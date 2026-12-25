using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Os dois botões das janelas flutuantes: a ação principal em azul cheio e as demais com contorno.</summary>
    internal static class BotoesDasJanelas
    {
        internal static readonly Color Azul = Color.FromRgb(0x3D, 0x6B, 0xDB);
        internal static readonly Style Primario = Estilo(Azul, Color.FromRgb(0x33, 0x59, 0xBF), Color.FromRgb(0x29, 0x48, 0x9B), Colors.White, Azul, FontWeights.SemiBold);
        internal static readonly Style Secundario = Estilo(Colors.White, Color.FromRgb(0xEE, 0xF1, 0xF5), Color.FromRgb(0xDF, 0xE5, 0xEC),
            Color.FromRgb(0x1F, 0x29, 0x37), Color.FromRgb(0xC2, 0xC8, 0xD1), FontWeights.Normal);

        /// <summary>O botão que desliga solta o foco, e o Tab recomeçaria do alto da janela: antes, o foco vai para o começo do
        /// próximo passo.</summary>
        internal static void Ligar(Button botao, bool ligado, UIElement proximoPasso)
        {
            if (!ligado && botao.IsKeyboardFocused) proximoPasso.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            botao.IsEnabled = ligado;
        }

        private static Style Estilo(Color fundo, Color sobre, Color pressionado, Color texto, Color borda, FontWeight peso)
        {
            var moldura = new FrameworkElementFactory(typeof(Border));
            moldura.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            moldura.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            moldura.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            moldura.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            moldura.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var conteudo = new FrameworkElementFactory(typeof(ContentPresenter));
            conteudo.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            conteudo.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            conteudo.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            conteudo.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            moldura.AppendChild(conteudo);

            var estilo = new Style(typeof(Button));
            estilo.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Button)) { VisualTree = moldura }));
            estilo.Setters.Add(new Setter(Control.BackgroundProperty, Pincel(fundo)));
            estilo.Setters.Add(new Setter(Control.ForegroundProperty, Pincel(texto)));
            estilo.Setters.Add(new Setter(Control.BorderBrushProperty, Pincel(borda)));
            estilo.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            estilo.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(16, 7, 16, 7)));
            estilo.Setters.Add(new Setter(Control.FontWeightProperty, peso));
            estilo.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            var passando = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            passando.Setters.Add(new Setter(Control.BackgroundProperty, Pincel(sobre)));
            estilo.Triggers.Add(passando);
            var pressionando = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressionando.Setters.Add(new Setter(Control.BackgroundProperty, Pincel(pressionado)));
            estilo.Triggers.Add(pressionando);
            // O foco pelo teclado escurece o contorno, além do retângulo tracejado padrão.
            var focado = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focado.Setters.Add(new Setter(Control.BorderBrushProperty, Pincel(Color.FromRgb(0x1B, 0x2F, 0x6B))));
            estilo.Triggers.Add(focado);
            var desabilitado = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            desabilitado.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            desabilitado.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Arrow));
            estilo.Triggers.Add(desabilitado);
            estilo.Seal();
            return estilo;
        }

        private static Brush Pincel(Color cor)
        {
            var pincel = new SolidColorBrush(cor);
            pincel.Freeze();
            return pincel;
        }
    }
}
