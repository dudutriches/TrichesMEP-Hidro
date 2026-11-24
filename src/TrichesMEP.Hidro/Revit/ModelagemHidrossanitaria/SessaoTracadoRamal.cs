using System;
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
    /// <summary>Sessão sem transação durante navegação. Entrada nativa apenas enfileira intenções.
    /// O harness nativo (tests\nativo) chega a campos e métodos privados desta classe pelo nome:
    /// tests\TrichesMEP.Hidro.Tests confere que eles existem.</summary>
    internal sealed class SessaoTracadoRamal : IDisposable
    {
        private const string ContextoMudou = "A vista ou o documento mudou. Inicie o traçado novamente.";
        private static readonly TimeSpan IntervaloDaPrevia = TimeSpan.FromMilliseconds(40);
        private static readonly TimeSpan ConferenciaDaArea = TimeSpan.FromMilliseconds(150);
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
        private SaidaRamal _saida;
        private Color _cor;
        private double _nivelMm;
        private PreviaRamal _previa;
        private BarraTracadoRamal _barra;
        private DicaTracadoRamal _cartao, _faixa;
        // Com o ensaio reprovado, confirmar uma rota com curva falharia pelo mesmo motivo: só a reta fica, a sessão inteira.
        private string _avisoEnsaio;
        private string _resultado;
        private EntradaViewportRamal _entrada;
        private DispatcherTimer _pulso;
        private bool _inscrita, _ocupada, _montando, _descartada, _invalidada;
        // A mensagem do destino ou da última ação, na barra e no cartão.
        private string _erro;
        private string _motivoInvalidacao;
        private DateTime _ultimaPrevia, _ultimaArea;
        private QuadroCursorRamal _camera, _cameraPedido;
        private Ponto? _destinoPedido, _cursor;
        private double _escalaCursor; // mm por pixel em que a captura mostrada foi avaliada
        private PontaLivreRamal[] _pontas = new PontaLivreRamal[0];
        // O destino sob o cursor ou fixado, e a ponta livre capturada nele. A ligação física é do MontadorRamal.
        private DestinoRamal _destino;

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

        /// <summary>Confere, antes de o comando pedir tubo e declividade, se o traçado pode abrir na vista ativa.</summary>
        internal static void ExigirPlanta(UIApplication app)
        {
            UIDocument ui = app.ActiveUIDocument;
            ViewPlan planta = ui == null ? null : PreviaRamal.PlantaDePiso(ui.ActiveGraphicalView);
            if (planta == null || ui.Document.IsFamilyDocument || ui.Document.IsReadOnly)
                throw new InvalidOperationException("Abra uma planta de piso de um projeto editável.");
            // Com a aba da vista destacada, a janela dela não fica dentro da principal e a entrada do traçado não a alcança.
            if (EntradaViewportRamal.LocalizarVista(app.MainWindowHandle, AreaDaVista(ui, planta.Id)) == IntPtr.Zero)
                throw new InvalidOperationException("Não foi possível identificar a planta dentro da janela principal do Revit. " +
                    "Se a aba da vista está destacada, encaixe-a de volta e chame o comando de novo.");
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
                AreaViewportRamal area = AreaDaVista(sessao._ui, sessao._vistaId);
                sessao._cartao = new DicaTracadoRamal(app.MainWindowHandle);
                sessao._faixa = new DicaTracadoRamal(app.MainWindowHandle);
                sessao.AtualizarBarra(); sessao._barra.Show(); sessao._barra.Posicionar(area);
                // O primeiro clique pode chegar antes da primeira atualização da prévia: preparar a projeção antes de
                // habilitar a entrada.
                sessao._camera = sessao.CapturarCamera();
                sessao._entrada = new EntradaViewportRamal(app.MainWindowHandle, sessao._barra.Handle,
                    area, sessao.PedirPelaVista);
                sessao._inscrita = true;
                app.Idling += sessao.EmIdle;
                app.ViewActivated += sessao.VistaAtivada;
                app.Application.DocumentChanged += sessao.DocumentoAlterado;
                app.Application.DocumentClosing += sessao.DocumentoFechando;
                sessao._pulso = new DispatcherTimer(DispatcherPriority.Background) { Interval = IntervaloDaPrevia };
                sessao._pulso.Tick += sessao.Pulsar;
                sessao._pulso.Start();
                sessao._entrada.FocarVista();
                sessao.AtualizarBarra();
                Log.Info($"Traçar Ramal: origem {tuboId.IntegerValue}:{conectorId}, DN {sessao._saida.DiametroMm:0.##}, {declividade:0.##}%, " +
                    $"{sessao._pontas.Length} pontas livres candidatas" + (sessao._avisoEnsaio == null ? "." : "; " + sessao._avisoEnsaio));
            }
            catch { sessao.Dispose(); throw; }
        }

        private void DefinirOrigem(ElementId tuboId, int conectorId)
        {
            var tubo = _doc.GetElement(tuboId) as Pipe;
            _saida = MontadorRamal.Saida(tubo, conectorId, _declividade);
            _tuboId = tuboId; _conectorId = conectorId;
            _cor = MontadorRamal.Sistema(tubo)?.LineColor;
            _nivelMm = MontadorRamal.NivelMm(tubo);
            _pontas = MontadorRamal.PontasLivres(_doc, _vistaId, tuboId);
        }

        /// <summary>Monta e reverte uma rota a 45° para a prévia desenhar a curva que este tipo de tubo realmente cria
        /// (preferências de roteamento). Uma vez por sessão: tipo e DN não mudam na continuação.</summary>
        private void EnsaiarCurvaReal()
        {
            RotaRamal rota = TracadoRamal.RotaDeEnsaio(_saida);
            if (rota == null) return;
            XYZ[] pontos = rota.EmPes();
            Exception leitura = null;
            try
            {
                Montando(() => MontadorRamal.Ensaiar(_doc, _tuboId, _conectorId, rota, r =>
                {
                    // A montagem passou: uma falha daqui em diante é da leitura da peça, não do tipo de tubo.
                    try
                    {
                        double perna = _previa.UsarCurvaReal(r.ConexoesIds[1], pontos[0], pontos[1], pontos[2]);
                        string pecas = MontadorRamal.Pecas(_doc, r.ConexoesIds.Skip(1));
                        Log.Info(perna > 0 ? $"Traçar Ramal: curva de 45° deste tipo de tubo: {pecas}, perna de {perna * Medida.MmPorPe:0.#} mm."
                            : $"Traçar Ramal: a curva de 45° deste tipo de tubo ({pecas}) não tem geometria legível na planta; a prévia segue com a curva nominal.");
                    }
                    catch (Exception ex) { leitura = ex; }
                }));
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

        // O modelo muda por obra da própria sessão: enquanto isso DocumentoAlterado não a invalida.
        private void Montando(Action montar)
        {
            _montando = true;
            try { montar(); }
            finally { _montando = false; }
        }

        private void PedirPelaVista(AcaoTracadoRamal acao, int x, int y)
        {
            // Chamado pelo hook: não consultar Revit nem abrir janela aqui.
            if (_descartada || !_estado.Pedir(acao, _ocupada)) return;
            if (acao == AcaoTracadoRamal.FixarDestino || acao == AcaoTracadoRamal.FixarPontoLivre)
            {
                _cameraPedido = _camera;
                _destinoPedido = _cameraPedido != null && _cameraPedido.TentarProjetar(x, y, out Ponto p) ? p : (Ponto?)null;
            }
        }
        private void PedirPelaBarra(AcaoTracadoRamal acao)
        {
            PedirPelaVista(acao, 0, 0);
            Acordar("O Revit não recebeu a ação. Encerre e abra o traçado novamente.");
        }

        // Só acorda a API: nem o hook nem o timer do WPF consultam Document, UIView ou desenham.
        private void Acordar(string recusado)
        {
            try
            {
                var pedido = _evento.Raise();
                if (pedido != ExternalEventRequest.Accepted && pedido != ExternalEventRequest.Pending) Invalidar(recusado);
            }
            catch (Exception ex) { Log.Erro("Traçar Ramal: o Revit não aceitou acordar a sessão.", ex); Invalidar(ex.Message); }
        }

        private bool ContextoAtual()
        {
            try { return _doc.IsValidObject && !_doc.IsReadOnly && _app.ActiveUIDocument?.Document.Equals(_doc) == true
                && _app.ActiveUIDocument.ActiveGraphicalView?.Id == _vistaId; }
            // Sem como ler, a sessão encerra como se o contexto tivesse mudado; o log guarda a causa.
            catch (Exception ex) { Log.Erro("Traçar Ramal: não foi possível ler a vista ou o documento ativos.", ex); return false; }
        }
        private static UIView VistaUi(UIDocument ui, ElementId vistaId) => ui.GetOpenUIViews().First(v => v.ViewId == vistaId);
        internal static AreaViewportRamal AreaDaVista(UIDocument ui, ElementId vistaId)
        {
            var r = VistaUi(ui, vistaId).GetWindowRectangle();
            return new AreaViewportRamal { Esquerda = r.Left, Topo = r.Top, Direita = r.Right, Base = r.Bottom };
        }
        private QuadroCursorRamal CapturarCamera()
        {
            var vistaUi = VistaUi(_ui, _vistaId); var r = vistaUi.GetWindowRectangle(); var cantos = vistaUi.GetZoomCorners();
            View vista = _ui.ActiveGraphicalView;
            return new QuadroCursorRamal(r.Left, r.Top, r.Right, r.Bottom,
                cantos[0].EmMm(), cantos[1].EmMm(), vista.RightDirection.SemUnidade(), vista.UpDirection.SemUnidade());
        }

        /// <param name="forcar">Nenhuma chamada da sessão o liga; o harness nativo o informa por posição.</param>
        private bool AtualizarDestino(int x, int y, bool forcar = false)
        {
            if (_estado.Fixado) return false;
            _camera = CapturarCamera();
            if (!_camera.TentarProjetar(x, y, out Ponto p))
            {
                EsquecerDestino();
                _previa.Ocultar(); _erro = "A posição não pertence à área válida da planta."; AtualizarBarra(); return false;
            }
            // Compara o cursor, não o destino: com uma ponta capturada o destino é a ponta e não acompanha o cursor.
            // A escala entra porque o alcance da captura é em pixels: o zoom com o cursor parado muda a ponta capturada.
            double escala = _camera.UnidadesPorPixel;
            if (!forcar && _cursor.HasValue && Math.Abs(escala - _escalaCursor) < 1e-9)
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
            double raio = CapturaRamal.RaioMm(_saida.DiametroMm, System.Windows.Media.VisualTreeHelper.GetDpi(_barra).DpiScaleX,
                _camera?.UnidadesPorPixel ?? 0);
            _destino = DestinoRamal.Avaliar(_saida, _pontas, p, raio, capturar, _avisoEnsaio);
            _estado.AtualizarDestino(_destino.PontoMm, _destino.Alternativas);
            DesenharAtual();
        }
        // Sem o cursor guardado, voltar ao mesmo ponto recalcula o destino em vez de manter a prévia oculta.
        private void EsquecerDestino() { _destino = null; _cursor = null; _estado.ReiniciarDestino(); }
        private void DesenharAtual()
        {
            _erro = _estado.Atual == null ? _destino?.SemRota : _destino?.Aviso;
            if (_estado.Atual == null) _previa.Ocultar();
            else
                _previa.Atualizar(_estado.Atual.Rota.EmPes(), _saida.DiametroMm / Medida.MmPorPe, _cor, _destino?.Captura != null,
                    _estado.Alternativas.Where(a => a != _estado.Atual).Select(a => a.Rota.EmPes()));
            AtualizarBarra();
        }
        private int? TuboCapturado => _estado.Atual == null ? null : _destino?.Captura?.Ponta.TuboId;
        private void AtualizarBarra()
        {
            _barra?.Atualizar(TextoTracadoRamal.Painel(_estado, _nivelMm, _erro, _ocupada, TuboCapturado, _resultado));
            if (_faixa == null || _entrada == null) return;
            _faixa.MostrarNoTopo(TextoTracadoRamal.Atalhos(_estado, _ocupada, TuboCapturado.HasValue), _entrada.Area);
            if (_estado.Fixado || _ocupada) _cartao.Ocultar();
        }
        private void MostrarCartao(int x, int y)
        {
            string texto = TextoTracadoRamal.Cartao(_estado, _erro, TuboCapturado);
            if (texto.Length == 0) { _cartao.Ocultar(); return; }
            _cartao.MostrarJunto(texto, TextoTracadoRamal.Tom(_estado, _erro), x, y, _entrada.Area);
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
            if (!cursor) _cartao?.Ocultar();
            if (_estado.Pendente == AcaoTracadoRamal.Nenhuma && !_estado.CancelamentoPedido && !_invalidada && !cursor) return;
            Acordar("O Revit não recebeu a atualização da prévia.");
        }

        private void AtualizarEmContexto(bool idling)
        {
            if (_descartada || _ocupada) return;
            if (_invalidada || !ContextoAtual()) { EncerrarInvalidada(); return; }
            try
            {
                if (DateTime.UtcNow - _ultimaArea >= ConferenciaDaArea)
                {
                    _ultimaArea = DateTime.UtcNow;
                    AreaViewportRamal area = AreaDaVista(_ui, _vistaId);
                    bool mudou = !area.MesmaArea(_entrada.Area);
                    _entrada.AtualizarArea(area);
                    if (mudou) { _barra.Posicionar(area); AtualizarBarra(); }
                }
                if (idling) _entrada.HabilitarSeDisponivel();
                ProcessarAcao();
                if (_descartada) return;
                if (!_estado.Fixado && DateTime.UtcNow - _ultimaPrevia >= IntervaloDaPrevia)
                {
                    _ultimaPrevia = DateTime.UtcNow;
                    if (_entrada.TentarCursor(out int x, out int y)) { AtualizarDestino(x, y); MostrarCartao(x, y); }
                }
            }
            catch (Exception ex) { _erro = ex.Message; Log.Erro("Traçar Ramal: a sessão falhou ao atualizar e foi encerrada.", ex); EncerrarComAviso(_erro); }
        }

        // Repete as guardas de AtualizarEmContexto: o harness nativo chama este método direto.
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
                else if (acao == AcaoTracadoRamal.Alternar && _estado.PodeAlternar)
                {
                    // O motivo de uma montagem recusada era da rota anterior: a nova volta ao aviso do destino.
                    _estado.Alternar(); DesenharAtual();
                }
                else if (acao == AcaoTracadoRamal.AjustarDestino)
                {
                    // O clique pode ter mudado o destino ou desligado a captura sem atualizar o cursor guardado na última
                    // atualização da prévia.
                    // Recalcular também ao voltar ao mesmo pixel, para a prévia coincidir com o próximo clique.
                    _estado.Ajustar(); _cursor = null; _erro = null;
                }
                else if (acao == AcaoTracadoRamal.Confirmar && _estado.PodeConfirmar)
                {
                    _previa.ExigirDisponivel();
                    var rota = _estado.Atual.Rota;
                    // Entrada ligada durante a montagem também quando a confirmação veio da barra, cujo clique a
                    // suspendeu: cliques, Enter e Espaço chegam aqui e são ignorados enquanto _ocupada, em vez de ir ao
                    // Revit (o Enter repetiria o último comando). O Esc encerra mesmo com ela suspensa.
                    _entrada.HabilitarSeDisponivel(); AtualizarBarra();
                    ResultadoMontagemRamal resultado = null;
                    Montando(() => resultado = MontadorRamal.Montar(_doc, _tuboId, _conectorId, rota, _destino?.Captura?.Ponta));
                    _montagens++;
                    montagemConcluida = true;
                    _resultado = TextoTracadoRamal.Criado(rota, MontadorRamal.Pecas(_doc, resultado.ConexoesIds),
                        resultado.Conectado ? TuboCapturado : null);
                    Log.Info($"Traçar Ramal: {_resultado} Tubo final {resultado.TuboFinalId.IntegerValue}.");
                    // Ligado a uma ponta de destino, o ramal não tem ponta livre para continuar; sem ligação, a sessão segue.
                    if (resultado.Conectado) { Encerrar(_resultado); return; }
                    // IDs retornados após a montagem; não reusar Connector anterior à regeneração/commit.
                    DefinirOrigem(resultado.TuboFinalId, resultado.ConectorFinalId);
                    EsquecerDestino(); _previa.Ocultar(); _erro = null; _camera = CapturarCamera();
                }
            }
            catch (Exception ex)
            {
                _erro = ex.Message; Log.Erro("Traçar Ramal: ação recusada.", ex);
                // A montagem reverte sua transação. A sessão conserva o destino para ajuste/revisão,
                // salvo se o usuário já pediu para encerrar: aí a falha é avisada antes de fechar.
                if (montagemConcluida || _invalidada || _estado.CancelamentoPedido || !ContextoAtual())
                {
                    if (montagemConcluida) _erro = "O trecho foi criado, mas não foi possível continuar: " + _erro;
                    // Depois do Esc, só o botão fecha o aviso: um segundo Esc o fecharia antes da leitura.
                    EncerrarComAviso(_erro, _estado.CancelamentoPedido);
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

        private void Invalidar(string motivo) { _invalidada = true; _motivoInvalidacao = motivo; _entrada?.Suspender(); }
        private void VistaAtivada(object sender, ViewActivatedEventArgs e)
        { if (!ContextoAtual()) Invalidar(ContextoMudou); }
        private void DocumentoAlterado(object sender, DocumentChangedEventArgs e)
        {
            if (!e.GetDocument().Equals(_doc)) return;
            if (!_montando) Invalidar("O modelo mudou durante a prévia. Inicie o traçado novamente.");
        }
        private void DocumentoFechando(object sender, DocumentClosingEventArgs e)
        { if (e.Document.Equals(_doc)) { Invalidar("O documento foi fechado."); Dispose(); } }
        private void EncerrarInvalidada() => EncerrarComAviso(_motivoInvalidacao ?? ContextoMudou);
        // A sessão fecha antes de o aviso abrir: com o diálogo na tela ela não pode continuar tomando a entrada.
        private void EncerrarComAviso(string aviso, bool ignorarEsc = false)
        {
            Dispose();
            Dialogos.Aviso(aviso, ignorarEsc);
        }

        internal static JObject Diagnostico() => _atual?.Snapshot() ?? _ultimo ?? new JObject { ["ativa"] = false };
        private JObject Snapshot() => new JObject { ["ativa"] = !_descartada, ["fixado"] = _estado.Fixado,
            ["opcao"] = _estado.Atual?.Id, ["quantidadeOpcoes"] = _estado.Quantidade, ["montagens"] = _montagens,
            ["tuboOrigemId"] = _tuboId?.IntegerValue, ["conectorOrigemId"] = _conectorId, ["erro"] = _motivoInvalidacao ?? _erro };

        public void Dispose() => Encerrar(null);

        /// <param name="despedida">O que a última confirmação criou: a faixa fica uns segundos com ele e fecha sozinha.</param>
        private void Encerrar(string despedida)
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
            Limpar(() => { if (despedida != null && _entrada != null) _faixa?.Despedir(despedida, _entrada.Area, TimeSpan.FromSeconds(5)); else _faixa?.Close(); });
            if (ReferenceEquals(_atual, this)) _atual = null;
        }
        private static void Limpar(Action acao) { try { acao(); } catch (Exception ex) { Log.Erro("Traçar Ramal: falha ao encerrar a sessão.", ex); } }
        private sealed class Evento : IExternalEventHandler
        {
            public string GetName() => "TrichesMEP Hidro: traçado interativo";
            public void Execute(UIApplication app) => _atual?.AtualizarEmContexto(false);
        }
    }
}
