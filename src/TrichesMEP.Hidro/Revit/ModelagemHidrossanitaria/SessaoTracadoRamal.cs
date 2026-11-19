using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Sessão sem transação durante navegação. Entrada nativa apenas enfileira intenções.</summary>
    internal sealed class SessaoTracadoRamal : IDisposable
    {
        private static SessaoTracadoRamal _atual;
        // O Revit pode continuar usando o ExternalEvent após Execute; não liberar dentro do callback.
        private static readonly Evento _handler = new Evento();
        private static ExternalEvent _evento;
        private static JObject _ultimo;
        private readonly UIApplication _app;
        private readonly UIDocument _ui;
        private readonly Document _doc;
        private readonly ElementId _vistaId;
        private readonly double _declividade;
        private readonly EstadoTracadoRamal _estado = new EstadoTracadoRamal();
        private ElementId _tuboId;
        private int _conectorId, _montagens;
        private XYZ _origem, _eixo;
        private Color _cor;
        private double _dnMm, _nivelMm, _minimoMm;
        private PreviaRamal _previa;
        private BarraTracadoRamal _barra;
        // Sobre a planta, sem foco nem clique: cartão junto do cursor e faixa de atalhos no topo da vista.
        private DicaTracadoRamal _cartao, _faixa;
        private string _avisoEnsaio, _resultado, _despedida;
        // Por que o último destino livre não tem rota (TracadoRamal.CalcularAlternativas); nulo com rota ou captura.
        private string _motivoSemRota;
        private EntradaViewportRamal _entrada;
        private DispatcherTimer _pulso;
        // A ação pendente e o pedido de encerrar ficam no estado (EstadoTracadoRamal.Pedir).
        private bool _inscrita, _ocupada, _montando, _descartada, _invalidada;
        private string _erro;
        private DateTime _ultimoFrame, _ultimaArea;
        private QuadroCursorRamal _camera, _cameraPedido;
        private Ponto? _destinoPedido, _cursor;
        private double _escalaCursor; // mm por pixel em que a captura mostrada foi avaliada
        // Captura visual: pontas livres candidatas e a que está sob o cursor. A ligação física é do MontadorRamal.
        private PontaLivreRamal[] _pontas = new PontaLivreRamal[0];
        private CapturaRamal _captura;
        private int _sistemaId;

        private SessaoTracadoRamal(UIApplication app, double declividade)
        {
            _app = app; _ui = app.ActiveUIDocument; _doc = _ui.Document;
            _vistaId = _ui.ActiveGraphicalView.Id; _declividade = declividade;
        }
        internal static bool MostrarSeAtiva()
        {
            if (_atual == null || _atual._descartada) return false;
            _atual._barra?.Activate(); return true;
        }
        internal static void Iniciar(UIApplication app, ElementId tuboId, int conectorId, double declividade)
        {
            if (_atual != null) throw new InvalidOperationException("Encerre o traçado interativo já aberto.");
            var sessao = new SessaoTracadoRamal(app, declividade); _atual = sessao;
            try
            {
                if (_evento == null) _evento = ExternalEvent.Create(_handler);
                sessao.DefinirOrigem(tuboId, conectorId);
                sessao._previa = new PreviaRamal(sessao._ui);
                sessao.EnsaiarCurvaReal();
                sessao._barra = new BarraTracadoRamal(app.MainWindowHandle, sessao.PedirPelaBarra);
                AreaViewportRamal area = sessao.Area();
                sessao._cartao = new DicaTracadoRamal(app.MainWindowHandle);
                sessao._faixa = new DicaTracadoRamal(app.MainWindowHandle);
                sessao.AtualizarBarra(); sessao._barra.Show(); sessao._barra.Posicionar(area);
                // O primeiro clique pode chegar antes do primeiro quadro: preparar a projeção antes de habilitar a entrada.
                sessao._camera = sessao.CapturarCamera();
                sessao._entrada = new EntradaViewportRamal(app.MainWindowHandle, sessao._barra.Handle,
                    area, sessao.PedirPelaVista);
                sessao._inscrita = true;
                app.Idling += sessao.EmIdle;
                app.ViewActivated += sessao.VistaAtivada;
                app.Application.DocumentChanged += sessao.DocumentoAlterado;
                app.Application.DocumentClosing += sessao.DocumentoFechando;
                sessao._pulso = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
                sessao._pulso.Tick += sessao.Pulsar;
                sessao._pulso.Start();
                sessao._entrada.FocarVista();
                sessao.AtualizarBarra();
                Log.Info($"Traçar Ramal: origem {tuboId.IntegerValue}:{conectorId}, DN {sessao._dnMm:0.##}, {declividade:0.##}%, " +
                    $"{sessao._pontas.Length} pontas livres candidatas" + (sessao._avisoEnsaio == null ? "." : "; " + sessao._avisoEnsaio));
            }
            catch { sessao.Dispose(); throw; }
        }

        private void DefinirOrigem(ElementId tuboId, int conectorId)
        {
            var tubo = _doc.GetElement(tuboId) as Pipe;
            Connector conector = tubo?.ConnectorManager.Lookup(conectorId);
            if (conector == null) throw new InvalidOperationException("A ponta de origem não está disponível.");
            Connector conferido = MontadorRamal.EscolherOrigem(tubo, conector.Origin);
            if (conferido.Id != conectorId) throw new InvalidOperationException("A ponta de continuação ficou ambígua.");
            XYZ eixo = conector.CoordinateSystem.BasisZ;
            if (!TracadoRamal.SaidaAlinhada(eixo.X, eixo.Y, eixo.Z, _declividade, out double queda))
                throw new InvalidOperationException(TextoTracadoRamal.SaidaDesalinhada(queda, _declividade));
            _tuboId = tuboId; _conectorId = conectorId;
            _origem = conector.Origin; _eixo = eixo;
            _dnMm = 2 * conector.Radius * Medida.MmPorPe;
            PipingSystemType sistema = MontadorRamal.Sistema(tubo);
            _cor = sistema?.LineColor; _sistemaId = sistema?.Id.IntegerValue ?? -1;
            _nivelMm = tubo.ReferenceLevel.ProjectElevation * Medida.MmPorPe;
            // Deixa espaço para a tomada das conexões. A montagem ainda verifica o comprimento real.
            _minimoMm = Math.Max(2 * _dnMm, _doc.Application.ShortCurveTolerance * Medida.MmPorPe);
            // Pontas livres de tubos retos visíveis na planta. O modelo não muda durante a prévia: lidas uma vez por origem.
            _pontas = new FilteredElementCollector(_doc, _vistaId).OfClass(typeof(Pipe)).Cast<Pipe>()
                .Where(t => t.Id != tuboId && !t.Pinned && (t.Location as LocationCurve)?.Curve is Line)
                .SelectMany(t => t.ConnectorManager.Connectors.Cast<Connector>()
                    .Where(c => c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping && !c.IsConnected
                        && c.Shape == ConnectorProfileType.Round)
                    .Select(c => new PontaLivreRamal(t.Id.IntegerValue, c.Id, EmMm(c.Origin), Vetor(c.CoordinateSystem.BasisZ),
                        2 * c.Radius * Medida.MmPorPe, MontadorRamal.Sistema(t)?.Id.IntegerValue ?? -1)))
                .ToArray();
        }

        /// <summary>Monta e reverte uma rota a 45° para a prévia desenhar a curva que este tipo de tubo realmente cria
        /// (preferências de roteamento). Uma vez por sessão: tipo e DN não mudam na continuação. Roda antes da inscrição
        /// em DocumentChanged (ver Iniciar): o ensaio revertido não chega a DocumentoAlterado.</summary>
        private void EnsaiarCurvaReal()
        {
            double modulo = Math.Sqrt(_eixo.X * _eixo.X + _eixo.Y * _eixo.Y);
            double x = _eixo.X / modulo * _dnMm, y = _eixo.Y / modulo * _dnMm;
            Ponto origem = EmMm(_origem);
            RotaRamal rota = TracadoRamal.CalcularAlternativas(origem, _eixo.X, _eixo.Y, origem.X + 8 * x - 3 * y,
                origem.Y + 8 * y + 3 * x, _dnMm, _declividade, _minimoMm).FirstOrDefault(a => a.Id == "45-final")?.Rota;
            if (rota == null) return;
            XYZ[] pontos = Pontos(rota);
            Exception leitura = null;
            try
            {
                MontadorRamal.Ensaiar(_doc, _tuboId, _conectorId, pontos, rota, r =>
                {
                    // A montagem passou: uma falha daqui em diante é da leitura da peça, não do tipo de tubo.
                    try
                    {
                        double perna = _previa.UsarCurvaReal(_doc, r.ConexoesIds[1], pontos[0], pontos[1], pontos[2]);
                        Log.Info($"Traçar Ramal: curva de 45° deste tipo de tubo: {Pecas(r.ConexoesIds.Skip(1))}, perna de {perna * Medida.MmPorPe:0.#} mm.");
                    }
                    catch (Exception ex) { leitura = ex; }
                });
            }
            // Só a recusa da montagem: as conferências de Montar e a API do Revit criando as peças. As exceções do Revit
            // não derivam das do .NET. Outra falha é defeito e sobe com a causa.
            catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException
                || ex is Autodesk.Revit.Exceptions.ApplicationException)
            {
                // A prévia segue com a curva nominal; confirmar daria o mesmo motivo, então o usuário já fica sabendo.
                Log.Erro("Traçar Ramal: o ensaio da curva real falhou.", ex);
                _erro = _avisoEnsaio = "A montagem de ensaio falhou com este tipo de tubo: " + ex.Message;
            }
            // Leitura falha não tira as rotas a 45°: a prévia só fica com a curva nominal.
            if (leitura != null) Log.Erro("Traçar Ramal: a montagem de ensaio passou, mas a leitura da curva real falhou; a prévia segue com a curva nominal.", leitura);
        }

        private void PedirPelaVista(AcaoTracadoRamal acao, int x, int y)
        {
            // Chamado pelo hook: não consultar Revit nem abrir janela aqui. Esc não descarta uma confirmação já pedida, e
            // depois dele nada mais entra (ver EstadoTracadoRamal.Pedir).
            if (_descartada || !_estado.Pedir(acao, _ocupada)) return;
            if (acao == AcaoTracadoRamal.FixarDestino || acao == AcaoTracadoRamal.FixarPontoLivre)
            {
                _cameraPedido = _camera;
                _destinoPedido = _cameraPedido != null && _cameraPedido.TentarProjetar(x, y, out Ponto p) ? p : (Ponto?)null;
            }
        }
        private void PedirPelaBarra(AcaoTracadoRamal acao)
        {
            // O clique na barra suspende a entrada, e o Esc logo depois ainda encerra: a política o aceita suspensa.
            PedirPelaVista(acao, 0, 0);
            try
            {
                var pedido = _evento.Raise();
                if (pedido != ExternalEventRequest.Accepted && pedido != ExternalEventRequest.Pending)
                    Invalidar("O Revit não recebeu a ação. Encerre e abra o traçado novamente.");
            }
            catch (Exception ex) { Invalidar(ex.Message); }
        }

        private bool ContextoAtual()
        {
            try { return _doc.IsValidObject && !_doc.IsReadOnly && _app.ActiveUIDocument?.Document.Equals(_doc) == true
                && _app.ActiveUIDocument.ActiveGraphicalView?.Id == _vistaId; }
            // Sem como ler, a sessão encerra como se o contexto tivesse mudado; o log guarda a causa.
            catch (Exception ex) { Log.Erro("Traçar Ramal: não foi possível ler a vista ou o documento ativos.", ex); return false; }
        }
        private UIView VistaUi() => _ui.GetOpenUIViews().First(v => v.ViewId == _vistaId);
        private AreaViewportRamal Area()
        {
            var r = VistaUi().GetWindowRectangle();
            return new AreaViewportRamal { Esquerda = r.Left, Topo = r.Top, Direita = r.Right, Base = r.Bottom };
        }
        private QuadroCursorRamal CapturarCamera()
        {
            var vistaUi = VistaUi(); var r = vistaUi.GetWindowRectangle(); var cantos = vistaUi.GetZoomCorners();
            View vista = _ui.ActiveGraphicalView;
            return new QuadroCursorRamal(r.Left, r.Top, r.Right, r.Bottom,
                EmMm(cantos[0]), EmMm(cantos[1]), Vetor(vista.RightDirection), Vetor(vista.UpDirection));
        }
        private static Ponto EmMm(XYZ p) => new Ponto(p.X * Medida.MmPorPe, p.Y * Medida.MmPorPe, p.Z * Medida.MmPorPe);
        private static Ponto Vetor(XYZ p) => new Ponto(p.X, p.Y, p.Z);

        private bool AtualizarDestino(int x, int y, bool forcar = false)
        {
            if (_estado.Fixado) return false;
            _camera = CapturarCamera();
            if (!_camera.TentarProjetar(x, y, out Ponto p))
            {
                _estado.AtualizarDestino(default, Array.Empty<AlternativaRamal>()); _captura = null;
                _previa.Ocultar(); _erro = "A posição não pertence à área válida da planta."; AtualizarBarra(); return false;
            }
            // Compara o cursor, não o destino: com uma ponta capturada o destino é a ponta e não acompanha o cursor.
            // A escala entra porque o alcance da captura é em pixels: o zoom com o cursor parado muda a ponta capturada.
            double escala = _camera.UnidadesPorPixel;
            if (!forcar && _estado.Destino.HasValue && _cursor.HasValue && Math.Abs(escala - _escalaCursor) < 1e-9)
            {
                var anterior = _cursor.Value;
                if (Math.Abs(p.X - anterior.X) < 0.1 && Math.Abs(p.Y - anterior.Y) < 0.1) return _estado.Atual != null;
            }
            _cursor = p; _escalaCursor = escala;
            AplicarDestino(p);
            return _estado.Atual != null;
        }
        /// <summary>Perto de uma ponta livre o destino passa a ser a ponta: rotas que chegam alinhadas a ela, ou a recusa
        /// com o motivo. <paramref name="capturar"/> falso mantém o ponto livre sob o cursor.</summary>
        private void AplicarDestino(Ponto p, bool capturar = true)
        {
            // Alcance de 12 px lógicos em torno do cursor, e nunca menor que um diâmetro do tubo.
            double raio = Math.Max(_dnMm, 12 * System.Windows.Media.VisualTreeHelper.GetDpi(_barra).DpiScaleX
                * (_camera?.UnidadesPorPixel ?? 0));
            _captura = capturar ? CapturaRamal.NoCursor(_pontas, p.X, p.Y, raio, q => CapturaRamal.Avaliar(EmMm(_origem),
                _eixo.X, _eixo.Y, _sistemaId, _dnMm, _declividade, _minimoMm, q)) : null;
            PontaLivreRamal ponta = _captura?.Ponta;
            // Ensaio reprovado: confirmar uma rota com curva falharia pelo mesmo motivo. Só a reta fica, com o aviso a sessão
            // inteira; atrás da saída ou com a reta curta vale o motivo com a medida, fora do eixo, o do ensaio.
            string motivo = null;
            var alternativas = _captura?.Alternativas ?? TracadoRamal.CalcularAlternativas(EmMm(_origem), _eixo.X, _eixo.Y,
                p.X, p.Y, _dnMm, _declividade, _minimoMm, _avisoEnsaio != null, out motivo);
            _motivoSemRota = motivo;
            if (_avisoEnsaio != null) alternativas = alternativas.Where(a => a.Rota.PontosMm.Count == 2).ToArray();
            _estado.AtualizarDestino(ponta?.PosicaoMm ?? p, alternativas); _erro = _captura?.Aviso ?? _avisoEnsaio;
            DesenharAtual();
        }
        private void DesenharAtual()
        {
            if (_estado.Atual == null)
            {
                _previa.Ocultar();
                _erro = _captura?.Recusa ?? _motivoSemRota ?? _avisoEnsaio + " Só o ramal reto fica disponível.";
            }
            else
            {
                _previa.Atualizar(Pontos(_estado.Atual.Rota), _dnMm / Medida.MmPorPe, _cor, _captura != null,
                    _estado.Alternativas.Where(a => a != _estado.Atual).Select(a => Pontos(a.Rota)));
            }
            AtualizarBarra();
        }
        private static XYZ[] Pontos(RotaRamal rota) => rota.PontosMm
            .Select(p => new XYZ(p.X, p.Y, p.Z) / Medida.MmPorPe).ToArray();
        private int? TuboCapturado => _captura == null || _estado.Atual == null ? (int?)null : _captura.Ponta.TuboId;
        // Família e tipo de cada conexão criada: a prova de que a peça é a do tipo de tubo.
        private string Pecas(IEnumerable<ElementId> ids) => string.Join(", ", ids
            .Select(id => (_doc.GetElement(id) as FamilyInstance)?.Symbol).Where(s => s != null)
            .Select(s => s.FamilyName + " : " + s.Name).Distinct());
        private void AtualizarBarra()
        {
            _barra?.Atualizar(_estado, _nivelMm, _erro, _ocupada, TuboCapturado, _resultado);
            if (_faixa == null || _entrada == null) return;
            // Faixa de atalhos no topo da planta; o cartão só existe com a prévia móvel.
            _faixa.MostrarNoTopo(TextoTracadoRamal.Atalhos(_estado, _ocupada, TuboCapturado.HasValue), 0, _entrada.Area);
            if (_estado.Fixado || _ocupada) _cartao.Ocultar();
        }
        private void MostrarCartao(int x, int y)
        {
            string texto = TextoTracadoRamal.Cartao(_estado, _erro, TuboCapturado);
            if (texto.Length == 0) { _cartao.Ocultar(); return; }
            // Verde: rota pronta. Âmbar: liga com aviso. Vermelho: não há rota, com o motivo.
            _cartao.MostrarJunto(texto, _estado.Atual == null ? 2 : string.IsNullOrEmpty(_erro) ? 0 : 1, x, y, _entrada.Area);
        }

        private void EmIdle(object sender, IdlingEventArgs e)
        { AtualizarEmContexto(true); }

        private void Pulsar(object sender, EventArgs e)
        {
            if (_descartada || _ocupada) return;
            bool naPlanta = _entrada.TentarCursor(out _, out _), cursor = naPlanta && !_estado.Fixado;
            // Com o cursor na planta, Espaço, Enter e Esc são da sessão, com o destino fixado ou não: sem o foco
            // na vista, o Enter abriria a vista selecionada no Navegador e encerraria o traçado.
            if (naPlanta) _entrada.FocarVista();
            if (!cursor) _cartao?.Ocultar(); // cursor fora da planta ou Revit em segundo plano
            if (_estado.Pendente == AcaoTracadoRamal.Nenhuma && !_estado.CancelamentoPedido && !_invalidada && !cursor) return;
            try
            {
                // Apenas acorda a API; não consultar Document, UIView ou desenhar no timer WPF.
                var pedido = _evento.Raise();
                if (pedido != ExternalEventRequest.Accepted && pedido != ExternalEventRequest.Pending)
                    Invalidar("O Revit não recebeu a atualização da prévia.");
            }
            catch (Exception ex) { Invalidar(ex.Message); }
        }

        private void AtualizarEmContexto(bool idling)
        {
            if (_descartada || _ocupada) return;
            if (_invalidada || !ContextoAtual()) { EncerrarInvalidada(); return; }
            try
            {
                if (DateTime.UtcNow - _ultimaArea >= TimeSpan.FromMilliseconds(150))
                {
                    _ultimaArea = DateTime.UtcNow;
                    AreaViewportRamal area = Area();
                    bool mudou = !area.MesmaArea(_entrada.Area);
                    _entrada.AtualizarArea(area);
                    // Vista movida ou redimensionada: a barra e a faixa acompanham.
                    if (mudou) { _barra.Posicionar(area); AtualizarBarra(); }
                }
                if (idling) _entrada.HabilitarSeDisponivel();
                ProcessarAcao();
                if (_descartada) return;
                if (!_estado.Fixado && DateTime.UtcNow - _ultimoFrame >= TimeSpan.FromMilliseconds(40))
                {
                    _ultimoFrame = DateTime.UtcNow;
                    if (_entrada.TentarCursor(out int x, out int y)) { AtualizarDestino(x, y); MostrarCartao(x, y); }
                }
            }
            catch (Exception ex) { _erro = ex.Message; Log.Erro("Traçado interativo", ex); Dispose(); Dialogos.Aviso(_erro); }
        }

        private void ProcessarAcao()
        {
            if (_descartada || _ocupada) return;
            if (_invalidada || !ContextoAtual()) { EncerrarInvalidada(); return; }
            AcaoTracadoRamal acao = _estado.RetirarPendente();
            if (acao == AcaoTracadoRamal.Nenhuma) { if (_estado.CancelamentoPedido) Dispose(); return; }
            _ocupada = true;
            bool montagemConcluida = false;
            try
            {
                if ((acao == AcaoTracadoRamal.FixarDestino || acao == AcaoTracadoRamal.FixarPontoLivre) && !_estado.Fixado)
                {
                    // Congela coordenadas do modelo correspondentes ao clique, nunca pixels da tela.
                    var atual = CapturarCamera();
                    if (_destinoPedido.HasValue && _cameraPedido.MesmoEnquadramento(atual))
                    {
                        // Botão esquerdo prende à ponta livre capturada; o direito fixa o ponto livre do clique.
                        AplicarDestino(_destinoPedido.Value, acao == AcaoTracadoRamal.FixarDestino);
                        if (_estado.Fixar())
                            Log.Info($"Traçar Ramal: destino fixado, rota {_estado.Atual.Id}" +
                                (TuboCapturado.HasValue ? $", presa à ponta do tubo {TuboCapturado}." : ", ponto livre."));
                    }
                    else
                    {
                        _camera = atual;
                        // Reavalia já no enquadramento novo: a prévia mostra o que o próximo clique fará e o aviso
                        // fica até o cursor se mover.
                        if (_cursor.HasValue) { _escalaCursor = atual.UnidadesPorPixel; AplicarDestino(_cursor.Value); }
                        _erro = "A vista mudou durante o clique. Confira a prévia e clique novamente.";
                    }
                }
                else if (acao == AcaoTracadoRamal.Alternar && _estado.Quantidade > 1)
                {
                    // O motivo de uma montagem recusada era da rota anterior: a nova volta ao aviso da captura.
                    _erro = _captura?.Aviso ?? _avisoEnsaio; _estado.Alternar(); DesenharAtual();
                }
                else if (acao == AcaoTracadoRamal.AjustarDestino)
                {
                    // O clique pode ter mudado o destino ou desligado a captura sem atualizar o cursor do último frame.
                    // Recalcular também ao voltar ao mesmo pixel, para a prévia coincidir com o próximo clique.
                    _estado.Ajustar(); _cursor = null; _erro = null; _pulso.Start();
                }
                else if (acao == AcaoTracadoRamal.Confirmar && _estado.PodeConfirmar)
                {
                    _previa.ExigirDisponivel();
                    var rota = _estado.Atual.Rota;
                    // Entrada ligada durante a montagem também quando a confirmação veio da barra, cujo clique a
                    // suspendeu: cliques, Enter e Espaço chegam aqui e são ignorados enquanto _ocupada, em vez de ir ao
                    // Revit (o Enter repetiria o último comando). O Esc encerra mesmo com ela suspensa.
                    _entrada.HabilitarSeDisponivel(); AtualizarBarra();
                    ResultadoMontagemRamal resultado;
                    _montando = true;
                    try { resultado = MontadorRamal.Montar(_doc, _tuboId, _conectorId, Pontos(rota), rota, _captura?.Ponta); }
                    finally { _montando = false; }
                    _montagens++;
                    montagemConcluida = true;
                    _resultado = $"Criado: {rota.PontosMm.Count - 1} tubo(s), {rota.ComprimentoHorizontalMm / 1000:0.00} m; peças: " +
                        Pecas(resultado.ConexoesIds) + (resultado.Conectado ? $"; ligado à ponta do tubo {TuboCapturado}." : ".");
                    Log.Info($"Traçar Ramal: {_resultado} Tubo final {resultado.TuboFinalId.IntegerValue}.");
                    // Ligado a uma ponta de destino, o ramal não tem ponta livre para continuar; sem ligação, a sessão segue.
                    if (resultado.Conectado) { _despedida = _resultado; Dispose(); return; }
                    // IDs retornados após a montagem; não reusar Connector anterior à regeneração/commit.
                    DefinirOrigem(resultado.TuboFinalId, resultado.ConectorFinalId);
                    _estado.ReiniciarDestino(); _captura = null; _previa.Ocultar(); _erro = null; _camera = CapturarCamera(); _pulso.Start();
                }
            }
            catch (Exception ex)
            {
                _erro = ex.Message; Log.Erro("Traçado interativo: ação recusada", ex);
                // A montagem reverte sua transação. A sessão conserva o destino para ajuste/revisão,
                // salvo se o usuário já pediu para encerrar: aí a falha é avisada antes de fechar.
                if (montagemConcluida || _invalidada || _estado.CancelamentoPedido || !ContextoAtual())
                {
                    if (montagemConcluida) _erro = "O trecho foi criado, mas não foi possível continuar: " + _erro;
                    // Depois do Esc, só o botão fecha o aviso: um segundo Esc o fecharia antes da leitura.
                    Dispose(); Dialogos.Aviso(_erro, ignorarEsc: _estado.CancelamentoPedido);
                }
            }
            finally
            {
                _ocupada = false;
                if (!_descartada && _estado.CancelamentoPedido) Dispose();
                // Habilita já: Esc ou clique enfileirados durante a montagem não podem esperar o próximo Idling.
                if (!_descartada) { AtualizarBarra(); _entrada.FocarVista(); _entrada.HabilitarSeDisponivel(); }
            }
        }

        private void Invalidar(string motivo) { _invalidada = true; _erro = motivo; _entrada?.Suspender(); }
        private void VistaAtivada(object sender, ViewActivatedEventArgs e)
        { if (!ContextoAtual()) Invalidar("A vista ou o documento mudou. Inicie o traçado novamente."); }
        private void DocumentoAlterado(object sender, DocumentChangedEventArgs e)
        {
            if (!e.GetDocument().Equals(_doc)) return;
            if (!_montando) Invalidar("O modelo mudou durante a prévia. Inicie o traçado novamente.");
        }
        private void DocumentoFechando(object sender, DocumentClosingEventArgs e)
        { if (e.Document.Equals(_doc)) { Invalidar("O documento foi fechado."); Dispose(); } }
        private void EncerrarInvalidada()
        {
            string motivo = _erro ?? "A vista ou o documento mudou. Inicie o traçado novamente.";
            Dispose(); Dialogos.Aviso(motivo);
        }
        internal static JObject Diagnostico() => _atual?.Snapshot() ?? _ultimo ?? new JObject { ["ativa"] = false };
        private JObject Snapshot() => new JObject { ["ativa"] = !_descartada, ["fixado"] = _estado.Fixado,
            ["opcao"] = _estado.Atual?.Id, ["quantidadeOpcoes"] = _estado.Quantidade, ["montagens"] = _montagens,
            ["tuboOrigemId"] = _tuboId?.IntegerValue, ["conectorOrigemId"] = _conectorId, ["erro"] = _erro };
        public void Dispose()
        {
            if (_descartada) return;
            _descartada = true;
            _ultimo = Snapshot(); _estado.Encerrar();
            Limpar(() => { if (_pulso != null) { _pulso.Stop(); _pulso.Tick -= Pulsar; } });
            Limpar(() => _entrada?.Dispose());
            Limpar(() => _previa?.Dispose());
            if (_inscrita)
            {
                Limpar(() => _app.Idling -= EmIdle); Limpar(() => _app.ViewActivated -= VistaAtivada);
                Limpar(() => _app.Application.DocumentChanged -= DocumentoAlterado);
                Limpar(() => _app.Application.DocumentClosing -= DocumentoFechando);
            }
            Limpar(() => _barra?.Fechar());
            Limpar(() => _cartao?.Close());
            // Depois de confirmar, a faixa fica uns segundos com o que foi criado e fecha sozinha.
            Limpar(() => { if (_despedida != null && _entrada != null) _faixa?.Despedir(_despedida, _entrada.Area, TimeSpan.FromSeconds(5)); else _faixa?.Close(); });
            if (ReferenceEquals(_atual, this)) _atual = null;
        }
        private static void Limpar(Action acao) { try { acao(); } catch (Exception ex) { Log.Erro("Limpeza do traçado interativo", ex); } }
        private sealed class Evento : IExternalEventHandler
        {
            public string GetName() => "TrichesMEP Hidro: traçado interativo";
            public void Execute(UIApplication app) => _atual?.AtualizarEmContexto(false);
        }
    }
}
