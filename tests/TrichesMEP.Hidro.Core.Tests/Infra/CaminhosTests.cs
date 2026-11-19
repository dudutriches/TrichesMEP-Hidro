using System;
using System.IO;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Tests.Apoio;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Infra
{
    /// <summary>Os caminhos padrão do Hidro ficam em IsolamentoHidroTests.</summary>
    public sealed class CaminhosTests
    {
        [Fact]
        public void Construtor_DerivaAsSubpastas()
        {
            var caminhos = new Caminhos(@"C:\cfg\TrichesMEP.Hidro", @"D:\local\TrichesMEP.Hidro");

            Assert.Equal(@"C:\cfg\TrichesMEP.Hidro", caminhos.PastaConfig);
            Assert.Equal(@"C:\cfg\TrichesMEP.Hidro\logs", caminhos.PastaLogs);
            Assert.Equal(@"D:\local\TrichesMEP.Hidro\WebView2", caminhos.PastaWebView2);
        }

        [Fact]
        public void Construtor_NaoCriaPastas()
        {
            using (var pasta = new PastaTemporaria())
            {
                string config = Path.Combine(pasta.Caminho, "config");
                string local = Path.Combine(pasta.Caminho, "local");

                new Caminhos(config, local);

                Assert.False(Directory.Exists(config));
                Assert.False(Directory.Exists(local));
            }
        }

        [Theory]
        [InlineData(null, @"D:\local")]
        [InlineData("", @"D:\local")]
        [InlineData(@"C:\cfg", null)]
        [InlineData(@"C:\cfg", "   ")]
        public void Construtor_PastaVazia_Recusa(string pastaConfig, string pastaLocal)
        {
            Assert.Throws<ArgumentException>(() => new Caminhos(pastaConfig, pastaLocal));
        }

        [Fact]
        public void PastaVersao_LeODadoDoAppDomain()
        {
            try
            {
                AppDomain.CurrentDomain.SetData(Caminhos.ChavePastaVersao, @"C:\versoes\1.0.0_20261014");
                Assert.Equal(@"C:\versoes\1.0.0_20261014", Caminhos.PastaVersao);

                AppDomain.CurrentDomain.SetData(Caminhos.ChavePastaVersao, null);
                Assert.Null(Caminhos.PastaVersao);
            }
            finally
            {
                AppDomain.CurrentDomain.SetData(Caminhos.ChavePastaVersao, null);
            }
        }
    }
}
