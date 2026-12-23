using System;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;
using static TrichesMEP.Hidro.Core.FerramentasMep.Vetor;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public class PlanoJuncaoOrtogonalTests
    {
        private static Ponto Principal(double x) => new Ponto(x, 0, -0.01 * x);
        private static Ponto Ramal(double y, double altura) => new Ponto(0, y, altura + 0.02 * y);

        private static void Perto(Ponto esperado, Ponto obtido) =>
            Assert.InRange(Norma(Subtrair(obtido, esperado)), 0, 1e-7);

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        [InlineData(true, false, false)]
        [InlineData(true, true, true)]
        public void CorteEBocaPermanecemNosDoisEixosComInclinacoesDiferentes(bool inverterP, bool inverterR, bool elevada)
        {
            double altura = elevada ? 167 : 0;
            Ponto p0 = Principal(-1000), p1 = Principal(1000);
            Ponto r0 = Ramal(200, altura), r1 = Ramal(1100, altura);
            Ponto corte = Principal(160), boca = Ramal(64, altura);
            var plano = PlanoJuncaoOrtogonal.Calcular(inverterP ? p1 : p0, inverterP ? p0 : p1,
                inverterR ? r1 : r0, inverterR ? r0 : r1, p0, r0, elevada, Subtrair(boca, corte), 2.54);

            Perto(corte, plano.CentroJuncao);
            Perto(boca, plano.BocaNoRamal);
            Perto(Unitario(Subtrair(p1, p0)), plano.DirecaoJusantePrincipal);
            Perto(Unitario(Subtrair(r1, r0)), plano.DirecaoRamal);
            Assert.Equal(inverterR ? 0 : 1, plano.IndiceMantidoRamal);
            Assert.Equal(altura, plano.DesnivelNoCruzamentoMm, 8);
            if (elevada) Perto(Unitario(new Ponto(-1, 0, 1)), plano.DirecaoBraco);
            else Perto(Unitario(Subtrair(plano.DirecaoRamal, plano.DirecaoJusantePrincipal)), plano.DirecaoBraco);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(0.615)]
        [InlineData(2.89)]
        public void TrechoElevadoVenceDesnivelMedidoComRotacaoETranslacaoDoModelo(double angulo)
        {
            Ponto Rodar(Ponto v) => Girar(v, new Ponto(0, 0, 1), angulo);
            Ponto Local(Ponto p) => Somar(new Ponto(153000, -87600, 2345), Rodar(p));
            Ponto braco = Unitario(new Ponto(-1, 0, 1));
            double comprimento = 350, altura = 400;
            Ponto centro = Principal(320), boca = Ramal(60, altura);
            Ponto bolsas = Subtrair(Subtrair(boca, centro), Escalar(braco, comprimento));
            var plano = PlanoJuncaoOrtogonal.Calcular(Local(Principal(-1500)), Local(Principal(1500)),
                Local(Ramal(150, altura)), Local(Ramal(1350, altura)), Local(Principal(800)), Local(Ramal(200, altura)),
                true, Rodar(bolsas), 2.54, permitirTrechoInclinado: true);

            Assert.Equal(comprimento, plano.ComprimentoDiagonalMm, 7);
            Perto(Local(centro), plano.CentroJuncao);
            Perto(Local(boca), plano.BocaNoRamal);
            Perto(plano.BocaNoRamal, Somar(Somar(plano.CentroJuncao, Rodar(bolsas)),
                Escalar(plano.DirecaoBraco, plano.ComprimentoDiagonalMm)));
        }

        [Theory]
        [InlineData(-400, 500)]
        [InlineData(400, -500)]
        public void EmTubosNiveladosQueSeCruzamOsCliquesDefinemOsLados(double x, double y)
        {
            var plano = PlanoJuncaoOrtogonal.Calcular(new Ponto(-800, 0, 0), new Ponto(800, 0, 0),
                new Ponto(0, -700, 0), new Ponto(0, 700, 0), new Ponto(x, 0, 0), new Ponto(0, y, 0),
                false, null, 2.54);
            Perto(new Ponto(Math.Sign(x), 0, 0), plano.DirecaoJusantePrincipal);
            Perto(new Ponto(0, Math.Sign(y), 0), plano.DirecaoRamal);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PedeOutraVistaQuandoOCliqueIndistinguivelDefineOLado(bool coletorNivelado)
        {
            var p0 = coletorNivelado ? new Ponto(-1000, 0, 0) : Principal(-1000);
            var p1 = coletorNivelado ? new Ponto(1000, 0, 0) : Principal(1000);
            var erro = Assert.Throws<InvalidOperationException>(() => PlanoJuncaoOrtogonal.CalcularPorSelecao(p0, p1,
                Ramal(-1000, 0), Ramal(3000, 0), null, null, false, null, 2.54));
            Assert.Contains("vista", erro.Message);
            Assert.Contains(coletorNivelado ? "coletor" : "ramal", erro.Message);
        }

        [Theory]
        [InlineData(100, 1000, 1)]
        [InlineData(-1000, -100, 0)]
        public void DecliveECruzamentoExternoDeterminamOsLadosMesmoSemClique(double y0, double y1, int mantido)
        {
            var plano = PlanoJuncaoOrtogonal.CalcularPorSelecao(Principal(-1000), Principal(1000), Ramal(y0, 0),
                Ramal(y1, 0), null, null, false, null, 2.54);
            Assert.Equal(mantido, plano.IndiceMantidoRamal);
            Perto(Unitario(Subtrair(Principal(1000), Principal(-1000))), plano.DirecaoJusantePrincipal);
        }

        [Fact]
        public void RecusaEixosParalelosOuVerticaisECliqueAmbiguo()
        {
            var origem = new Ponto(0, 0, 0);
            var fim = new Ponto(1000, 0, 0);
            void Recusar(Ponto inicioR, Ponto fimR, Ponto cliqueP)
            {
                Assert.Throws<InvalidOperationException>(() => PlanoJuncaoOrtogonal.Calcular(origem, fim,
                    inicioR, fimR, cliqueP, fimR, false, null, 2.54));
            }
            Recusar(new Ponto(0, 150, 0), new Ponto(800, 150, 0), fim);
            Recusar(new Ponto(100, 0, 0), new Ponto(100, 0, 400), fim);
            Recusar(new Ponto(230, 450, 0), new Ponto(230, 1000, 0), new Ponto(230, 0, 0));
        }

        [Theory]
        [InlineData(5, false)]
        [InlineData(80.375, true)]
        [InlineData(2200, false)]
        [InlineData(-0.51, false)]
        [InlineData(-5, true)]
        [InlineData(-80.375, false)]
        public void AjusteCorrespondeAsBocasMedidasNasEstacoesDosDoisTubos(double subir, bool inverter)
        {
            Ponto p0 = Principal(-1000), p1 = Principal(1000), r0 = Ramal(150, 40), r1 = Ramal(900, 40);
            Ponto centro = Principal(140), bocaOriginal = Ramal(55, 40);
            Ponto bocaFinal = Somar(bocaOriginal, new Ponto(0, 0, subir));
            Ponto medida = Subtrair(bocaFinal, centro);
            var plano = PlanoJuncaoOrtogonal.ProporElevacao(inverter ? p1 : p0, inverter ? p0 : p1,
                inverter ? r1 : r0, inverter ? r0 : r1, p0, r1, true, medida, 2.54);
            Perto(centro, plano.CentroJuncao);
            Perto(bocaFinal, plano.BocaNoRamal);
            Assert.Equal(subir, plano.ElevacaoRamalMm, 7);
            Assert.Equal(40, plano.DesnivelNoCruzamentoMm, 7);
            Perto(Unitario(Subtrair(r1, r0)), plano.DirecaoRamal);
            Assert.Equal(inverter ? 0 : 1, plano.IndiceMantidoRamal);
        }

        [Fact]
        public void PropoeDescidaMasNaoAjusteDentroDaToleranciaDaBoca()
        {
            Ponto medida = Subtrair(Ramal(60, 30), Principal(140));
            PlanoJuncaoOrtogonal Medir(double cota) => PlanoJuncaoOrtogonal.ProporElevacao(Principal(-1000), Principal(1000),
                Ramal(150, cota), Ramal(900, cota), Principal(300), Ramal(600, cota), true, medida, 2.54);
            Assert.Equal(-1, Medir(31).ElevacaoRamalMm, 7);
            Assert.Equal(0, Medir(30.4).ElevacaoRamalMm);
            Assert.Equal(0, Medir(30).ElevacaoRamalMm);
            Assert.Equal(0, Medir(29.8).ElevacaoRamalMm);
            // Sem quem confirme o ajuste, o ramal acima da boca continua recusado.
            Assert.Throws<InvalidOperationException>(() => PlanoJuncaoOrtogonal.Calcular(Principal(-1000), Principal(1000),
                Ramal(150, 31), Ramal(900, 31), Principal(300), Ramal(600, 31), true, medida, 2.54));
        }

        [Fact]
        public void RecusaDesnivelIncompativelECortesQueUltrapassamOsTubos()
        {
            void Recusar(Ponto deslocamento, bool permitirTrecho = false) =>
                Assert.Throws<InvalidOperationException>(() => PlanoJuncaoOrtogonal.Calcular(
                    Principal(-1000), Principal(1000), Ramal(200, 0), Ramal(900, 0), Principal(500), Ramal(500, 0),
                    true, deslocamento, 2.54, permitirTrecho));
            Recusar(new Ponto(-150, 55, 180));
            Recusar(new Ponto(-1500, 55, 16.1));
            Recusar(new Ponto(-150, 950, 20.5));
            Recusar(new Ponto(-150, 55, 180), true);
        }
    }
}
