using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Shafts.AmbientesDoPavimento;
using static TrichesMEP.Hidro.Core.Tests.Shafts.BanheiroDaTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    [Collection(EstudoDeReferenciaTests.ForaDoTesteDeDesempenho)]
    public sealed class AmbientesDoPavimentoTests
    {
        private static readonly Prisma[] ComOutroAoNorte = Com(AoNorte());

        /// <summary>Em cada planta, o lugar do aparelho com este ponto e este centro do corpo e o ambiente que contém
        /// <paramref name="doAmbiente"/>.</summary>
        private static void AssertPonto(IEnumerable<BanheiroDaTorre> plantas, IEnumerable<Prisma> elementos,
            (double X, double Y) ponto, (double X, double Y) centro, (double X, double Y) esperado, (double X, double Y) doAmbiente)
        {
            foreach (BanheiroDaTorre planta in plantas)
            {
                AmbientesDoPavimento ambientes = planta.Ambientes(elementos);
                var (ambiente, lugar) = ambientes.MaisProximo(planta.Em(ponto.X, ponto.Y), planta.Em(centro.X, centro.Y));
                Assert.Equal(esperado.X, planta.DeVolta(lugar).X, 2);
                Assert.Equal(esperado.Y, planta.DeVolta(lugar).Y, 2);
                Assert.Equal(ambientes.De(planta.Em(doAmbiente.X, doAmbiente.Y)), ambiente);
                Assert.NotEqual(Nenhum, ambiente);
            }
        }

        [Fact]
        public void ParedesEPortaFechamOAmbiente()
        {
            foreach (BanheiroDaTorre planta in Plantas)
            {
                AmbientesDoPavimento ambientes = planta.Ambientes(Com());
                Assert.True(ambientes.De(planta.Em(900, 1200)) > Fora);
                Assert.Equal(ambientes.De(planta.Em(900, 1200)), ambientes.De(planta.Em(1700, 200)));
                Assert.Equal(Fora, ambientes.De(planta.Em(-500, 1200)));
                Assert.Equal(Nenhum, ambientes.De(planta.Em(900, 75)));
                // A malha vai até 1 m das barreiras.
                Assert.Equal((Fora, Nenhum), (ambientes.De(planta.Em(-900, 1200)), ambientes.De(planta.Em(-1100, 1200))));
                Ponto livre = planta.Em(900, 1200);
                Assert.Equal((ambientes.De(livre), livre), ambientes.MaisProximo(livre, livre)); // o ponto que serve volta como está
            }
        }

        [Fact]
        public void MuretaEBoxNaoSeparam()
        {
            foreach (BanheiroDaTorre planta in Plantas)
            {
                PavimentoLido comPainel = planta.Pavimento(
                    Com(Parede(40, 150, 1000, 1750, 1100, 0, 1200), Porta(41, 150, 1800, 1750, 1810)));
                PavimentoLido comBox = VidroDeBox.Separar(comPainel, new[] { "Porta ou janela 41 (ARQ)" },
                    new[] { planta.Chuveiro(1300, 2350, 1500, 2550) }, CancellationToken.None).Pavimento;
                int Contar(PavimentoLido pavimento)
                {
                    var ambientes = new AmbientesDoPavimento(pavimento, new[] { planta.Em(1400, 2400) }, CancellationToken.None);
                    return new[] { 500.0, 1500, 2200 }.Select(y => ambientes.De(planta.Em(900, y))).Distinct().Count();
                }
                Assert.Equal((2, 1), (Contar(comPainel), Contar(comBox)));
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)] // torta em relação às outras, e à malha
        public void ParedeFinaSepara(double graus)
        {
            var daParede = new BanheiroDaTorre(graus, 944.5);
            foreach (BanheiroDaTorre planta in Plantas)
            {
                AmbientesDoPavimento ambientes = planta.Ambientes(Com(daParede.Elemento(Parede(40, -950, -5, 950, 5))));
                int A(double daParedeMm)
                {
                    Ponto ponto = daParede.Em(0, daParedeMm);
                    return ambientes.De(planta.Em(ponto.X, ponto.Y));
                }
                Assert.NotEqual(A(-400), A(400));
                // A 1 mm da face, a célula livre mais próxima pode ser a do outro lado.
                Assert.Equal((A(-400), A(400)), (A(-6), A(6)));
            }
        }

        [Theory]
        [InlineData(0, 1500, false)] // o topo só encosta no plano de corte
        [InlineData(0, 1501, true)]
        [InlineData(1500, 2850, true)] // a metade de cima de uma parede partida ali
        [InlineData(1501, 2850, false)]
        public void SeparaAParedeQueCortaOPlano(double fundoMm, double topoMm, bool separa)
        {
            AmbientesDoPavimento ambientes = new BanheiroDaTorre().Ambientes(Com(Parede(40, 150, 1200, 1750, 1300, fundoMm, topoMm)));
            Assert.Equal(separa, ambientes.De(new Ponto(900, 600, 0)) != ambientes.De(new Ponto(900, 1800, 0)));
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.ParedeLeve, 50, true)]
        [InlineData(CategoriaDoPrisma.ParedeLeve, 100, true)] // a parede cresce 50, e cada face toma 12,5
        [InlineData(CategoriaDoPrisma.ParedeLeve, 105, false)]
        [InlineData(CategoriaDoPrisma.ParedeLeve, 200, false)]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural, 100, true)]
        [InlineData(CategoriaDoPrisma.Pilar, 50, true)]
        [InlineData(CategoriaDoPrisma.Pilar, 100, false)] // o pilar não cresce
        public void FrestaDeModelagemNaoVaza(CategoriaDoPrisma categoria, double frestaMm, bool separa)
        {
            Prisma parede = PredioFicticio.Bloco("Parede 14 (ARQ)", categoria, 0, 150, 150, 2550 - frestaMm, NivelMm, NivelMm + 2850);
            Assert.All(Plantas, planta => Assert.Equal(separa, planta.Ambientes(Com(parede)).De(planta.Em(900, 1200)) != Fora));
        }

        [Fact]
        public void NaFrestaRespondeACelulaA40Mm()
        {
            // No meio de uma parede de 40 mm, as células dos dois lados ficam à mesma distância, e o giro não escolhe entre elas.
            var respostas = new HashSet<bool>();
            foreach (BanheiroDaTorre planta in Plantas)
            {
                AmbientesDoPavimento ambientes = planta.Ambientes(Com(Parede(40, 150, 1205, 900, 1245), Parede(41, 975, 1205, 1750, 1245)));
                respostas.Add(ambientes.De(planta.Em(937.5, 1225)) == ambientes.De(planta.Em(900, 600)));
                Assert.Equal(Nenhum, planta.Ambientes(Com(Parede(14, 0, 150, 150, 2450))).De(planta.Em(110, 2512.5))); // a 52 mm
            }
            Assert.Single(respostas);
        }

        [Theory]
        [InlineData(2580)]
        [InlineData(2400)]
        public void PontoNaParedeVaiParaOAmbiente(double centroYMm) =>
            AssertPonto(Plantas, Com(), (1400, 2580), (1400, centroYMm), (1400, 2530), (900, 1200));

        [Theory]
        [InlineData(60, 2640, 170, 2530)] // no canto das duas paredes, mais perto do lado de fora
        [InlineData(160, 1200, 170, 1200)] // livre, a menos de 20 mm da face
        [InlineData(170, 1200, 170, 1200)] // a 20 mm: fica
        [InlineData(1380, 2490, 1380, 2360)] // no vão fechado
        [InlineData(494, 1994, 485.858, 1985.858)] // na diagonal da quina de um pilar
        public void CliqueVaiParaOLugarMaisProximo(double x, double y, double esperadoX, double esperadoY)
        {
            IEnumerable<Prisma> elementos = Com(NoCanto(750, 120).Append(Pilar(1, 500, 2000, 700, 2200)).ToArray());
            AssertPonto(Plantas, elementos, (x, y), (x, y), (esperadoX, esperadoY), (900, 1200));
        }

        [Fact]
        public void PontoNaFaceVaiParaDoisCentimetrosDela()
        {
            foreach (double graus in new[] { 0.0, 37, 75 })
            {
                var planta = new BanheiroDaTorre(graus);
                AmbientesDoPavimento ambientes = planta.Ambientes(Com());
                foreach (double y in new[] { 2550.0, 2545, 2531 })
                    foreach (double x in Enumerable.Range(0, 81).Select(i => 1300 + 2.5 * i))
                    {
                        var (ambiente, lugar) = ambientes.MaisProximo(planta.Em(x, y), planta.Em(x, 2400));
                        Assert.InRange(planta.DeVolta(lugar).Y, 2529.99, 2530.01);
                        Assert.Equal(ambientes.De(planta.Em(900, 1200)), ambiente);
                    }
            }
        }

        [Fact]
        public void AparelhoDaVarandaNaoVaiParaTrasDaParede() => AssertPonto(Plantas, ComOutroAoNorte
            .Where(e => e.Referencia != "Parede 13 (ARQ)" && e.Referencia != "Porta ou janela 30 (ARQ)"),
            (1400, 2600), (1400, 2400), (1400, 2530), (-500, 1200));

        [Fact]
        public void PontoAtrasDeParedeFinaVoltaParaOLadoDoCorpo() => AssertPonto(Plantas,
            Com(Parede(40, 1100, 2330, 1650, 2350)), (1400, 2350), (1400, 2075), (1400, 2310), (900, 1200));

        [Fact]
        public void PontoParaNoPrimeiroLugarQueServe() => AssertPonto(Plantas, // o vão atrás da parede solta só serve por 20 mm
            Com(Parede(40, 1100, 2470, 1650, 2490)), (1400, 2550), (1400, 2075), (1400, 2530), (900, 1200));

        [Theory]
        [InlineData(1400, 1400)]
        [InlineData(1300, 1405.556)] // anda na direção do corpo, 10 mm além do centro
        public void CorpoQueAtravessaOVaoFicaNoAmbienteDoCentro(double x, double esperadoX) => AssertPonto(Plantas,
            Com(NoCanto(750, 120).Concat(AoNorte()).ToArray()), (x, 2550), (1400, 2370), (esperadoX, 2360), (900, 1200));

        [Fact]
        public void PontoNaoPassaDoOutroLadoDoCorpo() => // o corpo acaba a 10 mm da parede, e aí vale o lugar mais próximo do ponto
            AssertPonto(Plantas, Com(), (1400, 2550), (1405, 2545), (1400, 2530), (900, 1200));

        [Fact]
        public void PontoNaoAndaMaisQueODobroDaDistanciaAoCentro() => // a 110 mm do banheiro e a 80 do outro, com o centro a 40
            AssertPonto(Plantas, ComOutroAoNorte, (1400, 2640), (1400, 2600), (1400, 2720), (900, 3500));

        [Fact]
        public void EntradaInvalidaERecusada()
        {
            PavimentoLido pavimento = new BanheiroDaTorre().Pavimento(Com(NoCanto(750, 120)));
            Ponto bom = new Ponto(1400, 2400, 0);
            Assert.Throws<ArgumentNullException>("pavimento", () => new AmbientesDoPavimento(null, new[] { bom }, CancellationToken.None));
            Assert.Throws<ArgumentNullException>("perto", () => new AmbientesDoPavimento(pavimento, null, CancellationToken.None));
            Assert.Throws<ArgumentException>("perto", () =>
                new AmbientesDoPavimento(pavimento, new[] { bom, new Ponto(double.NaN, 0, 0) }, CancellationToken.None));
            LocalDeShaft lugar = new AmbientesDoPavimento(pavimento, new[] { bom }, CancellationToken.None).Vaos[0].Lugar;
            Assert.Throws<ArgumentNullException>("donos", () => new VaoFechado(lugar, null, new VistaDoVao[0], cheio: false));
        }

        [Fact]
        public void PontoLivreEmOutroAmbienteVaiParaODoCentro() => AssertPonto(Plantas, ComOutroAoNorte,
            (1400, 2740), (1400, 2400), (1400, 2530), (900, 1200));

        [Fact]
        public void SoTemAmbienteOPontoA400MmDele()
        {
            Prisma[] elementos = Com(Pilar(1, 400, 1000, 1250, 2000));
            AssertPonto(Plantas, elementos, (800, 1500), (800, 1500), (380, 1500), (900, 600));
            Assert.All(Plantas, planta =>
                Assert.Equal(Nenhum, planta.Ambientes(elementos).MaisProximo(planta.Em(801, 1500), planta.Em(801, 1500)).Ambiente));
        }

        [Fact]
        public void PontoLongeDeTudoNaoTemAmbiente()
        {
            // No meio de um bloco de 1 m e no pavimento só com a laje.
            foreach (Prisma[] elementos in new[] { Com(Pilar(1, 400, 1000, 1400, 2000)), Com().Take(1).ToArray() })
                foreach (BanheiroDaTorre planta in Plantas)
                {
                    Ponto ponto = planta.Em(900, 1500);
                    Assert.Equal((Nenhum, ponto), planta.Ambientes(elementos).MaisProximo(ponto, ponto));
                }
        }

        [Fact]
        public void ElementoPerdidoLongeNaoAumentaAMalha()
        {
            PavimentoLido pavimento = new BanheiroDaTorre().Pavimento(
                Com(NoCanto(750, 120).Append(Parede(99, 5e6, 5e6, 5001000, 5000150)).ToArray()));
            Ponto[] perto = { new Ponto(1400, 2400, 0), new Ponto(5e6, 5000300, 0) };
            foreach (int aparelhos in new[] { 1, 2 }) // o segundo também está perdido lá
            {
                var relogio = Stopwatch.StartNew();
                var ambientes = new AmbientesDoPavimento(pavimento, perto.Take(aparelhos).ToList(), CancellationToken.None);
                Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(2), $"Levou {relogio.Elapsed.TotalSeconds:0.0} s.");
                Assert.Single(ambientes.Vaos);
                Assert.True(ambientes.De(new Ponto(900, 1200, 0)) > Fora);
                // A malha vai até 20 m do aparelho.
                Assert.Equal((Fora, Nenhum), (ambientes.De(new Ponto(21300, 1200, 0)), ambientes.De(new Ponto(21500, 1200, 0))));
            }
        }

        [Fact]
        public void AmbienteCompridoTemUmNumeroSo()
        {
            // Os 20 m em volta de um aparelho encontram os do outro.
            Ponto[] perto = { new Ponto(2000, 1000, 0), new Ponto(38000, 1000, 0) };
            var ambientes = new AmbientesDoPavimento(new BanheiroDaTorre().Pavimento(new[]
            {
                Parede(1, 0, 0, 40000, 150), Parede(2, 0, 2000, 40000, 2150),
                Parede(3, 0, 150, 150, 2000), Parede(4, 39850, 150, 40000, 2000),
            }), perto, CancellationToken.None);
            Assert.True(ambientes.De(perto[0]) > Fora);
            Assert.Equal(ambientes.De(perto[0]), ambientes.De(perto[1]));
        }

        [Fact]
        public void CancelarInterrompe() => Assert.Throws<OperationCanceledException>(() => new AmbientesDoPavimento(
            new BanheiroDaTorre().Pavimento(Com()), new[] { new Ponto(1400, 2400, 0) }, new CancellationToken(true)));
    }
}
