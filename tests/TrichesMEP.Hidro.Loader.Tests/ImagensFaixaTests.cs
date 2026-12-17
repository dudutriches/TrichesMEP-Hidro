using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Autodesk.Windows;
using TrichesMEP.Hidro.Loader;
using Xunit;
using RibbonPanelControl = Autodesk.Private.Windows.RibbonPanelControl;

namespace TrichesMEP.Hidro.Loader.Tests
{
    public sealed class ImagensFaixaTests : IClassFixture<DispatcherDaFaixa>
    {
        private readonly DispatcherDaFaixa _sta;
        public ImagensFaixaTests(DispatcherDaFaixa sta) => _sta = sta;
        private static readonly Type Tipo = typeof(FaixaDef).Assembly.GetType("TrichesMEP.Hidro.Loader.ImagensFaixa", true);
        private const BindingFlags Interno = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        [Theory]
        [InlineData("FerramentasMep", 1)]
        [InlineData("CriarJuncoes", 1)]
        [InlineData("TracarRamal", 10)]
        [InlineData("Ventilacao", 1)]
        public void EnquadraArteNoMesmoBotaoSemAcumularEscala(string id, int margemEsperada) => Sta(() =>
        {
            var tipo = typeof(Faixa).Assembly.GetType("TrichesMEP.Hidro.Loader.IconesDeModelagem", true);
            var alvo = tipo.GetMethod("EhAlvo", Interno);
            var botoes = FaixaDef.Padrao().Botoes;
            Assert.Equal(new[] { "TracarRamal", "Ventilacao", "FerramentasMep", "CriarJuncoes" }, botoes
                .Concat(botoes.SelectMany(b => b.Itens ?? new System.Collections.Generic.List<BotaoDef>()))
                .Where(b => (bool)alvo.Invoke(null, new object[] { b.Id })).Select(b => b.Id));

            const int lado = 200;
            var pixels = Enumerable.Repeat(unchecked((int)0xffcc7711), lado * lado).ToArray();
            var fonte = BitmapSource.Create(lado, lado, 96, 96, PixelFormats.Bgra32, null, pixels, lado * 4);
            var enquadrar = tipo.GetMethod("Enquadrar", Interno);
            for (int tentativa = 0; tentativa < 2; tentativa++)
            {
                var imagem = (BitmapSource)enquadrar.Invoke(null, new object[] { id, fonte, 32.0 });
                Assert.Equal(32, imagem.Width, 4);
                Assert.Equal(32, imagem.Height, 4);
                var saida = new int[pixels.Length];
                imagem.CopyPixels(saida, lado * 4, 0);
                for (int y = 0; y < lado; y++)
                    for (int x = 0; x < lado; x++)
                        Assert.Equal(x >= margemEsperada && x < lado - margemEsperada &&
                            y >= margemEsperada && y < lado - margemEsperada, ((uint)saida[y * lado + x] >> 24) >= 128);
            }
            var dica = new int[pixels.Length];
            fonte.CopyPixels(dica, lado * 4, 0);
            Assert.Equal(pixels, dica);
        });

