using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class AlturaDeChegadaNaPrumadaTests
    {
        private static AlturaDeChegadaNaPrumada CaixaAbaixoDaBacia() => new AlturaDeChegadaNaPrumada(new[]
        {
            new PecaSanitaria(1,TipoPecaSanitaria.Bacia,new Ponto(0,0,19010),100),
            new PecaSanitaria(2,TipoPecaSanitaria.CaixaSifonada,new Ponto(1316.493,0,18533.915),50)
        });

        [Fact]
        public void CotaDaCaixaLimitaADerivacaoMesmoComABaciaAcima()
        {
            var chegada = CaixaAbaixoDaBacia();
            double maxima = chegada.CotaMaximaMm(new Ponto(0,0,18469),100);
            Assert.Equal(18520.75007,maxima,5);
            Assert.True(chegada.FaltaAltura(18469+200,maxima,"instalar a derivação no tubo 3"));
            Assert.Contains("tubo 3, faltam 148,25 mm",chegada.Aviso);
        }

        [Fact]
        public void MostraOMenorDeficitEIdentificaAEntradaCorrespondente()
        {
            var chegada = CaixaAbaixoDaBacia();
            Assert.False(chegada.FaltaAltura(120,140,"entrada com queda"));
            Assert.Null(chegada.Aviso);
            Assert.True(chegada.FaltaAltura(145,140,"primeira boca"));
            Assert.True(chegada.FaltaAltura(105.25,104,"segunda boca"));
            Assert.True(chegada.FaltaAltura(121,100,"terceira boca"));
            Assert.Contains("segunda boca, faltam 1,25 mm",chegada.Aviso);
            Assert.False(chegada.FaltaAltura(100.0001,100,"diferença dentro da tolerância"));
        }
    }
}
