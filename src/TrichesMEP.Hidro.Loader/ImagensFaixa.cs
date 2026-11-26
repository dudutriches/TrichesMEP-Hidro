using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Autodesk.Windows;
using RibbonPanelControl = Autodesk.Private.Windows.RibbonPanelControl;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>Amplia somente as imagens dos painéis próprios; mantém fontes, comandos e templates do Revit.</summary>
    internal sealed class ImagensFaixa : IDisposable
    {
        private static readonly DependencyProperty[] Propriedades =
        { FrameworkElement.WidthProperty, FrameworkElement.HeightProperty, Image.StretchProperty, FrameworkElement.MarginProperty };
        private readonly RibbonControl _faixa;
        private readonly RibbonTab _aba;
        private readonly FaixaDef _def;
        private readonly ConditionalWeakTable<Image, object[]> _originais = new ConditionalWeakTable<Image, object[]>();
        private DispatcherOperation _operacao;
        private bool _encerrada, _falhaRegistrada;

        internal ImagensFaixa(RibbonControl faixa, FaixaDef def)
        {
            _faixa = faixa ?? throw new ArgumentNullException(nameof(faixa));
            _def = def;
            _aba = faixa.Tabs.Single(t => t.Id == def.Aba || t.Title == def.Aba);
            _aba.Activated += LayoutAlterado;
            _faixa.AutoHideModeChanged += LayoutAlterado;
            _faixa.Loaded += Carregada;
            Agendar();
        }

        private void LayoutAlterado(object sender, EventArgs e) => Agendar();
        private void Carregada(object sender, RoutedEventArgs e) => Agendar();

        private void Agendar()
        {
            if (_encerrada || _faixa.Dispatcher.HasShutdownStarted || _faixa.Dispatcher.HasShutdownFinished ||
                (_operacao != null && (_operacao.Status == DispatcherOperationStatus.Pending || _operacao.Status == DispatcherOperationStatus.Executing))) return;
            _operacao = _faixa.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                try { if (!_encerrada && _aba.IsActive) Aplicar(); }
                catch (Exception ex) { RegistrarFalha(ex); }
                finally { _operacao = null; }
            }));
        }

        private void Aplicar()
        {
            foreach (var painel in Descendentes(_faixa).OfType<RibbonPanelControl>().Where(p => PainelProprio(p, _aba, _def)))
            {
                string[] ids = _def.Botoes.Where(b => b.Painel == painel.Panel.Source.Title && b.Formato != FaixaDef.FormatoPequeno)
                    .Select(b => "TrichesMEPHidro_" + b.Id).ToArray();
                var botoes = painel.Panel.Source.Items.OfType<RibbonButton>()
                    .Where(b => ids.Any(id => b.Id == id || (b.Id != null && b.Id.EndsWith("%" + id, StringComparison.Ordinal)))).ToArray();
                foreach (var controle in Descendentes(painel).OfType<RibbonItemControl>())
                {
                    var modelo = botoes.SingleOrDefault(b => ReferenceEquals(controle.DataContext, b) || ReferenceEquals(controle.Content, b));
                    if (modelo == null || modelo.LargeImage == null) continue;
                    var imagens = Descendentes(controle).OfType<Image>()
                        .Where(i => i.Name == "mImage" && ReferenceEquals(i.Source, modelo.LargeImage)).ToArray();
                    if (imagens.Length != 1) { RegistrarFalha(); continue; }
                    var imagem = imagens[0];
                    var botao = Ancestrais(imagem).TakeWhile(p => !ReferenceEquals(p, controle)).OfType<FrameworkElement>()
                        .FirstOrDefault(e => e.Name == "mButton");
                    if (botao == null || !Ampliar(imagem, botao)) RegistrarFalha();
                }
            }
        }

        internal static bool PainelProprio(RibbonPanelControl painel, RibbonTab aba, FaixaDef def) =>
            painel?.Panel?.Source != null && ReferenceEquals(painel.Tab, aba) && aba.Panels.Any(p => ReferenceEquals(p, painel.Panel)) &&
            def.Paineis.Contains(painel.Panel.Source.Title);

        internal bool Ampliar(Image imagem, FrameworkElement botao)
        {
            object[] anteriores = _originais.GetValue(imagem, i => Propriedades.Select(i.GetValue).ToArray());
            bool aplicada = false;
            try
            {
                imagem.SetCurrentValue(FrameworkElement.WidthProperty, 48.0);
                imagem.SetCurrentValue(FrameworkElement.HeightProperty, 48.0);
                imagem.SetCurrentValue(Image.StretchProperty, Stretch.Uniform);
                imagem.SetCurrentValue(FrameworkElement.MarginProperty, new Thickness(2, 0, 2, 0));
                botao.UpdateLayout();
                var rotulos = Descendentes(botao).OfType<FrameworkElement>()
                    .Where(e => (e is TextBlock || e is AccessText) && e.Visibility == Visibility.Visible && e.ActualWidth > 0 && e.ActualHeight > 0).ToArray();
                Rect figura = Limites(imagem, botao);
                aplicada = Math.Abs(imagem.ActualWidth - 48) < 0.01 && Math.Abs(imagem.ActualHeight - 48) < 0.01 &&
                    Dentro(figura, botao) && rotulos.Length > 0 && rotulos.All(r => Dentro(Limites(r, botao), botao) && figura.Bottom <= Limites(r, botao).Top + 0.5);
                return aplicada;
            }
            catch (Exception ex) { RegistrarFalha(ex); return false; }
            finally
            {
                if (!aplicada)
                {
                    for (int i = 0; i < Propriedades.Length; i++) imagem.SetCurrentValue(Propriedades[i], anteriores[i]);
                    botao.UpdateLayout();
                }
            }
        }

        private static Rect Limites(FrameworkElement elemento, FrameworkElement botao) =>
            elemento.TransformToAncestor(botao).TransformBounds(new Rect(0, 0, elemento.ActualWidth, elemento.ActualHeight));
        private static bool Dentro(Rect area, FrameworkElement botao) => area.Left >= -0.5 && area.Top >= -0.5 &&
            area.Right <= botao.ActualWidth + 0.5 && area.Bottom <= botao.ActualHeight + 0.5;

        private static IEnumerable<DependencyObject> Descendentes(DependencyObject pai, int nivel = 0)
        {
            if (nivel > 64) yield break;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(pai); i++)
            {
                var filho = VisualTreeHelper.GetChild(pai, i);
                yield return filho;
                foreach (var neto in Descendentes(filho, nivel + 1)) yield return neto;
            }
        }

        private static IEnumerable<DependencyObject> Ancestrais(DependencyObject filho)
        {
            for (int i = 0; i < 64 && (filho = VisualTreeHelper.GetParent(filho)) != null; i++) yield return filho;
        }

        private void RegistrarFalha(Exception ex = null)
        {
            if (_falhaRegistrada) return;
            _falhaRegistrada = true;
            RegistroLoader.Erro("Ampliação das imagens do Hidro indisponível neste layout; tamanho original preservado.", ex);
        }

        public void Dispose()
        {
            if (_encerrada) return;
            _encerrada = true;
            _aba.Activated -= LayoutAlterado;
            _faixa.AutoHideModeChanged -= LayoutAlterado;
            _faixa.Loaded -= Carregada;
            _operacao?.Abort();
            _operacao = null;
        }
    }
}
