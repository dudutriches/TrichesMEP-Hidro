using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class DesvioVertical45Tests
    {
        // Levantamento em planta: 45,013°, 38,43 mm entre a ponta livre e o corte,
        // 1.120,33 mm desde a ponta ligada. Os dois tubos têm queda de 2%.
        private static ReaproveitamentoRamal Encontro(double excesso, double angulo = 45.013)
        {
            const double cota = -3885.21, comprimento = 1120.33;
            double rad = angulo * Math.PI / 180, x = Math.Cos(rad), y = Math.Sin(rad);
            Ponto Em(double abscissa) => new Ponto(-abscissa * x, -abscissa * y, cota + excesso + .02 * abscissa);
            var ultimo = new UltimoTrechoRamal(14350695, 1, Em(comprimento), Em(38.43), new Ponto(x, y, -.02),
                50, 7, 100, 14350698, 1);
            var principal = new TrechoPrincipalRamal(14135878, new Ponto(-900, 0, cota + 18), new Ponto(420, 0, cota - 8.4), 75, 7);
            return ReaproveitamentoRamal.Avaliar(ultimo, principal.Projetar(0, 0, 150), 2);
        }

        [Fact]
        public void ExcentricidadeMedidaPreservaAfluenteECorteComDoisAngulosEspaciaisDe45()
        {
            var plano = Encontro(109.44);
            var a = Assert.Single(plano.Alternativas);
            Assert.Equal(ReaproveitamentoRamal.IdDesvioVertical, a.Id);
            var rota = a.Rota;
            var p = rota.PontosMm;
            Assert.Equal(plano.Tubo.FixaMm.Z, p[0].Z);
            Assert.Equal(plano.Destino.PontoMm.Z, p[3].Z);
            Assert.Equal(45, ApoioRamal.AnguloGraus(p[0], p[1], p[2]), 7);
            Assert.Equal(45, ApoioRamal.AnguloGraus(p[1], p[2], p[3]), 7);
            var trechos = plano.TrechosDoDesvioVertical(a);
            Assert.Equal(new[] { 2d, 104.08163265, 2d }, trechos.Select(t => Math.Round(t.DeclividadePercentual, 8)).ToArray());
            Assert.All(trechos, t => Assert.True(t.QuedaMm > 0));
            var diagonal = trechos[1];
            Assert.InRange(Math.Sqrt(diagonal.QuedaMm * diagonal.QuedaMm +
                diagonal.ComprimentoHorizontalMm * diagonal.ComprimentoHorizontalMm), 154.7, 154.8);
            string detalhe = plano.AvisoPara(a);
            Assert.Equal("Desvio vertical com dois joelhos de 45°", a.Nome);
            Assert.DoesNotContain(a.Nome, detalhe);
            Assert.Contains("A ligação de montante do tubo 14350695 é preservada.", detalhe);
            Assert.Contains("A diagonal mede 15,47 cm entre eixos", detalhe);
            Assert.Contains("Entrada e saída a 2%.", detalhe);
        }

        [Theory]
        [InlineData(35, 45.013)]    // diagonal menor que o trecho mínimo admitido
        [InlineData(2000, 45.013)]  // sem comprimento para as duas pernas
        [InlineData(109.44, 60)]    // sem junção ou tê compatível no fim
        [InlineData(-109.44, 45.013)] // não subir contra o escoamento
        public void NaoImprovisaUmDesvioSemEspacoOuAlinhamento(double excesso, double angulo)
        {
            var plano = Encontro(excesso, angulo);
            Assert.DoesNotContain(plano.Alternativas, a => a.Id == ReaproveitamentoRamal.IdDesvioVertical);
            Assert.NotNull(plano.Recusa);
        }
    }
}
