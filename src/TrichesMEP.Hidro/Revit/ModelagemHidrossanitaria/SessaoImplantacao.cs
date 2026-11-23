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
        internal IReadOnlyList<ImplantacaoSanitaria> Opcoes { get; }
        internal int Indice { get; private set; }
        internal ImplantacaoSanitaria Selecionada => Opcoes[Indice];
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
        private UI.Controls.Button _detalhes;
        private int _passos;
        private bool _montando;
        private bool _perfilInterativo;
        private readonly Dictionary<(TipoTrechoSanitario, double), PerfilTuboDaPrevia> _perfis = new Dictionary<(TipoTrechoSanitario, double), PerfilTuboDaPrevia>();
        private readonly Dictionary<int, MontagemVisualDaPrevia> _montagens = new Dictionary<int, MontagemVisualDaPrevia>();
        private bool _fechar, _abrirDetalhes, _emDetalhes, _descartada;

        private SessaoImplantacao(UIApplication app, IReadOnlyList<ImplantacaoSanitaria> opcoes)
        {
            _app = app; _ui = app.ActiveUIDocument; _doc = _ui.Document;
            _vista = _ui.ActiveGraphicalView.Id; Opcoes = opcoes;
        }
        internal static void Iniciar(UIApplication app, IReadOnlyList<ImplantacaoSanitaria> opcoes)
            => Abrir(app, opcoes, null, true);

        internal static void IniciarComFamilias(UIApplication app, IReadOnlyList<ImplantacaoSanitaria> opcoes,
            IReadOnlyDictionary<int, GeometriaVisualFamilia> familias)
            => Abrir(app, opcoes, familias, false);

        private static void Abrir(UIApplication app, IReadOnlyList<ImplantacaoSanitaria> opcoes,
            IReadOnlyDictionary<int, GeometriaVisualFamilia> familias, bool perfilInterativo)
        {
            Atual?.Dispose();
            if (opcoes == null || opcoes.Count == 0) throw new ArgumentException("Não foi encontrada uma interligação para as peças selecionadas.");
            var s = new SessaoImplantacao(app, opcoes) { _perfilInterativo = perfilInterativo };
            try
            {
                s._previa = new PreviaImplantacao(s._ui, s.Selecionada, familias);
                s._evento = ExternalEvent.Create(s);
                s.MontarBarra();
                var area = SessaoTracadoRamal.AreaDaVista(s._ui, s._vista);
                var handle = new WindowInteropHelper(s._barra).Handle;
                if (JanelaNativa.Area(handle, out var barra))
                    JanelaNativa.MoverSemAtivar(handle, area.Esquerda + 12, Math.Max(area.Topo, area.Base - (barra.Base - barra.Topo) - 12));
                s._entrada = new EntradaViewportRamal(app.MainWindowHandle, handle, area, (acao, x, y) => s.Pedir(acao), true);
                Atual = s;
                app.Idling += s.EmIdle;
                app.ViewActivated += s.VistaAtivada;
                app.Application.DocumentChanged += s.ModeloAlterado;
                app.Application.DocumentClosing += s.Fechando;
                s.Exibir();
                var marcadas = s._ui.Selection.GetElementIds().ToList();
                if (marcadas.Count > 0)
                {
                    s._ui.Selection.SetElementIds(Array.Empty<ElementId>());
                    s._selecaoAnterior = marcadas;
                }
                s._entrada.FocarVista(); s._entrada.HabilitarSeDisponivel();
            }
            catch { s.Dispose(); throw; }
        }

        private void MontarBarra()
        {
            _barra = new UI.Window { Title = "One Click Modelling", SizeToContent = SizeToContent.Height,
                Width = 416, ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            new WindowInteropHelper(_barra).Owner = _app.MainWindowHandle;
            var painel = new StackPanel { Margin = new Thickness(12, 7, 12, 7) };
            _titulo = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, FontSize = 14 };
            painel.Children.Add(_titulo);
            _resumoConexoes = new TextBlock { TextWrapping = TextWrapping.Wrap };
            painel.Children.Add(_resumoConexoes);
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

        private void AtualizarTexto()
        {
            _titulo.Text = (Indice + 1) + "/" + Opcoes.Count + "   " + Selecionada.Nome;
            var montagem = MontagemDesenhada;
            int avisos = Selecionada.Pendencias.Concat(Selecionada.Rede.Pendencias)
                .Concat(montagem?.Pendencias ?? Array.Empty<string>()).Distinct().Count();
            if (montagem != null)
            {
                _resumoConexoes.Text = (ConexoesDesenhadas == 1 ? "1 conexão na vista" : ConexoesDesenhadas + " conexões na vista") +
                    (montagem.Pendencias.Count == 0 ? "" : " · conferir montagem em Detalhes");
                var caixas = new HashSet<int>(Selecionada.Pecas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada).Select(p => p.Id));
                if (caixas.Count > 0 && montagem.Pendencias.Count == 0)
                {
                    var tubos = montagem.Tubos.Where(e => {
                        var t = Selecionada.Rede.Trechos[e.IndiceTrecho];
                        return t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId.HasValue && caixas.Contains(t.PecaId.Value);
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
            _detalhes.Content = avisos == 0 ? "Detalhes" : "Detalhes · " + avisos + " pend.";
        }
        private void Exibir()
        {
            if (!_montagens.TryGetValue(Indice, out var montagem))
            {
                _montando = true;
                try { montagem = ConexoesDaPrevia.CapturarComEscolha(_doc, _ui.ActiveGraphicalView, Selecionada, EscolherPerfil); }
                finally { _montando = false; }
                _montagens.Add(Indice, montagem);
            }
            MontagemDesenhada = montagem;
            _previa.Mostrar(Selecionada, montagem);
            AtualizarTexto();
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
            try { return _perfis[chave] = JanelaUsoPeca.EscolherPerfil(_app.MainWindowHandle, rede, diametro, candidatos); }
            finally { _emDetalhes = false; }
        }
        private void Pedir(AcaoTracadoRamal acao)
        {
            if (_descartada || _emDetalhes) return;
            if (acao == AcaoTracadoRamal.Cancelar) _fechar = true;
            if (acao == AcaoTracadoRamal.Alternar) _passos = (_passos + 1) % Opcoes.Count;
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
                if (_passos != 0)
                {
                    Indice = (Indice + _passos) % Opcoes.Count; _passos = 0;
                    Exibir(); _entrada.FocarVista(); _entrada.HabilitarSeDisponivel();
                }
                if (_abrirDetalhes)
                {
                    _abrirDetalhes = false; _emDetalhes = true; _entrada.Suspender(); _barra.Hide();
                    try { JanelaOneClickModelling.MostrarImplantacao(app, Selecionada, MontagemDesenhada); }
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
                if (_selecaoAnterior != null && MesmaVista() && _ui.Selection.GetElementIds().Count == 0)
                    _ui.Selection.SetElementIds(_selecaoAnterior.Where(id => _doc.GetElement(id) != null).ToList());
            });
        }
    }
}
