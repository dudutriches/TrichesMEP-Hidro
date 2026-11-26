using System;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public class EncontroDeRamaisTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);

        private static void Perto(Ponto esperado, Ponto medido)
        {
            Assert.InRange(Vetor.Norma(Vetor.Subtrair(medido, esperado)), 0, 0.01);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void E32AplicaUmPorCentoSubindoParaAPontaDistanteEmQualquerOrdem(bool inverter)
        {
            Ponto perto = P(1500, 600, 200), longe = P(1500, 2000, 200);
            var plano = EncontroDeRamais.Calcular(inverter ? P(3000, 0, -30) : P(0, 0),
                inverter ? P(0, 0) : P(3000, 0, -30), inverter ? longe : perto, inverter ? perto : longe,
                P(300, 0, -3), perto, true, somenteAlinhar: true);
            Perto(P(1497.911, 602.090, -8.958), inverter ? plano.Ramal1 : plano.Ramal0);
            Perto(P(1497.911, 2002.090, 5.042), plano.PontaMantidaRamal);
        }

        [Fact]
        public void E45DeslocaRamalPelaPerpendicularComumPreservandoDoisPorCento()
        {
            var plano = EncontroDeRamais.Calcular(P(0, 0), P(3000, 0), P(1500, 600, 200), P(1500, 2000, 228),
                P(2500, 0), P(1500, 800, 204), false, somenteAlinhar: true);
            Perto(P(1500, 603.759, 12.075), plano.Ramal0);
            Perto(P(1500, 2003.759, 40.075), plano.Ramal1);
            Perto(P(1500, 0), plano.Encontro);
        }

        [Fact]
        public void E44ProlongaRamalInclinadoMantendoExtremoOriginalMesmoComCliquePertoDaBoca()
        {
            var plano = EncontroDeRamais.Calcular(P(0, 0), P(3000, 0), P(1500, 400, 200), P(1500, 1500, 222),
                P(250, 0), P(1500, 405, 200.1), false, exigirLadoPrincipal: true);
            Assert.Equal(0, plano.IndiceMantidoPrincipal);
            Assert.Equal(1, plano.IndiceMantidoRamal);
            Perto(P(1500, 1503.838, 30.077), plano.PontaMantidaRamal);
        }

        [Theory]
        [InlineData(-400, -200, 0, 0)]
        [InlineData(400, 200, 1, 1)]
        [InlineData(-400, 200, 0, 1)]
        public void E14CliquesIndependentesEscolhemOsDoisLados(double x, double y, int p, int r)
        {
            var plano = EncontroDeRamais.Calcular(P(-1500, 0), P(1500, 0), P(0, -500), P(0, 1500),
                P(x, 0), P(0, y), false, exigirLadoPrincipal: true);
            Assert.Equal(p, plano.IndiceMantidoPrincipal);
            Assert.Equal(r, plano.IndiceMantidoRamal);
            Perto(P(0, 0), plano.Encontro);
        }

        [Fact]
        public void E46CruzaPrumadaNaCotaDoRamalSemGirarEmPlanta()
        {
            var plano = EncontroDeRamais.Calcular(P(0, 0, -1000), P(0, 0, 1000), P(600, 0), P(2000, 0),
                P(0, 0, 50), P(800, 0), false, 90, 5);
            Perto(P(0, 0), plano.Encontro);
            Perto(P(2000, 0), plano.PontaMantidaRamal);
        }

        [Theory]
        [InlineData(42,45,42)]
        [InlineData(55,45,45)]
        [InlineData(82,90,90)]
        [InlineData(87,90,87)]
        public void EndireitaSomenteForaDaToleranciaMantendoAPontaEscolhida(double entrada, double alvo, double esperado)
        {
            double rad = entrada * Math.PI / 180;
            Ponto de = P(1500, 600), para = P(1500 + 1400 * Math.Cos(rad), 600 + 1400 * Math.Sin(rad));
            var plano = EncontroDeRamais.Calcular(P(0, 0), P(3000, 0), de, para, P(2500, 0), para, false, alvo, 5);
            Assert.Equal(esperado, EncontroDeRamais.AnguloAgudo(P(0, 0), P(3000, 0), plano.Ramal0, plano.Ramal1), 8);
            Perto(para, plano.PontaMantidaRamal);
        }

        [Fact]
        public void RecusaParalelismoEmPlantaMesmoSeAsCotasDiferem()
        {
            Assert.Throws<InvalidOperationException>(() => EncontroDeRamais.Calcular(P(0,0), P(3000,0),
                P(0,20,10), P(3000,20,25), P(1000,0), P(500,20), false));
        }

        [Fact]
        public void RecusaTransferirDeclividadeDePrumada()
        {
            Assert.Throws<InvalidOperationException>(() => EncontroDeRamais.Calcular(P(0,0,-500), P(0,0,500),
                P(600,0), P(2000,0), P(0,0), P(800,0), true));
        }

        [Fact]
        public void ApararRecusaCliqueNoProprioCorteDoPrincipal()
        {
            Assert.Throws<InvalidOperationException>(() => EncontroDeRamais.Calcular(P(-1500, 0), P(1500, 0),
                P(0, 300), P(0, 1500), P(0, 0), P(0, 400), false, exigirLadoPrincipal: true));
        }
    }
}
