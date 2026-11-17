using System;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class TracadoRamalTests
    {
        private static readonly Ponto Origem = new Ponto(100, 200, 3500);

        [Fact]
        public void RetaPreservaDestinoEAplicaDeclividadeInformada()
        {
            RotaRamal rota = Calcular(3, 0, 1300, 200, 75, 2.5);

            Assert.Equal(2, rota.PontosMm.Count);
            AssertPonto(rota.PontosMm[0], 100, 200, 3500);
            AssertPonto(rota.PontosMm[1], 1300, 200, 3470);
            Assert.Equal(75, rota.DiametroMm);
            Assert.Equal(2.5, rota.DeclividadePercentual);
            Assert.Equal(1200, rota.ComprimentoHorizontalMm, 8);
            Assert.Equal(30, rota.QuedaMm, 8);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void DesvioEmEixoRotacionadoMantemQuarentaECincoGrausEQuedaContinua(int lado)
        {
            // Coordenadas no referencial da saída: 1400 mm à frente e 400 mm de lado.
            double x = 100 + 0.6 * 1400 - 0.8 * 400 * lado;
            double y = 200 + 0.8 * 1400 + 0.6 * 400 * lado;
            RotaRamal rota = Calcular(3, 4, x, y, 50, 1.75);
            // A virada em planta passa um pouco de 45°, para a curva ter 45° exatos entre os dois trechos inclinados.
            double s = 0.0175, cosseno = Math.Sqrt(.5) * (1 + s * s) - s * s, seno = Math.Sqrt(1 - cosseno * cosseno);
            double reto = 1400 - 400 * cosseno / seno, diagonal = 400 / seno;

            Assert.Equal(3, rota.PontosMm.Count);
            AssertPonto(rota.PontosMm[1], 100 + .6 * reto, 200 + .8 * reto, 3500 - reto * s);
            AssertPonto(rota.PontosMm[2], x, y, 3500 - (reto + diagonal) * s);
            Assert.Equal(reto + diagonal, rota.ComprimentoHorizontalMm, 8);
            Assert.Equal((reto + diagonal) * s, rota.QuedaMm, 8);
        }

        [Fact]
        public void RetaToleraErroNumericoNaProjecaoDoDestino()
        {
            RotaRamal rota = Calcular(1, 0, 1300, 200.0005, 75, 2.5);

            Assert.Equal(2, rota.PontosMm.Count);
            AssertPonto(rota.PontosMm[1], 1300, 200, 3470);
        }

        [Theory]
        [InlineData(-900, 200)] // atrás da saída
        [InlineData(125, 200)] // reta menor que o comprimento mínimo
        [InlineData(700, 1000)] // destino fora da abertura de 45°
        [InlineData(700, 790)] // primeiro trecho curto
        [InlineData(700, 220)] // diagonal curta
        public void RejeitaTrajetosSemDoisTrechosMontaveisOuUmaRetaValida(double x, double y)
        {
            Assert.False(TracadoRamal.TentarCalcular(Origem, 1, 0, x, y, 75, 1, 50, out var rota, out string motivo));
            Assert.Null(rota);
            Assert.False(string.IsNullOrWhiteSpace(motivo));
        }

        [Theory]
        [InlineData(0, 0, 75, 1, 50)]
        [InlineData(1, 0, 0, 1, 50)]
        [InlineData(1, 0, 75, 0, 50)]
        [InlineData(1, 0, 75, double.PositiveInfinity, 50)]
        [InlineData(1, 0, 75, 1, double.NaN)]
        public void RejeitaEntradasInvalidas(double dx, double dy, double dn, double declividade, double minimo)
        {
            Assert.False(TracadoRamal.TentarCalcular(Origem, dx, dy, 1300, 200, dn, declividade, minimo, out var rota, out string motivo));
            Assert.Null(rota);
            Assert.False(string.IsNullOrWhiteSpace(motivo));
        }

        private static RotaRamal Calcular(double dx, double dy, double x, double y, double dn, double declividade)
        {
            Assert.True(TracadoRamal.TentarCalcular(Origem, dx, dy, x, y, dn, declividade, 50, out var rota, out string motivo), motivo);
            return rota;
        }

        private static void AssertPonto(Ponto ponto, double x, double y, double z)
        {
            Assert.Equal(x, ponto.X, 8);
            Assert.Equal(y, ponto.Y, 8);
            Assert.Equal(z, ponto.Z, 8);
        }
    }
}
