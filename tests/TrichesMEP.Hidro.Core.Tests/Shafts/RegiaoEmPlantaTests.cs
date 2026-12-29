using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class RegiaoEmPlantaTests
    {
        [Fact]
        public void LajeComMuitosFurosMantemOsLimitesDaAberturaEmTodaACelula()
        {
            var furos = Enumerable.Range(-5, 12)
                .Select(i => PredioFicticio.Retangulo(i * 2000 - 500, -500, i * 2000 + 500, 500)).ToArray();
            var laje = new RegiaoEmPlanta(PredioFicticio.Retangulo(-12000, -3000, 15000, 3000), furos);
            foreach (var furo in furos)
            {
                var centro = new Ponto(furo[0].X + 500, 0, 0);
                Assert.False(laje.Contem(centro));
                Assert.Equal(500, laje.DistanciaMm(centro));
                Assert.False(laje.Cobre(centro, 500));
                Assert.True(laje.Cobre(centro, 500.01));
                Assert.True(laje.Contem(new Ponto(centro.X + 510, 0, 0)));
                var borda = new Ponto(centro.X + 420, 0, 0);
                Assert.False(laje.Cobre(borda, 80));
                Assert.True(laje.Cobre(borda, 80.01));
            }
        }

        /// <summary>Com muitos furos, só os de perto são medidos. A resposta é a de quem mede todos, um a um.</summary>
        [Fact]
        public void MuitosFurosRespondemComoCadaFuroSozinho()
        {
            var sorteio = new Random(105);
            var furos = Enumerable.Range(0, 60).Select(i =>
            {
                double x = i % 10 * 1100, y = i / 10 * 1100, lado = 80 + sorteio.Next(700);
                return PredioFicticio.Retangulo(x, y, x + lado, y + lado);
            }).ToArray();
            var contorno = PredioFicticio.Retangulo(-500, -500, 11500, 7000);
            var laje = new RegiaoEmPlanta(contorno, furos);
            var comUmFuro = furos.Select(furo => new RegiaoEmPlanta(contorno, new[] { furo })).ToArray();
            int cobertos = 0, dentroDoFuro = 0;
            for (int i = 0; i < 4000; i++)
            {
                var ponto = new Ponto(sorteio.NextDouble() * 11000, sorteio.NextDouble() * 6500, 0);
                double alcanceMm = sorteio.Next(200), ladoMm = 1 + sorteio.Next(300);
                var ate = new Ponto(ponto.X + ladoMm, ponto.Y + ladoMm, 0);
                var quadrado = PredioFicticio.Retangulo(ponto.X, ponto.Y, ponto.X + ladoMm, ponto.Y + ladoMm);
                bool coberto = laje.DistanciaMm(ponto, ate) < alcanceMm, sobrepoe = comUmFuro.All(r => r.Sobrepoe(quadrado));
                Assert.Equal(coberto, laje.Cobre(ponto, ate, alcanceMm));
                Assert.Equal(sobrepoe, laje.Sobrepoe(quadrado));
                if (coberto) cobertos++;
                if (!sobrepoe) dentroDoFuro++;
            }
            Assert.True(cobertos > 500 && dentroDoFuro > 100, $"{cobertos} cobertos, {dentroDoFuro} dentro de um furo");
        }

        [Fact]
        public void FuroFicaForaDaRegiaoMasDentroDoContorno()
        {
            RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao; // furo de (1000,1000) a (2000,2000)
            var noFuro = new Ponto(1500, 1500, 0);
            Assert.False(laje.Contem(noFuro));
            Assert.True(laje.ContemNoContorno(noFuro));
            Assert.Equal(500, laje.DistanciaMm(noFuro), 3);
        }

        [Fact]
        public void PontoNaRegiaoFicaADistanciaZero()
        {
            RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao;
            var naLaje = new Ponto(5000, 4000, 0);
            Assert.Equal(0, laje.DistanciaMm(naLaje));
            Assert.True(laje.Cobre(naLaje, 0));
        }

        [Theory]
        [InlineData(-85, 4000)]
        [InlineData(10085, 4000)]
        [InlineData(5000, -85)]
        [InlineData(5000, 8085)]
        public void CobreContaSoAbaixoDoAlcance(double x, double y)
        {
            RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao;
            Assert.False(laje.Cobre(new Ponto(x, y, 0), 85));
            Assert.True(laje.Cobre(new Ponto(x, y, 0), 86));
        }

        [Theory]
        [InlineData(10080, 8080)] // na diagonal da quina, a 113 mm
        [InlineData(1500, 1500)] // no meio do furo
        public void CaixaEnvolventeNaoBastaParaCobrir(double x, double y)
        {
            Assert.False(PredioFicticio.LajeComFuro().Regiao.Cobre(new Ponto(x, y, 0), 85));
        }

        [Fact]
        public void PoligonoDentroDoFuroNaoSobrepoe()
        {
            RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao;
            Assert.False(laje.Sobrepoe(PredioFicticio.Retangulo(1400, 1400, 1600, 1600)));
            Assert.True(laje.Sobrepoe(PredioFicticio.Retangulo(1900, 1400, 2100, 1600)));
            Assert.True(laje.Sobrepoe(PredioFicticio.Retangulo(1800, 1400, 2000, 1600))); // encostado na borda do furo
            Assert.True(laje.Sobrepoe(PredioFicticio.Retangulo(5000, 4000, 5200, 4200)));
        }

        [Fact]
        public void CaixaEnvolventeNaoBastaParaSobrepor()
        {
            RegiaoEmPlanta emL = PredioFicticio.EmLSemLaje().Elementos.Single(e => e.Referencia == "A1").Regiao;
            Assert.False(emL.Sobrepoe(PredioFicticio.Retangulo(6000, 5000, 7000, 6000))); // no canto vazio do L
            Assert.True(emL.Sobrepoe(PredioFicticio.Retangulo(3000, 5000, 7000, 6000)));
        }

        [Fact]
        public void PoligonoEncostadoPorForaDaCaixaSobrepoe()
        {
            // as bordas se tocam até 0,1 mm: a caixa envolvente não pode recusar antes disso
            var parede = new RegiaoEmPlanta(PredioFicticio.Retangulo(3000, 0, 3090, 4000));
            Assert.True(parede.Sobrepoe(PredioFicticio.Retangulo(3090.05, 1000, 3300, 2000)));
            Assert.False(parede.Sobrepoe(PredioFicticio.Retangulo(3090.5, 1000, 3300, 2000)));
        }

        [Fact]
        public void SegmentoQueAtravessaSobrepoe()
        {
            var parede = new RegiaoEmPlanta(PredioFicticio.Retangulo(3000, 0, 3090, 4000));
            Assert.True(parede.Sobrepoe(new[] { new Ponto(2995, 2000, 0), new Ponto(3095, 2000, 0) }));
            Assert.False(parede.Sobrepoe(new[] { new Ponto(2895, 2000, 0), new Ponto(2995, 2000, 0) }));
        }

        // A laje vai de (0, 0) a (10000, 8000), com o furo de (1000, 1000) a (2000, 2000).
        [Theory]
        [InlineData(-500, 4000, -200, 4300, 200)] // por fora, com uma ponta mais perto
        [InlineData(-60, 1000, -60, 3000, 60)] // paralelo a um lado
        [InlineData(-100, 8000, 0, 8100, 70.711)] // a quina, no meio do segmento: 100/√2
        [InlineData(-100, 7900, 100, 8100, 0)] // encosta só na quina
        [InlineData(-300, 8000, 0, 8000, 0)] // encosta com a ponta
        [InlineData(-500, 4000, 10500, 4100, 0)] // atravessa de fora a fora
        [InlineData(4000, 4000, 6000, 5000, 0)] // fica dentro
        [InlineData(1200, 1300, 1700, 1800, 200)] // fica no furo
        [InlineData(1500, 1500, 2500, 1500, 0)] // sai do furo
        [InlineData(1500, -500, 1500, 1500, 0)] // de fora até o furo
        [InlineData(-200, 4000, -200, 4000, 200)] // sem comprimento, vale como ponto
        public void DistanciaDoSegmentoEDoPontoDeleMaisProximo(double x0, double y0, double x1, double y1, double esperadaMm)
        {
            RegiaoEmPlanta laje = PredioFicticio.LajeComFuro().Regiao;
            Ponto de = new Ponto(x0, y0, 0), ate = new Ponto(x1, y1, 0);
            Assert.Equal(esperadaMm, laje.DistanciaMm(de, ate), 3);
            Assert.Equal(esperadaMm, laje.DistanciaMm(ate, de), 3);
        }

        /// <summary>A força bruta mede ponto a ponto, a cada 1 mm ou menos: passa da medida exata em até meio milímetro.</summary>
        [Fact]
        public void DistanciaDoSegmentoBateComAForcaBruta()
        {
            // Planta em U com um furo no fundo, fora dos eixos: reentrância, quinas para dentro e para fora e parede fina.
            double c = Math.Cos(0.35), s = Math.Sin(0.35);
            Ponto[] Girado(params double[] xy) => Enumerable.Range(0, xy.Length / 2)
                .Select(i => new Ponto(xy[2 * i] * c - xy[2 * i + 1] * s, xy[2 * i] * s + xy[2 * i + 1] * c, 0)).ToArray();
            var emU = new RegiaoEmPlanta(Girado(0, 0, 1000, 0, 1000, 900, 940, 900, 940, 400, 300, 400, 300, 700, 0, 700),
                new[] { Girado(400, 100, 700, 100, 700, 300, 400, 300) });
            var sorteio = new Random(20261225);
            Ponto Sorteado(Ponto centro, double alcanceMm) => new Ponto(centro.X + (sorteio.NextDouble() * 2 - 1) * alcanceMm,
                centro.Y + (sorteio.NextDouble() * 2 - 1) * alcanceMm, 0);

            int longe = 0, encostam = 0;
            for (int i = 0; i < 3000; i++)
            {
                Ponto de = Sorteado(new Ponto(350, 450, 0), 900), ate = Sorteado(de, 400);
                double porAmostraMm = PorAmostraMm(emU, de, ate), exataMm = emU.DistanciaMm(de, ate);
                Assert.InRange(exataMm, porAmostraMm - 0.5, porAmostraMm + 1e-6);
                Assert.Equal(exataMm < 85, emU.Cobre(de, ate, 85));
                if (exataMm == 0) encostam++; else longe++;
            }
            Assert.True(longe > 500 && encostam > 500, $"{longe} longe, {encostam} encostam"); // o sorteio cobre os dois lados
        }

        private static double PorAmostraMm(RegiaoEmPlanta regiao, Ponto de, Ponto ate)
        {
            int partes = (int)Math.Ceiling(Math.Sqrt(Math.Pow(ate.X - de.X, 2) + Math.Pow(ate.Y - de.Y, 2)));
            return Enumerable.Range(0, partes + 1).Min(i => regiao.DistanciaMm(
                new Ponto(de.X + (ate.X - de.X) * i / partes, de.Y + (ate.Y - de.Y) * i / partes, 0)));
        }

        [Fact]
        public void MudarAListaRecebidaNaoMudaARegiao()
        {
            Ponto[] retangulo = PredioFicticio.Retangulo(0, 0, 10000, 8000), abertura = PredioFicticio.Retangulo(1000, 1000, 2000, 2000);
            List<Ponto> contorno = retangulo.ToList(), furo = abertura.ToList();
            var furos = new List<IReadOnlyList<Ponto>> { furo };
            var laje = new RegiaoEmPlanta(contorno, furos);
            contorno.Clear();
            furo.Clear();
            furos.Clear();
            Assert.Equal(retangulo, laje.Contorno);
            Assert.Equal(abertura, Assert.Single(laje.Furos));
        }
    }
}
