using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>Monta a janela da prévia 3D fora do Revit, sem exibi-la: mede o layout, simula o clique e desenha
    /// a cena em memória para conferir que a peça aparece onde os marcadores são posicionados.</summary>
    public sealed class JanelaBoca3DTests
    {
        private const BindingFlags Membros = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Ponto[] Bocas = { new Ponto(7000, -25200, 22000), new Ponto(7700, -24900, 22000), new Ponto(7350, -25050, 21900) };
        private static readonly Ponto Cubo = new Ponto(7300, -25000, 22250);

        private sealed class Janela
        {
            private readonly object _alvo;
            internal readonly FrameworkElement Raiz, Cena;
            internal Janela(IReadOnlyList<Ponto> vertices, IReadOnlyList<int> triangulos, int bocas = 3)
            {
                var produto = Repositorio.Produto("TrichesMEP.Hidro");
                var tipoMarca = produto.GetType("TrichesMEP.Hidro.Janelas.MarcaBoca", true);
                var marcas = Array.CreateInstance(tipoMarca, bocas);
                for (int i = 0; i < bocas; i++)
                    marcas.SetValue(Activator.CreateInstance(tipoMarca, Membros, null,
                        new object[] { Bocas[i], i == 2 ? new Ponto(0, 0, -1) : new Ponto(i == 0 ? -1 : 1, 0, 0), "DN 40 mm" }, null), i);
                _alvo = Activator.CreateInstance(produto.GetType("TrichesMEP.Hidro.Janelas.JanelaBoca3D", true), Membros, null,
                    new object[] { "Ralo de ensaio", "Qual saída?", vertices, triangulos, null, marcas }, null);
                Raiz = (FrameworkElement)((Window)_alvo).Content;
                Cena = Ler<FrameworkElement>("Cena");
                Raiz.Measure(new Size(528, 2000));
                Raiz.Arrange(new Rect(0, 0, 528, Raiz.DesiredSize.Height));
                Raiz.UpdateLayout();
            }
            internal T Ler<T>(string propriedade) => (T)_alvo.GetType().GetProperty(propriedade, Membros).GetValue(_alvo);
            internal T Chamar<T>(string metodo, params object[] args) => (T)_alvo.GetType().GetMethod(metodo, Membros).Invoke(_alvo, args);
            internal void Girar(double dx, double dy) { _alvo.GetType().GetMethod("Girar", Membros).Invoke(_alvo, new object[] { dx, dy }); Raiz.UpdateLayout(); }
            internal Point CentroDaMarca(int i)
            {
                var marca = Chamar<UIElement>("Marca", i);
                return new Point(Canvas.GetLeft(marca) + 14, Canvas.GetTop(marca) + 14);
            }
        }

        private static void EmSta(Action corpo)
        {
            Exception erro = null;
            var thread = new Thread(() =>
            {
                try { corpo(); }
                catch (Exception ex) { erro = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (erro != null) ExceptionDispatchInfo.Capture(erro is TargetInvocationException t && t.InnerException != null ? t.InnerException : erro).Throw();
        }

        private static (List<Ponto>, List<int>) CuboDeEnsaio(double lado)
        {
            double m = lado / 2;
            var v = new List<Ponto>();
            foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                v.Add(new Ponto(Cubo.X + x * m, Cubo.Y + y * m, Cubo.Z + z * m));
            var t = new List<int> { 0,1,3, 0,3,2, 4,6,7, 4,7,5, 0,4,5, 0,5,1, 2,3,7, 2,7,6, 0,2,6, 0,6,4, 1,5,7, 1,7,3 };
            return (v, t);
        }

        [Fact]
        public void LigaCadaBocaAoSeuMarcadorPelaSetaInclusiveDepoisDeGirarEAproximar()
        {
            EmSta(() =>
            {
                var janela = new Janela(new Ponto[0], new int[0]);
                Assert.Equal(300, janela.Cena.ActualHeight);
                Assert.True(janela.Cena.ActualWidth > 400);
                void Conferir(bool dentroDaCena)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var seta = janela.Chamar<System.Windows.Shapes.Line>("Seta", i);
                        var boca = janela.Chamar<Point>("Projetar", Bocas[i]);
                        var marca = janela.CentroDaMarca(i);
                        // A seta nasce na boca e termina no centro do marcador.
                        Assert.Equal(boca.X, seta.X1, 6);
                        Assert.Equal(boca.Y, seta.Y1, 6);
                        Assert.Equal(marca.X, seta.X2, 6);
                        Assert.Equal(marca.Y, seta.Y2, 6);
                        // E aponta para onde o tubo sai: o mesmo rumo de um ponto 100 mm adiante na direção da boca.
                        var d = i == 2 ? new Ponto(0, 0, -1) : new Ponto(i == 0 ? -1 : 1, 0, 0);
                        var adiante = janela.Chamar<Point>("Projetar", new Ponto(Bocas[i].X + 100 * d.X, Bocas[i].Y + 100 * d.Y, Bocas[i].Z + 100 * d.Z)) - boca;
                        var desenhada = marca - boca;
                        Assert.True(desenhada.Length > 10, "A seta " + i + " ficou curta demais para separar o marcador da boca.");
                        Assert.Equal(0, Vector.CrossProduct(adiante, desenhada) / (adiante.Length * desenhada.Length), 6);
                        Assert.True(adiante * desenhada > 0);
                        if (!dentroDaCena) continue;
                        Assert.InRange(marca.X, 14, janela.Cena.ActualWidth - 14);
                        Assert.InRange(marca.Y, 14, janela.Cena.ActualHeight - 14);
                    }
                }
                Conferir(true);
                var antes = Enumerable.Range(0, 3).Select(janela.CentroDaMarca).ToArray();
                // Os marcadores precisam ser clicáveis um a um.
                Assert.True((antes[0] - antes[1]).Length > 28 && (antes[0] - antes[2]).Length > 28 && (antes[1] - antes[2]).Length > 28);

                janela.Girar(60, -25);
                Conferir(true);
                Assert.True((janela.CentroDaMarca(0) - antes[0]).Length > 5, "O giro deve mover os marcadores.");

                var centro = new Point(janela.Cena.ActualWidth / 2, janela.Cena.ActualHeight / 2);
                double distancia = (janela.CentroDaMarca(1) - centro).Length;
                janela.Chamar<object>("Aproximar", 0.5);
                janela.Raiz.UpdateLayout();
                Conferir(false);
                Assert.Equal(2 * distancia, (janela.CentroDaMarca(1) - centro).Length, 6);
            });
        }

        [Fact]
        public void TrazParaAFrenteOMarcadorEscolhido()
        {
            EmSta(() =>
            {
                var janela = new Janela(new Ponto[0], new int[0]);
                janela.Chamar<object>("Selecionar", 0);
                Assert.Equal(1, Panel.GetZIndex(janela.Chamar<UIElement>("Marca", 0)));
                janela.Chamar<object>("Selecionar", 2);
                Assert.Equal(0, Panel.GetZIndex(janela.Chamar<UIElement>("Marca", 0)));
                Assert.Equal(1, Panel.GetZIndex(janela.Chamar<UIElement>("Marca", 2)));
            });
        }

        [Fact]
        public void SelecionaPeloCliqueNoMarcadorESoConfirmaNoBotao()
        {
            EmSta(() =>
            {
                var janela = new Janela(new Ponto[0], new int[0]);
                var usar = janela.Ler<Button>("BotaoUsar");
                Assert.False(usar.IsEnabled);
                Assert.Equal(-1, janela.Ler<int>("Selecionada"));

                janela.Chamar<UIElement>("Marca", 1).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                    { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                Assert.Equal(1, janela.Ler<int>("Selecionada"));
                Assert.True(usar.IsEnabled);
                Assert.Equal(-1, janela.Ler<int>("Escolhida")); // Fechar sem confirmar equivale a cancelar.

                // A lista de saídas acompanha o marcador e também seleciona.
                var rolagem = ((Panel)janela.Raiz).Children.OfType<ScrollViewer>().Single();
                var linhas = ((Panel)rolagem.Content).Children.OfType<RadioButton>().ToArray();
                Assert.Equal(3, linhas.Length);
                Assert.True(linhas[1].IsChecked);
                linhas[2].IsChecked = true;
                Assert.Equal(2, janela.Ler<int>("Selecionada"));
                Assert.False(linhas[1].IsChecked);

                usar.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal(2, janela.Ler<int>("Escolhida"));
            });
        }

        [Fact]
        public void PintaAAcaoPrincipalDeAzulEOCancelarComContorno()
        {
            EmSta(() =>
            {
                var janela = new Janela(new Ponto[0], new int[0]);
                var botoes = ((Panel)((Panel)janela.Raiz).Children.OfType<StackPanel>().Last()).Children.OfType<Button>().ToArray();
                Assert.Equal(2, botoes.Length);
                var azul = Color.FromRgb(0x3D, 0x6B, 0xDB);
                Assert.Equal(azul, ((SolidColorBrush)botoes[0].Background).Color);
                Assert.Equal(Colors.White, ((SolidColorBrush)botoes[0].Foreground).Color);
                Assert.Equal(Colors.White, ((SolidColorBrush)botoes[1].Background).Color);
                Assert.NotEqual(Colors.White, ((SolidColorBrush)botoes[1].BorderBrush).Color);
                // Enquanto nenhuma saída está escolhida, o botão azul fica esmaecido.
                Assert.Equal(0.45, botoes[0].Opacity, 6);
                janela.Chamar<object>("Selecionar", 1);
                Assert.Equal(1.0, botoes[0].Opacity, 6);
                // O azul cheio precisa aparecer de fato no desenho, com canto arredondado pelo modelo novo.
                var moldura = (Border)VisualTreeHelper.GetChild(botoes[0], 0);
                Assert.Equal(7, moldura.CornerRadius.TopLeft);
                Assert.Equal(azul, ((SolidColorBrush)moldura.Background).Color);
            });
        }

        [Fact]
        public void JaTrazSelecionadaAUnicaSaida()
        {
            EmSta(() =>
            {
                var janela = new Janela(new Ponto[0], new int[0], 1);
                Assert.Equal(0, janela.Ler<int>("Selecionada"));
                Assert.True(janela.Ler<Button>("BotaoUsar").IsEnabled);
                Assert.Equal(-1, janela.Ler<int>("Escolhida"));
            });
        }

        [Fact]
        public void RecusaMalhaQueCitaVerticeInexistente()
        {
            EmSta(() => Assert.Throws<ArgumentException>(() =>
            {
                try { new Janela(new[] { new Ponto(0, 0, 0) }, new[] { 0, 1, 2 }); }
                catch (TargetInvocationException ex) { throw ex.InnerException; }
            }));
        }

        // Ferramenta de inspeção, não verifica nada: com HIDRO_MALHA_BOCA3D (malha exportada do Revit em JSON) e
        // HIDRO_RETRATO_BOCA3D (pasta de saída), grava a janela com a peça real em PNG para conferência visual.
        [Fact]
        public void RetrataMalhaExportada()
        {
            string arquivo = Environment.GetEnvironmentVariable("HIDRO_MALHA_BOCA3D"), retrato = Environment.GetEnvironmentVariable("HIDRO_RETRATO_BOCA3D");
            if (string.IsNullOrEmpty(arquivo) || string.IsNullOrEmpty(retrato)) return;
            EmSta(() =>
            {
                var dados = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(arquivo));
                Ponto P(Newtonsoft.Json.Linq.JToken t) => new Ponto((double)t[0], (double)t[1], (double)t[2]);
                var produto = Repositorio.Produto("TrichesMEP.Hidro");
                var tipoMarca = produto.GetType("TrichesMEP.Hidro.Janelas.MarcaBoca", true);
                var portas = dados["portas"].ToArray();
                var marcas = Array.CreateInstance(tipoMarca, portas.Length);
                for (int i = 0; i < portas.Length; i++)
                    marcas.SetValue(Activator.CreateInstance(tipoMarca, Membros, null, new object[] { P(portas[i]["origem"]), P(portas[i]["eixo"]),
                        "DN " + portas[i]["dn"] + " mm · " + ((double)portas[i]["eixo"][2] < -0.7 ? "sai para baixo" : "sai pela lateral") }, null), i);
                var alvo = (Window)Activator.CreateInstance(produto.GetType("TrichesMEP.Hidro.Janelas.JanelaBoca3D", true), Membros, null, new object[] {
                    "ID " + dados["id"] + " — EGP_ACE - ESG_Ralo Linear / UnMEP - 90 cm", "Qual saída receberá o ramal de descarga?",
                    dados["vertices"].Select(P).ToList(), dados["triangulos"].Select(t => (int)t).ToList(),
                    dados["arestas"].Select(a => (IReadOnlyList<Ponto>)a.Select(P).ToList()).ToList(), marcas }, null);
                var raiz = (FrameworkElement)alvo.Content;
                raiz.Measure(new Size(528, 2000));
                raiz.Arrange(new Rect(0, 0, 528, raiz.DesiredSize.Height));
                raiz.UpdateLayout();
                foreach (var giro in new[] { new Point(0, 0), new Point(120, 60), new Point(-260, -40) })
                {
                    alvo.GetType().GetMethod("Girar", Membros).Invoke(alvo, new object[] { giro.X, giro.Y });
                    alvo.GetType().GetMethod("Selecionar", Membros).Invoke(alvo, new object[] { 0 });
                    raiz.UpdateLayout();
                    var imagem = new RenderTargetBitmap(560, (int)raiz.ActualHeight + 32, 96, 96, PixelFormats.Pbgra32);
                    var fundo = new DrawingVisual();
                    using (var dc = fundo.RenderOpen()) dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 560, raiz.ActualHeight + 32));
                    imagem.Render(fundo);
                    imagem.Render(raiz);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(imagem));
                    using (var saida = System.IO.File.Create(System.IO.Path.Combine(retrato, "ralo_" + giro.X + "_" + giro.Y + ".png"))) png.Save(saida);
                }
            });
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(90, 40)]
        [InlineData(-200, -70)]
        public void DesenhaAPecaNoPixelEmQueACameraAProjeta(double dx, double dy)
        {
            EmSta(() =>
            {
                var (vertices, triangulos) = CuboDeEnsaio(160);
                var janela = new Janela(vertices, triangulos);
                janela.Girar(dx, dy);
                // O desenho em memória inclui o deslocamento da margem da raiz, que TranslatePoint não conta.
                var origem = janela.Cena.TranslatePoint(new Point(0, 0), janela.Raiz) + VisualTreeHelper.GetOffset(janela.Raiz);
                int largura = 528, altura = (int)Math.Ceiling(janela.Raiz.ActualHeight) + 32;
                var imagem = new RenderTargetBitmap(largura, altura, 96, 96, PixelFormats.Pbgra32);
                imagem.Render(janela.Raiz);
                string retrato = Environment.GetEnvironmentVariable("HIDRO_RETRATO_BOCA3D");
                if (!string.IsNullOrEmpty(retrato))
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(imagem));
                    using (var arquivo = System.IO.File.Create(System.IO.Path.Combine(retrato, "boca3d_" + dx + "_" + dy + ".png")))
                        png.Save(arquivo);
                }
                var pixels = new byte[largura * altura * 4];
                imagem.CopyPixels(pixels, largura * 4, 0);

                // A cor premultiplicada das bordas semitransparentes pode parecer a da peça.
                // A segunda imagem mantém layout e sobreposições e oculta apenas a malha 3D.
                var vista = Assert.Single(((Grid)janela.Cena).Children.OfType<Viewport3D>());
                vista.Visibility = Visibility.Hidden;
                janela.Raiz.UpdateLayout();
                var semPeca = new RenderTargetBitmap(largura, altura, 96, 96, PixelFormats.Pbgra32);
                semPeca.Render(janela.Raiz);
                var fundo = new byte[pixels.Length];
                semPeca.CopyPixels(fundo, largura * 4, 0);

                double somaX = 0, somaY = 0; int quantos = 0;
                for (int y = 0; y < altura; y++)
                    for (int x = 0; x < largura; x++)
                    {
                        int i = (y * largura + x) * 4;
                        if (pixels[i] == fundo[i] && pixels[i + 1] == fundo[i + 1]
                            && pixels[i + 2] == fundo[i + 2] && pixels[i + 3] == fundo[i + 3]) continue;
                        somaX += x - origem.X + 0.5; somaY += y - origem.Y + 0.5; quantos++;
                    }
                Assert.True(quantos > 100, "A peça não foi desenhada: " + quantos + " pixels.");
                var esperado = janela.Chamar<Point>("Projetar", Cubo);
                Assert.InRange(somaX / quantos, esperado.X - 2.5, esperado.X + 2.5);
                Assert.InRange(somaY / quantos, esperado.Y - 2.5, esperado.Y + 2.5);
            });
        }
    }
}
