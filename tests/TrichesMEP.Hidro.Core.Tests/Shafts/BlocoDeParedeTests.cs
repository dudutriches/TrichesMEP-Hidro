using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.BanheiroDaTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O shaft que a arquitetura desenha como parede maciça. Sem outra medida, ele tem 800 × 120 mm e fica no canto nordeste
    /// do banheiro da torre, de 950 a 1750 em X e de 2430 a 2550 em Y.</summary>
    public sealed class BlocoDeParedeTests
    {
        // Um ponto de cada ambiente, para dizer de quem é o bloco e quem o vê.
        private static readonly (double X, double Y) Banheiro = (1400, 1200), Norte = (900, 3500), LadoDeFora = (-500, 1200);

        // GiradoDaOMesmo e OrdemDaLeituraNaoMuda trocam os dois e repetem os outros testes.
        private BanheiroDaTorre _planta = new BanheiroDaTorre();
        private Func<Prisma[], IEnumerable<Prisma>> _ler = elementos => elementos;

        private static Prisma Bloco(double x0 = 950, double y0 = 2430, double x1 = 1750, double y1 = 2550,
            double fundoMm = 0, double topoMm = 2850) => Parede(40, x0, y0, x1, y1, fundoMm, topoMm);

        private static Prisma Bloco(params (double X, double Y)[] contorno) => new Prisma("Parede 40 (ARQ)", CategoriaDoPrisma.ParedeLeve,
            new RegiaoEmPlanta(contorno.Select(p => new Ponto(p.X, p.Y, 0)).ToList()), NivelMm, NivelMm + 2850);

        private AmbientesDoPavimento Ambientes(Prisma[] elementos) => _planta.Ambientes(_ler(elementos));

        private int De(AmbientesDoPavimento ambientes, (double X, double Y) ponto) => ambientes.De(_planta.Em(ponto.X, ponto.Y));

        private void AssertNenhum(Prisma[] elementos) => Assert.Empty(Ambientes(elementos).Vaos);

        /// <summary>O bloco e mais nada, com estas medidas, este meio e, na ordem, estes donos.</summary>
        private void AssertUm(Prisma[] elementos, double larguraMm, double profundidadeMm, double x, double y,
            params (double X, double Y)[] donos)
        {
            AmbientesDoPavimento ambientes = Ambientes(elementos);
            AssertBloco(ambientes, Assert.Single(ambientes.Vaos), larguraMm, profundidadeMm, x, y, donos);
        }

        private void AssertBloco(AmbientesDoPavimento ambientes, VaoFechado bloco, double larguraMm, double profundidadeMm, double x,
            double y, params (double X, double Y)[] donos)
        {
            Assert.True(bloco.Cheio);
            LocalDeShaft lugar = bloco.Lugar;
            Assert.Equal((larguraMm, profundidadeMm, "Parede 40 (ARQ)"),
                (Math.Round(lugar.Dimensoes.LarguraMm, 3), Math.Round(lugar.Dimensoes.ProfundidadeMm, 3), lugar.Apoio));
            Assert.Equal((x, y), (Math.Round(_planta.DeVolta(lugar.Centro).X, 3), Math.Round(_planta.DeVolta(lugar.Centro).Y, 3)));
            Assert.Equal(AmbientesDoPavimento.Nenhum, ambientes.De(lugar.Centro));
            Assert.Equal(donos.Select(d => De(ambientes, d)), bloco.Donos);
            // Cada dono vê o bloco sem parede no meio, e o primeiro fica na frente dele.
            Assert.Equal(bloco.Donos.Select(d => (d, 0.0)), bloco.Vistas.Take(donos.Length).Select(v => (v.Ambiente, v.ParedeMm)));
            double aFrenteMm = profundidadeMm / 2 + 100;
            Assert.Equal(bloco.Donos[0], ambientes.De(new Ponto(lugar.Centro.X + lugar.Direcao.Y * aFrenteMm,
                lugar.Centro.Y - lugar.Direcao.X * aFrenteMm, 0)));
        }

        private void AssertVistas(Prisma[] elementos, params ((double X, double Y) De, double ParedeMm, double TrechoMm)[] vistas)
        {
            AmbientesDoPavimento ambientes = Ambientes(elementos);
            Assert.Equal(vistas.Select(v => (De(ambientes, v.De), v.ParedeMm, v.TrechoMm)), Assert.Single(ambientes.Vaos).Vistas
                .Select(v => (v.Ambiente, Math.Round(v.ParedeMm, 3), Math.Round(v.TrechoMm, 3))));
        }

        [Fact]
        public void BlocoEncostadoNaParede()
        {
            Prisma[] elementos = Com(Bloco());
            AssertUm(elementos, 800, 120, 1350, 2490, Banheiro);
            AssertDirecao(1, 0, _planta, Ambientes(elementos).Vaos[0]); // de frente para o sul
        }

        [Fact]
        public void TrechoMaisGrossoDaParede() =>
            AssertUm(Com(Parede(12, 0, 2550, 900, 2700), Bloco(900, 2450, 1900, 2700)), 1000, 250, 1400, 2575, Banheiro);

        [Fact]
        public void VidroNaPontaNaoTira()
        {
            Prisma[] elementos = Com(Bloco(), Parede(41, 930, 150, 950, 2550));
            AssertUm(elementos, 800, 120, 1350, 2490, Banheiro);
            // O outro lado do vidro vê a ponta; com 40 mm livres até ele, não.
            AssertVistas(elementos, (Banheiro, 0, 800), ((500, 1200), 20, 120), (LadoDeFora, 150, 920));
            AssertVistas(Com(Bloco(), Parede(41, 890, 150, 910, 2550)), (Banheiro, 0, 800), (LadoDeFora, 150, 920));
        }

        [Fact]
        public void VistaPelaPontaNoLimiteExato()
        {
            // Com a face da outra a 70 mm da ponta, não há para onde olhar. A ponta de 125 mm acaba onde cairia o terceiro raio.
            AssertVistas(Com(Bloco(955, 2430, 1750, 2550), Parede(41, 785, 2452, 885, 2510)), (Banheiro, 0, 795), (LadoDeFora, 150, 915));
            AssertVistas(Com(Bloco(950, 2425, 1750, 2550)), (Banheiro, 0, 925), (LadoDeFora, 150, 925));
        }

        [Fact]
        public void FaceEmDecimosDeMilimetroNaoMudaAVista()
        {
            // A parede divide a frente, e as faces dela ficam a 0,2 mm da medida redonda em que cairiam dois raios.
            AssertVistas(Com(Bloco(), Parede(41, 1024.8, 150, 1124.8, 2430)),
                (Banheiro, 0, 600), ((500, 1200), 0, 220), (LadoDeFora, 150, 920));
            // A 0,1 mm da frente, de onde saem os raios. É a menor distância em que um cruzamento conta.
            AssertVistas(Com(Bloco(), Parede(41, 1300, 2300, 1350, 2429.9)), (Banheiro, 0, 920), (LadoDeFora, 150, 920));
        }

        [Fact]
        public void BlocoEmVarandaAberta()
        {
            Prisma[] semOSul = Com(Bloco()).Where(e => e.Referencia != "Parede 13 (ARQ)" && e.Referencia != "Porta ou janela 30 (ARQ)")
                .ToArray();
            AssertUm(semOSul, 800, 120, 1350, 2490, LadoDeFora);
            Assert.Equal(AmbientesDoPavimento.Fora, Ambientes(semOSul).Vaos[0].Donos[0]);
        }

        [Fact]
        public void BlocoDosDoisLados() => AssertUm(Com(AoNorte().Concat(new[]
        {
            Parede(12, 0, 2550, 700, 2700), Parede(41, 1500, 2450, 1750, 2600), Bloco(700, 2450, 1500, 2700),
        }).ToArray()), 800, 250, 1100, 2575, Banheiro, Norte);

        [Fact]
        public void AFrenteEADaPrimeiraFaceComprida()
        {
            // Os dois lados servem. O mesmo contorno em sentido horário, a partir do mesmo vértice, dá a mesma resposta.
            void Assertar((double X, double Y)[] donos, params (double X, double Y)[] contorno)
            {
                foreach (var volta in new[] { contorno, contorno.Take(1).Concat(contorno.Skip(1).Reverse()).ToArray() })
                    AssertUm(Com(AoNorte().Concat(new[]
                    {
                        Parede(12, 0, 2550, 700, 2700), Parede(41, 1500, 2450, 1750, 2600), Bloco(volta),
                    }).ToArray()), 800, 250, 1100, 2575, donos);
            }
            (double X, double Y)[] doNorte = { Norte, Banheiro }, doBanheiro = { Banheiro, Norte };
            Assertar(doNorte, (1500, 2700), (700, 2700), (700, 2450), (1500, 2450));
            Assertar(doBanheiro, (700, 2700), (700, 2450), (1500, 2450), (1500, 2700)); // o primeiro lado é o curto
            // As faces de 799,5 e de 800 empatam; as de 798 e de 800, não.
            Assertar(doBanheiro, (700.5, 2450), (1500, 2450), (1500, 2700), (700, 2700));
            Assertar(doNorte, (702, 2450), (1500, 2450), (1500, 2700), (700, 2700));
        }

        [Fact]
        public void BlocoTemVistaPorTras()
        {
            Prisma[] elementos = Com(AoNorte().Append(Bloco(950, 2700, 1750, 2820)).ToArray());
            AssertUm(elementos, 800, 120, 1350, 2760, Norte);
            AssertVistas(elementos, (Norte, 0, 920), (LadoDeFora, 150, 120), (Banheiro, 150, 800));
        }

        [Fact]
        public void BlocoQueEntraNaParede() => // 30 mm: do fundo dele ao lado de fora, sobram 120. Da ponta, só um dos dois raios sai
            AssertVistas(Com(Bloco(950, 2460, 1750, 2580)), (Banheiro, 0, 860), (LadoDeFora, 120, 920));

        [Fact]
        public void AmbientePequenoComPortaTambemEDono()
        {
            // De 0,45 m²: no vão, ele não contaria.
            Prisma[] elementos = Com(Bloco(), Parede(41, 700, 1950, 1750, 2000), Parede(42, 700, 2000, 750, 2550),
                Porta(31, 900, 1950, 1500, 2000));
            AssertUm(elementos, 800, 120, 1350, 2490, (1400, 2200));
            AssertVistas(elementos, ((1400, 2200), 0, 920), (LadoDeFora, 150, 920));
        }

        [Fact]
        public void FrestaNaPontaNaoTira()
        {
            AmbientesDoPavimento ComFresta(double larguraMm) => Ambientes(Com(Bloco(),
                Parede(41, 930 - larguraMm, 2280, 950 - larguraMm, 2550), Parede(42, 950 - larguraMm, 2280, 970, 2300),
                Parede(43, 950, 2300, 970, 2430)));
            foreach (double larguraMm in new[] { 90, 101 })
            {
                AmbientesDoPavimento estreita = ComFresta(larguraMm);
                Assert.Equal(new[] { false, true }, estreita.Vaos.Select(v => v.Cheio));
                AssertBloco(estreita, estreita.Vaos[1], 800, 120, 1350, 2490, Banheiro);
            }
            foreach (double larguraMm in new[] { 102, 110 }) Assert.False(Assert.Single(ComFresta(larguraMm).Vaos).Cheio);
        }

        [Fact]
        public void BlocoAoLadoDeVao()
        {
            AmbientesDoPavimento ambientes = Ambientes(Com(NoCanto(750, 120).Append(Bloco(150, 2430, 600, 2550)).ToArray()));
            Assert.Equal(new[] { false, true }, ambientes.Vaos.Select(v => v.Cheio));
            Assert.Equal(De(ambientes, Banheiro), Assert.Single(ambientes.Vaos[0].Donos));
            AssertBloco(ambientes, ambientes.Vaos[1], 450, 120, 375, 2490, Banheiro);
        }

        [Fact]
        public void PontaDentroDeVaoNaoServe()
        {
            VaoFechado vao = Assert.Single(Ambientes(Com(Bloco(150, 2430, 900, 2550), Parede(41, 900, 2380, 1750, 2430))).Vaos);
            Assert.False(vao.Cheio);
            Assert.Equal((850, 120), (Math.Round(vao.Lugar.Dimensoes.LarguraMm, 3), Math.Round(vao.Lugar.Dimensoes.ProfundidadeMm, 3)));
        }

        [Fact]
        public void VaoNaFrenteNaoContaComoAmbiente()
        {
            // De 600 × 120, na frente de 12 das 16 amostras.
            VaoFechado vao = Assert.Single(Ambientes(Com(Bloco(), Parede(41, 1150, 2260, 1750, 2310),
                Parede(42, 1100, 2260, 1150, 2430))).Vaos);
            Assert.False(vao.Cheio);
            Assert.Equal((600, 120), (Math.Round(vao.Lugar.Dimensoes.LarguraMm, 3), Math.Round(vao.Lugar.Dimensoes.ProfundidadeMm, 3)));
        }

        [Fact]
        public void PontaFechadaNaoServe()
        {
            AssertNenhum(Com(Bloco(), Parede(41, 810, 1500, 880, 2550))); // a face a 70 mm da ponta
            AssertUm(Com(Bloco(), Parede(41, 808, 1500, 878, 2550)), 800, 120, 1350, 2490, Banheiro);
            AssertUm(Com(Bloco(), Parede(41, 850, 1500, 910, 2550)), 800, 120, 1350, 2490, Banheiro); // parede fina
            AssertNenhum(Com(Bloco(), Parede(41, 810, 2350, 950, 2455))); // livre só a 80 mm atrás da frente
        }

        [Fact]
        public void PortaTapaMasNaoServeDeEncosto()
        {
            AssertNenhum(Com(Bloco(), Porta(31, 850, 1500, 900, 2550)));
            AssertNenhum(Com(Bloco(), Porta(31, 950, 2400, 1750, 2430)));
            AssertNenhum(Com(Bloco(), Parede(12, 0, 2550, 900, 2700), Porta(31, 900, 2550, 1900, 2700, fundoMm: 1100)));
            AssertUm(Com(Bloco(), Parede(12, 0, 2550, 900, 2700), Pilar(1, 900, 2550, 1900, 2700)), 800, 120, 1350, 2490, Banheiro);
        }

        [Fact]
        public void ParedeFinaNaoServeDeEncosto() => // atrás dela, ainda são 170 mm livres até a parede do norte
            AssertNenhum(Com(Bloco(950, 2200, 1750, 2320), Parede(41, 950, 2320, 1750, 2380)));

        [Fact]
        public void DoisTercosDasAmostrasBastam()
        {
            // Das doze amostras de um bloco de 640 mm, oito e sete. A que decide fica em x = 1350; a até 1 mm da parede, é dela.
            Prisma bloco = Bloco(1110, 2430, 1750, 2550);
            Prisma AFrente(double x1) => Parede(41, x1 - 100, 150, x1, 2430);
            Prisma AsCostas(double x0) => PredioFicticio.Bloco("Parede 12 (ARQ)", CategoriaDoPrisma.ParedeEstrutural, x0, 2550, 1900,
                2700, NivelMm, NivelMm + 2850);
            AssertUm(Com(bloco, AFrente(1348)), 640, 120, 1430, 2490, Banheiro);
            AssertNenhum(Com(bloco, AFrente(1349)));
            AssertUm(Com(bloco, AsCostas(1351)), 640, 120, 1430, 2490, LadoDeFora);
            AssertNenhum(Com(bloco, AsCostas(1352)));
        }

        [Fact]
        public void DegrauDaParedeDaMesmaLinha()
        {
            // Na frente, ela fica a mais de 81 mm; às costas, a até 21 mm.
            void Assertar(double frenteMm, double costasMm, bool serve)
            {
                Prisma[] elementos = Com(Parede(12, 0, frenteMm, 900, costasMm), Bloco(900, 2450, 1900, 2700));
                if (serve) AssertUm(elementos, 1000, 250, 1400, 2575, Banheiro); else AssertNenhum(elementos);
            }
            Assertar(2531, 2700, serve: false); Assertar(2532, 2700, serve: true);
            Assertar(2550, 2678, serve: false); Assertar(2550, 2679, serve: true);
        }

        [Fact]
        public void FrenteDivididaNaoServe()
        {
            AssertNenhum(Com(Bloco(), Parede(41, 1300, 150, 1400, 2430)));
            AssertUm(Com(Bloco(), Parede(41, 1100, 150, 1120, 2430)), 800, 120, 1350, 2490, Banheiro);
        }

        [Fact]
        public void TocoNaoEBloco() => AssertNenhum(Com(Bloco(900, 1850, 1050, 2550)));

        [Fact]
        public void ParedeInteiraGrossaNaoEBloco() =>
            AssertNenhum(Com(Bloco(600, 1400, 750, 2550), Parede(41, 750, 1400, 1750, 1650)));

        [Fact]
        public void PedacoDaMesmaParedeNaoEBloco() =>
            AssertNenhum(Com(Parede(12, 0, 2550, 900, 2700), Bloco(900, 2550, 1900, 2700)));

        [Fact]
        public void MedidasDoBloco()
        {
            Prisma[] DeMedidas(double comprimentoMm, double espessuraMm) =>
                Com(Bloco(1750 - comprimentoMm, 2550 - espessuraMm, 1750, 2550));
            foreach (var (comprimentoMm, espessuraMm) in new[] { (800, 101), (399, 120), (1201, 120), (1200, 501) })
                AssertNenhum(DeMedidas(comprimentoMm, espessuraMm));
            foreach (var (comprimentoMm, espessuraMm) in new[] { (800, 102), (400, 120), (1200, 120), (1200, 500) })
                AssertUm(DeMedidas(comprimentoMm, espessuraMm), comprimentoMm, espessuraMm, 1750 - comprimentoMm / 2.0,
                    2550 - espessuraMm / 2.0, Banheiro);
        }

        [Fact]
        public void ContornoRecortadoNaoEBloco()
        {
            // Com 75% do retângulo, ainda é.
            Prisma[] ComRecorte(double recorteMm) => Com(Bloco((1250, 2430), (1750, 2430), (1750, 2550), (950, 2550),
                (950, 2430 + recorteMm), (1250, 2430 + recorteMm)));
            AssertNenhum(ComRecorte(81));
            AssertUm(ComRecorte(80), 800, 120, 1350, 2490, Banheiro);
            AssertUm(Com(Bloco((950, 2550), (1070, 2430), (1630, 2430), (1750, 2550))), 800, 120, 1350, 2490, Banheiro);
        }

        [Fact]
        public void ParedeComPocoDentroNaoEBloco()
        {
            RegiaoEmPlanta Retangulo(double x0, double y0, double x1, double y1) =>
                new RegiaoEmPlanta(PredioFicticio.Retangulo(x0, y0, x1, y1));
            var oca = new RegiaoEmPlanta(Retangulo(950, 2300, 1750, 2550).Contorno, new[] { Retangulo(1050, 2350, 1650, 2470).Contorno });
            VaoFechado poco = Assert.Single(Ambientes(Com(
                new Prisma("Parede 40 (ARQ)", CategoriaDoPrisma.ParedeLeve, oca, NivelMm, NivelMm + 2850))).Vaos);
            Assert.False(poco.Cheio);
        }

        [Fact]
        public void ParedePertoDaFrenteNaoTira() => // sem parede fina no caminho, a amostra para a 20 mm dela, onde ainda é banheiro
            AssertVistas(Com(Bloco(), Parede(41, 950, 2265, 1750, 2365)), (Banheiro, 0, 920), (LadoDeFora, 150, 920));

        [Fact]
        public void RevestimentoNaFrente()
        {
            AssertUm(Com(Bloco(), Parede(41, 950, 2370, 1750, 2430)), 800, 120, 1350, 2490, Banheiro);
            AssertNenhum(Com(Bloco(), Parede(41, 950, 2360, 1750, 2430)));
            // Só até 80 mm da frente: a 20 mm dela, a de 50 mm acaba antes e a de 60, não. Nem duas, uma na outra.
            AssertUm(Com(Bloco(), Parede(41, 950, 2360, 1750, 2410)), 800, 120, 1350, 2490, Banheiro);
            AssertNenhum(Com(Bloco(), Parede(41, 950, 2350, 1750, 2410)));
            AssertNenhum(Com(Bloco(), Parede(41, 950, 2370, 1750, 2430), Parede(42, 950, 2310, 1750, 2370)));
        }

        [Fact]
        public void RevestimentoEmVolta() => AssertUm(Com(Bloco(950, 2400, 1750, 2520), Parede(41, 920, 2370, 1750, 2400),
            Parede(42, 920, 2400, 950, 2550), Parede(43, 950, 2520, 1750, 2550)), 800, 120, 1350, 2460, Banheiro);

        [Fact]
        public void FrestaAtrasDoBloco()
        {
            AssertUm(Com(Bloco(950, 2330, 1750, 2450)), 800, 120, 1350, 2390, Banheiro);
            AssertNenhum(Com(Bloco(950, 2320, 1750, 2440)));
            // Até 25 mm, ali não cabe ambiente, e quem está do outro lado da parede ainda vê o fundo.
            AssertVistas(Com(Bloco(950, 2405, 1750, 2525)), (Banheiro, 0, 920), (LadoDeFora, 150, 920));
            AssertVistas(Com(Bloco(950, 2404, 1750, 2524)), (Banheiro, 0, 920), (LadoDeFora, 150, 120));
        }

        [Fact]
        public void SoDePisoATeto()
        {
            AssertNenhum(Com(Bloco(topoMm: 1999)));
            AssertUm(Com(Bloco(topoMm: 2000)), 800, 120, 1350, 2490, Banheiro);
            AssertNenhum(Com(Bloco(fundoMm: 500)));
            AssertUm(Com(Bloco(fundoMm: 499)), 800, 120, 1350, 2490, Banheiro);
        }

        [Fact]
        public void PeDireitoBaixo()
        {
            // Dois terços de 2200 mm são menos que o corte da planta, a 1500 mm do nível.
            IReadOnlyList<VaoFechado> Vaos(double topoMm) => new AmbientesDoPavimento(new PavimentoLido(NivelMm, NivelMm + 2200,
                _ler(Com(Bloco(topoMm: topoMm))).Select(_planta.Elemento).ToList()), new[] { _planta.Em(1400, 2400) },
                CancellationToken.None).Vaos;
            Assert.Empty(Vaos(1500));
            Assert.True(Assert.Single(Vaos(1501)).Cheio);
        }

        [Fact]
        public void PilarNaoEBloco() => AssertNenhum(Com(Pilar(1, 950, 2430, 1750, 2550)));

        [Fact]
        public void ParedeEmCimaDeEstruturaNaoEBloco()
        {
            AssertNenhum(Com(Bloco(), Pilar(1, 950, 2430, 1750, 2550)));
            AssertNenhum(Com(Bloco(), PredioFicticio.Bloco("Parede 1 (EST)", CategoriaDoPrisma.ParedeEstrutural, 950, 2430, 1750, 2550,
                NivelMm, NivelMm + 2850)));
            AssertNenhum(Com(Bloco(), Pilar(1, 1250, 2430, 1450, 2550)));
            AssertUm(Com(Bloco(), Pilar(1, 950, 2430, 1150, 2550)), 800, 120, 1350, 2490, Banheiro); // não chega ao centro
        }

        [Theory]
        [InlineData(30, 0)]
        [InlineData(90, 0)]
        [InlineData(71, 0)] // aqui, sem arredondar, o ruído muda as respostas dos limites exatos
        [InlineData(30, 1e8)] // a 100 km da origem
        public void GiradoDaOMesmo(double graus, double longeMm)
        {
            _planta = new BanheiroDaTorre(graus, longeMm);
            RepetirOsDeCima();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void OrdemDaLeituraNaoMuda(int semente)
        {
            var sorteio = new Random(semente);
            _ler = elementos => elementos.OrderBy(_ => sorteio.Next()).ToList();
            RepetirOsDeCima();
        }

        // Os que não têm parâmetro.
        private void RepetirOsDeCima()
        {
            MethodInfo[] testes = GetType().GetMethods()
                .Where(m => m.IsDefined(typeof(FactAttribute)) && m.GetParameters().Length == 0).ToArray();
            Assert.NotEmpty(testes);
            foreach (MethodInfo teste in testes) ((Action)teste.CreateDelegate(typeof(Action), this))();
        }
    }
}
