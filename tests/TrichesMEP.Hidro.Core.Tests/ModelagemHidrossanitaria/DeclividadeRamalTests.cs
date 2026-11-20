using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class DeclividadeRamalTests
    {
        [Theory]
        [InlineData(40, 2)]
        [InlineData(75, 2)]
        [InlineData(100, 1)]
        [InlineData(150, 1)]
        public void MinimoUsualEDoisPorCentoAteDn75EUmDepois(double dn, double minimo)
        {
            Assert.Equal(minimo, DeclividadeRamal.MinimoUsual(dn));
            Assert.Contains($"DN {dn:0.##}", DeclividadeRamal.Sugestao(dn));
        }

        [Fact]
        public void MinimoUsualTrataComoDn75ODiametroDentroDaToleranciaDeDn()
        {
            Assert.Equal(2, DeclividadeRamal.MinimoUsual(75.05));
            Assert.Equal(1, DeclividadeRamal.MinimoUsual(75.2));
        }

        [Theory]
        [InlineData("1,5", 1.5)]
        [InlineData("1.5", 1.5)]
        [InlineData(" 2 ", 2)]
        [InlineData("1e0", 1)]
        public void LeVirgulaOuPontoEmQualquerFormatoRegional(string texto, double esperado)
        {
            Assert.True(DeclividadeRamal.TentarLer(texto, out double valor));
            Assert.Equal(esperado, valor);
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("dois")]
        [InlineData("0")]
        [InlineData("-1")]
        [InlineData("NaN")]
        [InlineData("1e999")]
        public void RecusaTextoQueNaoEUmPercentualPositivo(string texto)
        {
            Assert.False(DeclividadeRamal.TentarLer(texto, out _));
        }

        [Fact]
        public void AvisoAbaixoDoUsualCitaOMinimoDoDnEOValorPedido()
        {
            string aviso = DeclividadeRamal.AbaixoDoUsual(0.5, 100);
            Assert.StartsWith("Abaixo de 1%, o mínimo usual para DN 100.", aviso);
            Assert.Contains($"usar {0.5:0.##}% assim mesmo", aviso);
            Assert.StartsWith("Abaixo de 2%", DeclividadeRamal.AbaixoDoUsual(1, 50));
        }
    }
}
