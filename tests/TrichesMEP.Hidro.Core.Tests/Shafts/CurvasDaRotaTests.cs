using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>As curvas que a rota pede: duas de 45 graus em cada quina e, entre caminhos do mesmo comprimento, o de menos curvas. A
    /// diagonal junto à quina guarda a folga e não sai do prédio.</summary>
    public sealed class CurvasDaRotaTests
    {
        private static Ponto Em(double x, double y) => new Ponto(x, y, 0);

        private static ResultadoDaBusca Buscar(PavimentoLido pavimento, Ponto prumada, Ponto shaft, double externoMm = 110)
        {
            var grade = new GradeDeRotas(pavimento, new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma),
                new RegiaoEmPlanta[0], new[] { prumada }, externoMm, 80);
            return BuscaDeRotas.DaPrumada(grade, prumada, 1, CancellationToken.None)
                .Ate(PredioFicticio.Retangulo(shaft.X - 50, shaft.Y - 50, shaft.X + 50, shaft.Y + 50));
        }

        private static Rota Rotear(PavimentoLido pavimento, Ponto prumada, Ponto shaft)
        {
            ResultadoDaBusca resultado = Buscar(pavimento, prumada, shaft);
            Assert.Equal(SituacaoDaBusca.ComRota, resultado.Situacao);
            return resultado.Rota;
        }

        /// <summary>O ângulo de cada virada em planta, em graus.</summary>
        private static List<double> Viradas(Rota rota)
        {
            var rumos = Enumerable.Range(1, rota.Pontos.Count - 1).Select(i => (De: rota.Pontos[i - 1], Ate: rota.Pontos[i]))
                .Where(t => Math.Abs(t.Ate.X - t.De.X) + Math.Abs(t.Ate.Y - t.De.Y) > 0.001)
                .Select(t => Math.Atan2(t.Ate.Y - t.De.Y, t.Ate.X - t.De.X) * 180 / Math.PI).ToList();
            return Enumerable.Range(1, rumos.Count - 1).Select(i => Math.Abs(Math.IEEERemainder(rumos[i] - rumos[i - 1], 360)))
                .Where(giro => giro > 0.01).ToList();
        }

        [Fact]
        public void AQuinaEhContornadaEmDuasCurvasDe45()
        {
            // A quina do pilar, em (2000, 2000), fica a 141 mm da diagonal de (1850, 1950) a (1950, 1850): o tubo passa por ela. São
            // 2100 mm de cada lado e uma diagonal de 141,42.
            PavimentoLido pavimento = PredioFicticio.Com(
                PredioFicticio.Bloco("P2", CategoriaDoPrisma.Pilar, 2000, 2000, 6000, 6000, 0, 3000));
            Rota rota = Rotear(pavimento, Em(1850, 4050), Em(4050, 1850));
            Assert.Equal(new[] { 45.0, 45.0 }, Viradas(rota).Select(giro => Math.Round(giro, 1)));
            Assert.Equal(4341.42, rota.ComprimentoMm, 2);
        }

        [Fact]
        public void NoEmpateVaiPeloCaminhoDeMenosCurvas()
        {
            // Parede de 4 m girada 20 graus entre a prumada e o shaft. Ao longo dela há muitos caminhos do mesmo comprimento, do
            // que vira só nas pontas ao que vira a cada 100 mm, em escada.
            double giro = 20 * Math.PI / 180;
            Ponto Girado(double x, double y) =>
                Em(5000 + x * Math.Cos(giro) - y * Math.Sin(giro), 4000 + x * Math.Sin(giro) + y * Math.Cos(giro));
            var parede = new Prisma("E1", CategoriaDoPrisma.ParedeEstrutural,
                new RegiaoEmPlanta(new[] { Girado(-2000, -100), Girado(2000, -100), Girado(2000, 100), Girado(-2000, 100) }), 0, 3000);
            var pavimento = new PavimentoLido(0, 3150, new[]
            {
                PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 10000, 8000, 3000, 3150),
                PredioFicticio.Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 2500, 2550), parede,
            });
            Rota rota = Rotear(pavimento, Em(4750, 3350), Em(4350, 4250));
            Assert.True(Viradas(rota).Count <= 6, $"{Viradas(rota).Count} viradas em {rota.ComprimentoMm:0} mm");
        }

        [Fact]
        public void NoEmpateOForroAoLadoDoShaftNaoTrazOutraCurva()
        {
            // Quem cruza reto o forro alto, de x = 1500 a 1700, fica com a mesma sobra. O outro, 30 mm mais alto que o do pavimento, só
            // alcança a célula de onde a diagonal chega ao shaft. A rota que acaba num passo reto chega livre dele, e a busca guarda as
            // duas: mesmo comprimento, mesma altura e mesma sobra, com uma curva a mais.
            PavimentoLido pavimento = PredioFicticio.Com(
                PredioFicticio.Bloco("F2", CategoriaDoPrisma.Forro, 1500, 0, 1700, 8000, 2650, 2700),
                PredioFicticio.Bloco("F3", CategoriaDoPrisma.Forro, 2890, 1890, 2910, 1910, 2530, 2580));
            Rota rota = Rotear(pavimento, Em(1050, 1050), Em(3050, 2050));
            Assert.Equal(2414.21, rota.ComprimentoMm, 1);
            Assert.Single(Viradas(rota));
        }

        [Fact]
        public void ADiagonalNaoCortaAQuinaDaFachada()
        {
            // Planta em L, com a quina de fora em (3960, 2960). A diagonal de (3950, 3050) a (4050, 2950) correria 113 mm fora do prédio.
            RegiaoEmPlanta emL = new RegiaoEmPlanta(
                new[] { Em(0, 0), Em(10000, 0), Em(10000, 2960), Em(3960, 2960), Em(3960, 8000), Em(0, 8000) });
            var pavimento = new PavimentoLido(0, 3150, new[]
            {
                new Prisma("L1", CategoriaDoPrisma.Laje, emL, 3000, 3150), new Prisma("F1", CategoriaDoPrisma.Forro, emL, 2500, 2550),
            });
            Rota rota = Rotear(pavimento, Em(3950, 6050), Em(8050, 2950));
            Assert.All(PredioFicticio.Eixo(rota.Pontos),
                eixo => Assert.True(pavimento.SobOTeto(eixo), $"({eixo.X:0}; {eixo.Y:0}) fica fora do prédio"));
        }

        [Theory]
        [InlineData(40)]
        [InlineData(50)]
        [InlineData(75)]
        [InlineData(110)]
        public void ADiagonalNaoAtravessaChapaFina(double externoMm)
        {
            // Chapa de 5 mm, de fachada a fachada, sobre os centros de uma diagonal da malha. Os centros dos dois lados ficam a 68,2 mm
            // dela, mais que o alcance do tubo fino, e nenhuma quina fica perto.
            const double meiaMm = 2.5 * 1.41421356237; // na horizontal
            PavimentoLido pavimento = PredioFicticio.Com(new Prisma("E1", CategoriaDoPrisma.ParedeEstrutural, new RegiaoEmPlanta(new[]
            {
                Em(-200 - meiaMm, -200), Em(-200 + meiaMm, -200), Em(8200 + meiaMm, 8200), Em(8200 - meiaMm, 8200),
            }), 0, 3000));
            Assert.Equal(SituacaoDaBusca.SemRota, Buscar(pavimento, Em(3050, 1050), Em(1050, 3050), externoMm).Situacao);
        }

        [Theory]
        [InlineData(101.6, 261.6)] // o tubo, 30 de cada lado e 100 da malha
        [InlineData(110, 270)]
        [InlineData(160, 320)]
        public void APassagemGarantidaTemRotaEmQualquerGiro(double externoMm, double larguraMm)
        {
            foreach (double graus in new double[] { 0, 10, 26.565, 45, 70 })
                for (double deslocadaMm = 0; deslocadaMm < 100; deslocadaMm += 7)
                {
                    // Parede de 1 m de espessura, de fachada a fachada, com uma passagem só.
                    double cosseno = Math.Cos(graus * Math.PI / 180), seno = Math.Sin(graus * Math.PI / 180);
                    Ponto Girado(double x, double y) => Em(2500 + deslocadaMm + x * cosseno - y * seno, 4000 + x * seno + y * cosseno);
                    Prisma Parede(string referencia, double x0, double x1) => new Prisma(referencia, CategoriaDoPrisma.ParedeEstrutural,
                        new RegiaoEmPlanta(new[] { Girado(x0, -500), Girado(x1, -500), Girado(x1, 500), Girado(x0, 500) }), 0, 3000);
                    PavimentoLido pavimento = PredioFicticio.Com(
                        Parede("E1", -9000, -larguraMm / 2), Parede("E2", larguraMm / 2, 9000));
                    Assert.True(Buscar(pavimento, Girado(0, -1200), Girado(0, 1200), externoMm).Situacao == SituacaoDaBusca.ComRota,
                        $"passagem de {larguraMm:0} mm a {graus} graus, deslocada {deslocadaMm} mm");
                }
        }
    }
}
