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
        public void UsoRealDe18De12AlinhaNaPrumadaSoDeslocandoDeLado()
        {
            // Uso real de 18/12 (mm desde a ponta inferior da prumada): o plugin de referência moveu 7,931 mm em -Y, sem girar; a ponta 0 era a ligada.
            var plano = EncontroDeRamais.Calcular(P(0, 0, 520), P(0, 0, 0), P(281.073, 7.931, -107.25), P(185.424, 7.931, -107.25),
                P(0, 0, 260), P(233, 7.931, -107.25), false, somenteAlinhar: true);
            Perto(P(281.073, 0, -107.25), plano.Ramal0);
            Perto(P(185.424, 0, -107.25), plano.Ramal1);
            Perto(P(0, 0, -107.25), plano.Encontro);
            Assert.Equal(0, plano.IndiceMantidoRamal);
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

        [Theory]
        [InlineData(false, 1269.091, 0, 2135, 1500, 0)]
        [InlineData(true, 1268.929, -12.689, 2134.919, 1500.14, 4.632)]
        public void E98EE100ApararMantemRamalA60GrausEmPlanta(bool comDeclividade, double xEncontro, double zEncontro, double x, double y, double z)
        {
            // Bancada de 22/12: o plugin de referência não girou o ramal e montou o cotovelo a 60°.
            var plano = EncontroDeRamais.Calcular(P(0, 0), P(3000, 0, comDeclividade ? -30 : 0), P(1500, 400), P(2135, 1500),
                P(900, 0), P(2135, 1500), comDeclividade, exigirLadoPrincipal: true);
            Perto(P(xEncontro, 0, zEncontro), plano.Encontro);
            Perto(P(x, y, z), plano.PontaMantidaRamal);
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
        [InlineData(0.01, 0)] // o desvio aponta para o ramal: era recusado como paralelo em planta
        [InlineData(0.005, 0.0087)] // a 60° do ramal: o Tê o girava 30°
        public void PrumadaPoucoForaDoPrumoNaoTemDirecaoEmPlanta(double dx, double dy)
        {
            Ponto p0 = P(0, 0, -1000), p1 = P(dx, dy, 1000), r0 = P(400, 0), r1 = P(1500, 0);
            Assert.Equal(90, EncontroDeRamais.AnguloAgudo(p0, p1, r0, r1), 2);
            var te = EncontroDeRamais.Calcular(p0, p1, r0, r1, P(0, 0, 500), P(560, 0), false, 90);
            Perto(r0, te.Ramal0);
            Perto(r1, te.Ramal1);
            var aparar = EncontroDeRamais.Calcular(p0, p1, r0, r1, P(0, 0, 500), P(560, 0), false, exigirLadoPrincipal: true);
            Perto(P(0, 0), aparar.Encontro);
            Assert.Equal(1, aparar.IndiceMantidoPrincipal);
        }

        [Fact]
        public void RecusaDuasPrumadasPoucoForaDoPrumo()
        {
            // Sem serem paralelas, só se encontrariam a quilômetros dali.
            Assert.Throws<InvalidOperationException>(() => EncontroDeRamais.Calcular(P(0, 0), P(0.01, 0, 1000),
                P(100, 0), P(100, 0.01, 1000), P(0, 0, 500), P(100, 0, 500), false));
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

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void RamalOrtogonalEndireitadoA45GrausSegueDeclividadeDoColetorEmQualquerOrdemDeDesenho(bool inverterPrincipal, bool inverterRamal)
        {
            Ponto pAlto = P(0, 0), pBaixo = P(3000, 0, -30), rPerto = P(1500, 400), rLonge = P(1500, 1400);
            var plano = EncontroDeRamais.Calcular(inverterPrincipal ? pBaixo : pAlto, inverterPrincipal ? pAlto : pBaixo,
                inverterRamal ? rLonge : rPerto, inverterRamal ? rPerto : rLonge,
                P(900, 0, -9), P(1500, 1200), comDeclividade: true, anguloAlvoGraus: 45);
            Perto(P(1899.922, 0, -18.999), plano.Encontro);
            Perto(P(792.760, 1107.162, -3.342), plano.PontaMantidaRamal);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RamalOrtogonalEmColetorPlanoUsaCliqueNoPrincipalSemDependerDoSentidoDoRamal(bool inverterRamal)
        {
            Ponto rPerto = P(1500, 400), rLonge = P(1500, 1400);
            Ponto r0 = inverterRamal ? rLonge : rPerto, r1 = inverterRamal ? rPerto : rLonge;
            var esquerda = EncontroDeRamais.Calcular(P(0, 0), P(3000, 0), r0, r1,
                P(900, 0), P(1500, 1200), comDeclividade: false, anguloAlvoGraus: 45);
            var direita = EncontroDeRamais.Calcular(P(0, 0), P(3000, 0), r0, r1,
                P(2100, 0), P(1500, 1200), comDeclividade: false, anguloAlvoGraus: 45);
            Perto(P(1900, 0), esquerda.Encontro);
            Perto(P(1100, 0), direita.Encontro);
        }

        [Theory]
        [InlineData(1500, 400, 1596, 1500, 0.15, 1500, 1504.181)] // E105
        [InlineData(1500, 400, 1596, 1500, 0.85, 1500, 1504.181)] // E107
        [InlineData(1596, 1500, 1500, 400, 0.85, 1500, 1504.181)] // E109
        [InlineData(1500, 400, 1590.893, 1441.481, 1, 1590.893, 1441.481)] // E106, com a ponta distante ligada
        [InlineData(1456.5, -498, 1630.5, 1494, 0.4, 1456.5, 1501.584)] // E108, mantida a parte clicada
        public void TeEndireitaEmTornoDaPontaLigadaOuDaMaisPertoDoPrincipal(double x0, double y0, double x1, double y1, double t,
            double xEsperado, double yMantida)
        {
            // Bancada de 22/12: a 85°, dentro da tolerância do projeto, o plugin de referência endireitou o ramal até 90°.
            var plano = EncontroDeRamais.Calcular(P(0, 0), P(3000, 0), P(x0, y0), P(x1, y1),
                P(900, 0), P(x0 + t * (x1 - x0), y0 + t * (y1 - y0)), false, 90);
            Perto(P(xEsperado, 0), plano.Encontro);
            Perto(P(xEsperado, yMantida), plano.PontaMantidaRamal);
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

        [Fact]
        public void D1PontaLigadaDistanteAndaPelaPerpendicularComumAtePrumada()
        {
            // Uso real de 18/12: com a ponta distante ligada no lugar do clique, o plugin de referência transladou o ramal 7,931 mm em -Y.
            var plano = EncontroDeRamais.Calcular(P(0, 0, -1000), P(0, 0, 1000), P(600, 7.931), P(2000, 7.931),
                P(0, 0, 500), P(2000, 7.931), false, exigirLadoPrincipal: true);
            Assert.Equal(1, plano.IndiceMantidoPrincipal);
            Assert.Equal(1, plano.IndiceMantidoRamal);
            Perto(P(0, 0), plano.Encontro);
            Perto(P(2000, 0), plano.PontaMantidaRamal);
        }
    }
}
