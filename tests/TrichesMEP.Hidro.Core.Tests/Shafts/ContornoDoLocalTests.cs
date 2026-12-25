using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O shaft inteiro, e não alguns pontos dele, contra o contorno das lajes. A faixa de menos de 50 mm junto a cada
    /// borda conta como dentro; a abertura também, com aviso.</summary>
    public sealed class ContornoDoLocalTests
    {
        private const string Abertura = "Abertura existente na laje. Confira se ela está livre.";
        private const double FaixaDaBordaMm = 50;

        private static readonly DimensoesDoShaft Fila530 = new DimensoesDoShaft(530, 210);
        // Centro do local de 530 × 210 das conferências, de 1735 a 2265 e de 1895 a 2105 antes do giro.
        private static readonly Ponto Centro = new Ponto(2000, 2000, 0);

        private static Ponto Girado(double x, double y, double giroGraus)
        {
            double angulo = giroGraus * Math.PI / 180;
            return new Ponto(x * Math.Cos(angulo) - y * Math.Sin(angulo), x * Math.Sin(angulo) + y * Math.Cos(angulo), 0);
        }

        private static RegiaoEmPlanta Contorno(double giroGraus, params (double X, double Y)[] pontos) =>
            new RegiaoEmPlanta(pontos.Select(p => Girado(p.X, p.Y, giroGraus)).ToArray());

        private static RegiaoEmPlanta Faixa(double giroGraus, double x0, double x1) =>
            Contorno(giroGraus, (x0, 0), (x1, 0), (x1, 8000), (x0, 8000));

        /// <summary>Laje de 10 × 8 m com um recorte que entra pelo sul, dado pelos pontos dele, de oeste para leste.</summary>
        private static RegiaoEmPlanta ComRecorte(double giroGraus, params (double X, double Y)[] recorte) => Contorno(giroGraus,
            recorte.Prepend((0, 0)).Concat(new (double, double)[] { (10000, 0), (10000, 8000), (0, 8000) }).ToArray());

        /// <summary>O mesmo, com um recorte reto que vai até y = 1960 e entra 65 mm sob o local.</summary>
        private static RegiaoEmPlanta ComRecorteReto(double giroGraus, double x0, double x1) =>
            ComRecorte(giroGraus, (x0, 0), (x0, 1960), (x1, 1960), (x1, 0));

        private static RegiaoEmPlanta ComFuro(double x0, double y0, double x1, double y1) =>
            new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 10000, 8000), new[] { PredioFicticio.Retangulo(x0, y0, x1, y1) });

        private static Prisma Laje(string referencia, bool doTeto, RegiaoEmPlanta regiao) =>
            new Prisma(referencia, CategoriaDoPrisma.Laje, regiao, doTeto ? 3000 : -150, doTeto ? 3150 : 0);

        /// <summary>O pavimento com estas lajes no piso, ou no teto, e a outra laje muito maior que o prédio.</summary>
        private static PavimentoLido Pavimento(bool noTeto, IEnumerable<RegiaoEmPlanta> lajes, params Prisma[] outros) =>
            new PavimentoLido(0, 3150, lajes.Select((regiao, i) => Laje("L" + i, noTeto, regiao))
                .Append(Laje("LO", !noTeto, new RegiaoEmPlanta(PredioFicticio.Retangulo(-50000, -50000, 50000, 50000))))
                .Concat(outros).ToList());

        private static VerificacaoDoLocal Verificar(PavimentoLido pavimento, LocalDeShaft local) =>
            new GeradorDeCandidatos(pavimento, null, comDestino: false, new RegiaoEmPlanta[0], new ShaftExistente[0],
                new[] { new PrumadaDeEntrada("TQ-1", RedeDaPrumada.Esgoto, new Ponto(8000, 6000, 0), 100, 110, null) }).Verificar(local);

        /// <summary>O local das conferências, girado em volta da origem com o prédio.</summary>
        private static VerificacaoDoLocal Verificar(PavimentoLido pavimento, double giroGraus = 0) => Verificar(pavimento,
            new LocalDeShaft(Girado(Centro.X, Centro.Y, giroGraus), Girado(1, 0, giroGraus), Fila530, null, -1, doUsuario: true));

        public static IEnumerable<object[]> Recortes() =>
            from noTeto in new[] { false, true }
            from giroGraus in new double[] { 0, 30, -17.3 }
            from recorte in new[] { (De: 1750.0, Ate: 1900.0), (1800, 1950), (2050, 2200), (1862, 1970) }
            select new object[] { noTeto, giroGraus, recorte.De, recorte.Ate };

        [Theory]
        [MemberData(nameof(Recortes))]
        public void RecorteEmQualquerAlturaDaLarguraEhForaDaLaje(bool noTeto, double giroGraus, double x0, double x1)
        {
            // o meio do recorte fica a mais de 50 mm da laje, e nenhum canto, meio de lado nem o centro do local cai nele
            Assert.Equal(MotivoDeDescarte.ForaDaLaje,
                Verificar(Pavimento(noTeto, new[] { ComRecorteReto(giroGraus, x0, x1) }), giroGraus).Motivo);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        public void RecorteNaFaixaDaBordaContaComoDentro(double giroGraus)
        {
            // 90 mm de largura: nenhum ponto fica a 50 mm da laje
            Assert.Equal(MotivoDeDescarte.Nenhum,
                Verificar(Pavimento(false, new[] { ComRecorteReto(giroGraus, 1800, 1890) }), giroGraus).Motivo);
        }

        // Nestes também, os cantos, os meios dos lados e o centro do local ficam sobre a laje.
        private static readonly Dictionary<string, (double X, double Y)[]> OutrosRecortes = new Dictionary<string, (double, double)[]>
        {
            // 150 mm de largura, a 15° do norte
            ["inclinado"] = new (double, double)[] { (1275, 0), (1800, 1960), (1950, 1960), (1425, 0) },
            // na borda sul do local, o V tem 180 mm de largura
            ["em V"] = new (double, double)[] { (1356, 0), (1868, 2300), (2380, 0) },
            ["em dentes"] = new (double, double)[]
            {
                (1500, 0), (1500, 1950), (1650, 1950), (1650, 1700), (1795, 1700), (1795, 1950), (1945, 1950), (1945, 1700),
                (2060, 1700), (2060, 1950), (2210, 1950), (2210, 0),
            },
            ["irregular"] = new (double, double)[] { (900, 0), (1310, 820), (1770, 1610), (1812, 1985), (1931, 1941), (1968, 1580), (2700, 0) },
        };

        [Theory]
        [InlineData("inclinado", 0)]
        [InlineData("em V", 0)]
        [InlineData("em dentes", 0)]
        [InlineData("irregular", 0)]
        [InlineData("inclinado", 41)]
        [InlineData("irregular", -68)]
        public void RecorteDeQualquerFormaEhForaDaLaje(string recorte, double giroGraus)
        {
            Assert.Equal(MotivoDeDescarte.ForaDaLaje,
                Verificar(Pavimento(false, new[] { ComRecorte(giroGraus, OutrosRecortes[recorte]) }), giroGraus).Motivo);
        }

        [Fact]
        public void ShaftGiradoSobreRecorteRetoEhForaDaLaje()
        {
            // a 30°, o lado sul do local passa pelo recorte entre o canto, em x = 1823, e o meio, em x = 2052
            var local = new LocalDeShaft(Centro, Girado(1, 0, 30), Fila530, null, -1, doUsuario: true);
            Assert.Equal(MotivoDeDescarte.ForaDaLaje, Verificar(Pavimento(false, new[] { ComRecorteReto(0, 1860, 2010) }), local).Motivo);
        }

        [Theory]
        [InlineData(90, false, 0, MotivoDeDescarte.Nenhum)] // cada borda tem a sua faixa
        [InlineData(90, false, 30, MotivoDeDescarte.Nenhum)]
        [InlineData(150, false, 0, MotivoDeDescarte.ForaDaLaje)]
        [InlineData(150, false, 30, MotivoDeDescarte.ForaDaLaje)]
        [InlineData(150, true, 0, MotivoDeDescarte.Nenhum)]
        [InlineData(150, true, 30, MotivoDeDescarte.Nenhum)]
        public void VaoEntrePaineisForaDosMeiosDoLado(double vaoMm, bool comViga, double giroGraus, MotivoDeDescarte esperado)
        {
            // o vão cruza o local de lado a lado, entre o canto e o meio
            double ate = 1790 + vaoMm;
            Prisma[] vigas = comViga
                ? new[] { new Prisma("V1", CategoriaDoPrisma.Viga, Faixa(giroGraus, 1800, ate - 10), 2700, 3150) } : new Prisma[0];
            Assert.Equal(esperado,
                Verificar(Pavimento(true, new[] { Faixa(giroGraus, 0, 1790), Faixa(giroGraus, ate, 10000) }, vigas), giroGraus).Motivo);
        }

        [Theory]
        [InlineData(1700, MotivoDeDescarte.Nenhum)] // uma passa por baixo da outra
        [InlineData(1880, MotivoDeDescarte.Nenhum)] // vão de 90 mm
        [InlineData(1940, MotivoDeDescarte.ForaDaLaje)] // vão de 150 mm
        public void LajesEmCotasDiferentesSomam(double inicioDoRebaixo, MotivoDeDescarte esperado)
        {
            // a laje vai até x = 1790, e a do rebaixo, 30 cm mais baixa, segue até o fim do prédio
            var rebaixo = new Prisma("L9", CategoriaDoPrisma.Laje, Faixa(0, inicioDoRebaixo, 10000), -450, -300);
            Assert.Equal(esperado, Verificar(Pavimento(false, new[] { Faixa(0, 0, 1790) }, rebaixo)).Motivo);
        }

        [Theory]
        [InlineData(40, MotivoDeDescarte.Nenhum)]
        [InlineData(60, MotivoDeDescarte.ForaDaLaje)]
        public void BordaDaLajeAceitaMenosDe50mm(double passaMm, MotivoDeDescarte esperado)
        {
            var laje = new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 1895 + passaMm, 10000, 8000));
            Assert.Equal(esperado, Verificar(Pavimento(false, new[] { laje })).Motivo);
        }

        [Theory]
        [InlineData(590, MotivoDeDescarte.Nenhum)]
        [InlineData(640, MotivoDeDescarte.ForaDaLaje)] // a 320 mm do piso, entre o canto e o meio do lado
        public void SemLajeLidaValeOPisoAcabadoCom300mmEmVolta(double vaoMm, MotivoDeDescarte esperado)
        {
            Prisma Piso(string referencia, RegiaoEmPlanta regiao) => new Prisma(referencia, CategoriaDoPrisma.Piso, regiao, -50, 0);
            VerificacaoDoLocal verificacao = Verificar(new PavimentoLido(0, 3150, new[]
            {
                Laje("L1", doTeto: true, Faixa(0, 0, 10000)), Piso("A1", Faixa(0, 0, 1600)), Piso("A2", Faixa(0, 1600 + vaoMm, 10000)),
            }));
            Assert.Equal(esperado, verificacao.Motivo);
            Assert.DoesNotContain(Abertura, verificacao.Avisos);
        }

        [Theory]
        [InlineData(1790, 1500, 1920, 2060)] // entre o canto e o meio do lado
        [InlineData(1950, 1500, 2150, 2060)]
        [InlineData(1840, 1920, 1900, 1980)] // passagem de 6 cm, toda na faixa de 50 mm junto à borda
        [InlineData(1500, 1500, 2600, 2600)] // o local inteiro na abertura
        public void AberturaSobOLocalAvisa(double x0, double y0, double x1, double y1)
        {
            VerificacaoDoLocal verificacao = Verificar(Pavimento(false, new[] { ComFuro(x0, y0, x1, y1) }));
            Assert.Equal(MotivoDeDescarte.Nenhum, verificacao.Motivo);
            Assert.Contains(Abertura, verificacao.Avisos);
        }

        [Fact]
        public void AberturaAoLadoDoLocalNaoAvisa()
        {
            // o furo encosta na borda leste
            Assert.DoesNotContain(Abertura, Verificar(Pavimento(false, new[] { ComFuro(2265, 1500, 2600, 2600) })).Avisos);
        }

        [Fact]
        public void AberturaNaLajeDoTetoNaoAvisa()
        {
            VerificacaoDoLocal verificacao = Verificar(Pavimento(true, new[] { ComFuro(1500, 1500, 2600, 2600) }));
            Assert.Equal(MotivoDeDescarte.Nenhum, verificacao.Motivo);
            Assert.DoesNotContain(Abertura, verificacao.Avisos);
        }

        [Fact]
        public void FuroPreenchidoPorOutraLajeNaoEhAbertura()
        {
            // o rebaixo do banheiro: a laje principal tem o furo, e outra laje, mais baixa, ocupa o furo inteiro
            var rebaixo = PredioFicticio.Bloco("L9", CategoriaDoPrisma.Laje, 1500, 1500, 2600, 2600, -450, -300);
            Assert.DoesNotContain(Abertura, Verificar(Pavimento(false, new[] { ComFuro(1500, 1500, 2600, 2600) }, rebaixo)).Avisos);
        }

        [Theory]
        [InlineData(2220, false)] // a faixa da outra laje vai até 2270 e cobre o que o local entra na abertura
        [InlineData(2213, true)] // vai até 2263: o local, até 2265, passa dela
        public void AberturaNaFaixaDaOutraLajeContaComoLaje(double juntaMm, bool avisa)
        {
            // limite conhecido: a abertura começa 5 mm depois da junta das duas lajes, e o local entra 40 ou 47 mm nela
            var comFuro = new RegiaoEmPlanta(PredioFicticio.Retangulo(juntaMm, 0, 10000, 8000),
                new[] { PredioFicticio.Retangulo(juntaMm + 5, 1000, juntaMm + 400, 3000) });
            VerificacaoDoLocal verificacao = Verificar(Pavimento(false, new[] { Faixa(0, 0, juntaMm), comFuro }));
            Assert.Equal(MotivoDeDescarte.Nenhum, verificacao.Motivo);
            Assert.Equal(avisa, verificacao.Avisos.Contains(Abertura));
        }

        /// <summary>Lajes sorteadas com recortes de qualquer largura, em qualquer giro, e o shaft também. O local aprovado não tem
        /// ponto a 50 mm ou mais da laje, e o reprovado tem.</summary>
        [Fact]
        public void NenhumPontoDoLocalAprovadoFicaForaDaFaixa()
        {
            var sorteio = new Random(20261224);
            double Entre(double de, double ate) => de + (ate - de) * sorteio.NextDouble();
            int aprovados = 0, reprovados = 0;
            for (int caso = 0; caso < 400; caso++)
            {
                double giroGraus = Entre(-90, 90), x0 = Entre(1500, 2300), x1 = x0 + Entre(10, 400), fundo = Entre(1800, 2100);
                double torto = Entre(-80, 80);
                RegiaoEmPlanta laje = ComRecorte(giroGraus, (x0, 0), (x0 + torto, fundo), (x1 + torto, fundo), (x1, 0));
                var local = new LocalDeShaft(Girado(Centro.X, Centro.Y, giroGraus), Girado(1, 0, giroGraus + Entre(-20, 20)), Fila530,
                    null, -1, doUsuario: true);
                double maiorMm = PontosDo(local, passoMm: 5).Max(p => laje.DistanciaMm(p));
                // A malha de 5 mm erra até 3,6 mm, e a borda do local recua 1 mm: perto do limite, o caso não decide nada.
                if (Math.Abs(maiorMm - FaixaDaBordaMm) < 5) continue;
                bool dentro = maiorMm < FaixaDaBordaMm;
                if (dentro) aprovados++; else reprovados++;
                Assert.Equal(dentro ? MotivoDeDescarte.Nenhum : MotivoDeDescarte.ForaDaLaje,
                    Verificar(Pavimento(false, new[] { laje }), local).Motivo);
            }
            Assert.True(aprovados > 50 && reprovados > 50, $"{aprovados} aprovados e {reprovados} reprovados");
        }

        private static IEnumerable<Ponto> PontosDo(LocalDeShaft local, double passoMm)
        {
            Ponto a = local.Retangulo[0], b = local.Retangulo[1], d = local.Retangulo[3];
            int nx = (int)Math.Ceiling(local.Dimensoes.LarguraMm / passoMm), ny = (int)Math.Ceiling(local.Dimensoes.ProfundidadeMm / passoMm);
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= ny; j++)
                {
                    double u = (double)i / nx, v = (double)j / ny;
                    yield return new Ponto(a.X + (b.X - a.X) * u + (d.X - a.X) * v, a.Y + (b.Y - a.Y) * u + (d.Y - a.Y) * v, 0);
                }
        }
    }
}
