using System;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public sealed class CotoveloMepTests
    {
        private static readonly Ponto Direita = new Ponto(1, 0, 0);
        private static readonly Ponto Cima = new Ponto(0, 1, 0);

        [Theory]
        [InlineData(SentidoCotovelo.Cima, 0, 0, 1)]
        [InlineData(SentidoCotovelo.Baixo, 0, 0, -1)]
        [InlineData(SentidoCotovelo.Esquerda, 0, -1, 0)]
        [InlineData(SentidoCotovelo.Direita, 0, 1, 0)]
        public void E21AE24SaemNaDirecaoMedidaParaBocaMenosX(SentidoCotovelo sentido, int x, int y, int z)
        {
            var vetor = CotoveloMep.Direcao(new Ponto(-1, 0, 0), sentido, Direita, Cima);
            Assert.Equal(x, vetor.X, 9);
            Assert.Equal(y, vetor.Y, 9);
            Assert.Equal(z, vetor.Z, 9);
        }

        [Theory]
        [InlineData(SentidoCotovelo.Cima)]
        [InlineData(SentidoCotovelo.Baixo)]
        [InlineData(SentidoCotovelo.Esquerda)]
        [InlineData(SentidoCotovelo.Direita)]
        public void TuboInclinadoConservaNoventaGraus(SentidoCotovelo sentido)
        {
            var entrada = new Ponto(1, 2, -0.02);
            var saida = CotoveloMep.Direcao(entrada, sentido, Direita, Cima);
            Assert.Equal(0, Vetor.Produto(entrada, saida), 9);
            Assert.Equal(1, Vetor.Norma(saida), 9);
            if (sentido == SentidoCotovelo.Cima) Assert.True(saida.Z > 0.99);
            if (sentido == SentidoCotovelo.Baixo) Assert.True(saida.Z < -0.99);
            if (sentido == SentidoCotovelo.Direita || sentido == SentidoCotovelo.Esquerda)
                Assert.Equal(0, saida.Z, 9);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void PrumadaUsaHorizontalDaVistaERecusaSaidaColinear(int z)
        {
            var ponta = new Ponto(0, 0, z);
            var direita = new Ponto(0, 1, 0);
            var cima = new Ponto(0, 0, 1);
            Assert.Equal(1, CotoveloMep.Direcao(ponta, SentidoCotovelo.Direita, direita, cima).Y, 9);
            Assert.Equal(-1, CotoveloMep.Direcao(ponta, SentidoCotovelo.Esquerda, direita, cima).Y, 9);
            Assert.Throws<InvalidOperationException>(() => CotoveloMep.Direcao(ponta, SentidoCotovelo.Cima, direita, cima));
            Assert.Throws<InvalidOperationException>(() => CotoveloMep.Direcao(ponta, SentidoCotovelo.Baixo, direita, cima));
        }

        [Fact]
        public void EscolheBocaMaisProximaDoRaioMesmoComCliqueEmOutraCota()
        {
            var pertoEmPlanta = Boca(1, 2, 3000);
            var longeEmPlanta = Boca(2, 50, 0);
            Assert.Equal(1, CotoveloMep.EscolherPonta(longeEmPlanta, pertoEmPlanta, new Ponto(0, 0, 0), new Ponto(0, 0, 1)));
        }

        [Fact]
        public void BocasSobrepostasEmPlantaPrecisamDeOutraVista()
        {
            var alta = Boca(1, 0, 3000);
            var baixa = Boca(2, 0, 0);
            Assert.Throws<InvalidOperationException>(() => CotoveloMep.EscolherPonta(alta, baixa, new Ponto(0, 0, 0), new Ponto(0, 0, 1)));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        public void RaioIndefinidoNaoEscolheUmaPontaArbitraria(double z)
        {
            Assert.Throws<InvalidOperationException>(() => CotoveloMep.EscolherPonta(Boca(1, 2, 0), Boca(2, 50, 0),
                new Ponto(0, 0, 0), new Ponto(0, 0, z)));
        }

        private static ConectorMep Boca(int id, double x, double z) => new ConectorMep(id, new Ponto(x, 0, z),
            Direita, 100, false, "Piping", "Round");
    }
}
