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

        [Fact]
        public void MedeODesnivelQueOAjusteDoRamalPrecisaVencer()
        {
            // Tubos do journal de 22/12/2026: ramal nivelado e coletor a 1%, com 0,79 mm entre os eixos no cruzamento.
            Ponto p0 = P(0, 151.7, -1.517), p1 = P(0, 406.2, -4.062), r0 = P(-519.3, 0, 0.794), r1 = P(-151.2, 0, 0.794);
            PlanoJuncaoOrtogonal Calcular(double ajuste) => PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(p0, p1,
                Somar(r0, P(0, 0, ajuste)), Somar(r1, P(0, 0, ajuste)), p1, r0, null, 2.54);
            var erro = Assert.Throws<InvalidOperationException>(() => Calcular(0));
            Assert.Contains("0,08 cm", erro.Message);

            var medida = PlanoJuncaoOrtogonal.MedirInspecaoHorizontal(p0, p1, r0, r1, p1, r0, 2.54);
            Assert.Equal(0.794, medida.DesnivelNoCruzamentoMm, 6);
            Assert.Equal(1, medida.IndiceMantidoPrincipal);
            Assert.Equal(0, medida.IndiceMantidoRamal);
            Assert.Equal(0, Calcular(-medida.DesnivelNoCruzamentoMm).DesnivelNoCruzamentoMm, 6);
        }

        [Theory]
        [InlineData(-120, 1, 1)]
        [InlineData(120, -1, 0)]
        [InlineData(-120, -1, 0)]
        [InlineData(120, 1, 1)]
        public void OAjusteDeCotaNaoTrocaOLadoMantidoDoRamalInclinado(double desnivel, double yClique, int mantido)
        {
            // O clique fica no eixo de antes do ajuste, a 1 mm do cruzamento: 120 mm a 2% valem 2,4 mm ao longo do ramal.
            Ponto Ramal(double y, double cota) => P(0, y, cota + 0.02 * y);
            Ponto p0 = P(-1000, 0), p1 = P(2000, 0), cliqueP = P(500, 0), cliqueR = Ramal(yClique, desnivel);
            var medida = PlanoJuncaoOrtogonal.MedirInspecaoHorizontal(p0, p1, Ramal(-1000, desnivel), Ramal(800, desnivel),
                cliqueP, cliqueR, 2.54);
            var ajustado = PlanoJuncaoOrtogonal.CalcularInspecaoHorizontal(p0, p1, Ramal(-1000, 0), Ramal(800, 0),
                cliqueP, cliqueR, null, 2.54);
            Assert.Equal(desnivel, medida.DesnivelNoCruzamentoMm, 9);
            Assert.Equal(mantido, medida.IndiceMantidoRamal);
            Assert.Equal(mantido, ajustado.IndiceMantidoRamal);
        }

        [Fact]
        public void MedirMantemAsOutrasRecusasDaInspecao() =>
            Assert.Throws<InvalidOperationException>(() => PlanoJuncaoOrtogonal.MedirInspecaoHorizontal(
                P(0, 0), P(1200, 0), P(0, 0, 80), P(0, 2, 3000), null, null, 2.54));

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
