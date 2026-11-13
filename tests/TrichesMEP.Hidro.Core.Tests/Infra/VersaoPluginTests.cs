using System.Reflection;
using TrichesMEP.Hidro.Core.Infra;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Infra
{
    public sealed class VersaoPluginTests
    {
        private const string Informativa = "1.0.1+e099ddfa089fd07827ce5eb8d78abdff9209ab6c";

        [Theory]
        [InlineData(@"C:\Addins\2023\TrichesMEP.Hidro\versoes\1.0.1_20261015")]
        [InlineData(@"C:\Addins\2023\TrichesMEP.Hidro\versoes\1.0.1_20261015\")]
        public void Montar_PastaDaVersaoEVersaoInformativa_MostraNumeroDataECommit(string pasta)
        {
            Assert.Equal("TrichesMEP Hidro 1.0.1 · 15/10/2026 · e099ddf", VersaoPlugin.Montar(pasta, Informativa));
        }

        [Theory]
        [InlineData(@"C:\versoes\1.4.0_20261028_r02")]
        [InlineData(@"C:\versoes\1.4.0_20261028_r99\")]
        public void Montar_RevisaoInterna_MantemVersaoPublicaDataECommit(string pasta)
        {
            Assert.Equal("TrichesMEP Hidro 1.4.0 · 28/10/2026 · e099ddf", VersaoPlugin.Montar(pasta, "1.4.0+e099ddfa089fd07827ce5eb8d78abdff9209ab6c"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void Montar_SemPastaDaVersao_MostraDesenvolvimentoComOCommit(string pasta)
        {
            Assert.Equal("TrichesMEP Hidro (desenvolvimento) · e099ddf", VersaoPlugin.Montar(pasta, Informativa));
        }

        [Theory]
        [InlineData(@"C:\versoes\versao-de-teste", "TrichesMEP Hidro versao-de-teste · e099ddf")]
        [InlineData(@"C:\versoes\1.0.1_20261345", "TrichesMEP Hidro 1.0.1_20261345 · e099ddf")]
        [InlineData(@"C:\versoes\1.0_20261015", "TrichesMEP Hidro 1.0_20261015 · e099ddf")]
        [InlineData(@"C:\versoes\1.4.0_20261028_r00", "TrichesMEP Hidro 1.4.0_20261028_r00 · e099ddf")]
        [InlineData(@"C:\versoes\1.4.0_20261028_r2", "TrichesMEP Hidro 1.4.0_20261028_r2 · e099ddf")]
        [InlineData(@"C:\versoes\1.4.0_20261028_r02-extra", "TrichesMEP Hidro 1.4.0_20261028_r02-extra · e099ddf")]
        public void Montar_NomeDePastaForaDoPadrao_MostraONomeComoEsta(string pasta, string esperado)
        {
            Assert.Equal(esperado, VersaoPlugin.Montar(pasta, Informativa));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("1.0.1")]
        [InlineData("1.0.1+")]
        public void Montar_SemCommit_MostraSoNumeroEData(string informativa)
        {
            Assert.Equal("TrichesMEP Hidro 1.0.1 · 15/10/2026", VersaoPlugin.Montar(@"C:\versoes\1.0.1_20261015", informativa));
        }

        [Fact]
        public void Montar_SemNada_MostraSoDesenvolvimento()
        {
            Assert.Equal("TrichesMEP Hidro (desenvolvimento)", VersaoPlugin.Montar(null, null));
        }

        [Fact]
        public void Texto_TrazOCommitDaVersaoInformativaDoNucleo()
        {
            string informativa = typeof(VersaoPlugin).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
            int mais = informativa.IndexOf('+');

            string texto = VersaoPlugin.Texto();

            Assert.StartsWith("TrichesMEP Hidro ", texto);
            if (mais >= 0) Assert.EndsWith(" · " + informativa.Substring(mais + 1, 7), texto);
        }
    }
}
