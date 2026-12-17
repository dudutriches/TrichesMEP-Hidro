using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Autodesk.Windows;
using RibbonPanelControl = Autodesk.Private.Windows.RibbonPanelControl;
using Path = System.Windows.Shapes.Path;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>Aproveita a área dos botões da aba Hidro e acomoda a legenda e a seta do menu nativo.</summary>
    internal sealed class ImagensFaixa : IDisposable
    {
        private static readonly DependencyProperty[] Propriedades =
        { FrameworkElement.WidthProperty, FrameworkElement.HeightProperty, Image.StretchProperty, FrameworkElement.MarginProperty };
        private static readonly int[] TamanhoPadrao = { 48 };
        private static readonly int[] TamanhosModelagem = { 60, 59, 58, 57, 56, 54, 52, 48, 44, 40, 36 };
        private const double EscalaIconesModelagem = 0.95;
        // Todos os botões principais da aba ficam 5% menores; os itens das listas não passam por aqui.
        private const double EscalaBotoesPrincipais = 0.95;
        private static readonly DependencyProperty[] PropriedadesRotulo =
        { TextBlock.FontSizeProperty, FrameworkElement.MarginProperty, TextBlock.LineStackingStrategyProperty, TextBlock.LineHeightProperty, DockPanel.DockProperty };
        private static readonly DependencyProperty[] PropriedadesSeta = { FrameworkElement.VerticalAlignmentProperty };
        private static readonly DependencyProperty[] PropriedadesControle = { FrameworkElement.MarginProperty };
        private readonly RibbonControl _faixa;
        private readonly RibbonTab _aba;
        private readonly FaixaDef _def;
        private readonly RibbonSplitButton _menuMep;
        private ListBox _listaMenuAberta;
        private double _alturaMenuOriginal;
        private double _larguraMenuOriginal;
        private ItemsPanelTemplate _painelMenuOriginal;
        private Popup _popupMenu;
        private double _larguraPopupOriginal;
        private readonly ConditionalWeakTable<FrameworkElement, object[]> _originais = new ConditionalWeakTable<FrameworkElement, object[]>();
        private DispatcherOperation _operacao;
        private int _quadrosSemMenu;
        private bool _encerrada, _falhaRegistrada;

        internal ImagensFaixa(RibbonControl faixa, FaixaDef def)
        {
            _faixa = faixa ?? throw new ArgumentNullException(nameof(faixa));
            _def = def;
            _aba = faixa.Tabs.Single(t => t.Id == def.Aba || t.Title == def.Aba);
            _menuMep = _aba.Panels.Where(p => p.Source != null).SelectMany(p => p.Source.Items).OfType<RibbonSplitButton>()
                .FirstOrDefault(b => b.Id?.Split('%').Last() == "TrichesMEPHidro_FerramentasMep");
            if (_menuMep != null)
            {
                _menuMep.DropDownOpened += MenuAberto;
                _menuMep.DropDownClosed += MenuFechado;
            }
            _aba.Activated += LayoutAlterado;
            _faixa.AutoHideModeChanged += LayoutAlterado;
            _faixa.Loaded += Carregada;
            _faixa.SizeChanged += TamanhoAlterado;
            Agendar();
        }

        private void LayoutAlterado(object sender, EventArgs e) => Agendar();
        private void Carregada(object sender, RoutedEventArgs e) => Agendar();
        private void TamanhoAlterado(object sender, SizeChangedEventArgs e) => Agendar();

        private void MenuAberto(object sender, EventArgs e)
        {
            // O Revit desenha o popup no quadro seguinte à abertura. Organizado depois dele, o menu mostrava a lista nativa antes das colunas.
            _quadrosSemMenu = 0;
            CompositionTarget.Rendering -= AntesDoQuadro;
            CompositionTarget.Rendering += AntesDoQuadro;
        }

        private void AntesDoQuadro(object sender, EventArgs e)
        {
            try
            {
                // Sem o popup em 30 quadros, desiste: o menu fica com a lista nativa.
                if (OrganizarMenuAberto() || ++_quadrosSemMenu >= 30) PararDeEsperarQuadro();
            }
            catch (Exception ex) { PararDeEsperarQuadro(); RegistrarFalha(ex); }
        }

        private void PararDeEsperarQuadro() => CompositionTarget.Rendering -= AntesDoQuadro;

        // Falso enquanto o popup do menu ainda não existe.
        private bool OrganizarMenuAberto()
        {
            if (_encerrada || _listaMenuAberta != null) return true;
            foreach (PresentationSource fonte in PresentationSource.CurrentSources)
            {
                if (!fonte.Dispatcher.CheckAccess()) continue;
                if (!(fonte.RootVisual is FrameworkElement raiz) || !ReferenceEquals(raiz.DataContext, _menuMep)) continue;
                // O popup é medido depois da abertura. A ListBox nativa pode pedir mais altura que a janela
                // recebida do Windows, sem perceber que as últimas linhas ficaram fora da área visível.
                raiz.UpdateLayout();
                var lista = Descendentes(raiz).OfType<ListBox>().FirstOrDefault(l => l.Name == "PART_ListButtonList");
                if (lista == null || raiz.ActualHeight <= 0) continue;
                _alturaMenuOriginal = lista.MaxHeight;
                _larguraMenuOriginal = lista.MaxWidth;
                _painelMenuOriginal = lista.ItemsPanel;
                _listaMenuAberta = lista;
                _popupMenu = raiz.Parent as Popup;
                if (_popupMenu != null) _larguraPopupOriginal = _popupMenu.MaxWidth;
                double larguraDisponivel = Math.Min(_faixa.ActualWidth, LarguraUtilDoPopup(fonte));
                if (OrganizarMenu(lista, larguraDisponivel, raiz.ActualHeight, _popupMenu))
                {
                    lista.LayoutUpdated += ConferirLarguraDoMenu;
                    // As colunas entram no layout deste quadro, e não no seguinte.
                    raiz.UpdateLayout();
                }
                return true;
            }
            return false;
        }

        private void MenuFechado(object sender, EventArgs e)
        {
            PararDeEsperarQuadro();
            if (_listaMenuAberta == null) return;
            try
            {
                RestaurarUmaColuna(_listaMenuAberta);
                _listaMenuAberta.SetCurrentValue(FrameworkElement.MaxHeightProperty, _alturaMenuOriginal);
            }
            catch (Exception ex) { RegistrarFalha(ex); }
            finally { _listaMenuAberta = null; _painelMenuOriginal = null; _popupMenu = null; }
        }

        private void ConferirLarguraDoMenu(object sender, EventArgs e)
        {
            var lista = _listaMenuAberta;
            if (lista == null || !lista.IsArrangeValid) return;
            try
            {
                var painel = Descendentes(lista).OfType<ColunasMenuMep>().FirstOrDefault();
                if (painel == null || !painel.IsArrangeValid) return;
                var viewport = Ancestrais(painel).OfType<ScrollContentPresenter>().FirstOrDefault();
                if (viewport == null || !viewport.IsArrangeValid || viewport.ActualWidth <= 0) return;
                var area = Limites(painel, viewport);
                if (area.Left >= -0.5 && area.Right <= viewport.ActualWidth + 0.5) return;
                // Três colunas que não couberam tentam as duas da regra anterior antes de voltar a uma.
                var reserva = (int[])painel.GetValue(ColunasMenuMep.ReservaProperty);
                if (reserva.Length == 0) { RestaurarUmaColuna(lista, preservarFoco: true); return; }
                double largura = (double)painel.GetValue(ColunasMenuMep.LarguraReservaProperty);
                TrocarPainel(lista, ColunasMenuMep.Modelo(reserva, new int[0], 0), largura, largura, preservarFoco: true);
            }
            catch (Exception ex) { RegistrarFalha(ex); }
        }

        private void RestaurarUmaColuna(ListBox lista, bool preservarFoco = false)
        {
            lista.LayoutUpdated -= ConferirLarguraDoMenu;
            TrocarPainel(lista, _painelMenuOriginal, _larguraMenuOriginal, _larguraPopupOriginal, preservarFoco);
        }

        private void TrocarPainel(ListBox lista, ItemsPanelTemplate painel, double larguraLista, double larguraPopup, bool preservarFoco)
        {
            var popup = _popupMenu;
            int indiceFocado = -1;
            if (preservarFoco && popup?.IsOpen == true && lista.IsKeyboardFocusWithin &&
                Keyboard.FocusedElement is DependencyObject foco &&
                ItemsControl.ContainerFromElement(lista, foco) is ListBoxItem linha)
            {
                int indice = lista.ItemContainerGenerator.IndexFromContainer(linha);
                // O Revit fecha o popup se o item focado desaparecer durante a troca de painel.
                if (indice >= 0 && ReferenceEquals(Keyboard.Focus(lista), lista)) indiceFocado = indice;
            }
            lista.SetCurrentValue(ItemsControl.ItemsPanelProperty, painel);
            lista.SetCurrentValue(FrameworkElement.MaxWidthProperty, larguraLista);
            if (popup != null) popup.SetCurrentValue(FrameworkElement.MaxWidthProperty, larguraPopup);
            if (indiceFocado < 0) return;
            lista.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (_encerrada || !popup.IsOpen || !ReferenceEquals(Keyboard.FocusedElement, lista) ||
                    lista.ItemsPanel != painel || indiceFocado >= lista.Items.Count) return;
                lista.ScrollIntoView(lista.Items[indiceFocado]);
                lista.UpdateLayout();
                if (popup.IsOpen && ReferenceEquals(Keyboard.FocusedElement, lista) &&
                    lista.ItemContainerGenerator.ContainerFromIndex(indiceFocado) is ListBoxItem item) item.Focus();
            }));
        }

        private static double LarguraUtilDoPopup(PresentationSource fonte)
        {
            if (!(fonte is HwndSource janela) || janela.CompositionTarget == null) return 0;
            IntPtr monitor = MonitorFromWindow(janela.Handle, 2); // MONITOR_DEFAULTTONEAREST
            var info = new InfoMonitor { Tamanho = Marshal.SizeOf<InfoMonitor>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return 0;
            var largura = new Vector(info.AreaUtil.Direita - info.AreaUtil.Esquerda, 0);
            return janela.CompositionTarget.TransformFromDevice.Transform(largura).X;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetanguloMonitor
        {
            internal int Esquerda, Topo, Direita, Base;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct InfoMonitor
        {
            internal int Tamanho;
            internal RetanguloMonitor Monitor, AreaUtil;
            internal uint Flags;
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr MonitorFromWindow(IntPtr janela, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref InfoMonitor info);

        internal static bool OrganizarMenu(ListBox lista, double larguraDisponivel, double alturaDisponivel, Popup popup)
        {
            if (lista.ActualHeight > alturaDisponivel)
                lista.SetCurrentValue(FrameworkElement.MaxHeightProperty, alturaDisponivel);
            double acumulada = 0;
            var separacoes = new List<KeyValuePair<int,double>>();
            for (int i = 0; i < lista.Items.Count; i++)
            {
                var linha = lista.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;
                if (linha == null || linha.DesiredSize.Height <= 0) { separacoes.Clear(); break; }
                acumulada += linha.DesiredSize.Height;
                if (lista.Items[i] is RibbonSeparator) separacoes.Add(new KeyValuePair<int,double>(i + 1, acumulada));
            }
            if (popup == null) return false;
            // Quebra depois de um grupo inteiro. A segunda coluna deve caber na altura da primeira.
            var primeira = separacoes.FirstOrDefault(p => p.Value >= acumulada / 2 && p.Value < acumulada);
            double larguraDuas = 2 * lista.ActualWidth + 8;
            int[] duas = primeira.Key > 0 && larguraDuas <= larguraDisponivel ? new[] { primeira.Key } : new int[0];
            // Três colunas com grupos inteiros, na ordem do menu: vale a divisão cuja coluna mais alta é a menor.
            int[] quebras = null;
            double maisAlta = double.MaxValue;
            for (int a = 0; a < separacoes.Count; a++)
                for (int b = a + 1; b < separacoes.Count && separacoes[b].Value < acumulada; b++)
                {
                    double alta = Math.Max(separacoes[a].Value,
                        Math.Max(separacoes[b].Value - separacoes[a].Value, acumulada - separacoes[b].Value));
                    if (alta < maisAlta) { maisAlta = alta; quebras = new[] { separacoes[a].Key, separacoes[b].Key }; }
                }
            double largura = 3 * lista.ActualWidth + 2 * 8;
            int[] reserva = duas;
            if (quebras == null || largura > larguraDisponivel)
            {
                if (duas.Length == 0) return false;
                quebras = duas; largura = larguraDuas; reserva = new int[0];
            }
            popup.SetCurrentValue(FrameworkElement.MaxWidthProperty, largura);
            lista.SetCurrentValue(FrameworkElement.MaxWidthProperty, largura);
            lista.SetCurrentValue(ItemsControl.ItemsPanelProperty, ColunasMenuMep.Modelo(quebras, reserva, larguraDuas));
            return true;
        }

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
                    var id = modelo.Id.Split('%').Last();
                    AfastarDoBotaoAnterior(controle, id);
                    var imagens = Descendentes(controle).OfType<Image>()
                        .Where(i => i.Name == "mImage" && ReferenceEquals(i.Source, modelo.LargeImage)).ToArray();
                    if (imagens.Length != 1) { RegistrarFalha(); continue; }
                    var imagem = imagens[0];
                    var botao = Ancestrais(imagem).TakeWhile(p => !ReferenceEquals(p, controle)).OfType<FrameworkElement>()
                        .FirstOrDefault(e => e.Name == "mButton" || (modelo is RibbonSplitButton && e.Name == "mDropDownButton"));
                    bool usarEspacoDaFaixa = EspacamentoFaixa.RamalCompacto(id) || modelo is RibbonSplitButton;
                    if (botao == null || !Ampliar(imagem, botao, usarEspacoDaFaixa)) RegistrarFalha();
                }
            }
        }

        // O conteúdo da lista Ventilação fica à esquerda, colado no One Click; a margem iguala o vão entre os desenhos.
        internal void AfastarDoBotaoAnterior(FrameworkElement controle, string id)
        {
            if (id != "TrichesMEPHidro_Ventilacao") return;
            var margem = (Thickness)Originais(controle, PropriedadesControle)[0];
            controle.SetCurrentValue(FrameworkElement.MarginProperty,
                new Thickness(margem.Left + EspacamentoFaixa.EspacoAntesDaVentilacao, margem.Top, margem.Right, margem.Bottom));
        }

        internal static bool PainelProprio(RibbonPanelControl painel, RibbonTab aba, FaixaDef def) =>
            painel?.Panel?.Source != null && ReferenceEquals(painel.Tab, aba) && aba.Panels.Any(p => ReferenceEquals(p, painel.Panel)) &&
            def.Paineis.Contains(painel.Panel.Source.Title);

        internal bool Ampliar(Image imagem, FrameworkElement botao, bool usarEspacoDaFaixa)
        {
            bool aplicada = false;
            var rotulos = Descendentes(botao).OfType<FrameworkElement>()
                .Where(e => (e is TextBlock || e is AccessText) && e.Visibility == Visibility.Visible &&
                    e.ActualWidth > 0 && e.ActualHeight > 0).ToArray();
            var compactos = rotulos.OfType<TextBlock>().Where(t => usarEspacoDaFaixa && t.Name == "mText").ToArray();
            bool temMenu = usarEspacoDaFaixa && botao.Name == "mDropDownButton";
            var seta = temMenu ? Descendentes(botao).OfType<Path>().FirstOrDefault(p => p.Name == "mArrow") : null;
            try
            {
                Originais(imagem, Propriedades);
                if (temMenu && seta == null) return false;
                imagem.SetCurrentValue(Image.StretchProperty, Stretch.Uniform);
                imagem.SetCurrentValue(FrameworkElement.MarginProperty, new Thickness(2, 0, 2, 0));
                foreach (var t in compactos)
                {
                    var original = Originais(t, PropriedadesRotulo);
                    t.SetCurrentValue(TextBlock.FontSizeProperty, Math.Min((double)original[0], 11.5));
                    t.SetCurrentValue(FrameworkElement.MarginProperty, new Thickness(0));
                    t.SetCurrentValue(TextBlock.LineStackingStrategyProperty, LineStackingStrategy.BlockLineHeight);
                    t.SetCurrentValue(TextBlock.LineHeightProperty, 13.0);
                    if (seta != null && VisualTreeHelper.GetParent(seta) is DockPanel painelTexto && painelTexto.Children.Contains(t))
                    {
                        // O template do Revit empilha texto e seta. Na mesma linha, ambos ficam dentro do botão do menu.
                        t.SetCurrentValue(DockPanel.DockProperty, Dock.Left);
                        Originais(seta, PropriedadesSeta);
                        seta.SetCurrentValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                    }
                }
                var larguras = compactos.ToDictionary(t => t, t => new FormattedText(t.Text ?? "", CultureInfo.CurrentUICulture,
                    t.FlowDirection, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize,
                    Brushes.Black, VisualTreeHelper.GetDpi(t).PixelsPerDip).WidthIncludingTrailingWhitespace);
                foreach (double tamanho in usarEspacoDaFaixa ? TamanhosModelagem : TamanhoPadrao)
                {
                    imagem.SetCurrentValue(FrameworkElement.WidthProperty, tamanho);
                    imagem.SetCurrentValue(FrameworkElement.HeightProperty, tamanho);
                    botao.UpdateLayout();
                    Rect figura = Limites(imagem, botao);
                    aplicada = Math.Abs(imagem.ActualWidth - tamanho) < 0.01 && Math.Abs(imagem.ActualHeight - tamanho) < 0.01 &&
                        Dentro(figura, botao) && rotulos.Length > 0 && rotulos.All(r => r.ActualWidth > 0 && r.ActualHeight > 0 &&
                            Dentro(Limites(r, botao), botao) && figura.Bottom <= Limites(r, botao).Top + 0.5) &&
                        larguras.All(r => r.Key.ActualWidth + 1 >= r.Value) && (seta == null || Dentro(Limites(seta, botao), botao));
                    if (!aplicada) continue;
                    // Reduz o tamanho que já cabia no botão, sem deixar um candidato maior ocupar a folga.
                    double reduzido = tamanho * EscalaBotoesPrincipais * (usarEspacoDaFaixa ? EscalaIconesModelagem : 1);
                    imagem.SetCurrentValue(FrameworkElement.WidthProperty, reduzido);
                    imagem.SetCurrentValue(FrameworkElement.HeightProperty, reduzido);
                    botao.UpdateLayout();
                    break;
                }
                return aplicada;
            }
            catch (Exception ex) { RegistrarFalha(ex); return false; }
            finally
            {
                if (!aplicada)
                {
                    Restaurar(imagem, Propriedades);
                    foreach (var t in compactos) Restaurar(t, PropriedadesRotulo);
                    if (seta != null) Restaurar(seta, PropriedadesSeta);
                    botao.UpdateLayout();
                }
            }
        }

        private object[] Originais(FrameworkElement elemento, DependencyProperty[] propriedades) =>
            _originais.GetValue(elemento, original => propriedades.Select(original.GetValue).ToArray());

        private void Restaurar(FrameworkElement elemento, DependencyProperty[] propriedades)
        {
            if (!_originais.TryGetValue(elemento, out var valores)) return;
            for (int i = 0; i < propriedades.Length; i++) elemento.SetCurrentValue(propriedades[i], valores[i]);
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
            _faixa.SizeChanged -= TamanhoAlterado;
            if (_menuMep != null)
            {
                _menuMep.DropDownOpened -= MenuAberto;
                _menuMep.DropDownClosed -= MenuFechado;
                MenuFechado(_menuMep, EventArgs.Empty);
            }
            _operacao?.Abort();
            _operacao = null;
        }
    }
}
