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
using TrichesMEP.Hidro.Revit.Shafts;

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
        private double _declividade;
        private bool _contraEscoamento;
        private readonly EstadoTracadoRamal _estado = new EstadoTracadoRamal();
        private readonly Stack<MontadorRamal.PassoMontadoRamal> _passosMontados = new Stack<MontadorRamal.PassoMontadoRamal>();
        private ElementId _tuboId;
        private int _conectorId, _montagens;
        private double? _quedaDaPonta;
        private DerivacaoRamal _origemLateral;
        private UltimoTrechoRamal _ultimoTrecho;
        private SaidaRamal _saida;
        private MontadorRamal.PerfilRamal _perfil;
        private Color _cor;
        private double _nivelMm;
        private PreviaRamal _previa;
        private BarraTracadoRamal _barra;
        private DicaTracadoRamal _cartao, _faixa;
        // A curva medida depende do tipo e do DN. Uma recusa só restringe a combinação ensaiada.
        private ElementId _tipoDaCurva;
        private double _dnDaCurva;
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
        private TrechoPrincipalRamal[] _principais;
        private ColunaPrumadaRamal[] _prumadas;
        private readonly Dictionary<(int Tipo, int Sistema, double DnColuna, double DnRamal, int Angulo), MedidaEntradaPrumadaRamal>
            _medidasPrumada = new Dictionary<(int, int, double, double, int), MedidaEntradaPrumadaRamal>();
        // O destino sob o cursor ou fixado, e a ponta livre capturada nele. A ligação física é do MontadorRamal.
        private DestinoRamal _destino;
        private GeometriaMontagemRamal _geometria;
        private RotaRamal _rotaEnsaiada;
        private (int Tubo, int Porta, int? Corpo, int? Alvo, int? PortaAlvo, bool Reuso,
            int? Prumada, int? Angulo, double? Corte) _ligacaoEnsaiada;
        private string _familiaDaPrevia;
        private string _descricaoDoEncaixe;

        private SessaoTracadoRamal(UIApplication app, double declividade, bool contraEscoamento)
        {
            _app = app; _ui = app.ActiveUIDocument; _doc = _ui.Document;
            _vistaId = _ui.ActiveGraphicalView.Id; _declividade = declividade; _contraEscoamento = contraEscoamento;
        }

        internal static bool MostrarSeAtiva()
        {
            if (_atual == null || _atual._descartada) return false;
            _atual._barra?.Activate(); return true;
        }

        /// <summary>Fecha o traçado aberto antes de outro comando: o hook dele tomaria o Esc da seleção do outro comando.</summary>
        internal static void EncerrarSeAtiva() => _atual?.Dispose();

        /// <summary>Confere, antes de o comando pedir tubo e declividade, se o traçado pode abrir na vista ativa.</summary>
        internal static void ExigirPlanta(UIApplication app)
        {
            UIDocument ui = app.ActiveUIDocument;
            ViewPlan planta = ui == null ? null : PreviaRamal.PlantaDePiso(ui.ActiveGraphicalView);
            if (planta == null || ui.Document.IsFamilyDocument || ui.Document.IsReadOnly)
                throw new InvalidOperationException("Abra uma planta de piso de um projeto editável.");
            // Com a aba da vista destacada, a janela dela não fica dentro da principal e a entrada do traçado não a alcança.
            if (JanelaNativa.LocalizarVista(app.MainWindowHandle, JanelaDaVista.Area(ui, planta.Id)) == IntPtr.Zero)
                throw new InvalidOperationException("Não foi possível identificar a planta dentro da janela principal do Revit. " +
                    "Se a aba da vista está destacada, encaixe-a de volta e chame o comando de novo.");
        }

        internal static void Iniciar(UIApplication app, ElementId tuboId, int conectorId, double declividade) =>
            IniciarOrientado(app, tuboId, conectorId, declividade, false);

        internal static void IniciarOrientado(UIApplication app, ElementId tuboId, int conectorId, double declividade,
            bool contraEscoamento, MontadorRamal.PerfilRamal perfil = null) => Abrir(app, tuboId, conectorId, declividade, null, null, contraEscoamento, perfil);

        internal static void IniciarDerivacaoOrientada(UIApplication app, DerivacaoRamal origem, double declividade,
            double dnRamalMm, bool contraEscoamento) =>
            Abrir(app, new ElementId(origem.TuboId), null, declividade, origem, dnRamalMm, contraEscoamento);

        private static void Abrir(UIApplication app, ElementId tuboId, int? porta, double declividade, DerivacaoRamal origem,
            double? diametroRamalMm, bool contraEscoamento, MontadorRamal.PerfilRamal perfil = null)
        {
            if (_atual != null) throw new InvalidOperationException("Encerre o traçado interativo já aberto.");
            SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false);
            SessaoShafts.EncerrarSeAtiva();
            var sessao = new SessaoTracadoRamal(app, declividade, contraEscoamento); _atual = sessao;
            try
            {
                if (_evento == null) _evento = ExternalEvent.Create(_handler);
                if (origem == null) sessao.DefinirOrigem(tuboId, porta.Value, perfil);
                else sessao.DefinirOrigemLateral(origem, diametroRamalMm.Value);
                sessao._previa = new PreviaRamal(sessao._ui);
                sessao.AtualizarCurva(sessao._saida, contraEscoamento);
                sessao._barra = new BarraTracadoRamal(app.MainWindowHandle, sessao.PedirPelaBarra, sessao.PedirOpcoes);
                sessao.MostrarOpcoes();
                AreaViewportRamal area = JanelaDaVista.Area(sessao._ui, sessao._vistaId);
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
                string local = origem == null ? $"{tuboId.IntegerValue}:{porta}" : $"corpo do tubo {origem.TuboId}";
                Log.Info($"Traçar Ramal: origem {local}, DN {sessao._saida.DiametroMm:0.##}, {declividade:0.##}%, " +
                    $"{sessao._pontas.Length} pontas livres candidatas" + (sessao._avisoEnsaio == null ? "." : "; " + sessao._avisoEnsaio));
            }
            catch { sessao.Dispose(); throw; }
        }

        private UltimoTrechoRamal TrechoParaReaproveitar(Element origem, int conectorId) =>
            origem is Pipe tubo ? MontadorRamal.UltimoTrecho(tubo, conectorId, _passosMontados.Any(p => p.EncaixaDireto(tubo.Id))) : null;

        private void DefinirOrigem(ElementId tuboId, int conectorId, MontadorRamal.PerfilRamal perfil = null) =>
            PrepararOrigem(tuboId, conectorId, _declividade, _contraEscoamento, perfil).Invoke();

        // No desfazer, toda leitura que pode falhar ocorre antes de assimilar o grupo.
        // A sessão só troca a origem depois que o Revit confirma a alteração.
        private Action PrepararOrigem(ElementId tuboId, int conectorId, double declividade, bool contra, MontadorRamal.PerfilRamal perfil = null)
        {
            Element elemento = _doc.GetElement(tuboId);
            perfil ??= MontadorRamal.PerfilRamal.Ler(elemento, conectorId);
            var saida = SaidaDaPonta(elemento, conectorId, declividade, contra, perfil);
            XYZ eixo = DestinosDeDescarga.Portas(elemento).Lookup(conectorId).CoordinateSystem.BasisZ;
            var ultimo = contra ? null : TrechoParaReaproveitar(elemento, conectorId);
            var candidatos = LerCandidatos(tuboId, perfil);
            return () =>
            {
                _declividade = declividade;
                _contraEscoamento = contra;
                _saida = saida;
                _quedaDaPonta = -100 * eixo.Z / Math.Sqrt(eixo.X * eixo.X + eixo.Y * eixo.Y);
                _origemLateral = null;
                _ultimoTrecho = ultimo;
                _conectorId = conectorId;
                (_tuboId, _perfil, _cor, _nivelMm, _pontas, _principais, _prumadas) = candidatos;
            };
        }

        private void DefinirOrigemLateral(DerivacaoRamal origem, double dnRamalMm)
        {
            var tubo = _doc.GetElement(new ElementId(origem.TuboId)) as Pipe;
            var trecho = MontadorRamal.TrechoDeOrigem(tubo);
            double tolerancia = _doc.Application.ShortCurveTolerance * Medida.MmPorPe;
            var corte = trecho.Projetar(origem.PontoMm.X, origem.PontoMm.Y, TracadoRamal.ComprimentoMinimoMm(trecho.DiametroMm, tolerancia));
            if (corte == null || Math.Abs(corte.PontoMm.Z - origem.PontoMm.Z) > TracadoRamal.ToleranciaDeLigacaoMm)
                throw new OrigemRecusada("Falta espaço para a junção nesse ponto da principal. Escolha um ponto mais ao centro.");
            _saida = SaidaDaPrincipal(corte, dnRamalMm, _declividade);
            _origemLateral = corte;
            _quedaDaPonta = null;
            (_tuboId, _perfil, _cor, _nivelMm, _pontas, _principais, _prumadas) = LerCandidatos(tubo.Id, MontadorRamal.PerfilRamal.Ler(tubo, 0));
        }

        private static SaidaRamal SaidaDaPonta(Element origem, int conectorId, double queda, bool contra,
            MontadorRamal.PerfilRamal perfil) => perfil.SaidaDeElemento(origem, conectorId, queda, contra);

        private SaidaRamal SaidaDaPrincipal(DerivacaoRamal corte, double dn, double queda)
        {
            double minimo = TracadoRamal.ComprimentoMinimoMm(dn, _doc.Application.ShortCurveTolerance * Medida.MmPorPe);
            return corte.SaidaPara(corte.PontoMm.X + 1, corte.PontoMm.Y, queda, minimo, 45, dn)
                ?? corte.SaidaPara(corte.PontoMm.X + 1, corte.PontoMm.Y, queda, minimo, 90, dn)
                ?? throw new OrigemRecusada("A queda da principal não permite definir uma saída por junção ou tê.");
        }

        private (ElementId, MontadorRamal.PerfilRamal, Color, double, PontaLivreRamal[], TrechoPrincipalRamal[], ColunaPrumadaRamal[])
            LerCandidatos(ElementId id, MontadorRamal.PerfilRamal perfil) =>
            (id, perfil, perfil.Cor, perfil.NivelMm,
                MontadorRamal.PontasLivres(_doc, _vistaId, id), MontadorRamal.TrechosPrincipais(_doc, _vistaId, id),
                PrumadasDoRamal.Ler(_doc, _vistaId, id));

        private void AtualizarCurva(SaidaRamal saida, bool contra)
        {
            var tipo = _perfil.Tipo;
            if (tipo == _tipoDaCurva && Math.Abs(_dnDaCurva - saida.DiametroMm) <= TracadoRamal.ToleranciaDeDnMm) return;
            // A criação da amostra e a reversão do grupo também disparam DocumentoAlterado durante a sessão.
            Montando(() =>
            {
                if (UsarPontaReal(contra)) EnsaiarCurvaReal(_tuboId, _conectorId, saida);
                else EnsaiarEmTuboProvisorio(saida);
            });
            _tipoDaCurva = tipo;
            _dnDaCurva = saida.DiametroMm;
        }

        private bool UsarPontaReal(bool contra) => _origemLateral == null && !_saida.BocaDePeca && !contra;

        private void EnsaiarEmTuboProvisorio(SaidaRamal saida)
        {
            // A amostra só toca um tubo independente, inclusive ao partir de uma peça.
            XYZ horizontal = new XYZ(saida.DirecaoX, saida.DirecaoY, 0).Normalize();
            XYZ eixo = horizontal - XYZ.BasisZ * (saida.DeclividadePercentual / 100);
            double comprimento = 4 * saida.ComprimentoMinimoMm / Medida.MmPorPe;
            XYZ fim = saida.OrigemMm.EmPes() + XYZ.BasisZ.CrossProduct(horizontal) * comprimento;
            using (var grupo = new TransactionGroup(_doc, "Amostra da curva do ramal"))
            {
                if (grupo.Start() != TransactionStatus.Started) throw new InvalidOperationException("O ensaio da curva não iniciou.");
                try
                {
                    ElementId id;
                    using (var tx = new Transaction(_doc, "Preparar amostra do tipo de tubo"))
                    {
                        if (tx.Start() != TransactionStatus.Started) throw new InvalidOperationException("O ensaio da curva não iniciou.");
                        Pipe amostra = _perfil.Criar(_doc, fim - eixo * comprimento, fim, saida.DiametroMm);
                        id = amostra.Id;
                        if (tx.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("O Revit recusou a amostra da curva.");
                    }
                    var tubo = (Pipe)_doc.GetElement(id);
                    int porta = MontadorRamal.EscolherOrigem(tubo, fim).Id;
                    var medida = MontadorRamal.Saida(tubo, porta, saida.DeclividadePercentual);
                    if (Math.Abs(medida.DiametroMm - saida.DiametroMm) > TracadoRamal.ToleranciaDeDnMm)
                        throw new OrigemRecusada("O tipo de tubo não aceitou o DN informado.");
                    EnsaiarCurvaReal(id, porta, medida);
                }
                finally { if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack(); }
            }
        }

        /// <summary>Monta e reverte uma rota a 45° para a prévia desenhar a curva que este tipo de tubo realmente cria
        /// (preferências de roteamento). Repete ao trocar tipo ou DN.</summary>
        private void EnsaiarCurvaReal(ElementId tuboId, int porta, SaidaRamal saida)
        {
            _previa.EsquecerCurva();
            _avisoEnsaio = null;
            RotaRamal rota = TracadoRamal.RotaDeEnsaio(saida);
            if (rota == null) return;
            XYZ[] pontos = rota.EmPes();
            Exception leitura = null;
            try
            {
                MontadorRamal.Ensaiar(_doc, tuboId, porta, rota, r =>
                {
                    // A montagem passou: uma falha daqui em diante é da leitura da peça, não do tipo de tubo.
                    try
                    {
                        double perna = _previa.UsarCurvaReal(r.ConexoesIds[1], pontos[0], pontos[1], pontos[2]);
                        string pecas = MontadorRamal.Pecas(_doc, r.ConexoesIds.Skip(1));
                        Log.Info(perna > 0 ? $"Traçar Ramal: curva de 45° deste tipo de tubo: {pecas}, perna de {perna * Medida.MmPorPe:0.#} mm."
                            : $"Traçar Ramal: a curva de 45° deste tipo de tubo ({pecas}) precisa ser medida na rota apontada.");
                    }
                    catch (Exception ex) { leitura = ex; }
                });
            }
            // Só a recusa da montagem: as conferências de Montar e a API do Revit criando as peças. As exceções do Revit
            // não derivam das do .NET. Outra falha é defeito e sobe com a causa.
            catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException
                || ex is Autodesk.Revit.Exceptions.ApplicationException)
            {
                Log.Erro("Traçar Ramal: o ensaio da curva real falhou.", ex);
                _avisoEnsaio = "A montagem de ensaio falhou com este tipo de tubo: " + ex.Message;
                _erro = RestricaoDaCurva;
            }
            if (leitura != null) Log.Erro("Traçar Ramal: a geometria da curva será medida na montagem da prévia apontada.", leitura);
        }

        // O modelo muda por obra da própria sessão: enquanto isso DocumentoAlterado não a invalida.
        private void Montando(Action montar)
        {
            _montando = true;
            try { montar(); }
            finally { _montando = false; }
        }

        private void MostrarOpcoes() =>
            _barra.DefinirOpcoes(new OpcoesTracadoRamal(_declividade, _saida.DiametroMm, _contraEscoamento));

        private void PedirOpcoes(OpcoesTracadoRamal novas)
        {
            if (!_descartada && _estado.PedirOpcoes(novas, _ocupada))
                Acordar("O Revit não recebeu o ajuste do ramal.");
        }

        private void ProcessarAjusteOuCancelar()
        {
            if (_estado.CancelamentoPedido) { Dispose(); return; }
            var novas = _estado.RetirarOpcoes();
            if (novas == null) return;
            _ocupada = true;
            try
            {
                AtualizarDesfazer();
                AplicarOpcoesDaBarra(novas);
            }
            finally
            {
                _ocupada = false;
                if (!_descartada && _estado.CancelamentoPedido) Dispose();
                if (!_descartada) AtualizarBarra();
            }
        }

        private void AplicarOpcoesDaBarra(OpcoesTracadoRamal novas)
        {
            double dnOrigem = _origemLateral?.Trecho.DiametroMm ?? _saida.DiametroMm;
            string recusa = novas.ValidarAjuste(dnOrigem, _origemLateral != null);
            if (recusa != null) { _barra.AvisarAjuste(recusa); return; }
            double dn = _origemLateral == null ? dnOrigem : novas.DiametroMm.Value;
            double queda = novas.DeclividadePercentual.Value;
            bool contra = novas.ContraEscoamento;
            if (dn == _saida.DiametroMm && queda == _declividade && contra == _contraEscoamento)
            {
                MostrarOpcoes();
                return;
            }
            if (queda < DeclividadeRamal.MinimoUsual(dn))
            {
                double? confirmada = JanelaDeclividadeRamal.ConfirmarAbaixoDoUsual(_barra.Handle, dn, queda);
                if (!confirmada.HasValue || _descartada || _estado.CancelamentoPedido) return;
                if (_invalidada || !ContextoAtual()) { EncerrarInvalidada(); return; }
                queda = confirmada.Value;
            }
            if (!TentarAlterarSaida(dn, queda, contra)) return;
            MostrarOpcoes();
            RedesenharComAjuste();
        }

        private bool TentarAlterarSaida(double dn, double queda, bool contra)
        {
            try
            {
                Element origem = _doc.GetElement(_tuboId);
                var saida = _origemLateral == null ? SaidaDaPonta(origem, _conectorId, queda, contra, _perfil)
                    : SaidaDaPrincipal(_origemLateral, dn, queda);
                var ultimo = _origemLateral == null && !contra ? TrechoParaReaproveitar(origem, _conectorId) : null;
                // Só substituir o estado ativo depois de conferir a ponta e a amostra do novo DN.
                AtualizarCurva(saida, contra);
                _saida = saida;
                _declividade = queda;
                _contraEscoamento = contra;
                _ultimoTrecho = ultimo;
                return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException ||
                ex is Autodesk.Revit.Exceptions.ArgumentException || ex is Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                Log.Info("Traçar Ramal: ajuste recusado: " + ex.Message);
                _barra.AvisarAjuste(ex.Message);
                return false;
            }
        }

        private void RedesenharComAjuste()
        {
            Ponto? ponto = _estado.Fixado ? _estado.Destino : _cursor ?? _estado.Destino;
            bool capturar = !_estado.Fixado || TuboCapturado.HasValue;
            EsquecerDestino();
            _erro = RestricaoDaCurva;
            _cartao.Ocultar();
            if (ponto.HasValue) AplicarDestino(ponto.Value, capturar);
            else _previa.Ocultar();
        }

        private void ContinuarDaPonta(ResultadoMontagemRamal resultado)
        {
            DefinirOrigem(resultado.TuboFinalId, resultado.ConectorFinalId);
            AtualizarCurva(_saida, _contraEscoamento);
            MostrarOpcoes();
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
            if (_descartada) return;
            if (acao == AcaoTracadoRamal.DesfazerTrecho)
            {
                if (!_estado.PedirDesfazer(_passosMontados.Count > 0, _ocupada)) return;
            }
            else PedirPelaVista(acao, 0, 0);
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

        private QuadroCursorRamal CapturarCamera() =>
            JanelaDaVista.CapturarCamera(JanelaDaVista.Obter(_ui, _vistaId), _ui.ActiveGraphicalView);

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
            _destino = AvaliarOrientado(p, raio, capturar);
            // Um pixel na planta costuma representar mais que a tolerância angular de uma bolsa.
            // Perto do cruzamento, usa a interseção dos eixos para manter o último DN na sua direção.
            if (capturar && !_contraEscoamento && _origemLateral == null && _destino.CorpoApontado != null)
            {
                var corte = ToqueRamal.NoProlongamento(_ultimoTrecho, _destino.CorpoApontado,
                    Math.Max(raio, _saida.DiametroMm));
                if (corte != null) _destino = AvaliarOrientado(corte.PontoMm, 0.01, true, somenteHorizontal: true);
            }
            if (capturar && _destino.PontaApontada == null && _destino.CorpoApontado == null && _destino.Prumada == null)
            {
                var preferida = _destino.Alternativas.FirstOrDefault(a => a.Id == _estado.Atual?.Id)
                    ?? _destino.Alternativas.FirstOrDefault();
                var toque = ToqueRamal.Encontrar(preferida?.Rota.PontosMm, _saida.OrigemMm, p,
                    _saida.DiametroMm, _principais);
                if (toque != null) _destino = AvaliarOrientado(toque.PontoMm, 0.01, true, somenteHorizontal: true);
            }
            if (_destino.SaidaLateral != null) _saida = _destino.SaidaLateral;
            _estado.AtualizarDestino(_destino.PontoMm, _destino.Alternativas);
            DesenharAtual();
        }
        // Sem o cursor guardado, voltar ao mesmo ponto recalcula o destino em vez de manter a prévia oculta.
        private void EsquecerDestino()
        {
            _destino = null; _cursor = null; _rotaEnsaiada = null; _geometria = null;
            _estado.ReiniciarDestino();
        }

        // A amostra provisória requer luva. Na boca direta, confira a curva pela própria rota quando faltar a amostra.
        private string RestricaoDaCurva => _saida.BocaDePeca ? null : _avisoEnsaio;

        private DestinoRamal AvaliarOrientado(Ponto p, double raio, bool capturar, bool somenteHorizontal = false) =>
            DestinoRamal.AvaliarComPrumadas(_saida, _pontas, _principais, somenteHorizontal ? null : _prumadas, p, raio, capturar,
                RestricaoDaCurva, _quedaDaPonta, _contraEscoamento, _origemLateral, _ultimoTrecho, MedirEntrada);

        private MedidaEntradaPrumadaRamal MedirEntrada(TrechoColunaRamal trecho, int angulo)
        {
            double dn = _saida.DiametroMm;
            var chave = (trecho.TipoPrumadaId, trecho.SistemaId, trecho.DiametroMm, dn, angulo);
            if (_medidasPrumada.TryGetValue(chave, out var medida)) return medida;
            Montando(() =>
            {
                var tubo = _doc.GetElement(new ElementId(trecho.TuboId)) as Pipe
                    ?? throw new InvalidOperationException("A prumada indicada não está mais disponível.");
                medida = MontadorRamal.MedirEntradaPrumada(tubo, _perfil, dn, angulo);
            });
            return _medidasPrumada[chave] = medida;
        }

        private PlanoChegadaPrumadaRamal PlanoPrumada => _estado.Atual?.ChegadaPrumada;

        private ResultadoMontagemRamal MontarAtual()
        {
            var alternativa = _estado.Atual;
            if (PlanoPrumada != null)
                return MontadorRamal.MontarNaPrumada(_doc, _tuboId, _conectorId, alternativa.Rota, _origemLateral, _perfil, PlanoPrumada);
            if (_destino.Reaproveitamento != null)
                return MontadorRamal.MontarReaproveitando(_doc, _destino.Reaproveitamento, alternativa);
            return _contraEscoamento
                ? MontadorRamal.MontarContraEscoamento(_doc, _tuboId, _conectorId, alternativa.Rota, _destino.PontaApontada,
                    _origemLateral, _destino.CorpoApontado, _perfil)
                : MontadorRamal.MontarComDerivacao(_doc, _tuboId, _conectorId, alternativa.Rota, _destino.PontaApontada,
                    _origemLateral, _destino.CorpoApontado, _perfil);
        }
        // A rota de declividade constante termina no joelho. O eixo gráfico vai até a boca da junção.
        private static XYZ[] EixoDaPrevia(AlternativaRamal alternativa)
        {
            var pontos = alternativa.Rota.EmPes();
            var plano = alternativa.ChegadaPrumada;
            return plano?.VerticeMm != null ? pontos.Append(plano.BocaMm.EmPes()).ToArray() : pontos;
        }

        private void DesenharAtual()
        {
            _previa.CursorNaMontante = _contraEscoamento;
            _familiaDaPrevia = null;
            _descricaoDoEncaixe = null;
            _erro = _destino?.SemRota;
            while (_estado.Atual != null)
            {
                var rota = _estado.Atual.Rota;
                // Para um contato, a mesma montagem da confirmação mede as bolsas e a posição real da boca.
                // Na planta livre a amostra da curva é reutilizada quando disponível.
                bool medir = _origemLateral != null || TuboCapturado.HasValue ||
                    (rota.PontosMm.Count > 2 && !_previa.TemCurvaReal);
                GeometriaMontagemRamal geometria = null;
                if (medir)
                {
                    var chave = (_tuboId.IntegerValue, _conectorId, _destino.CorpoApontado?.TuboId,
                        _destino.PontaApontada?.TuboId, _destino.PontaApontada?.ConectorId, _destino.Reaproveitamento != null,
                        PlanoPrumada?.TuboId, PlanoPrumada?.AnguloNominalGraus, PlanoPrumada?.ZCentroCorteMm);
                    try
                    {
                        if (_rotaEnsaiada == null || !_ligacaoEnsaiada.Equals(chave) ||
                            _rotaEnsaiada.DiametroMm != rota.DiametroMm || !_rotaEnsaiada.PontosMm.SequenceEqual(rota.PontosMm))
                        {
                            Montando(() => _geometria = GeometriaMontagemRamal.Ensaiar(_doc, MontarAtual));
                            _rotaEnsaiada = rota; _ligacaoEnsaiada = chave;
                        }
                        geometria = _geometria;
                    }
                    catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException ||
                        ex is Autodesk.Revit.Exceptions.ApplicationException &&
                        !(ex is Autodesk.Revit.Exceptions.RegenerationFailedException) &&
                        !(ex is Autodesk.Revit.Exceptions.ModificationForbiddenException))
                    {
                        _erro = "O Revit recusou o encaixe desta rota. " + ex.Message;
                        _estado.RecusarMontagemAtual();
                        continue;
                    }
                }
                _erro = _destino.AvisoPara(_estado.Atual, _origemLateral?.TuboId);
                // A descrição de uma junção já ensaiada acompanha a rota azul. Um aviso posterior conserva o próprio tom.
                if (geometria != null && (NaPrincipal || _origemLateral != null) && _destino.PontaApontada == null && _avisoEnsaio == null)
                    _descricaoDoEncaixe = _erro;
                _previa.Atualizar(EixoDaPrevia(_estado.Atual), rota.DiametroMm / Medida.MmPorPe, _cor, TuboCapturado.HasValue,
                    _estado.Alternativas.Where(a => a != _estado.Atual).Select(EixoDaPrevia), geometria);
                _familiaDaPrevia = geometria == null ? (rota.PontosMm.Count > 2 ? _previa.FamiliaCurva : null)
                    : string.Join(", ", geometria.Pecas.Select(f => f.Familia).Distinct());
                break;
            }
            if (_estado.Atual == null)
            {
                var contato = _destino?.CorpoApontado;
                if (contato == null) _previa.Ocultar();
                else
                {
                    var referencia = _destino.Reaproveitamento?.Tubo.FixaMm ?? _saida.OrigemMm;
                    double angulo = AnguloDoContato(contato, referencia);
                    Montando(() => _familiaDaPrevia = _previa.MostrarContato(contato, referencia, _saida.DiametroMm,
                        angulo, _cor, _declividade));
                    _erro = string.Join("\n", new[] { _erro, _familiaDaPrevia }.Where(s => !string.IsNullOrWhiteSpace(s)));
                }
            }
            AtualizarBarra();
        }
        private static double AnguloDoContato(DerivacaoRamal corte, Ponto origem)
        {
            var a = corte.Trecho.InicioMm; var b = corte.Trecho.FimMm;
            double x = b.X-a.X, y = b.Y-a.Y, dx = corte.PontoMm.X-origem.X, dy = corte.PontoMm.Y-origem.Y;
            double norma = Math.Sqrt((x*x+y*y)*(dx*dx+dy*dy));
            return norma > 0 && Math.Abs(x*dx+y*dy)/norma < Math.Cos(67.5*Math.PI/180) ? 90 : 45;
        }
        private bool NaPeca => _destino?.PontaApontada?.BocaDePeca == true;
        private bool NaPrincipal => _destino?.CorpoApontado != null;
        private int? TuboCapturado => _estado.Atual == null ? null :
            PlanoPrumada?.TuboId ?? _destino?.PontaApontada?.TuboId ?? _destino?.CorpoApontado?.TuboId;
        private void AtualizarDesfazer() =>
            _barra?.AtualizarDesfazer(_passosMontados.Count > 0, _ocupada, _montagens == 1 && _passosMontados.Count == 0);

        private void AtualizarBarra()
        {
            _barra?.HabilitarAjustes(!_ocupada);
            AtualizarDesfazer();
            _barra?.Atualizar(TextoTracadoRamal.PainelParaDestino(_estado, _nivelMm, _erro, _ocupada, TuboCapturado, _resultado,
                NaPrincipal, _origemLateral != null, _contraEscoamento, _destino?.CorpoApontado?.Trecho.DiametroMm ?? _origemLateral?.Trecho.DiametroMm, NaPeca));
            if (_faixa == null || _entrada == null) return;
            _faixa.MostrarNoTopo(TextoTracadoRamal.Atalhos(_estado, _ocupada, TuboCapturado.HasValue, _principais.Length > 0 || _prumadas.Length > 0), _entrada.Area);
            if (_estado.Fixado || _ocupada) _cartao.Ocultar();
        }
        private void MostrarCartao(int x, int y)
        {
            var contato = _destino?.CorpoApontado;
            if (_destino?.Prumada != null)
            {
                var captura = _destino.Prumada;
                var rota = _estado.Atual?.Rota;
                double? inicio = rota?.PontosMm[0].Z ?? captura.ZChegadaMm;
                double? alvo = PlanoPrumada?.ZBocaMm ?? captura.ZAlvoColunaMm;
                _cartao.DefinirCorte(inicio - _nivelMm, alvo - _nivelMm, rota != null, rota, naPrumada: true,
                    diagonalMm: PlanoPrumada?.ProjecaoDiagonalMm ?? 0);
            }
            else if (contato != null && _estado.Atual == null && !_contraEscoamento)
            {
                Ponto origem = _destino.Reaproveitamento?.Tubo.FixaMm ?? _saida.OrigemMm;
                Ponto boca = _previa.BocaDaProposta?.EmMm() ?? contato.PontoMm;
                double dx = boca.X-origem.X, dy = boca.Y-origem.Y;
                double chegada = origem.Z - Math.Sqrt(dx*dx+dy*dy)*_declividade/100;
                _cartao.DefinirCorte(chegada-_nivelMm, boca.Z-_nivelMm, _previa.BocaDaProposta != null);
            }
            else if (_estado.Atual != null && contato != null && _destino.Reaproveitamento != null && _geometria?.Tubos.Length > 0)
            {
                var rota = _estado.Atual.Rota;
                var ultimo = _geometria.Tubos[_geometria.Tubos.Length-1];
                XYZ centro = contato.PontoMm.EmPes();
                XYZ boca = ultimo.Inicio.DistanceTo(centro)<ultimo.Fim.DistanceTo(centro) ? ultimo.Inicio : ultimo.Fim;
                _cartao.DefinirCorte(rota.PontosMm[0].Z-_nivelMm, boca.EmMm().Z-_nivelMm, true, rota);
            }
            else _cartao.DefinirCorte(null, null, false);
            string texto = PlanoPrumada != null ? TextoTracadoRamal.CartaoNaPrumada(_estado, _nivelMm, _erro)
                : TextoTracadoRamal.CartaoParaDestino(_estado, _erro, TuboCapturado, NaPrincipal, NaPeca);
            if (texto.Length == 0) { _cartao.Ocultar(); return; }
            _cartao.MostrarJunto(texto, TextoTracadoRamal.Tom(_estado, _erro == _descricaoDoEncaixe ? null : _erro), x, y, _entrada.Area);
        }

        private void EmIdle(object sender, IdlingEventArgs e)
        { AtualizarEmContexto(true); }

        private void FocarVistaSeLivre()
        {
            if (!_barra.EditandoParametros) _entrada.FocarVista();
        }

        private void Pulsar(object sender, EventArgs e)
        {
            if (_descartada || _ocupada) return;
            bool naPlanta = _entrada.TentarCursor(out _, out _), cursor = naPlanta && !_estado.Fixado;
            // Com o cursor na planta, Espaço, Enter e Esc são da sessão, com o destino fixado ou não: sem o foco
            // na vista, o Enter abriria a vista selecionada no Navegador e encerraria o traçado.
            if (naPlanta) FocarVistaSeLivre();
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
                    AreaViewportRamal area = JanelaDaVista.Area(_ui, _vistaId);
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
            if (acao == AcaoTracadoRamal.Nenhuma) { ProcessarAjusteOuCancelar(); return; }
            _ocupada = true;
            string concluida = null;
            try
            {
                if (acao == AcaoTracadoRamal.DesfazerTrecho)
                {
                    PrepararAlteracao();
                    DesfazerUltimoTrecho(out concluida);
                    RetomarPreviaMovel();
                    return;
                }
                if ((acao == AcaoTracadoRamal.FixarDestino || acao == AcaoTracadoRamal.FixarPontoLivre) && !_estado.Fixado)
                    acao = FixarNoClique(acao);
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
                if (acao == AcaoTracadoRamal.Confirmar && _estado.PodeConfirmar)
                {
                    _previa.ExigirDisponivel();
                    PrepararAlteracao();
                    var passo = FotografarPasso();
                    ResultadoMontagemRamal resultado = null;
                    Montando(() => resultado = MontarAtual());
                    concluida = "O trecho foi criado";
                    ConcluirMontagem(resultado, passo);
                }
            }
            catch (Exception ex)
            {
                _erro = ex.Message; Log.Erro("Traçar Ramal: ação recusada.", ex);
                // A montagem reverte sua transação. A sessão conserva o destino para ajuste/revisão,
                // salvo se o usuário já pediu para encerrar: aí a falha é avisada antes de fechar.
                if (concluida != null || _invalidada || _estado.CancelamentoPedido || !ContextoAtual())
                {
                    if (concluida != null) _erro = concluida + ", mas não foi possível continuar: " + _erro;
                    // Depois do Esc, só o botão fecha o aviso: um segundo Esc o fecharia antes da leitura.
                    EncerrarComAviso(_erro, _estado.CancelamentoPedido);
                }
            }
            finally
            {
                _ocupada = false;
                if (!_descartada && _estado.CancelamentoPedido) Dispose();
                // Habilita já: Esc ou clique enfileirados durante a montagem não podem esperar o próximo Idling.
                if (!_descartada) { AtualizarBarra(); FocarVistaSeLivre(); _entrada.HabilitarSeDisponivel(); }
            }
        }

        private void PrepararAlteracao()
        {
            // O clique na barra suspende a entrada. Durante a transação, o hook precisa absorver
            // os cliques e o Enter repetido, mantendo o Esc disponível.
            _entrada.HabilitarSeDisponivel();
            AtualizarBarra();
        }

        private MontadorRamal.PassoMontadoRamal FotografarPasso()
        {
            // A saída lateral divide a principal e só admite o desfazer nativo. Uma ligação no destino encerra a sessão.
            if (_origemLateral != null || TuboCapturado.HasValue) return null;
            return new MontadorRamal.PassoMontadoRamal(_doc.GetElement(_tuboId), _conectorId,
                _declividade, _saida.DiametroMm, _contraEscoamento);
        }

        private void ConcluirMontagem(ResultadoMontagemRamal resultado, MontadorRamal.PassoMontadoRamal passo)
        {
            _montagens++;
            string pecas = MontadorRamal.Pecas(_doc, resultado.ConexoesIds);
            _resultado = PlanoPrumada != null ? TextoTracadoRamal.CriadoNaPrumada(_estado.Atual, pecas)
                : TextoTracadoRamal.CriadoParaDestino(_estado.Atual.Rota, pecas, resultado.Conectado ? TuboCapturado : null, NaPrincipal, NaPeca);
            Log.Info($"Traçar Ramal: {_resultado} Tubo final {resultado.TuboFinalId.IntegerValue}.");
            if (resultado.Conectado) { Encerrar(_resultado); return; }
            if (passo != null)
            {
                passo.Registrar(resultado);
                _passosMontados.Push(passo);
            }
            ContinuarDaPonta(resultado);
            RetomarPreviaMovel();
        }

        private void DesfazerUltimoTrecho(out string concluida)
        {
            Action retomar = ReverterPasso(_passosMontados.Peek());
            concluida = "O trecho foi desfeito";
            retomar();
            _passosMontados.Pop();
            _montagens--;
            _resultado = "Último trecho desfeito.";
            AtualizarCurva(_saida, _contraEscoamento);
            MostrarOpcoes();
        }

        private Action ReverterPasso(MontadorRamal.PassoMontadoRamal passo)
        {
            Action retomar = null;
            Montando(() => passo.Desfazer(_doc, () => retomar = PrepararOrigem(passo.TuboId, passo.ConectorId,
                passo.Declividade, passo.ContraEscoamento)));
            return retomar;
        }

        private void RetomarPreviaMovel()
        {
            EsquecerDestino();
            _previa.Ocultar();
            _cartao.Ocultar();
            _erro = _familiaDaPrevia = _descricaoDoEncaixe = null;
            _ligacaoEnsaiada = default;
            _cameraPedido = null;
            _destinoPedido = null;
            _camera = CapturarCamera();
        }

        /// <summary>Em ponto livre, o clique esquerdo fixa e já confirma, para o traçado seguir de clique em clique.
        /// A ligação a outro tubo, que encerra a sessão, e o botão direito esperam a confirmação.</summary>
        private AcaoTracadoRamal FixarNoClique(AcaoTracadoRamal acao)
        {
            // Congela coordenadas do modelo correspondentes ao clique, nunca pixels da tela.
            var atual = CapturarCamera();
            if (!_destinoPedido.HasValue || !_cameraPedido.MesmoEnquadramento(atual))
            {
                _camera = atual;
                // Reavalia já no enquadramento novo: a prévia mostra o que o próximo clique fará e o aviso
                // fica até o cursor se mover.
                if (_cursor.HasValue) { _escalaCursor = atual.UnidadesPorPixel; AplicarDestino(_cursor.Value); }
                _erro = "A vista mudou durante o clique. Confira a prévia e clique novamente.";
                return AcaoTracadoRamal.Nenhuma;
            }
            AplicarDestino(_destinoPedido.Value, acao == AcaoTracadoRamal.FixarDestino);
            if (!_estado.Fixar()) return AcaoTracadoRamal.Nenhuma;
            Log.Info($"Traçar Ramal: destino fixado, rota {_estado.Atual.Id}" +
                (PlanoPrumada != null ? $", entrada na prumada {TuboCapturado}." :
                 NaPrincipal ? $", derivação na principal {TuboCapturado}." :
                 TuboCapturado.HasValue ? $", presa à boca {TuboCapturado}." : ", ponto livre."));
            return TuboCapturado.HasValue ? AcaoTracadoRamal.Nenhuma : _estado.Interpretar(acao);
        }

        private void Invalidar(string motivo) { _invalidada = true; _motivoInvalidacao = motivo; _entrada?.Suspender(); }
        private void VistaAtivada(object sender, ViewActivatedEventArgs e)
        { if (!ContextoAtual()) Invalidar(ContextoMudou); }
        private void DocumentoAlterado(object sender, DocumentChangedEventArgs e) =>
            ConferirAlteracao(e.GetDocument().Equals(_doc));

        private void ConferirAlteracao(bool mesmoDocumento)
        {
            if (mesmoDocumento && !_montando) Invalidar("O modelo mudou durante a prévia. Inicie o traçado novamente.");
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
            ["familiaDaPrevia"] = _familiaDaPrevia, ["previaDesenhada"] = _previa?.DesenhouQuadro ?? false,
            ["desenhoContraFluxo"] = _contraEscoamento, ["reaproveitamento"] = _destino?.Reaproveitamento != null,
            ["contatoEmPlanta"] = _destino?.CorpoApontado?.TuboId,
            ["opcao"] = _estado.Atual?.Id, ["quantidadeOpcoes"] = _estado.Quantidade, ["montagens"] = _montagens,
            ["tuboOrigemId"] = _tuboId?.IntegerValue, ["conectorOrigemId"] = _origemLateral == null ? (int?)_conectorId : null,
            ["derivacaoOrigemId"] = _origemLateral?.TuboId, ["derivacaoDestinoId"] = _destino?.CorpoApontado?.TuboId,
            ["contraEscoamento"] = _contraEscoamento, ["dnRamalMm"] = _saida?.DiametroMm,
            ["erro"] = _motivoInvalidacao ?? _erro };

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