        [Fact]
        public void AmpliaImagemPara48MenosCincoPorCentoPreservandoFonteTextoEBindings() => Sta(() =>
        {
            using (var contexto = new Contexto())
            {
                Image imagem; Border origem;
                Border botao = CriarBotao(out imagem, out origem);
                var fonte = imagem.Source;
                var rotulo = (TextBlock)((StackPanel)botao.Child).Children[1];
                var binding = BindingOperations.GetBindingExpression(imagem, FrameworkElement.WidthProperty);
                Assert.True(Ampliar(contexto, imagem, botao));
                Assert.Equal(48 * 0.95, imagem.ActualWidth, 3);
                Assert.Equal(48 * 0.95, imagem.ActualHeight, 3);
                Assert.Equal(Stretch.Uniform, imagem.Stretch);
                Assert.Equal(new Thickness(2, 0, 2, 0), imagem.Margin);
                Assert.Same(fonte, imagem.Source);
                Assert.Same(binding, BindingOperations.GetBindingExpression(imagem, FrameworkElement.WidthProperty));
                Assert.Equal(104, botao.ActualWidth);
                Assert.Equal(72, botao.ActualHeight);
                Assert.Equal(new Thickness(0), rotulo.Margin);
                Assert.Equal(12, rotulo.FontSize);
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

        [Fact]
        public void IconeDeModelagemSomaAsDuasReducoesDeCincoPorCentoComRotuloInteiro() => Sta(() =>
        {
            using (var contexto = new Contexto())
            {
                Image imagem; Border origem;
                Border botao = CriarBotao(out imagem, out origem);
                var rotulo = (TextBlock)((StackPanel)botao.Child).Children[1];
                rotulo.ClearValue(FrameworkElement.HeightProperty);
                rotulo.Margin = new Thickness(2, 1, 2, 4);
                Organizar(botao);
                Assert.True(Ampliar(contexto, imagem, botao, true));
                Assert.InRange(imagem.ActualHeight, 57 * 0.95 * 0.95, 59 * 0.95 * 0.95);
                Assert.Equal(imagem.ActualWidth, imagem.ActualHeight, 2);
                Assert.Equal(11.5, rotulo.FontSize);
                Assert.Equal(13, rotulo.LineHeight);
                botao.Height = 62;
                Organizar(botao);
                Assert.True(Ampliar(contexto, imagem, botao, true));
                Assert.InRange(imagem.ActualHeight, 44 * 0.95 * 0.95, 48 * 0.95 * 0.95);
                botao.Height = 40;
                Organizar(botao);
                Assert.False(Ampliar(contexto, imagem, botao, true));
                Assert.Equal(32, imagem.Width);
                Assert.Equal(12, rotulo.FontSize);
                Assert.Equal(new Thickness(2, 1, 2, 4), rotulo.Margin);
                Assert.True(double.IsNaN(rotulo.LineHeight));
            }
        });

        private static bool Ampliar(Contexto contexto, Image imagem, FrameworkElement botao, bool usarEspacoDaFaixa = false) =>
            (bool)Tipo.GetMethod("Ampliar", Interno).Invoke(contexto.Instancia, new object[] { imagem, botao, usarEspacoDaFaixa });

        [Fact]
        public void MenuEmDuasColunasPreservaAlturasDeItensESeparadores() => Sta(() =>
        {
            var tipo = typeof(FaixaDef).Assembly.GetType("TrichesMEP.Hidro.Loader.ColunasMenuMep", true);
            var painel = (Panel)Activator.CreateInstance(tipo);
            var quebras = (DependencyProperty)tipo.GetField("QuebrasProperty", Interno).GetValue(null);
            painel.SetValue(quebras, new[] { 3 });
            var linhas = new[] {
                new Border { Width = 180, Height = 48 }, new Border { Width = 196, Height = 48 },
                new Border { Height = 5 }, new Border { Width = 213, Height = 48 }, new Border { Width = 212, Height = 48 }
            };
            foreach (var linha in linhas) painel.Children.Add(linha);
            painel.Measure(new Size(1920, 1080));
            painel.Arrange(new Rect(painel.DesiredSize));
            Assert.Equal(101, painel.ActualHeight);
            Assert.Equal(new Point(0, 96), linhas[2].TranslatePoint(new Point(), painel));
            Assert.Equal(new Point(204, 0), linhas[3].TranslatePoint(new Point(), painel));
            Assert.Equal(5, linhas[2].ActualHeight);
            Assert.Equal(48, linhas[3].ActualHeight);
        });

        [Fact]
        public void MenuEmTresColunasPreservaAlturasDeItensESeparadores() => Sta(() =>
        {
            var tipo = typeof(FaixaDef).Assembly.GetType("TrichesMEP.Hidro.Loader.ColunasMenuMep", true);
            var painel = (Panel)Activator.CreateInstance(tipo);
            painel.SetValue((DependencyProperty)tipo.GetField("QuebrasProperty", Interno).GetValue(null), new[] { 3, 5 });
            var linhas = new[] {
                new Border { Width = 180, Height = 48 }, new Border { Width = 196, Height = 48 }, new Border { Height = 5 },
                new Border { Width = 213, Height = 48 }, new Border { Height = 5 },
                // O WPF centraliza na coluna um item de largura fixa mais estreito: os conferidos têm a largura dela.
                new Border { Width = 170, Height = 48 }, new Border { Width = 150, Height = 48 }, new Border { Width = 170, Height = 48 }
            };
            foreach (var linha in linhas) painel.Children.Add(linha);
            painel.Measure(new Size(1920, 1080));
            painel.Arrange(new Rect(painel.DesiredSize));
            Assert.Equal(144, painel.ActualHeight);
            Assert.Equal(196 + 8 + 213 + 8 + 170, painel.DesiredSize.Width);
            Assert.Equal(new Point(0, 96), linhas[2].TranslatePoint(new Point(), painel));
            Assert.Equal(new Point(204, 0), linhas[3].TranslatePoint(new Point(), painel));
            Assert.Equal(new Point(425, 0), linhas[5].TranslatePoint(new Point(), painel));
            Assert.Equal(new Point(425, 96), linhas[7].TranslatePoint(new Point(), painel));
        });

        // Grupos de 2, 3, 3 e 1 linhas: Conectar, Ramal, Conexões e Sistema em miniatura.
        [Theory]
        [InlineData(616.0, new[] { 3, 7 })]
        [InlineData(615.0, new[] { 7 })]
        public void MenuUsaTresColunasQuandoCabemEDuasQuandoNao(double largura, int[] esperadas) => Sta(() =>
        {
            var lista = new ListBox { Width = 200, Height = 700, MaxWidth = 400 };
            var popup = new Popup { MaxWidth = 400 };
            foreach (int linhas in new[] { 2, 3, 3, 1 })
            {
                if (lista.Items.Count > 0) lista.Items.Add(new RibbonSeparator());
                for (int i = 0; i < linhas; i++) lista.Items.Add(new Border { Width = 180, Height = 48 });
            }
            Organizar(lista);
            var organizar = Tipo.GetMethod("OrganizarMenu", Interno);
            Assert.True((bool)organizar.Invoke(null, new object[] { lista, largura, 2000.0, popup }));
            var painel = lista.ItemsPanel.LoadContent();
            Assert.Equal(esperadas, (int[])painel.GetValue((DependencyProperty)painel.GetType().GetField("QuebrasProperty", Interno).GetValue(null)));
            double esperada = (esperadas.Length + 1) * 200 + esperadas.Length * 8;
            Assert.Equal(esperada, lista.MaxWidth);
            Assert.Equal(esperada, popup.MaxWidth);
        });

        [Fact]
        public void MenuVoltaAUmaColunaSeOPopupForMaisEstreitoQueAFaixa() => Sta(() =>
        {
            using (var contexto = new Contexto())
            {
                var lista = new ListBox { Width = 380, Height = 150, MaxWidth = 400 };
                var popup = new Popup { MaxWidth = 400 };
                lista.Items.Add(new Border { Width = 215, Height = 48 });
                lista.Items.Add(new RibbonSeparator());
                lista.Items.Add(new Border { Width = 196, Height = 48 });
                Organizar(lista);
                var painelOriginal = lista.ItemsPanel;
                var organizar = Tipo.GetMethod("OrganizarMenu", Interno);
                Assert.True((bool)organizar.Invoke(null, new object[] { lista, 1080.0, 120.0, popup }));
                Assert.NotSame(painelOriginal, lista.ItemsPanel);
                Organizar(lista);
                Assert.Equal(380, lista.ActualWidth);

                void Estado(string campo, object valor) => Tipo.GetField(campo, Interno).SetValue(contexto.Instancia, valor);
                Estado("_listaMenuAberta", lista);
                Estado("_painelMenuOriginal", painelOriginal);
                Estado("_larguraMenuOriginal", 400.0);
                Estado("_popupMenu", popup);
                Estado("_larguraPopupOriginal", 400.0);
                Tipo.GetMethod("ConferirLarguraDoMenu", Interno).Invoke(contexto.Instancia, new object[] { lista, EventArgs.Empty });

                Assert.Same(painelOriginal, lista.ItemsPanel);
                Assert.Equal(400, lista.MaxWidth);
                Assert.Equal(400, popup.MaxWidth);
                Assert.Equal(120, lista.MaxHeight);
            }
        });

        // Depois de montadas, 3 colunas de 180 DIP não cabem em nenhuma das listas; 2 colunas cabem só na de 420.
        [Theory]
        [InlineData(420.0, true)]
        [InlineData(300.0, false)]
        public void MenuEmTresColunasQueNaoCabeTentaDuasAntesDeUma(double largura, bool ficaEmDuas) => Sta(() =>
        {
            using (var contexto = new Contexto())
            {
                var lista = new ListBox { Width = largura, Height = 700, MaxWidth = 500 };
                var popup = new Popup { MaxWidth = 500 };
                foreach (int linhas in new[] { 2, 3, 3, 1 })
                {
                    if (lista.Items.Count > 0) lista.Items.Add(new RibbonSeparator());
                    for (int i = 0; i < linhas; i++) lista.Items.Add(new Border { Width = 180, Height = 48 });
                }
                Organizar(lista);
                var painelOriginal = lista.ItemsPanel;
                Assert.True((bool)Tipo.GetMethod("OrganizarMenu", Interno).Invoke(null, new object[] { lista, 2000.0, 2000.0, popup }));
                int[] Quebras()
                {
                    var painel = lista.ItemsPanel.LoadContent();
                    return (int[])painel.GetValue((DependencyProperty)painel.GetType().GetField("QuebrasProperty", Interno).GetValue(null));
                }
                Assert.Equal(new[] { 3, 7 }, Quebras());

                void Estado(string campo, object valor) => Tipo.GetField(campo, Interno).SetValue(contexto.Instancia, valor);
                Estado("_listaMenuAberta", lista);
                Estado("_painelMenuOriginal", painelOriginal);
                Estado("_larguraMenuOriginal", 500.0);
                Estado("_popupMenu", popup);
                Estado("_larguraPopupOriginal", 500.0);
                var conferir = Tipo.GetMethod("ConferirLarguraDoMenu", Interno);
                Organizar(lista);
                conferir.Invoke(contexto.Instancia, new object[] { lista, EventArgs.Empty });

                Assert.NotSame(painelOriginal, lista.ItemsPanel);
                Assert.Equal(new[] { 7 }, Quebras());
                Assert.Equal(2 * largura + 8, lista.MaxWidth);
                Assert.Equal(2 * largura + 8, popup.MaxWidth);

                Organizar(lista);
                conferir.Invoke(contexto.Instancia, new object[] { lista, EventArgs.Empty });
                if (ficaEmDuas)
                    Assert.Equal(new[] { 7 }, Quebras());
                else
                {
                    Assert.Same(painelOriginal, lista.ItemsPanel);
                    Assert.Equal(500, lista.MaxWidth);
                    Assert.Equal(500, popup.MaxWidth);
                }
            }
        });

        // Na r05, o Revit desenhou a lista nativa por uns 67 ms antes das 3 colunas: a troca tem de entrar no primeiro quadro.
        [Fact]
        public void MenuAbertoGanhaColunasAntesDoPrimeiroQuadro() => Sta(() =>
        {
            using (var contexto = new Contexto())
            using (var fonte = new HwndSource(new HwndSourceParameters("menu") { WindowStyle = unchecked((int)0x80000000) }))
            {
                var antesDoQuadro = Tipo.GetMethod("AntesDoQuadro", Interno);
                Assert.NotNull(antesDoQuadro);
                var menu = new RibbonSplitButton { Id = "TrichesMEPHidro_FerramentasMep" };
                Tipo.GetField("_menuMep", Interno).SetValue(contexto.Instancia, menu);
                contexto.Faixa.Measure(new Size(1920, 160));
                contexto.Faixa.Arrange(new Rect(0, 0, 1920, 160));
                Tipo.GetMethod("MenuAberto", Interno).Invoke(contexto.Instancia, new object[] { menu, EventArgs.Empty });
                // Sem o popup neste quadro, nada muda; o quadro seguinte tenta de novo.
                antesDoQuadro.Invoke(contexto.Instancia, new object[] { null, EventArgs.Empty });

                var lista = new ListBox { Name = "PART_ListButtonList", MaxWidth = 400 };
                foreach (int linhas in new[] { 2, 3, 3, 1 })
                {
                    if (lista.Items.Count > 0) lista.Items.Add(new RibbonSeparator());
                    for (int i = 0; i < linhas; i++) lista.Items.Add(new Border { Width = 180, Height = 48 });
                }
                var raiz = new Border { Child = lista, DataContext = menu };
                var popup = new Popup { MaxWidth = 400, Child = raiz };
                fonte.SizeToContent = SizeToContent.WidthAndHeight;
                fonte.RootVisual = raiz;
                antesDoQuadro.Invoke(contexto.Instancia, new object[] { null, EventArgs.Empty });

                // Sem processar o dispatcher: o layout já tem as 3 colunas quando o quadro for desenhado.
                var topos = new[] { 0, 3, 7 }.Select(i => (FrameworkElement)lista.ItemContainerGenerator.ContainerFromIndex(i)).ToArray();
                Assert.All(topos, item => Assert.True(item != null && item.IsArrangeValid));
                var pontos = topos.Select(item => item.TranslatePoint(new Point(), lista)).ToArray();
                Assert.All(pontos, p => Assert.Equal(pontos[0].Y, p.Y));
                Assert.True(pontos[0].X < pontos[1].X && pontos[1].X < pontos[2].X);
            }
        });

        [Theory]
        [InlineData("FerramentasMep")]
        [InlineData("CriarJuncoes")]
        [InlineData("Ventilacao")]
        public void ListaMantemSetaNativaAoLadoDoNomeERestauraODockQuandoFaltaEspaco(string id) => Sta(() =>
        {
            using (var contexto = new Contexto())
            {
                Image imagem; Border origem;
                var botao = CriarBotao(out imagem, out origem);
                botao.Name = "mDropDownButton";
                var pilha = (StackPanel)botao.Child;
                var rotulo = (TextBlock)pilha.Children[1];
                pilha.Children.Remove(rotulo);
                rotulo.ClearValue(FrameworkElement.HeightProperty);
                rotulo.Text = FaixaDef.Padrao().Botoes.Single(b => b.Id == id).Texto;
                DockPanel.SetDock(rotulo, Dock.Top);
                var linha = new DockPanel();
                var seta = new System.Windows.Shapes.Path
                {
                    Name = "mArrow", Width = 5, Height = 3, VerticalAlignment = VerticalAlignment.Top,
                    Fill = Brushes.Black, Data = Geometry.Parse("M0,0 L5,0 2.5,3 Z")
                };
                linha.Children.Add(rotulo);
                linha.Children.Add(seta);
                pilha.Children.Add(linha);
                Organizar(botao);
                Assert.True(Ampliar(contexto, imagem, botao, true));
                Assert.Equal(Dock.Left, DockPanel.GetDock(rotulo));
                Assert.Equal(VerticalAlignment.Center, seta.VerticalAlignment);
                Assert.True(seta.TranslatePoint(new Point(), rotulo).X >= rotulo.ActualWidth - 0.5);
                botao.Height = 40;
                Organizar(botao);
                Assert.False(Ampliar(contexto, imagem, botao, true));
                Assert.Equal(Dock.Top, DockPanel.GetDock(rotulo));
                Assert.Equal(VerticalAlignment.Top, seta.VerticalAlignment);
            }
        });

        [Fact]
        public void BotaoCompactoTemLarguraCorrespondenteAoComandoNaFaixa() => Sta(() =>
        {
            var def = FaixaDef.Padrao();
            var aba = new RibbonTab { Id = def.Aba, Title = def.Aba };
            foreach (var titulo in def.Paineis)
            {
                var painel = new RibbonPanel { Source = new RibbonPanelSource { Title = titulo } };
                aba.Panels.Add(painel);
                foreach (var botao in def.Botoes.FindAll(b => b.Painel == titulo && b.Formato != FaixaDef.FormatoPequeno))
                    painel.Source.Items.Add(new RibbonButton { Id = "Painel%TrichesMEPHidro_" + botao.Id });
            }
            var espaco = typeof(FaixaDef).Assembly.GetType("TrichesMEP.Hidro.Loader.EspacamentoFaixa", true);
            var aplicar = espaco.GetMethod("Aplicar", Interno, null, new[] { typeof(RibbonTab), typeof(FaixaDef) }, null);
            int esperados = def.Botoes.Count(b => b.Formato != FaixaDef.FormatoPequeno);
            Assert.Equal(esperados, (int)aplicar.Invoke(null, new object[] { aba, def }));
            foreach (var botao in aba.Panels.SelectMany(p => p.Source.Items).OfType<RibbonButton>())
            {
                // A lista Ventilação tem rótulo curto: com os 8 DIP de margem antes dela, os desenhos da Modelagem ficam com o mesmo vão.
                bool menu = botao.Id.EndsWith("_FerramentasMep") || botao.Id.EndsWith("_CriarJuncoes");
                double esperada = menu ? 116 : botao.Id.EndsWith("_Ventilacao") ? 77 : 80;
                Assert.Equal(esperada, botao.Width);
                Assert.Equal(esperada, botao.MinWidth);
            }
            Assert.Equal("Ventilação", def.Botoes.Find(b => b.Id == "Ventilacao").Texto);
        });

        [Fact]
        public void VentilacaoGanhaOitoDipAntesSemAcumularAoReaplicar() => Sta(() =>
        {
            using (var contexto = new Contexto())
            {
                var afastar = Tipo.GetMethod("AfastarDoBotaoAnterior", Interno);
                Assert.NotNull(afastar);
                var ventilacao = new Border { Margin = new Thickness(1, 2, 3, 4) };
                var outro = new Border { Margin = new Thickness(1, 2, 3, 4) };
                // A faixa reaplica a cada troca de aba ou de tamanho; a margem parte sempre da original.
                for (int vez = 0; vez < 2; vez++)
                {
                    afastar.Invoke(contexto.Instancia, new object[] { ventilacao, "TrichesMEPHidro_Ventilacao" });
                    afastar.Invoke(contexto.Instancia, new object[] { outro, "TrichesMEPHidro_FerramentasMep" });
                }
                Assert.Equal(new Thickness(9, 2, 3, 4), ventilacao.Margin);
                Assert.Equal(new Thickness(1, 2, 3, 4), outro.Margin);
            }
        });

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
            pilha.Children.Add(new TextBlock { Name = "mText", Text = "Estudos", FontSize = 12, Height = 16 });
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

        private void Sta(Action acao) => _sta.Executar(acao);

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

    // O tema do AdWindows pertence ao dispatcher que o criou, assim como na sessão do Revit.
    public sealed class DispatcherDaFaixa : IDisposable
    {
        private readonly TaskCompletionSource<Dispatcher> _pronto = new TaskCompletionSource<Dispatcher>();
        private readonly Thread _thread;

        public DispatcherDaFaixa()
        {
            _thread = new Thread(() =>
            {
                _pronto.SetResult(Dispatcher.CurrentDispatcher);
                Dispatcher.Run();
            }) { IsBackground = true };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        internal void Executar(Action acao) => _pronto.Task.GetAwaiter().GetResult().Invoke(acao);

        public void Dispose()
        {
            _pronto.Task.GetAwaiter().GetResult().BeginInvokeShutdown(DispatcherPriority.Send);
            Assert.True(_thread.Join(TimeSpan.FromSeconds(10)), "O dispatcher da faixa não encerrou.");
        }
    }
}
