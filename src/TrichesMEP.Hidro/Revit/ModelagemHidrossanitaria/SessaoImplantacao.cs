using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Janelas;
using UI = System.Windows;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class SessaoImplantacao : IDisposable, IExternalEventHandler
    {
        internal static SessaoImplantacao Atual { get; private set; }
        internal static bool Ensaiando(Document doc) => Atual?._montando == true && Atual._doc.Equals(doc);

        /// <summary>Fecha a sessão aberta antes de outro comando: o hook dela tomaria o Esc da seleção do outro comando.
        /// Sem devolver a seleção, o outro comando não recebe as peças do One Click como pré-seleção (o Apagar Sistema
        /// apagaria os sistemas delas sem pedir clique).</summary>
        internal static void EncerrarSeAtiva(bool devolverSelecao)
        {
            if (Atual == null) return;
            if (!devolverSelecao) Atual._selecaoAnterior = null;
            Atual.Dispose();
        }
        internal IReadOnlyList<ImplantacaoSanitaria> Opcoes { get; private set; }
        internal int Indice { get; private set; }
        internal ImplantacaoSanitaria Selecionada => _opcaoDesenhada ?? Opcoes[Indice];
        internal long RevisaoDesenhada => _previa.RevisaoDesenhada;
        internal long RevisaoPreparada => _previa.RevisaoPreparada;
        internal int VistaDesenhada => _previa.VistaDesenhada;
        internal int TriangulosDesenhados => _previa.TriangulosDesenhados;
        internal int FamiliasDesenhadas => _previa.FamiliasDesenhadas;
        internal int ArestasDeFamilias => _previa.ArestasDeFamilias;
        internal int TriangulosDeFamilias => _previa.TriangulosDeFamilias;
        internal int ConexoesDesenhadas => _previa.ConexoesDesenhadas;
        internal MontagemVisualDaPrevia MontagemDesenhada { get; private set; }
        internal long PassesTransparentes => _previa.PassesTransparentes;
        internal int Transparencia => PreviaImplantacao.Transparencia;
        internal Guid ServidorId => _previa.GetServerId();
        private readonly UIApplication _app;
        private readonly UIDocument _ui;
        private readonly Document _doc;
        private readonly ElementId _vista;
        private List<ElementId> _selecaoAnterior;
        private EntradaViewportRamal _entrada;
        private PreviaImplantacao _previa;
        private ExternalEvent _evento;
        private UI.Window _barra;
        private TextBlock _titulo;
        private TextBlock _resumoConexoes;
        private TextBlock _indicadores;
        private TextBlock _situacao;
        private UI.Controls.Button _detalhes;
        private int _passos;
        private int _proximaParaVerificar;
        private int _restantesParaVerificar;
        private bool _testandoReserva;
        private ImplantacaoSanitaria _opcaoDesenhada;
        private bool _rumoIndicado, _semMontagemCompleta, _unicaMontagem;
        private readonly List<string> _motivosDeRecusa = new List<string>();
        private readonly List<(int Indice, ImplantacaoSanitaria Opcao)> _estudosParciais =
            new List<(int, ImplantacaoSanitaria)>();
        private string _descricaoRumo;
        private bool _montando;
        private bool _perfilInterativo;
        private readonly Dictionary<(TipoTrechoSanitario, double), PerfilTuboDaPrevia> _perfis = new Dictionary<(TipoTrechoSanitario, double), PerfilTuboDaPrevia>();
        private readonly Dictionary<ImplantacaoSanitaria, MontagemVisualDaPrevia> _montagens = new Dictionary<ImplantacaoSanitaria, MontagemVisualDaPrevia>();
        private bool _fechar, _abrirDetalhes, _emDetalhes, _descartada;

        private SessaoImplantacao(UIApplication app, IReadOnlyList<ImplantacaoSanitaria> opcoes)
        {
            _app = app; _ui = app.ActiveUIDocument; _doc = _ui.Document;
            _vista = _ui.ActiveGraphicalView.Id; Opcoes = opcoes;
        }
        internal static void Iniciar(UIApplication app, IReadOnlyList<ImplantacaoSanitaria> opcoes, List<ElementId> selecaoAnterior, bool rumoIndicado = false)
            => Abrir(app, opcoes, null, true, selecaoAnterior, rumoIndicado);

        internal static void IniciarComRumo(UIApplication app, IReadOnlyList<ImplantacaoSanitaria> opcoes, List<ElementId> selecaoAnterior, string descricaoRumo)
            => Abrir(app, opcoes, null, true, selecaoAnterior, descricaoRumo != null, descricaoRumo);

        internal static void IniciarComFamilias(UIApplication app, IReadOnlyList<ImplantacaoSanitaria> opcoes,
            IReadOnlyDictionary<int, GeometriaVisualFamilia> familias)
            => Abrir(app, opcoes, familias, false, app.ActiveUIDocument.Selection.GetElementIds().ToList());

        private static void Abrir(UIApplication app, IReadOnlyList<ImplantacaoSanitaria> opcoes,
            IReadOnlyDictionary<int, GeometriaVisualFamilia> familias, bool perfilInterativo, List<ElementId> selecaoAnterior, bool rumoIndicado = false, string descricaoRumo = null)
        {
            EncerrarSeAtiva(devolverSelecao: true);
            SessaoTracadoRamal.EncerrarSeAtiva();
            if (opcoes == null || opcoes.Count == 0) throw new ArgumentException("Não foi encontrada uma interligação para as peças selecionadas.");
            var s = new SessaoImplantacao(app, opcoes) { _perfilInterativo = perfilInterativo, _rumoIndicado = rumoIndicado, _descricaoRumo = descricaoRumo };
            try
            {
                // O ensaio pode tocar o coletor selecionado e o Revit pode desmarcá-lo no rollback.
                s._selecaoAnterior = selecaoAnterior;
                s._previa = new PreviaImplantacao(app, s.Selecionada, familias);
                s._evento = ExternalEvent.Create(s);
                s.MontarBarra();
                var area = SessaoTracadoRamal.AreaDaVista(s._ui, s._vista);
                var handle = new WindowInteropHelper(s._barra).Handle;
                s._entrada = new EntradaViewportRamal(app.MainWindowHandle, handle, area, (acao, x, y) => s.Pedir(acao), true);
                Atual = s;
                app.Idling += s.EmIdle;
                app.ViewActivated += s.VistaAtivada;
                app.Application.DocumentChanged += s.ModeloAlterado;
                app.Application.DocumentClosing += s.Fechando;
                s.IniciarBusca(0, opcoes.Count);
                if (s._ui.Selection.GetElementIds().Count > 0)
                    s._ui.Selection.SetElementIds(Array.Empty<ElementId>());
                s._entrada.FocarVista(); s._entrada.HabilitarSeDisponivel();
            }
            catch { s.Dispose(); throw; }
        }

        private void MontarBarra()
        {
            _barra = new UI.Window { Title = "One Click Modelling", SizeToContent = SizeToContent.Height,
                FontFamily = Janelas.FonteDasJanelas.Familia,
                Width = 416, ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            new WindowInteropHelper(_barra).Owner = _app.MainWindowHandle;
            var painel = new StackPanel { Margin = new Thickness(12, 7, 12, 7) };
            _titulo = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, FontSize = 14 };
            painel.Children.Add(_titulo);
            _resumoConexoes = new TextBlock { TextWrapping = TextWrapping.Wrap };
            painel.Children.Add(_resumoConexoes);
            _indicadores = new TextBlock { TextWrapping = TextWrapping.Wrap };
            _situacao = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
            painel.Children.Add(_indicadores);
            painel.Children.Add(_situacao);
            if (_previa.AvisoDeVisibilidade != null)
                painel.Children.Add(new TextBlock { Text = _previa.AvisoDeVisibilidade, TextWrapping = TextWrapping.Wrap });
            var acoes = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            UI.Controls.Button Botao(string nome, AcaoTracadoRamal acao)
            {
                var b = new UI.Controls.Button { Content = nome, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 5, 0) };
                b.Click += (_, __) => Pedir(acao); acoes.Children.Add(b); return b;
            }
            Botao("Próxima · Espaço", AcaoTracadoRamal.Alternar);
            _detalhes = Botao("Detalhes", AcaoTracadoRamal.AjustarDestino);
            Botao("Fechar · Esc", AcaoTracadoRamal.Cancelar);
            painel.Children.Add(acoes); _barra.Content = painel;
            _barra.PreviewKeyDown += (_, e) =>
            {
                if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None) return;
                if (e.Key != System.Windows.Input.Key.Space && e.Key != System.Windows.Input.Key.Escape) return;
                e.Handled = true;
                if (!e.IsRepeat) Pedir(e.Key == System.Windows.Input.Key.Escape ? AcaoTracadoRamal.Cancelar : AcaoTracadoRamal.Alternar);
            };
            _barra.Closing += (_, e) => { if (!_descartada) { e.Cancel = true; Pedir(AcaoTracadoRamal.Cancelar); } };
            AtualizarTexto(); _barra.Show();
        }

        private void PosicionarBarra()
        {
            _barra.UpdateLayout();
            var area = SessaoTracadoRamal.AreaDaVista(_ui, _vista);
            var handle = new WindowInteropHelper(_barra).Handle;
            if (JanelaNativa.Area(handle, out var barra))
                JanelaNativa.MoverSemAtivar(handle, area.Esquerda + 12, Math.Max(area.Topo, area.Base - (barra.Base - barra.Topo) - 12));
        }

        private void AtualizarTexto()
        {
            _titulo.Text = (Indice + 1) + "/" + Opcoes.Count + "   " + Selecionada.Nome;
            var montagem = MontagemDesenhada;
            if (_semMontagemCompleta && _perfilInterativo)
            {
                _titulo.Text = "Nenhuma alternativa com montagem completa";
                _resumoConexoes.Text = _motivosDeRecusa.First();
                _indicadores.Text = "";
                _situacao.Text = "Consulte os motivos em Detalhes.";
                _situacao.Foreground = System.Windows.Media.Brushes.DarkRed;
                _detalhes.Content = "Detalhes";
                _detalhes.IsEnabled = true;
                return;
            }
            if (montagem == null)
            {
                _titulo.Text = "Conferindo a montagem no Revit…";
                _resumoConexoes.Text = $"Alternativa {_proximaParaVerificar + 1} de {Opcoes.Count}";
                _detalhes.IsEnabled = false;
                return;
            }
            _detalhes.IsEnabled = true;
            int avisos = Selecionada.Pendencias.Concat(Selecionada.Rede.Pendencias)
                .Concat(montagem == null ? Array.Empty<string>() : PendenciasDaMontagem(montagem)).Distinct().Count();
            if (montagem != null)
            {
                _resumoConexoes.Text = (ConexoesDesenhadas == 1 ? "1 conexão na vista" : ConexoesDesenhadas + " conexões na vista") +
                    (montagem.Pendencias.Count == 0 ? "" : " · montagem incompleta");
                var caixas = new HashSet<int>(Selecionada.Pecas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada).Select(p => p.Id));
                if (caixas.Count > 0 && montagem.Pendencias.Count == 0)
                {
                    var tubos = montagem.Tubos.Where(e => {
                        var t = Selecionada.Rede.Trechos[e.IndiceTrecho];
                        return !e.CobertoPelaCurva && t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId.HasValue && caixas.Contains(t.PecaId.Value);
                    }).ToArray();
                    if (tubos.Length > 0 && tubos.All(e => e.InstanciaTemporariaId > 0))
                    {
                        var joelhos = montagem.Conexoes.Count(c => c.Sistema == TipoTrechoSanitario.Esgoto &&
                            c.Classe == Autodesk.Revit.DB.PartType.Elbow && c.PecaDoRamal.HasValue && caixas.Contains(c.PecaDoRamal.Value));
                        double metros = tubos.Sum(e => e.Inicio.DistanceTo(e.Fim)) * 0.3048;
                        _resumoConexoes.Text += Environment.NewLine + (caixas.Count == 1 ? "Saída da caixa" : "Saídas das caixas") +
                            $" · {joelhos} {(joelhos == 1 ? "joelho" : "joelhos")} · {metros:0.00} m de tubo";
                    }
                }
            }
            var redes = Selecionada.Rede.Trechos.Where(t => t.Tipo != TipoTrechoSanitario.Ventilacao)
                .Select(t => t.Tipo).Distinct().OrderBy(rede => rede).ToArray();
            var medidas = redes.Select(rede => NomeRede(rede) + $" {Selecionada.ComprimentoDaRedeMm(rede) / 1000:0.00} m");
            _indicadores.Text = "Eixos · " + string.Join(" · ", medidas);
            if (montagem != null && montagem.Pendencias.Count > 0 &&
                Selecionada.Pecas.Any(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada))
                _indicadores.Text += Environment.NewLine + $"Joelhos previstos na saída das caixas · {Selecionada.JoelhosSaidaCaixas}";

            if (montagem != null)
            {
                var destinos = Selecionada.Rede.DestinosAtendidos;
                var livres = redes.Where(rede => !destinos.Any(d => d.Rede == rede)).Select(NomeRede).ToArray();
                var estado = new List<string>();
                if (montagem.InterferenciasEstruturais.Count > 0)
                    estado.Add("Traçado bloqueado · " + montagem.InterferenciasEstruturais[0]);
                if (montagem.ImpedimentosDosDestinos.Count > 0)
                    estado.Add("Chegada pendente · " + montagem.ImpedimentosDosDestinos[0]);
                if (destinos.Count > 0)
                    estado.Add($"Chegadas com encaixe conferido · {montagem.DestinosConferidos.Count}/{destinos.Count}");
                if (_semMontagemCompleta) estado.Add("Nenhuma alternativa passou em todas as verificações de montagem.");
                if (livres.Length > 0) estado.Add((_descricaoRumo ?? (_rumoIndicado ? "Saída no rumo indicado" : "Sem destino selecionado")) + " · " + string.Join(", ", livres));
                if (montagem.InterferenciasEstruturais.Count == 0)
                {
                    string vigas = montagem.EstruturaConferida ? "Vigas verificadas · sem interseção" : "Vigas · verificação parcial";
                    if (montagem.EstruturaConferida && montagem.FolgaMinimaComprovadaMm >= 1)
                        vigas += $" · folga ≥ {Math.Floor(montagem.FolgaMinimaComprovadaMm.Value):0} mm";
                    estado.Add(vigas);
                }
                if (_restantesParaVerificar > 0) estado.Add("Verificando as próximas alternativas…");
                if (_unicaMontagem) estado.Add("Esta é a única alternativa disponível para prévia.");
                _situacao.Foreground = montagem.InterferenciasEstruturais.Count > 0 || montagem.ImpedimentosDosDestinos.Count > 0
                    ? System.Windows.Media.Brushes.DarkRed : System.Windows.SystemColors.ControlTextBrush;
                _situacao.Text = string.Join(Environment.NewLine, estado);
            }
            _detalhes.Content = avisos == 0 ? "Detalhes" : "Detalhes · " + avisos + " pend.";
        }

        internal static IEnumerable<string> PendenciasDaMontagem(MontagemVisualDaPrevia m) =>
            m.Pendencias.Concat(m.ImpedimentosDosDestinos).Concat(m.InterferenciasEstruturais).Concat(m.PendenciasEstruturais);

        private static string NomeRede(TipoTrechoSanitario tipo) => tipo == TipoTrechoSanitario.Servico ? "Serviço" : tipo.ToString();
        private MontagemVisualDaPrevia Montar(ImplantacaoSanitaria opcao)
        {
            if (!_previa.RevalidarCena(_app,opcao)) _montagens.Clear();
            if (!_montagens.TryGetValue(opcao, out var montagem))
            {
                var cena = _perfilInterativo && _perfis.Count == 0 ? _previa.Cena : null;
                montagem = cena?.MontagemAnterior(opcao);
                if (montagem == null)
                {
                    _montando = true;
                    // Na busca interativa a alternativa recusada nunca é desenhada; o diagnóstico mostra Opcoes[0] mesmo recusada.
                    try { montagem = ConexoesDaPrevia.CapturarComEscolha(_doc, _ui.ActiveGraphicalView, opcao, EscolherPerfil,
                        capturarVisuaisSeImpedida: !_perfilInterativo); }
                    finally { _montando = false; }
                    if (_perfis.Count == 0 && !Impedida(opcao, montagem)) cena?.GuardarMontagem(opcao, montagem);
                }
                _montagens.Add(opcao, montagem);
            }
            return montagem;
        }

        private static bool Impedida(ImplantacaoSanitaria opcao, MontagemVisualDaPrevia m) => m.Impedida(opcao);

        private void MostrarMontagem(int indice, MontagemVisualDaPrevia montagem, ImplantacaoSanitaria opcao = null)
        {
            if (MontagemDesenhada == null && indice != 0)
            {
                var primeira = Opcoes[indice];
                Opcoes = new[] { primeira }.Concat(Opcoes.Where((op, i) => i != indice)).ToArray();
                indice = 0;
            }
            Indice = indice;
            _opcaoDesenhada = opcao ?? Opcoes[Indice];
            MontagemDesenhada = montagem;
            _previa.Mostrar(Selecionada, montagem);
            AtualizarTexto();
            PosicionarBarra();
        }

        private void IniciarBusca(int inicio, int quantidade)
        {
            _motivosDeRecusa.Clear();
            _estudosParciais.Clear();
            _unicaMontagem = false;
            _testandoReserva = false;
            _proximaParaVerificar = inicio;
            _restantesParaVerificar = quantidade;
            VerificarProxima();
        }

        private void VerificarProxima()
        {
            int indice = _proximaParaVerificar;
            var principal = Opcoes[indice];
            var opcao = _testandoReserva ? principal.ReservaDeMontagem : principal;
            var montagem = Montar(opcao);
            bool impedida = Impedida(opcao, montagem);
            if (impedida) RegistrarRecusa(opcao, montagem, _testandoReserva);
            else if (!_perfilInterativo || montagem.EstruturaConferida)
            {
                _restantesParaVerificar = 0;
                MostrarMontagem(indice, montagem, opcao);
                return;
            }
            else _estudosParciais.Add((indice, opcao));

            // Uma falha local pode desaparecer na reserva. Um vínculo descarregado limita toda a seleção.
            if (!impedida && montagem.TemVinculoDescarregado) _restantesParaVerificar = 0;
            else if (_perfilInterativo && !_testandoReserva && principal.ReservaDeMontagem != null)
                _testandoReserva = true; // O Idling seguinte ensaia a reserva, sem avançar a lista visível.
            else
            {
                _testandoReserva = false;
                _proximaParaVerificar = (indice + 1) % Opcoes.Count;
                _restantesParaVerificar--;
            }
            if (_restantesParaVerificar == 0)
            {
                foreach (var estudo in _estudosParciais)
                {
                    var parcial = ReferenceEquals(estudo.Opcao, opcao) ? montagem : Montar(estudo.Opcao);
                    if (!Impedida(estudo.Opcao, parcial))
                    {
                        MostrarMontagem(estudo.Indice, parcial, estudo.Opcao);
                        return;
                    }
                    RegistrarRecusa(estudo.Opcao, parcial, !ReferenceEquals(Opcoes[estudo.Indice], estudo.Opcao));
                }
                if (MontagemDesenhada != null) _unicaMontagem = true;
                else
                {
                    _semMontagemCompleta = true;
                    if (!_perfilInterativo) { MostrarMontagem(0, Montar(Opcoes[0])); return; }
                }
            }
            AtualizarTexto();
            PosicionarBarra();
        }

        private void RegistrarRecusa(ImplantacaoSanitaria opcao, MontagemVisualDaPrevia montagem, bool reserva)
        {
            if (!_perfilInterativo) return;
            var motivos = montagem.ImpedimentosDosDestinos.Concat(montagem.InterferenciasEstruturais)
                .Concat(montagem.Pendencias).Distinct().ToList();
            if (motivos.Count == 0)
                motivos.Add($"Encaixe conferido em {montagem.DestinosConferidos.Count} de {opcao.Rede.DestinosAtendidos.Count} chegadas.");
            var nome = reserva ? opcao.Nome + " · giro de reserva" : opcao.Nome;
            _motivosDeRecusa.AddRange(motivos.Select(m => $"{nome} · {m}"));
        }
        private PerfilTuboDaPrevia EscolherPerfil(TipoTrechoSanitario rede, double diametro, IReadOnlyList<PerfilTuboDaPrevia> candidatos)
        {
            var chave = (rede, diametro);
            if (_perfis.TryGetValue(chave, out var anterior))
            {
                if (anterior == null) return null;
                var aplicavel = candidatos.FirstOrDefault(p => p.SistemaId == anterior.SistemaId && p.TipoId == anterior.TipoId);
                if (aplicavel != null) return aplicavel;
            }
            if (!_perfilInterativo) return null;
            _emDetalhes = true;
            _entrada.Suspender();
            try
            {
                var escolhido = JanelaUsoPeca.EscolherPerfil(_app.MainWindowHandle, rede, diametro, candidatos);
                _montagens.Clear();
                return _perfis[chave] = escolhido;
            }
            finally { _emDetalhes = false; }
        }
        private void Pedir(AcaoTracadoRamal acao)
        {
            if (_descartada || _emDetalhes) return;
            if (_restantesParaVerificar > 0 && acao != AcaoTracadoRamal.Cancelar) return;
            if (acao == AcaoTracadoRamal.Cancelar) _fechar = true;
            if (acao == AcaoTracadoRamal.Alternar && (!_perfilInterativo || !_semMontagemCompleta)) _passos++;
            if (acao == AcaoTracadoRamal.AjustarDestino) _abrirDetalhes = true;
            _evento.Raise();
        }
        private bool MesmaVista() => _doc.IsValidObject && _app.ActiveUIDocument?.Document.Equals(_doc) == true
            && _app.ActiveUIDocument.ActiveGraphicalView?.Id == _vista;
        private void EmIdle(object sender, IdlingEventArgs e)
        {
            if (_emDetalhes || _descartada) return;
            Execute(_app);
            if (_descartada) return;
            try
            {
                var area = SessaoTracadoRamal.AreaDaVista(_ui, _vista);
                if (!_entrada.Area.MesmaArea(area)) _entrada.AtualizarArea(area);
                _entrada.HabilitarSeDisponivel();
                if (_restantesParaVerificar > 0)
                {
                    VerificarProxima();
                    if (_restantesParaVerificar > 0) e.SetRaiseWithoutDelay();
                }
            }
            catch (Exception ex) { Log.Erro("One Click Modelling: a vista deixou de estar disponível.", ex); Dispose(); }
        }
        private void VistaAtivada(object sender, ViewActivatedEventArgs e)
        { if (!MesmaVista()) { _fechar = true; _entrada.Suspender(); } }
        private void ModeloAlterado(object sender, DocumentChangedEventArgs e)
        { if (!_montando && e.GetDocument().Equals(_doc)) { _fechar = true; _entrada.Suspender(); } }
        private void Fechando(object sender, DocumentClosingEventArgs e)
        { if (e.Document.Equals(_doc)) Dispose(); }
        public string GetName() => "One Click Modelling · comparar implantações";
        public void Execute(UIApplication app)
        {
            if (_descartada || _emDetalhes) return;
            try
            {
                if (_fechar || !MesmaVista()) { Dispose(); return; }
                if (_previa.Falha != null) throw new InvalidOperationException(_previa.Falha);
                if (_passos > 0 && _restantesParaVerificar == 0)
                {
                    int proxima = (Indice + 1) % Opcoes.Count;
                    if (_perfilInterativo)
                    {
                        _passos--;
                        if (Opcoes.Count > 1) IniciarBusca(proxima, Opcoes.Count - 1);
                        else { _unicaMontagem = true; AtualizarTexto(); PosicionarBarra(); }
                    }
                    else
                    {
                        proxima = (Indice + _passos) % Opcoes.Count;
                        _passos = 0;
                        MostrarMontagem(proxima, Montar(Opcoes[proxima]));
                    }
                    _entrada.FocarVista(); _entrada.HabilitarSeDisponivel();
                }
                if (_abrirDetalhes)
                {
                    _abrirDetalhes = false; _emDetalhes = true; _entrada.Suspender(); _barra.Hide();
                    try
                    {
                        if (_semMontagemCompleta && _perfilInterativo)
                        {
                            using (var aviso = new TaskDialog("One Click Modelling"))
                            {
                                aviso.MainInstruction = "Motivos da recusa das alternativas";
                                aviso.MainContent = string.Join(Environment.NewLine + Environment.NewLine, _motivosDeRecusa.Distinct());
                                aviso.Show();
                            }
                        }
                        else JanelaOneClickModelling.MostrarImplantacao(app, Selecionada, MontagemDesenhada);
                    }
                    finally { _emDetalhes = false; if (!_descartada) { _barra.Show(); _entrada.FocarVista(); _entrada.HabilitarSeDisponivel(); } }
                }
            }
            catch (Exception e)
            {
                Dispose(); Log.Erro("One Click Modelling: atualização da prévia.", e);
                Dialogos.Aviso("A prévia foi encerrada. " + e.Message);
            }
        }
        public void Dispose()
        {
            if (_descartada) return;
            _descartada = true;
            if (ReferenceEquals(Atual, this)) Atual = null;
            void Limpar(Action acao) { try { acao(); } catch (Exception e) { Log.Erro("One Click Modelling: encerramento.", e); } }
            Limpar(() => _app.Idling -= EmIdle); Limpar(() => _app.ViewActivated -= VistaAtivada);
            Limpar(() => _app.Application.DocumentChanged -= ModeloAlterado); Limpar(() => _app.Application.DocumentClosing -= Fechando);
            Limpar(() => _entrada?.Dispose()); Limpar(() => _barra?.Close()); Limpar(() => _previa?.Dispose()); Limpar(() => _evento?.Dispose());
            Limpar(() =>
            {
                if (_selecaoAnterior != null && _doc.IsValidObject && _app.ActiveUIDocument?.Document.Equals(_doc) == true &&
                    _ui.Selection.GetElementIds().Count == 0)
                    _ui.Selection.SetElementIds(_selecaoAnterior.Where(id => _doc.GetElement(id) != null).ToList());
            });
        }
    }
}
