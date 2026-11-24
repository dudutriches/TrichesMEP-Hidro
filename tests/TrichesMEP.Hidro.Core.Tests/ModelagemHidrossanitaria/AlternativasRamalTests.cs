using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria.ApoioRamal;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class AlternativasRamalTests
    {
        private static readonly Ponto Origem = new Ponto(100, 200, 3500);

        private static IReadOnlyList<AlternativaRamal> Alternativas(Ponto origem, double dx, double dy, double x, double y,
            double dn, double declividade, double minimo) =>
            TracadoRamal.CalcularAlternativas(new SaidaRamal(origem, dx, dy, 0, dn, declividade, minimo), x, y, out _);

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void TresAlternativasMantemDestinoDnQuedaEQuarentaECincoGrausEmEixoRotacionado(int lado)
        {
            double x = Origem.X + .6 * 1400 - .8 * 400 * lado;
            double y = Origem.Y + .8 * 1400 + .6 * 400 * lado;
            var alternativas = Alternativas(Origem, 3, 4, x, y, 75, 2, 100);
            Assert.Equal(new[] { "45-final", "45-inicio", "45-central" }, alternativas.Select(a => a.Id));
            double cosseno = CossenoDaVirada(.02), seno = Math.Sqrt(1 - cosseno * cosseno);
            double comprimento = 1400 - 400 * cosseno / seno + 400 / seno;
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
                    Assert.True(desvio < 1e-8 || Math.Abs(desvio / avanco - seno / cosseno) < 1e-9);
                }
            }
            Assert.Equal(3, alternativas[0].Rota.PontosMm.Count);
            Assert.Equal(4, alternativas[1].Rota.PontosMm.Count);
            Assert.Equal(4, alternativas[2].Rota.PontosMm.Count);
        }

        [Fact]
        public void InicioUsaMinimoECentroDivideOsTrechosRetos()
        {
            var alternativas = Alternativas(Origem, 1, 0, 1500, 600, 75, 2, 100);
            Assert.Equal(200, alternativas.Single(a => a.Id == "45-inicio").Rota.PontosMm[1].X, 8);
            double cosseno = CossenoDaVirada(.02), seno = Math.Sqrt(1 - cosseno * cosseno);
            Assert.Equal(100 + (1400 - 400 * cosseno / seno) / 2, alternativas.Single(a => a.Id == "45-central").Rota.PontosMm[1].X, 8);
            Assert.True(TracadoRamal.TentarCalcular(new SaidaRamal(Origem, 1, 0, 0, 75, 2, 100), 1500, 600, out var legado, out _));
            Assert.Equal(legado.PontosMm.ToArray(), alternativas[0].Rota.PontosMm.ToArray());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(25)]
        [InlineData(-25)]
        public void AlinhamentoAteVinteECincoMilimetrosProduzUmaRetaProjetada(double desvio)
        {
            var alternativa = Assert.Single(Alternativas(Origem, 2, 0, 1300, 200 + desvio, 75, 1, 100));
            Assert.Equal("reta", alternativa.Id);
            Assert.Equal(2, alternativa.Rota.PontosMm.Count);
            Assert.Equal(200, alternativa.Rota.PontosMm.Last().Y);
            Assert.Equal(3488, alternativa.Rota.PontosMm.Last().Z);
        }

        [Fact]
        public void RetiraDuplicataCentralQuandoOsDoisRetosSaoMinimos()
        {
            // Destino em que os dois trechos retos ficam no mínimo: a virada em planta não é de 45° exatos.
            double cosseno = CossenoDaVirada(.02), seno = Math.Sqrt(1 - cosseno * cosseno);
            var alternativas = Alternativas(Origem, 1, 0, 100 + 200 + 400 * cosseno / seno, 600, 75, 2, 100);
            Assert.Equal(new[] { "45-final", "45-inicio" }, alternativas.Select(a => a.Id));
        }

        [Fact]
        public void SemEspacoParaDoisRetosConservaApenasDesvioFinal()
        {
            var alternativa = Assert.Single(Alternativas(Origem, 1, 0, 650, 600, 75, 2, 100));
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
            Assert.Empty(Alternativas(Origem, 1, 0, x, y, dn, queda, minimo));
        }

        [Fact]
        public void DirecaoInvalidaNaoOfereceAlternativa()
        {
            Assert.Empty(Alternativas(Origem, 0, 0, 1300, 200, 75, 1, 100));
            Assert.Empty(Alternativas(Origem, double.NaN, 1, 1300, 200, 75, 1, 100));
        }

        [Theory]
        [InlineData(1, 0)]
        [InlineData(2, 0)]
        [InlineData(5, 0)]
        [InlineData(2, 1e6)]
        public void CadaCurvaTemQuarentaECincoGrausNoEspaco(double declividade, double longe)
        {
            // Uma curva de 45° que não fica com 45° entre os dois tubos inclinados não existe no catálogo.
            var origem = new Ponto(Origem.X + longe, Origem.Y - longe, Origem.Z);
            var alternativas = Alternativas(origem, 3, 4,
                origem.X + .6 * 1400 - .8 * 400, origem.Y + .8 * 1400 + .6 * 400, 75, declividade, 100);
            Assert.Equal(new[] { "45-final", "45-inicio", "45-central" }, alternativas.Select(a => a.Id));
            foreach (var alternativa in alternativas)
            {
                var p = alternativa.Rota.PontosMm;
                for (int i = 2; i < p.Count; i++) Assert.Equal(45, AnguloGraus(p[i - 2], p[i - 1], p[i]), 6);
                for (int i = 1; i < p.Count; i++)
                    Assert.Equal(Horizontal(p[i - 1], p[i]) * declividade / 100, p[i - 1].Z - p[i].Z, 6);
            }
        }

        [Fact]
        public void ComprimentoEQuedaDeCadaRotaSaoMedidosNosPontosDela()
        {
            double x = Origem.X + .6 * 1400, y = Origem.Y + .8 * 1400;
            var rotas = Alternativas(Origem, 3, 4, x, y, 75, 2, 100)
                .Concat(Alternativas(Origem, 3, 4, x - .8 * 400, y + .6 * 400, 75, 2, 100)).ToList();
            Assert.Equal(new[] { "reta", "45-final", "45-inicio", "45-central" }, rotas.Select(a => a.Id));
            // Ao mirar a cota de uma ponta, o último trecho deixa a declividade da rota: comprimento e queda só saem dos pontos.
            foreach (var livre in rotas.ToArray())
                foreach (double folga in new[] { .4, -.4 })
                {
                    AlternativaRamal naCota = TracadoRamal.AteACota(livre, livre.Rota.PontosMm.Last().Z + folga, 100);
                    Assert.NotNull(naCota);
                    rotas.Add(naCota);
                }
            foreach (var alternativa in rotas)
            {
                var p = alternativa.Rota.PontosMm;
                Assert.Equal(p.Zip(p.Skip(1), Horizontal).Sum(), alternativa.Rota.ComprimentoHorizontalMm, 1e-6);
                Assert.Equal(p[0].Z - p.Last().Z, alternativa.Rota.QuedaMm, 1e-6);
            }
        }
    }
}
