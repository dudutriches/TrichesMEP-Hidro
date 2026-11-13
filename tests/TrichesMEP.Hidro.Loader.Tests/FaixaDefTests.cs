using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using TrichesMEP.Hidro.Loader;
using Xunit;

namespace TrichesMEP.Hidro.Loader.Tests
{
    public sealed class FaixaDefTests
    {
        [Theory]
        [InlineData("estudos-preliminares", 128)]
        [InlineData("relatorio", 128)]
        [InlineData("tracar-ramal", 128)]
        [InlineData("estudos-preliminares", 32)]
        public void IconeGrandeCabeEm32DipSemPerderPixelsOuAlpha(string nome, int tamanho)
        {
            string pasta = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "Icons");
            var original = (BitmapSource)Faixa.Icone(pasta, nome, tamanho);
            double larguraOriginal = original.Width, dpiOriginal = original.DpiX;
            var ajustar = typeof(Faixa).GetMethod("IconeGrande", BindingFlags.NonPublic | BindingFlags.Static);
            var grande = (BitmapSource)ajustar.Invoke(null, new object[] { original });

            Assert.Equal(tamanho, grande.PixelWidth);
            Assert.Equal(tamanho, grande.PixelHeight);
            Assert.Equal(32.0, grande.Width, 8);
            Assert.Equal(32.0, grande.Height, 8);
            Assert.Equal(tamanho * 3.0, grande.DpiX, 8);
            Assert.Equal(tamanho * 3.0, grande.DpiY, 8);
            Assert.Equal(original.Format, grande.Format);
            Assert.True(grande.IsFrozen);
            int stride = (original.PixelWidth * original.Format.BitsPerPixel + 7) / 8;
            byte[] antes = new byte[stride * original.PixelHeight], depois = new byte[antes.Length];
            original.CopyPixels(antes, stride, 0);
            grande.CopyPixels(depois, stride, 0);
            Assert.Equal(antes, depois);
            // A imagem original continua disponível ao tooltip com sua dimensão lógica e DPI originais.
            Assert.Equal(larguraOriginal, original.Width);
            Assert.Equal(dpiOriginal, original.DpiX);
        }

        [Fact]
        public void LarguraGrandeAmpliaAreaDoBotaoSemCortarRotulos()
        {
            double largura = (double)typeof(FaixaDef).Assembly.GetType("TrichesMEP.Hidro.Loader.EspacamentoFaixa", true)
                .GetField("LarguraGrande", BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue();
            var fonte = new Typeface("Segoe UI");
            double maior = FaixaDef.Padrao().Botoes.Where(b => b.Formato == FaixaDef.FormatoGrande)
                .SelectMany(b => b.Texto.Split('\n'))
                .Max(linha => new FormattedText(linha, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    fonte, 12, Brushes.Black, 1.0).WidthIncludingTrailingWhitespace);
            // Ao menos 16 DIP por lado; os três comandos mantêm a mesma área ampliada de clique.
            Assert.InRange(largura - maior, 32, 48);
        }

        [Fact]
        public void FallbackMostraSomenteOsComandosHidrossanitarios()
        {
            var faixa = FaixaDef.Padrao();
            Assert.Equal("TrichesMEP Hidro", faixa.Aba);
            var ids = faixa.Botoes.Select(b => b.Id).ToArray();
            Assert.True(ids.Length == 2 || ids.Length == 3);
            Assert.Equal(new[] { "EstudosPreliminares", "DiagnosticoRede", "TracarRamal" }.Take(ids.Length), ids);
            Assert.Equal(new[] { "Estudos Preliminares", "Redes", "Modelagem" }.Take(ids.Length), faixa.Paineis);
            Assert.All(faixa.Botoes, botao => Assert.Equal(FaixaDef.PrefixoComando + botao.Id, botao.Comando));
        }

        [Fact]
        public void ManifestoRegistraSomenteAIdentidadeDoHidro()
        {
            var arquivo = Path.Combine(Repositorio.Raiz(), "tools", "TrichesMEP.Hidro.addin");
            var addin = Assert.Single(XDocument.Load(arquivo).Root.Elements("AddIn"));
            Assert.Equal("Application", (string)addin.Attribute("Type"));
            Assert.Equal("TrichesMEP Hidro", (string)addin.Element("Name"));
            Assert.Equal(new Guid("9DE761C4-777C-480D-98AC-B9611FEFCA91"), Guid.Parse((string)addin.Element("AddInId")));
            Assert.Equal(@"TrichesMEP.Hidro\loader\TrichesMEP.Hidro.Loader.dll", (string)addin.Element("Assembly"));
            Assert.Equal("TrichesMEP.Hidro.Loader.App", (string)addin.Element("FullClassName"));
        }

        [Fact]
        public void FaixaDaVersaoEEmbutidaTemOsMesmosBotoes()
        {
            var dir = Path.Combine(Repositorio.Raiz(), "src");
            var caminhoAddin = Path.Combine(dir, "TrichesMEP.Hidro", "faixa.json");
            var caminhoLoader = Path.Combine(dir, "TrichesMEP.Hidro.Loader", "faixa.json");
            var instalada = FaixaDef.Ler(File.Exists(caminhoAddin) ? caminhoAddin : caminhoLoader);
            var fallback = FaixaDef.Padrao();

            Assert.Equal(fallback.Aba, instalada.Aba);
            Assert.Equal(fallback.Paineis, instalada.Paineis);
            Assert.Equal(fallback.Botoes.Select(b => new { b.Id, b.Painel, b.Texto, b.Comando, b.Formato, b.Icone }),
                instalada.Botoes.Select(b => new { b.Id, b.Painel, b.Texto, b.Comando, b.Formato, b.Icone }));
        }
    }
}
