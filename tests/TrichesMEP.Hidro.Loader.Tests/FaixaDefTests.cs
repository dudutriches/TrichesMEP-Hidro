using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using TrichesMEP.Hidro.Loader;
using Xunit;

namespace TrichesMEP.Hidro.Loader.Tests
{
    public sealed class FaixaDefTests
    {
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
