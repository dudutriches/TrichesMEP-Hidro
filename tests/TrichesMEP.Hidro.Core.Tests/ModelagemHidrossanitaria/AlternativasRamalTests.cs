using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class AlternativasRamalTests
    {
        private static readonly Ponto Origem = new Ponto(100, 200, 3500);

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void TresAlternativasMantemDestinoDnQuedaEQuarentaECincoGrausEmEixoRotacionado(int lado)
        {
            double x = Origem.X + .6 * 1400 - .8 * 400 * lado;
            double y = Origem.Y + .8 * 1400 + .6 * 400 * lado;
            var alternativas = TracadoRamal.CalcularAlternativas(Origem, 3, 4, x, y, 75, 2, 100);
            Assert.Equal(new[] { "45-final", "45-inicio", "45-central" }, alternativas.Select(a => a.Id));
            double comprimento = 1000 + 400 * Math.Sqrt(2);
            foreach (var alternativa in alternativas)
            {
                Assert.False(string.IsNullOrWhiteSpace(alternativa.Nome));
                var rota = alternativa.Rota;
                Assert.Equal(75, rota.DiametroMm);
                Assert.Equal(2, rota.DeclividadePercentual);
                Assert.Equal(comprimento, rota.ComprimentoHorizontalMm, 8);
                Assert.Equal(comprimento * .02, rota.QuedaMm, 8);
                Ponto fim = rota.PontosMm.Last();
                Assert.Equal(x, fim.X, 8);
                Assert.Equal(y, fim.Y, 8);
                Assert.Equal(3500 - comprimento * .02, fim.Z, 8);
                for (int i = 1; i < rota.PontosMm.Count; i++)
                {
                    Ponto a = rota.PontosMm[i - 1], b = rota.PontosMm[i];
                    double dx = b.X - a.X, dy = b.Y - a.Y;
                    double horizontal = Math.Sqrt(dx * dx + dy * dy);
                    Assert.True(horizontal >= 100 - 1e-8);
                    Assert.Equal(horizontal * .02, a.Z - b.Z, 8);
                    double avanco = dx * .6 + dy * .8, desvio = Math.Abs(dy * .6 - dx * .8);
                    Assert.True(avanco > 0);
                    Assert.True(desvio < 1e-8 || Math.Abs(avanco - desvio) < 1e-8);
                }
            }
            Assert.Equal(3, alternativas[0].Rota.PontosMm.Count);
            Assert.Equal(4, alternativas[1].Rota.PontosMm.Count);
            Assert.Equal(4, alternativas[2].Rota.PontosMm.Count);
        }

        [Fact]
        public void InicioUsaMinimoECentroDivideOsTrechosRetos()
        {
            var alternativas = TracadoRamal.CalcularAlternativas(Origem, 1, 0, 1500, 600, 75, 2, 100);
            Assert.Equal(200, alternativas.Single(a => a.Id == "45-inicio").Rota.PontosMm[1].X, 8);
            Assert.Equal(600, alternativas.Single(a => a.Id == "45-central").Rota.PontosMm[1].X, 8);
            Assert.True(TracadoRamal.TentarCalcular(Origem, 1, 0, 1500, 600, 75, 2, 100, out var legado, out _));
            Assert.Equal(legado.PontosMm.ToArray(), alternativas[0].Rota.PontosMm.ToArray());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(25)]
        [InlineData(-25)]
        public void AlinhamentoAteVinteECincoMilimetrosProduzUmaRetaProjetada(double desvio)
        {
            var alternativa = Assert.Single(TracadoRamal.CalcularAlternativas(Origem, 2, 0, 1300, 200 + desvio, 75, 1, 100));
            Assert.Equal("reta", alternativa.Id);
            Assert.Equal(2, alternativa.Rota.PontosMm.Count);
            Assert.Equal(200, alternativa.Rota.PontosMm.Last().Y);
            Assert.Equal(3488, alternativa.Rota.PontosMm.Last().Z);
        }

        [Fact]
        public void RetiraDuplicataCentralQuandoOsDoisRetosSaoMinimos()
        {
            var alternativas = TracadoRamal.CalcularAlternativas(Origem, 1, 0, 700, 600, 75, 2, 100);
            Assert.Equal(new[] { "45-final", "45-inicio" }, alternativas.Select(a => a.Id));
        }

        [Fact]
        public void SemEspacoParaDoisRetosConservaApenasDesvioFinal()
        {
            var alternativa = Assert.Single(TracadoRamal.CalcularAlternativas(Origem, 1, 0, 650, 600, 75, 2, 100));
            Assert.Equal("45-final", alternativa.Id);
        }

        [Theory]
        [InlineData(-900, 200, 75, 1, 100)]
        [InlineData(150, 200, 75, 1, 100)]
        [InlineData(700, 1000, 75, 1, 100)]
        [InlineData(700, 226, 75, 1, 100)]
        [InlineData(1300, 200, 0, 1, 100)]
        [InlineData(1300, 200, 75, 0, 100)]
        [InlineData(1300, 200, 75, 1, double.NaN)]
        [InlineData(double.PositiveInfinity, 200, 75, 1, 100)]
        public void EntradasOuSegmentosInvalidosNaoOferecemAlternativa(double x, double y, double dn, double queda, double minimo)
        {
            Assert.Empty(TracadoRamal.CalcularAlternativas(Origem, 1, 0, x, y, dn, queda, minimo));
        }

        [Fact]
        public void DirecaoInvalidaNaoOfereceAlternativa()
        {
            Assert.Empty(TracadoRamal.CalcularAlternativas(Origem, 0, 0, 1300, 200, 75, 1, 100));
            Assert.Empty(TracadoRamal.CalcularAlternativas(Origem, double.NaN, 1, 1300, 200, 75, 1, 100));
        }
    }
}
