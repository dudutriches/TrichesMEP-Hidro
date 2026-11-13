using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Autodesk.Windows;
using TrichesMEP.Hidro.Loader;
using Xunit;
using RibbonPanelControl = Autodesk.Private.Windows.RibbonPanelControl;

namespace TrichesMEP.Hidro.Loader.Tests
{
    public sealed class ImagensFaixaTests
    {
        private static readonly Type Tipo = typeof(FaixaDef).Assembly.GetType("TrichesMEP.Hidro.Loader.ImagensFaixa", true);
        private const BindingFlags Interno = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        [Fact]
        public void AmpliaImagemPara48PreservandoFonteTextoEBindings() => Sta(() =>
        {
            using (var contexto = new Contexto())
            {
                Image imagem; Border origem;
                Border botao = CriarBotao(out imagem, out origem);
                var fonte = imagem.Source;
                var binding = BindingOperations.GetBindingExpression(imagem, FrameworkElement.WidthProperty);
                Assert.True(Ampliar(contexto, imagem, botao));
                Assert.Equal(48, imagem.ActualWidth);
                Assert.Equal(48, imagem.ActualHeight);
                Assert.Equal(Stretch.Uniform, imagem.Stretch);
                Assert.Equal(new Thickness(2, 0, 2, 0), imagem.Margin);
                Assert.Same(fonte, imagem.Source);
                Assert.Same(binding, BindingOperations.GetBindingExpression(imagem, FrameworkElement.WidthProperty));
                Assert.Equal(104, botao.ActualWidth);
                Assert.Equal(72, botao.ActualHeight);
                origem.Width = 31;
                Assert.Equal(31, imagem.Width); // A ligação permanece ativa após SetCurrentValue.
            }
        });

        [Fact]
        public void LayoutSemEspacoRestaura32MesmoAposUmaAmpliacao() => Sta(() =>
        {
            using (var contexto = new Contexto())
            {
                Image imagem; Border origem;
                Border botao = CriarBotao(out imagem, out origem);
                var binding = BindingOperations.GetBindingExpression(imagem, FrameworkElement.WidthProperty);
                Assert.True(Ampliar(contexto, imagem, botao));
                botao.Height = 56;
                Organizar(botao);
                Assert.False(Ampliar(contexto, imagem, botao));
                Assert.Equal(32, imagem.Width);
                Assert.Equal(32, imagem.Height);
                Assert.Equal(Stretch.None, imagem.Stretch);
                Assert.Equal(new Thickness(2), imagem.Margin);
                Assert.Same(binding, BindingOperations.GetBindingExpression(imagem, FrameworkElement.WidthProperty));
            }
        });

        [Fact]
        public void EscopoExigePainelDaInstanciaDaAbaHidro() => Sta(() =>
        {
            var def = FaixaDef.Padrao();
            var aba = new RibbonTab { Id = def.Aba, Title = def.Aba };
            var painel = new RibbonPanel { Source = new RibbonPanelSource { Title = def.Paineis[0] } };
            aba.Panels.Add(painel);
            var controle = new RibbonPanelControl { Panel = painel };
            var conferir = Tipo.GetMethod("PainelProprio", Interno);
            Assert.True((bool)conferir.Invoke(null, new object[] { controle, aba, def }));
            var outraAba = new RibbonTab { Id = def.Aba, Title = def.Aba };
            Assert.False((bool)conferir.Invoke(null, new object[] { controle, outraAba, def }));
            Assert.False((bool)conferir.Invoke(null, new object[] { new RibbonPanelControl(), aba, def }));
            painel.Source.Title = "Outro plugin";
            Assert.False((bool)conferir.Invoke(null, new object[] { controle, aba, def }));
        });

        [Fact]
        public void CoalesceEventosEDescartarCancelaOperacaoPendente() => Sta(() =>
        {
            using (var contexto = new Contexto())
            {
                var campo = Tipo.GetField("_operacao", Interno);
                var primeira = (DispatcherOperation)campo.GetValue(contexto.Instancia);
                Assert.Equal(DispatcherOperationStatus.Pending, primeira.Status);
                contexto.Faixa.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                contexto.Faixa.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Same(primeira, campo.GetValue(contexto.Instancia));
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                Assert.Null(campo.GetValue(contexto.Instancia));
                contexto.Faixa.AutoHideMode = Autodesk.Internal.Windows.RibbonAutoHideMode.HidePanelBar;
                var recolher = (DispatcherOperation)campo.GetValue(contexto.Instancia);
                Assert.NotNull(recolher);
                Assert.Equal(DispatcherOperationStatus.Pending, recolher.Status);
                contexto.Faixa.AutoHideMode = Autodesk.Internal.Windows.RibbonAutoHideMode.None;
                Assert.Same(recolher, campo.GetValue(contexto.Instancia));
                contexto.Dispose();
                Assert.Equal(DispatcherOperationStatus.Aborted, recolher.Status);
                contexto.Faixa.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                contexto.Aba.IsActive = true;
                contexto.Faixa.AutoHideMode = Autodesk.Internal.Windows.RibbonAutoHideMode.HidePanelBar;
                Assert.Null(campo.GetValue(contexto.Instancia));
            }
        });

        private static bool Ampliar(Contexto contexto, Image imagem, FrameworkElement botao) =>
            (bool)Tipo.GetMethod("Ampliar", Interno).Invoke(contexto.Instancia, new object[] { imagem, botao });

        private static Border CriarBotao(out Image imagem, out Border origem)
        {
            var fonte = BitmapSource.Create(128, 128, 384, 384, PixelFormats.Bgra32, null, new byte[128 * 128 * 4], 128 * 4);
            fonte.Freeze();
            imagem = new Image { Source = fonte, Margin = new Thickness(2), Stretch = Stretch.None };
            origem = new Border { Width = 32, Height = 32 };
            imagem.SetBinding(FrameworkElement.WidthProperty, new Binding("Width") { Source = origem });
            imagem.SetBinding(FrameworkElement.HeightProperty, new Binding("Height") { Source = origem });
            var pilha = new StackPanel { Margin = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            pilha.Children.Add(imagem);
            pilha.Children.Add(new TextBlock { Text = "Estudos", Height = 16 });
            var botao = new Border { Width = 104, Height = 72, Child = pilha };
            Organizar(botao);
            return botao;
        }

        private static void Organizar(FrameworkElement elemento)
        {
            elemento.Measure(new Size(elemento.Width, elemento.Height));
            elemento.Arrange(new Rect(0, 0, elemento.Width, elemento.Height));
            elemento.UpdateLayout();
        }

        private static void Sta(Action acao)
        {
            Exception erro = null;
            var thread = new Thread(() => { try { acao(); } catch (Exception ex) { erro = ex; } }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "O teste WPF não encerrou.");
            if (erro != null) ExceptionDispatchInfo.Capture(erro).Throw();
        }

        private sealed class Contexto : IDisposable
        {
            internal readonly RibbonControl Faixa = new RibbonControl();
            internal readonly RibbonTab Aba;
            internal readonly object Instancia;
            internal Contexto()
            {
                var def = FaixaDef.Padrao();
                Aba = new RibbonTab { Id = def.Aba, Title = def.Aba };
                Faixa.Tabs.Add(Aba);
                Instancia = Activator.CreateInstance(Tipo, Interno, null, new object[] { Faixa, def }, null);
            }
            public void Dispose() => ((IDisposable)Instancia).Dispose();
        }
    }
}
