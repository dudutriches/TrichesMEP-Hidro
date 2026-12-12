using System;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;
using static TrichesMEP.Hidro.Core.FerramentasMep.Vetor;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public class PlanoInspecaoHorizontalTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);
        private static void Perto(Ponto esperado, Ponto obtido) =>
            Assert.InRange(Norma(Subtrair(obtido, esperado)), 0, 1e-7);

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void ProlongaOsDoisTubosNoEncontroEmLEPreservaOsEixosComQuedasDiferentes(bool inverterColetor, bool inverterRamal)
        {
            Ponto Rodar(Ponto v) => Girar(v, P(0, 0, 1), 0.79);
            Ponto Local(Ponto p) => Somar(P(185000, -42000, 7400), Rodar(p));
            Ponto Coletor(double x) => Local(P(x, 0, -x * 0.01));
            Ponto Ramal(double y) => Local(P(0, y, y * 0.015));
            Ponto p0 = Coletor(450), p1 = Coletor(1500), r0 = Ramal(120), r1 = Ramal(1150);
            Ponto centro = Coletor(140), boca = Ramal(72);
            var plano = PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(inverterColetor ? p1 : p0, inverterColetor ? p0 : p1,
                inverterRamal ? r1 : r0, inverterRamal ? r0 : r1, null, null, Subtrair(boca, centro), 2.54);

            Perto(centro, plano.CentroJuncao);
            Perto(boca, plano.BocaNoRamal);
            Perto(Unitario(Subtrair(p1, p0)), plano.DirecaoJusantePrincipal);
            Perto(Unitario(Subtrair(r1, r0)), plano.DirecaoRamal);
            Perto(Unitario(Subtrair(plano.DirecaoRamal, plano.DirecaoJusantePrincipal)), plano.DirecaoBraco);
            Assert.Equal(inverterColetor ? 0 : 1, plano.IndiceMantidoPrincipal);
            Assert.Equal(inverterRamal ? 0 : 1, plano.IndiceMantidoRamal);
            Assert.Equal(0, plano.ElevacaoRamalMm);
            Assert.Equal(0, plano.ComprimentoDiagonalMm);
        }

        [Theory]
        [InlineData(-500, -350)]
        [InlineData(-500, 350)]
        [InlineData(500, -350)]
        [InlineData(500, 350)]
        public void ConservaOsLadosIndicadosNosCliquesDeUmCruzamentoInterno(double xClique, double yClique)
        {
            var plano = PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(P(-1000, 0), P(2000, 0), P(0, -1000), P(0, 800),
                P(xClique, 0), P(0, yClique), null, 2.54);
            Assert.Equal(xClique > 0 ? 1 : 0, plano.IndiceMantidoPrincipal);
            Assert.Equal(yClique > 0 ? 1 : 0, plano.IndiceMantidoRamal);
            Perto(P(Math.Sign(xClique), 0), plano.DirecaoJusantePrincipal);
            Perto(P(0, Math.Sign(yClique)), plano.DirecaoRamal);
        }

        [Theory]
        [InlineData(0, 400)]
        [InlineData(500, 0)]
        public void RecusaEscolhaDeLadoIndistinguivelNoCruzamentoInterno(double x, double y)
        {
            var erro = Assert.Throws<InvalidOperationException>(() => PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(
                P(-1500, 0), P(1500, 0), P(0, -1000), P(0, 1500), x == 0 ? (Ponto?)null : P(x, 0),
                y == 0 ? (Ponto?)null : P(0, y), null, 2.54));
            Assert.Contains("vista", erro.Message);
        }

        [Theory]
        [InlineData(0.5, true)]
        [InlineData(-0.5, true)]
        [InlineData(0.5001, false)]
        [InlineData(-8, false)]
        public void ConfereACotaDoCruzamentoSemMoverOsEixos(double desnivel, bool permitido)
        {
            PlanoJuncaoOrtogonal Calcular() => PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(P(0, 0), P(1000, 0),
                P(0, 0, desnivel), P(0, 1500, desnivel), null, null, P(-160, 90), 2.54);
            if (permitido)
            {
                var plano = Calcular();
                Perto(P(160, 0), plano.CentroJuncao);
                Perto(P(0, 90, desnivel), plano.BocaNoRamal);
                Assert.Equal(0, plano.ElevacaoRamalMm);
            }
            else Assert.Throws<InvalidOperationException>(() => Calcular());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PropoeSubidaPelasBocasMedidasMesmoComOsDoisEixosTerminandoAntesDoEncontro(bool inverter)
        {
            // Caso observado no journal: os eixos têm quedas de 1% e 0,71925% e desnível de 7,934 mm.
            Ponto Coletor(double x) => P(x, 0, -x * 0.01);
            Ponto Ramal(double y) => P(0, y, -7.934 + y * 0.0071925);
            Ponto p0 = Coletor(2700), p1 = Coletor(5200), r0 = Ramal(580), r1 = Ramal(3200);
            PlanoJuncaoOrtogonal Propor(Ponto? medida) => PlanoJuncaoOrtogonal.ProporElevacaoInspecaoHorizontal(
                inverter ? p1 : p0, inverter ? p0 : p1, inverter ? r1 : r0, inverter ? r0 : r1,
                null, null, medida, 2.54);

            var inicial = Propor(null);
            Assert.Equal(-7.934, inicial.DesnivelNoCruzamentoMm, 6);
            Assert.Equal(0, inicial.ElevacaoRamalMm);
            // O encaixe do catálogo acrescenta 0,8 mm ao desnível dos eixos.
            var alvo = Somar(Ramal(72), P(0, 0, 8.734));
            var final = Propor(Subtrair(alvo, Coletor(140)));
            Assert.Equal(8.734, final.ElevacaoRamalMm, 6);
            Perto(Coletor(140), final.CentroJuncao);
            Perto(alvo, final.BocaNoRamal);
            Assert.Equal(inverter ? 0 : 1, final.IndiceMantidoPrincipal);
            Assert.Equal(inverter ? 0 : 1, final.IndiceMantidoRamal);
            Perto(inicial.DirecaoRamal, final.DirecaoRamal);
            Perto(inicial.DirecaoJusantePrincipal, final.DirecaoJusantePrincipal);
        }

        [Theory]
        [InlineData(-7.934, 7.934)]
        [InlineData(-0.5001, 0.5001)]
        [InlineData(-0.5, 0)]
        [InlineData(0.5, 0)]
        [InlineData(0, 0)]
        public void SoPropoeSubidaForaDaToleranciaEPreservaOsLadosEscolhidos(double desnivel, double esperado)
        {
            var plano = PlanoJuncaoOrtogonal.ProporElevacaoInspecaoHorizontal(
                P(-1100, 0), P(1100, 0), P(0, -900, desnivel), P(0, 900, desnivel),
                P(-800, 0), P(0, 550, desnivel), P(140, 72), 2.54);
            Assert.Equal(esperado, plano.ElevacaoRamalMm, 7);
            Assert.Equal(0, plano.IndiceMantidoPrincipal);
            Assert.Equal(1, plano.IndiceMantidoRamal);
            Perto(P(-140, 0), plano.CentroJuncao);
            Perto(P(0, 72, desnivel + esperado), plano.BocaNoRamal);
        }

        [Fact]
        public void NaoRebaixaORamalNemMoveOColetorQuandoARelacaoSeInverte()
        {
            var erro = Assert.Throws<InvalidOperationException>(() =>
                PlanoJuncaoOrtogonal.ProporElevacaoInspecaoHorizontal(P(0, 0), P(1100, 0),
                    P(0, 0, 7.934), P(0, 900, 7.934), null, null, P(-140, 72), 2.54));
            Assert.Contains("baixar", erro.Message);
        }

        [Theory]
        [InlineData(-100, 90, 0, 100, 1000)] // centro coincidente com a ponta fixa do coletor
        [InlineData(-100, 98, 0, 1000, 100)] // sobra no ramal menor que o mínimo
        [InlineData(-150, 140, 0.501, 1000, 1000)] // boca da peça sairia da cota original do ramal
        public void RecusaBolsasIncompativeisComOTrechoQueSeConserva(double dx, double dy, double dz, double xFim, double yFim)
        {
            Assert.Throws<InvalidOperationException>(() => PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(
                P(0, 0), P(xFim, 0), P(0, 0), P(0, yFim), null, null, P(dx, dy, dz), 2.54));
        }

        [Theory]
        [InlineData(true, 2, 3000, false)]
        [InlineData(false, 2, -3000, false)]
        [InlineData(true, 1000, -1000, false)]
        [InlineData(false, 1000, 1000, false)]
        [InlineData(true, 1000, -20, true)]
        [InlineData(false, 1000, 20, true)]
        public void ExigeAvancoEmPlantaMaiorQueODesnivelNosDoisTubos(bool noColetor, double avanco, double desnivel, bool aceita)
        {
            Ponto fimP = noColetor ? P(avanco, 0, desnivel) : P(1200, 0);
            Ponto fimR = noColetor ? P(0, 1200) : P(0, avanco, desnivel);
            PlanoJuncaoOrtogonal Calcular() => PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(
                P(0, 0), fimP, P(0, 0), fimR, null, null, null, 2.54);
            if (aceita) Assert.NotNull(Calcular());
            else Assert.Throws<InvalidOperationException>(() => Calcular());
        }

        [Theory]
        [InlineData(0, 0, 1000)] // coluna vertical
        [InlineData(0, 0.3, 2000)] // coluna com pequena deriva
        [InlineData(1000, 0, 0)] // paralelo
        [InlineData(600, 800, 0)] // oblíquo
        [InlineData(0, 2, 0)] // curto demais para um tubo real
        public void RecusaTubosIncompativeisComInspecaoHorizontal(double x, double y, double z)
        {
            Assert.Throws<InvalidOperationException>(() => PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(
                P(0, 0), P(1200, 0), P(0, 0), P(x, y, z), null, null, null, 2.54));
        }
    }
}
