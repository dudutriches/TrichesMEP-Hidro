using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class GeradorDeCandidatosTests
    {
        private const string Solto = "Solto no ambiente: pede aval da ARQ";
        private const string SobreParedeFina = "Sobre parede fina: W8. Combine com a arquitetura.";
        private const string Abertura = "Abertura existente na laje. Confira se ela está livre.";
        private const string SobrepoeOutro = "Sobrepõe o shaft sugerido SH-02. Se este local vale, marque o outro como Descartado.";
        private const string ParedeEmbaixo = "Parede no pavimento de baixo: W9. Combine com a arquitetura.";
        private const string DoPavimento = "laje do pavimento", DoTeto = "laje do teto";
        internal const string SemApoioEmbaixo = "Sem pilar nem parede embaixo: a prumada fica solta no pavimento de baixo. Marque um " +
            "destino ou combine com a arquitetura.";

        private static readonly DimensoesDoShaft Lado210 = new DimensoesDoShaft(210, 210);
        private static readonly DimensoesDoShaft Fila530 = new DimensoesDoShaft(530, 210);
        // Centro do local solto das conferências, de 1895 a 2105 nas duas direções.
        private static readonly Ponto NoAmbiente = new Ponto(2000, 2000, 0);
        private static readonly Ponto CentroDoPilar = new Ponto(5000, 4000, 0);

        // Parede com 150 mm entre os braços, abertos para leste.
        private static readonly Ponto[] ParedeEmU =
        {
            new Ponto(2000, 2000, 0), new Ponto(4000, 2000, 0), new Ponto(4000, 2150, 0), new Ponto(2150, 2150, 0),
            new Ponto(2150, 2300, 0), new Ponto(4000, 2300, 0), new Ponto(4000, 2450, 0), new Ponto(2000, 2450, 0),
        };

        private static GeradorDeCandidatos Gerador(PavimentoLido analisado = null, PavimentoLido abaixo = null,
            IReadOnlyList<RegiaoEmPlanta> areasSemShaft = null, IReadOnlyList<ShaftExistente> existentes = null,
            bool comDestino = false) =>
            new GeradorDeCandidatos(analisado ?? PredioFicticio.Padrao(), abaixo, comDestino, areasSemShaft ?? new RegiaoEmPlanta[0],
                existentes ?? new ShaftExistente[0],
                new[] { new PrumadaDeEntrada("TQ-1", RedeDaPrumada.Esgoto, new Ponto(8000, 6000, 0), 100, 110, null) });

        private static GeradorDeCandidatos GeradorCom(params Prisma[] elementos) => Gerador(PredioFicticio.Com(elementos));

        /// <summary>Pavimento de baixo, do nível −3150 ao 0, só com estes elementos.</summary>
        private static PavimentoLido Abaixo(params Prisma[] elementos) => new PavimentoLido(-3150, 0, elementos);

        private static Prisma Bloco(string referencia, CategoriaDoPrisma categoria, double x0, double y0, double x1, double y1,
            double fundoMm = 0, double topoMm = 3000) => PredioFicticio.Bloco(referencia, categoria, x0, y0, x1, y1, fundoMm, topoMm);

        private static Prisma Contorno(string referencia, CategoriaDoPrisma categoria, params Ponto[] contorno) =>
            new Prisma(referencia, categoria, new RegiaoEmPlanta(contorno), 0, 3000);

        /// <summary>Vão de 800 mm que passa pelo local do ambiente, ao longo de X.</summary>
        private static Prisma Porta(double y0, bool aoLongoDeY = false) => Vao(1600, y0, 2400, y0 + 100, aoLongoDeY);

        /// <summary>Com <paramref name="aoLongoDeY"/>, o mesmo vão com X e Y trocados: o local do ambiente é simétrico.</summary>
        private static Prisma Vao(double x0, double y0, double x1, double y1, bool aoLongoDeY) => aoLongoDeY
            ? Bloco("J1", CategoriaDoPrisma.PortaOuJanela, y0, x0, y1, x1, 0, 2100)
            : Bloco("J1", CategoriaDoPrisma.PortaOuJanela, x0, y0, x1, y1, 0, 2100);

        // Paredes em T: a W2 chega de topo na face norte da W1.
        internal static Prisma W1() => Bloco("W1", CategoriaDoPrisma.ParedeLeve, 500, 2000, 4500, 2150);
        internal static Prisma W2() => Bloco("W2", CategoriaDoPrisma.ParedeLeve, 2400, 2150, 2550, 5000);
        /// <summary>Parede fina ao longo da W1, a 125 mm dela: um shaft de 200 mm de profundidade não cabe entre as duas.</summary>
        private static Prisma FinaAoLadoDaW1() => Bloco("W8", CategoriaDoPrisma.ParedeLeve, 500, 1830, 4500, 1875);
        private static Prisma PilarNaW1(string referencia, double x0) => Bloco(referencia, CategoriaDoPrisma.Pilar, x0, 2150, x0 + 300, 2350);
        private static Prisma VigaDoPisoSobAW1() => Bloco("V9", CategoriaDoPrisma.Viga, 2000, 0, 2200, 8000, -600, 0);

        /// <summary>Pilar de 300 × 600 em (0, 0). No fim da volta, o canto (300, 600) fica a um bilionésimo de milímetro do canto
        /// de partida.</summary>
        internal static Prisma PilarComCantoQuaseRepetido() => Contorno("P1", CategoriaDoPrisma.Pilar,
            new Ponto(0, 0, 0), new Ponto(300, 0, 0), new Ponto(300.08, 300, 0), new Ponto(300, 600, 0), new Ponto(299.91, 600, 0),
            new Ponto(300 + 1e-9, 600 + 1e-9, 0), new Ponto(0, 600, 0));

        private static LocalDeShaft[] NaFaceNorteDaW1(GeradorDeCandidatos gerador, DimensoesDoShaft dimensoes) =>
            NoApoio(gerador.Gerar(dimensoes), "W1").Where(l => l.Centro.Y > 2150).OrderBy(BordaOeste).ToArray();

        private static double BordaOeste(LocalDeShaft local) => Math.Round(local.Retangulo.Min(p => p.X), 3);

        /// <summary>As posições na face norte da W1 com uma viga do piso ao longo da parede, de x = 2000 a 3000, que passa da
        /// face. Com um tubo de 110, o shaft de 530 × 210 aceita 180 mm dela na largura e 20 mm na profundidade.</summary>
        private static double[] BordasComVigaAoLongoDaW1(double passaDaFaceMm) => NaFaceNorteDaW1(GeradorCom(W1(),
            Bloco("V9", CategoriaDoPrisma.Viga, 2000, 2000, 3000, 2150 + passaDaFaceMm, -600, 0)), Fila530).Select(BordaOeste).ToArray();

        /// <summary>Viga do piso que avança sob o local do ambiente, a partir da borda leste dele.</summary>
        private static Prisma VigaDoPiso(double avancoMm) => Bloco("V9", CategoriaDoPrisma.Viga, 2105 - avancoMm, 0, 2300, 8000, -600, 0);

        private static ShaftExistente Existente(string codigo, SituacaoDoShaft situacao) =>
            new ShaftExistente(codigo, situacao, PredioFicticio.Retangulo(2050, 2050, 2400, 2400));

        /// <summary>Shaft no lugar do local do ambiente ou a esta distância dele, ao longo de X.</summary>
        private static ShaftExistente NoMesmoLugar(string codigo, SituacaoDoShaft situacao, double deslocadoMm = 0) =>
            new ShaftExistente(codigo, situacao, PredioFicticio.Retangulo(1895 + deslocadoMm, 1895, 2105 + deslocadoMm, 2105));

        /// <summary>Confere o local solto em (2000, 2000). Ele é montado à mão para não encostar no elemento do teste.</summary>
        private static VerificacaoDoLocal NoAmbienteDe(GeradorDeCandidatos gerador, DimensoesDoShaft dimensoes = null) =>
            gerador.Verificar(new LocalDeShaft(NoAmbiente, new Ponto(1, 0, 0), dimensoes ?? Lado210, null, -1, doUsuario: true));

        private static void AssertDescarte(MotivoDeDescarte motivo, string referencia, VerificacaoDoLocal verificacao)
        {
            Assert.Equal(motivo, verificacao.Motivo);
            Assert.Equal(referencia, verificacao.Referencia);
        }

        private static void AssertLivre(VerificacaoDoLocal verificacao) => AssertDescarte(MotivoDeDescarte.Nenhum, null, verificacao);

        /// <summary>"x0 y0 x1 y1" da caixa do retângulo, em milímetros inteiros.</summary>
        internal static string Caixa(LocalDeShaft local)
        {
            IReadOnlyList<Ponto> r = local.Retangulo;
            return FormattableString.Invariant($"{r.Min(p => p.X):0} {r.Min(p => p.Y):0} {r.Max(p => p.X):0} {r.Max(p => p.Y):0}");
        }

        private static string[] Caixas(IEnumerable<LocalDeShaft> locais) =>
            locais.Select(Caixa).OrderBy(c => c, StringComparer.Ordinal).ToArray();

        private static IEnumerable<LocalDeShaft> NoApoio(IEnumerable<LocalDeShaft> locais, string apoio) =>
            locais.Where(l => l.Apoio == apoio);

        /// <summary>Contorno redondo. Com 360 lados e raio 150, cada vértice fica a 0,02 mm da linha entre os vizinhos.</summary>
        private static Ponto[] Redondo(Ponto centro, int lados = 360, double raioMm = 150) => Enumerable.Range(0, lados)
            .Select(lado => NoCirculo(centro, raioMm, lado * 2 * Math.PI / lados)).ToArray();

        private static Ponto NoCirculo(Ponto centro, double raioMm, double angulo) =>
            new Ponto(centro.X + raioMm * Math.Cos(angulo), centro.Y + raioMm * Math.Sin(angulo), 0);

        [Fact]
        public void EncostaNasQuatroFacesDoPilar()
        {
            GeradorDeCandidatos gerador = Gerador();
            IReadOnlyList<LocalDeShaft> locais = gerador.Gerar(Lado210);
            Assert.Equal(new[]
            {
                "4640 3850 4850 4060", "4640 3940 4850 4150", // oeste
                "4850 3640 5060 3850", "4850 4150 5060 4360", // sul e norte, canto oeste
                "4940 3640 5150 3850", "4940 4150 5150 4360", // sul e norte, canto leste
                "5150 3850 5360 4060", "5150 3940 5360 4150", // leste
            }, Caixas(locais));
            Assert.All(locais, l =>
            {
                Assert.Equal("P1", l.Apoio);
                Assert.False(l.DoUsuario);
                Assert.Same(Lado210, l.Dimensoes);
                AssertLivre(gerador.Verificar(l));
                Assert.Empty(gerador.Verificar(l).Avisos);
            });
            Assert.All(locais.GroupBy(l => l.Face), face => Assert.Equal(2, face.Count()));
            Assert.Equal(4, locais.Select(l => l.Face).Distinct().Count());
        }

        [Fact]
        public void FrenteDoLocalOlhaParaForaDoApoio()
        {
            Assert.All(Gerador().Gerar(Lado210), l =>
            {
                var frente = new Ponto(l.Direcao.Y, -l.Direcao.X, 0);
                // do centro do pilar ao centro do local são 150 + 105 mm no sentido da frente
                Assert.Equal(255, (l.Centro.X - CentroDoPilar.X) * frente.X + (l.Centro.Y - CentroDoPilar.Y) * frente.Y, 6);
            });
        }

        [Fact]
        public void SentidoDoContornoNaoMudaOLado()
        {
            Ponto[] horario = PredioFicticio.Retangulo(4850, 3850, 5150, 4150).Reverse().ToArray();
            Assert.Equal(Caixas(Gerador().Gerar(Lado210)),
                Caixas(GeradorCom(Contorno("P1", CategoriaDoPrisma.Pilar, horario)).Gerar(Lado210)));
        }

        [Fact]
        public void VerticeAlinhadoNaoDivideAFace()
        {
            GeradorDeCandidatos gerador = GeradorCom(Contorno("W1", CategoriaDoPrisma.ParedeEstrutural,
                new Ponto(2000, 2000, 0), new Ponto(3000, 2000, 0), new Ponto(4000, 2000, 0), new Ponto(4000, 2150, 0),
                new Ponto(2000, 2150, 0)));
            // a face sul começa em x = 2000 e a norte, em x = 4000
            Assert.Equal(new[]
            {
                "2000 1790 3200 2000", "2000 2150 3200 2360", "2050 2150 3250 2360", "2250 1790 3450 2000", "2300 2150 3500 2360",
                "2500 1790 3700 2000", "2550 2150 3750 2360", "2750 1790 3950 2000", "2800 1790 4000 2000", "2800 2150 4000 2360",
            }, Caixas(NoApoio(gerador.Gerar(new DimensoesDoShaft(1200, 210)), "W1")));
        }

        [Fact]
        public void VerticeQuaseAlinhadoEInicioNoMeioDoLadoNaoDividemAFace()
        {
            // o contorno começa no meio do lado sul, e o vértice do meio do lado norte sai 0,05 mm da linha
            GeradorDeCandidatos gerador = GeradorCom(Contorno("W1", CategoriaDoPrisma.ParedeLeve,
                new Ponto(3000, 2000, 0), new Ponto(4000, 2000, 0), new Ponto(4000, 2150, 0), new Ponto(3000, 2150.05, 0),
                new Ponto(2000, 2150, 0), new Ponto(2000, 2000, 0)));
            // o shaft do comprimento da parede só cabe na face inteira
            Assert.Equal(new[] { "2000 1790 4000 2000", "2000 2150 4000 2360" },
                Caixas(NoApoio(gerador.Gerar(new DimensoesDoShaft(2000, 210)), "W1")));
        }

        [Fact]
        public void PilarGiradoLongeDaOrigemComVerticeRepetido()
        {
            // pilar de 300 mm girado 30°, a mais de 1 km da origem
            var centro = new Ponto(1234567.8, -876543.2, 0);
            double cos = Math.Cos(Math.PI / 6), sen = Math.Sin(Math.PI / 6);
            Ponto Girado(double x, double y) => new Ponto(centro.X + x * cos - y * sen, centro.Y + x * sen + y * cos, 0);
            Prisma pilar = Contorno("P9", CategoriaDoPrisma.Pilar,
                Girado(-150, -150), Girado(150, -150), Girado(150, -150), Girado(150, 0), Girado(150, 150), Girado(-150, 150));

            LocalDeShaft[] locais = NoApoio(GeradorCom(pilar).Gerar(Lado210), "P9").ToArray();

            Assert.Equal(8, locais.Length);
            Assert.All(locais, l =>
            {
                var frente = new Ponto(l.Direcao.Y, -l.Direcao.X, 0);
                double dx = l.Centro.X - centro.X, dy = l.Centro.Y - centro.Y;
                Assert.Equal(255, dx * frente.X + dy * frente.Y, 3);
                Assert.Equal(45, Math.Abs(dx * l.Direcao.X + dy * l.Direcao.Y), 3);
            });
        }

        [Fact]
        public void FaceCurtaNaoGeraLocal()
        {
            Assert.Empty(Gerador().Gerar(Fila530));
        }

        [Fact]
        public void FaceDoTamanhoDoShaftGeraUmLocal()
        {
            Assert.Equal(new[] { "4640 3850 4850 4150", "4850 3640 5150 3850", "4850 4150 5150 4360", "5150 3850 5360 4150" },
                Caixas(Gerador().Gerar(new DimensoesDoShaft(300, 210))));
        }

        [Fact]
        public void FaceLongaAndaDe250Em250()
        {
            GeradorDeCandidatos gerador = GeradorCom(Bloco("W1", CategoriaDoPrisma.ParedeEstrutural, 2000, 2000, 4000, 2150));
            IEnumerable<double> inicios = NoApoio(gerador.Gerar(Fila530), "W1").Where(l => l.Centro.Y < 2000)
                .Select(l => Math.Round(l.Retangulo.Min(p => p.X) - 2000, 3)).OrderBy(x => x);
            Assert.Equal(new double[] { 0, 250, 500, 750, 1000, 1250, 1470 }, inicios);
        }

        [Fact]
        public void RenteAParedeVizinha()
        {
            GeradorDeCandidatos gerador = GeradorCom(W1(), W2());
            LocalDeShaft[] locais = NaFaceNorteDaW1(gerador, Fila530);
            // sem os passos a menos de 250 mm das duas posições rentes à W2, em 1870 e 2550
            Assert.Equal(new double[] { 500, 720, 970, 1220, 1470, 1870, 2220, 2550, 2970, 3220, 3470, 3720, 3970 },
                locais.Select(BordaOeste));
            Assert.All(locais, l =>
            {
                if (BordaOeste(l) == 2220) AssertDescarte(MotivoDeDescarte.Obstruido, "W2", gerador.Verificar(l));
                else AssertLivre(gerador.Verificar(l));
            });
        }

        [Fact]
        public void DuasParedesComAMesmaBordaDaoUmaPosicaoSo()
        {
            GeradorDeCandidatos gerador = GeradorCom(W1(), W2(), Bloco("W4", CategoriaDoPrisma.ParedeLeve, 2450, 2150, 2550, 3000));
            Assert.Single(NaFaceNorteDaW1(gerador, Fila530), l => BordaOeste(l) == 2550);
        }

        [Fact]
        public void BordasQuaseIguaisDaoUmaPosicaoSo()
        {
            // a W5 é a W2 0,5 mm a leste: de cada par de posições fica a mais próxima do início da face, em x = 4500
            GeradorDeCandidatos gerador = GeradorCom(W1(), W2(), Bloco("W5", CategoriaDoPrisma.ParedeLeve, 2400.5, 2150, 2550.5, 5000));
            LocalDeShaft[] locais = NaFaceNorteDaW1(gerador, Fila530);
            Assert.Equal(new double[] { 500, 720, 970, 1220, 1470, 1870.5, 2220, 2550.5, 2970, 3220, 3470, 3720, 3970 },
                locais.Select(BordaOeste));
            Assert.All(locais, l =>
            {
                if (BordaOeste(l) == 2220) AssertDescarte(MotivoDeDescarte.Obstruido, "W2", gerador.Verificar(l));
                else AssertLivre(gerador.Verificar(l));
            });
        }

        [Fact]
        public void RenteAParedeNaPontaDaFace()
        {
            // a W4 encosta na ponta oeste da W1: a ponta já é rente e o passo em 720, a 220 mm dela, não serve para nada
            GeradorDeCandidatos gerador = GeradorCom(W1(), Bloco("W4", CategoriaDoPrisma.ParedeLeve, 350, 2000, 500, 5000));
            LocalDeShaft[] locais = NaFaceNorteDaW1(gerador, Fila530);
            Assert.Equal(new double[] { 500, 970, 1220, 1470, 1720, 1970, 2220, 2470, 2720, 2970, 3220, 3470, 3720, 3970 },
                locais.Select(BordaOeste));
            Assert.All(locais, l => AssertLivre(gerador.Verificar(l)));
        }

        [Fact]
        public void RenteAParedeQuaseParalela()
        {
            // a cunha sobe 105 mm em 2 m: entra na faixa onde chega a 0,9 mm da W1, que Verificar já conta como encostado
            GeradorDeCandidatos gerador = GeradorCom(W1(), Contorno("W2", CategoriaDoPrisma.ParedeLeve,
                new Ponto(2400, 2150, 0), new Ponto(4400, 2150, 0), new Ponto(4400, 2255, 0)));
            LocalDeShaft[] locais = NaFaceNorteDaW1(gerador, Fila530);
            double renteMm = Math.Round(2400 + 0.9 * 2000 / 105 - 530, 3); // 1887,143
            Assert.Equal(new[] { 500, 720, 970, 1220, 1470, renteMm },
                locais.Where(l => gerador.Verificar(l).Motivo == MotivoDeDescarte.Nenhum).Select(BordaOeste));
            LocalDeShaft[] depois = locais.Where(l => BordaOeste(l) > renteMm).ToArray();
            Assert.Equal(2220, BordaOeste(depois[0]));
            Assert.All(depois, l => AssertDescarte(MotivoDeDescarte.Obstruido, "W2", gerador.Verificar(l)));
        }

        [Fact]
        public void RenteAPilarQuaseEmbutido()
        {
            // o pilar sai 0,95 mm da face: Verificar descarta os locais sobre ele, então há um local rente de cada lado
            GeradorDeCandidatos gerador = GeradorCom(W1(), Bloco("P2", CategoriaDoPrisma.Pilar, 2000, 2000, 2300, 2150.95));
            LocalDeShaft[] vizinhos = NaFaceNorteDaW1(gerador, Fila530).Where(l => BordaOeste(l) > 1400 && BordaOeste(l) < 2400).ToArray();
            Assert.Equal(new double[] { 1470, 1720, 1970, 2300 }, vizinhos.Select(BordaOeste));
            Assert.All(vizinhos, l =>
            {
                if (BordaOeste(l) == 1470 || BordaOeste(l) == 2300) AssertLivre(gerador.Verificar(l));
                else AssertDescarte(MotivoDeDescarte.Obstruido, "P2", gerador.Verificar(l));
            });
        }

        [Fact]
        public void RenteAAreaQueCobreAPontaDaFace()
        {
            // a área passa da ponta oeste da W1, em 500, e só tem um lado na frente dela, em 1500
            var area = new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 2100, 1500, 2600));
            GeradorDeCandidatos gerador = Gerador(PredioFicticio.Com(W1()), areasSemShaft: new[] { area });
            LocalDeShaft[] locais = NaFaceNorteDaW1(gerador, Fila530);
            AssertLivre(gerador.Verificar(locais.Single(l => BordaOeste(l) == 1500)));
            Assert.All(locais.Where(l => BordaOeste(l) < 1500), l => AssertDescarte(MotivoDeDescarte.AreaSemShaft, null, gerador.Verificar(l)));
            Assert.Contains(1220, locais.Select(BordaOeste)); // dentro da área não há posição rente que tire este passo
        }

        [Fact]
        public void RenteAoFuroDaArea()
        {
            // a área cobre a face norte da W1 inteira, menos no furo, de 1500 a 2600: nele o shaft cabe de 1500 a 2070
            var area = new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 1900, 5000, 3000),
                new[] { PredioFicticio.Retangulo(1500, 2150, 2600, 2600) });
            GeradorDeCandidatos gerador = Gerador(PredioFicticio.Com(W1()), areasSemShaft: new[] { area });
            ILookup<MotivoDeDescarte, LocalDeShaft> locais = NaFaceNorteDaW1(gerador, Fila530).ToLookup(l => gerador.Verificar(l).Motivo);
            Assert.Equal(new double[] { 1500, 2070 }, locais[MotivoDeDescarte.Nenhum].Select(BordaOeste));
            Assert.Equal(new[] { MotivoDeDescarte.Nenhum, MotivoDeDescarte.AreaSemShaft }, locais.Select(g => g.Key).OrderBy(m => m));
        }

        [Fact]
        public void RenteAosDoisFurosDaArea()
        {
            // a área cobre a face norte da W1 inteira, menos nos furos, de 1500 a 2600 e de 3000 a 4100
            var area = new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 1900, 5000, 3000),
                new[] { PredioFicticio.Retangulo(1500, 2150, 2600, 2600), PredioFicticio.Retangulo(3000, 2150, 4100, 2600) });
            GeradorDeCandidatos gerador = Gerador(PredioFicticio.Com(W1()), areasSemShaft: new[] { area });
            Assert.Equal(new double[] { 1500, 2070, 3000, 3570 }, NaFaceNorteDaW1(gerador, Fila530)
                .Where(l => gerador.Verificar(l).Motivo == MotivoDeDescarte.Nenhum).Select(BordaOeste));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RenteAoBracoDoUQuePassaDaPontaDaFace(bool comoAreaSemShaft)
        {
            // o U abre para a W1 com um braço em x 3000 a 3150 e o outro 100 mm além da ponta leste dela, em 4500:
            // o que fica fora da face não ocupa o trecho livre entre o primeiro braço e a ponta
            var emU = new RegiaoEmPlanta(new[]
            {
                new Ponto(3000, 2150, 0), new Ponto(3150, 2150, 0), new Ponto(3150, 2850, 0), new Ponto(4600, 2850, 0),
                new Ponto(4600, 2150, 0), new Ponto(4750, 2150, 0), new Ponto(4750, 3000, 0), new Ponto(3000, 3000, 0),
            });
            GeradorDeCandidatos gerador = comoAreaSemShaft
                ? Gerador(PredioFicticio.Com(W1()), areasSemShaft: new[] { emU })
                : GeradorCom(W1(), new Prisma("W2", CategoriaDoPrisma.ParedeLeve, emU, 0, 3000));
            LocalDeShaft[] locais = NaFaceNorteDaW1(gerador, Fila530);
            Assert.Equal(new double[] { 500, 720, 970, 1220, 1470, 1720, 1970, 2220, 2470, 2720, 3150, 3470, 3720, 3970 },
                locais.Select(BordaOeste));
            Assert.All(locais.Where(l => BordaOeste(l) != 2720), l => AssertLivre(gerador.Verificar(l)));

            LocalDeShaft doClique = gerador.DoUsuario(new Ponto(3300, 2250, 0), Fila530);
            Assert.Equal("3150 2150 3680 2360", Caixa(doClique));
        }

        [Fact]
        public void RenteAParedeInclinada()
        {
            // a 45°, a parede sai da faixa do shaft mais longe do que entra: conta do primeiro ao último ponto nela,
            // e a faixa começa e acaba 0,1 mm antes do retângulo recuado
            GeradorDeCandidatos gerador = GeradorCom(W1(), Contorno("W3", CategoriaDoPrisma.ParedeLeve,
                new Ponto(2400, 2150, 0), new Ponto(2600, 2150, 0), new Ponto(3600, 3150, 0), new Ponto(3400, 3150, 0)));
            IEnumerable<double> livresVizinhos = NaFaceNorteDaW1(gerador, Fila530)
                .Where(l => gerador.Verificar(l).Motivo == MotivoDeDescarte.Nenhum).Select(BordaOeste).Where(x => x > 1800 && x < 2900);
            Assert.Equal(new[] { 2400.9 - 530, 2809.1 }, livresVizinhos);
        }

        [Fact]
        public void NichoEntrePilaresTemLocal()
        {
            // vão de 600 mm, de 1530 a 2130: cabem nele os locais com a borda oeste de 1530 a 1600
            GeradorDeCandidatos gerador = GeradorCom(W1(), PilarNaW1("P2", 1230), PilarNaW1("P3", 2130));
            LocalDeShaft[] noVao = NaFaceNorteDaW1(gerador, Fila530).Where(l => BordaOeste(l) >= 1530 && BordaOeste(l) <= 1600).ToArray();
            Assert.Equal(new double[] { 1530, 1600 }, noVao.Select(BordaOeste));
            Assert.All(noVao, l => AssertLivre(gerador.Verificar(l)));
        }

        [Fact]
        public void RenteAVigaDoPiso()
        {
            // a viga vai de 2000 a 2200; com um tubo de 110 no shaft de 530, ela avança (530 − 110) / 2 − 30 = 180 mm sob ele
            GeradorDeCandidatos gerador = GeradorCom(W1(), VigaDoPisoSobAW1());
            LocalDeShaft[] locais = NaFaceNorteDaW1(gerador, Fila530);
            Assert.Contains(2000 + 180 - 530, locais.Select(BordaOeste));
            Assert.Contains(2200 - 180, locais.Select(BordaOeste));
            Assert.All(locais, l => AssertLivre(gerador.Verificar(l)));
        }

        [Fact]
        public void VigaDoPisoQuePassa15mmDaFaceNaoDaPosicaoRente()
        {
            // as posições são as de uma viga que nem chega à face
            Assert.Equal(BordasComVigaAoLongoDaW1(-10), BordasComVigaAoLongoDaW1(15));
        }

        [Fact]
        public void VigaDoPisoQuePassa25mmDaFaceDaPosicaoRente()
        {
            double[] bordas = BordasComVigaAoLongoDaW1(25);
            Assert.Contains(2000 + 180 - 530, bordas);
            Assert.Contains(3000 - 180, bordas);
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.ParedeLeve, 60, 3000, true)]
        [InlineData(CategoriaDoPrisma.ParedeLeve, 61, 3000, false)]
        [InlineData(CategoriaDoPrisma.ParedeLeve, 60, 1100, true)] // a que não chega ao teto também só avisa
        [InlineData(CategoriaDoPrisma.ParedeEstrutural, 45, 3000, false)]
        public void ParedeLeveDeAte60mmSoAvisaENaoGeraLocal(CategoriaDoPrisma categoria, double espessuraMm, double topoMm, bool fina)
        {
            // a parede entra 10 mm no local do ambiente
            GeradorDeCandidatos gerador = GeradorCom(Bloco("W8", categoria, 2095, 500, 2095 + espessuraMm, 5000, 0, topoMm));
            VerificacaoDoLocal verificacao = NoAmbienteDe(gerador);
            if (fina) AssertLivre(verificacao); else AssertDescarte(MotivoDeDescarte.Obstruido, "W8", verificacao);
            Assert.Equal(fina ? new[] { Solto, SobreParedeFina } : new[] { Solto }, verificacao.Avisos);
            Assert.Equal(fina, !NoApoio(gerador.Gerar(Lado210), "W8").Any());
        }

        [Fact]
        public void EspessuraDaParedeContaNaPerpendicularAoLadoMaisLongo()
        {
            MotivoDeDescarte Sobre(params Ponto[] contorno) =>
                NoAmbienteDe(GeradorCom(Contorno("W8", CategoriaDoPrisma.ParedeLeve, contorno))).Motivo;
            double cos = Math.Cos(Math.PI / 6), sen = Math.Sin(Math.PI / 6);
            Ponto Girado(double x, double y) => new Ponto(2000 + x * cos - y * sen, 2000 + x * sen + y * cos, 0);

            // 60 mm, girada 30°
            Assert.Equal(MotivoDeDescarte.Nenhum, Sobre(Girado(-1500, -30), Girado(1500, -30), Girado(1500, 30), Girado(-1500, 30)));
            // 100 × 60 mm, com um vértice no meio de cada lado de 100: os pedaços de 50 não fazem o de 60 passar por maior
            Assert.Equal(MotivoDeDescarte.Nenhum, Sobre(new Ponto(1950, 1970, 0), new Ponto(2000, 1970, 0), new Ponto(2050, 1970, 0),
                new Ponto(2050, 2030, 0), new Ponto(2000, 2030, 0), new Ponto(1950, 2030, 0)));
            // em L, com braços de 45 mm: conta como grossa
            Assert.Equal(MotivoDeDescarte.Obstruido, Sobre(new Ponto(2000, 2000, 0), new Ponto(3000, 2000, 0), new Ponto(3000, 2045, 0),
                new Ponto(2045, 2045, 0), new Ponto(2045, 3000, 0), new Ponto(2000, 3000, 0)));
        }

        [Fact]
        public void ParedeFinaNaoDaPosicaoRente()
        {
            // a W8 chega de topo na face norte da W1
            double[] Bordas(params Prisma[] paredes) => NaFaceNorteDaW1(GeradorCom(paredes), Fila530).Select(BordaOeste).ToArray();
            Assert.Equal(Bordas(W1()), Bordas(W1(), Bloco("W8", CategoriaDoPrisma.ParedeLeve, 2400, 2150, 2445, 5000)));
        }

        [Fact]
        public void MuretaNaoGeraLocal()
        {
            GeradorDeCandidatos gerador = GeradorCom(Bloco("M1", CategoriaDoPrisma.ParedeEstrutural, 7000, 1000, 9000, 1150, 0, 1100));
            Assert.All(gerador.Gerar(Lado210), l => Assert.Equal("P1", l.Apoio));
        }

        [Fact]
        public void CliquePertoEncostaNaFace()
        {
            GeradorDeCandidatos gerador = Gerador();
            LocalDeShaft local = gerador.DoUsuario(new Ponto(5150 + 200 + 105, 4000, 0), Lado210);
            Assert.Equal("P1", local.Apoio);
            Assert.True(local.DoUsuario);
            Assert.Equal("5150 3895 5360 4105", Caixa(local));
            Assert.Contains(gerador.Gerar(Lado210), l => l.Face == local.Face && l.Centro.X > 5150);
            Assert.Empty(gerador.Verificar(local).Avisos);
        }

        [Fact]
        public void CliqueA301DaBordaFicaSolto()
        {
            Assert.Equal("P1", Gerador().DoUsuario(new Ponto(5150 + 300 + 105, 4000, 0), Lado210).Apoio);
            Assert.Null(Gerador().DoUsuario(new Ponto(5150 + 301 + 105, 4000, 0), Lado210).Apoio);
        }

        [Fact]
        public void CliquePertoDoCantoDeslizaParaCaber()
        {
            Assert.Equal("5150 3940 5360 4150", Caixa(Gerador().DoUsuario(new Ponto(5200, 4140, 0), Lado210)));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(17)]
        [InlineData(30)]
        [InlineData(45)]
        [InlineData(73)]
        public void CliqueEmFaceDoTamanhoDoShaftFicaRenteNoPilarGirado(double giroGraus)
        {
            // girada, a face de 300 mm mede uma fração a menos: continua a ser do tamanho do shaft
            double cos = Math.Cos(giroGraus * Math.PI / 180), sen = Math.Sin(giroGraus * Math.PI / 180);
            Ponto Girado(double x, double y) =>
                new Ponto(CentroDoPilar.X + x * cos - y * sen, CentroDoPilar.Y + x * sen + y * cos, 0);
            GeradorDeCandidatos gerador = GeradorCom(Contorno("P1", CategoriaDoPrisma.Pilar,
                Girado(-150, -150), Girado(150, -150), Girado(150, 150), Girado(-150, 150)));
            var daLarguraDaFace = new DimensoesDoShaft(300, 210);

            // a 40 mm do início da face sul e 60 mm para fora dela
            LocalDeShaft local = gerador.DoUsuario(Girado(-110, -210), daLarguraDaFace);

            LocalDeShaft gerado = gerador.Gerar(daLarguraDaFace).Single(l => l.Face == local.Face);
            Assert.Equal(gerado.Centro.X, local.Centro.X, 6);
            Assert.Equal(gerado.Centro.Y, local.Centro.Y, 6);
            Assert.Equal(255, (local.Centro.X - CentroDoPilar.X) * sen - (local.Centro.Y - CentroDoPilar.Y) * cos, 6);
            AssertLivre(gerador.Verificar(local));
        }

        [Fact]
        public void CliqueDentroDoPilarFicaPorFora()
        {
            GeradorDeCandidatos gerador = Gerador();
            LocalDeShaft local = gerador.DoUsuario(CentroDoPilar, Lado210);
            Assert.Equal("P1", local.Apoio);
            double dx = Math.Abs(local.Centro.X - CentroDoPilar.X), dy = Math.Abs(local.Centro.Y - CentroDoPilar.Y);
            Assert.Equal(255, Math.Max(dx, dy), 6); // encostado: 150 do pilar + 105 do shaft
            Assert.Equal(0, Math.Min(dx, dy), 6);
            AssertLivre(gerador.Verificar(local));
        }

        [Fact]
        public void CliqueDentroDaParedeFicaNaFaceMaisProxima()
        {
            // parede de 150 mm e shaft de 600 de profundidade: as duas faces ficam sob o retângulo do clique
            GeradorDeCandidatos gerador = GeradorCom(Bloco("W1", CategoriaDoPrisma.ParedeLeve, 2000, 2000, 4000, 2150));
            Assert.Equal("2895 2150 3105 2750", Caixa(gerador.DoUsuario(new Ponto(3000, 2250, 0), new DimensoesDoShaft(210, 600))));
            Assert.Equal("2895 1400 3105 2000", Caixa(gerador.DoUsuario(new Ponto(3000, 1900, 0), new DimensoesDoShaft(210, 600))));
        }

        [Fact]
        public void CliqueLongeFicaSolto()
        {
            GeradorDeCandidatos gerador = Gerador();
            var clique = new Ponto(5150 + 800, 4000, 0);
            LocalDeShaft local = gerador.DoUsuario(clique, Lado210);
            Assert.Null(local.Apoio);
            Assert.Equal(-1, local.Face);
            Assert.True(local.DoUsuario);
            Assert.Equal(clique, local.Centro);
            Assert.Equal("5845 3895 6055 4105", Caixa(local));
            VerificacaoDoLocal verificacao = gerador.Verificar(local);
            AssertLivre(verificacao);
            Assert.Equal(new[] { Solto }, verificacao.Avisos);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void PontoSoltoSegueAFaceMaisProxima(double giroGraus)
        {
            // só a parede, de 2000 × 150, girada em torno do centro dela; o clique fica a 800 mm da face norte
            double cos = Math.Cos(giroGraus * Math.PI / 180), sen = Math.Sin(giroGraus * Math.PI / 180);
            Ponto Girado(double x, double y) => new Ponto(5000 + x * cos - y * sen, 4000 + x * sen + y * cos, 0);
            Prisma parede = Contorno("W1", CategoriaDoPrisma.ParedeLeve,
                Girado(-1000, -75), Girado(1000, -75), Girado(1000, 75), Girado(-1000, 75));
            var predio = new PavimentoLido(0, 3150, PredioFicticio.Sem("P1").Elementos.Append(parede).ToList());
            Ponto clique = Girado(0, 75 + 800);

            LocalDeShaft local = Gerador(predio).DoUsuario(clique, Fila530);

            Assert.Null(local.Apoio);
            Assert.Equal(clique, local.Centro);
            Assert.Equal(1, Math.Abs(local.Direcao.X * cos + local.Direcao.Y * sen), 6); // a menos do sentido
        }

        [Fact]
        public void SemApoioOPontoSoltoSegueOEixoX()
        {
            LocalDeShaft local = Gerador(PredioFicticio.Sem("P1")).DoUsuario(NoAmbiente, Fila530);
            Assert.Null(local.Apoio);
            Assert.Equal(new Ponto(1, 0, 0), local.Direcao);
        }

        [Fact]
        public void CliqueAlemDaPontaDaFaceFicaSolto()
        {
            var comprido = new DimensoesDoShaft(1170, 210);
            // a 100 mm do plano da face norte: a borda do retângulo já passa dele
            Assert.Null(Gerador().DoUsuario(new Ponto(5150 + 500, 4150 + 100, 0), comprido).Apoio);
            // a 50 mm da ponta, encosta com o centro na ponta da face
            Assert.Equal("4565 4150 5735 4360", Caixa(Gerador().DoUsuario(new Ponto(5150 + 50, 4150 + 150, 0), comprido)));
        }

        [Theory]
        [InlineData(2620, 210, "2550 2150 2760 2360")]
        [InlineData(2620, 1170, "2550 2150 3720 2360")]
        [InlineData(2480, 210, "2550 2150 2760 2360")] // clique sobre a W2
        public void CliqueNoCantoEncostaNasDuasParedes(double x, double larguraMm, string caixa)
        {
            GeradorDeCandidatos gerador = GeradorCom(W1(), W2());
            LocalDeShaft local = gerador.DoUsuario(new Ponto(x, 2210, 0), new DimensoesDoShaft(larguraMm, 210));
            Assert.Equal("W1", local.Apoio);
            Assert.True(local.DoUsuario);
            Assert.Equal(caixa, Caixa(local));
            AssertLivre(gerador.Verificar(local));
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(3, false)]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(3, true)]
        public void CliqueNoCantoExatoUsaAFaceEmQueCabe(int primeiroCanto, bool horario)
        {
            // o canto nordeste da W1 pertence à face norte, de 4 m, e ao topo leste, de 150 mm
            Ponto[] cantos = PredioFicticio.Retangulo(500, 2000, 4500, 2150);
            if (horario) Array.Reverse(cantos);
            GeradorDeCandidatos gerador = GeradorCom(Contorno("W1", CategoriaDoPrisma.ParedeLeve,
                cantos.Skip(primeiroCanto).Concat(cantos.Take(primeiroCanto)).ToArray()));
            LocalDeShaft local = gerador.DoUsuario(new Ponto(4500, 2150, 0), new DimensoesDoShaft(1170, 210));
            Assert.Equal("3330 2150 4500 2360", Caixa(local));
            AssertLivre(gerador.Verificar(local));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(17)]
        [InlineData(45)]
        [InlineData(73)]
        [InlineData(200)]
        public void CliqueAlemDaPontaUsaAFaceDoSeuLado(double giroGraus)
        {
            // parede de 90 mm com o topo tapado: 50 mm além da ponta, as duas faces compridas ficam à mesma distância do
            // clique, e o giro põe ruído na conta. Dos cliques em 42 e 48, os dois lados estão à vista
            double cos = Math.Cos(giroGraus * Math.PI / 180), sen = Math.Sin(giroGraus * Math.PI / 180);
            Ponto Girado(double x, double y) => new Ponto(2500 + x * cos - y * sen, 4000 + x * sen + y * cos, 0);
            Prisma Girada(string referencia, CategoriaDoPrisma categoria, double x0, double y0, double x1, double y1) =>
                Contorno(referencia, categoria, Girado(x0, y0), Girado(x1, y0), Girado(x1, y1), Girado(x0, y1));
            GeradorDeCandidatos gerador = GeradorCom(Girada("W1", CategoriaDoPrisma.ParedeLeve, 0, 0, 1500, 90),
                Girada("M1", CategoriaDoPrisma.NaoClassificado, 1600, -300, 1900, 390));

            foreach ((double y, double yDoCentro) in new[] { (20.0, -105.0), (42.0, -105.0), (48.0, 195.0), (70.0, 195.0) })
            {
                LocalDeShaft local = gerador.DoUsuario(Girado(1550, y), Lado210);
                Ponto esperado = Girado(1395, yDoCentro);
                Assert.Equal(esperado.X, local.Centro.X, 6);
                Assert.Equal(esperado.Y, local.Centro.Y, 6);
                AssertLivre(gerador.Verificar(local));
            }
        }

        [Fact]
        public void ContornoDeMuitosLadosNaoFalha()
        {
            // vão redondo no eixo da W1 e pilar redondo no lugar do P1
            GeradorDeCandidatos gerador = GeradorCom(W1(),
                Contorno("J1", CategoriaDoPrisma.PortaOuJanela, Redondo(new Ponto(2500, 2075, 0))),
                Contorno("P1", CategoriaDoPrisma.Pilar, Redondo(CentroDoPilar)));
            AssertDescarte(MotivoDeDescarte.PortaOuJanela, "J1",
                gerador.Verificar(NaFaceNorteDaW1(gerador, Fila530).Single(l => BordaOeste(l) == 2220)));

            LocalDeShaft local = gerador.DoUsuario(new Ponto(CentroDoPilar.X + 150 + 50, CentroDoPilar.Y, 0), Lado210);
            Assert.Equal("P1", local.Apoio);
            AssertLivre(gerador.Verificar(local));
        }

        [Theory]
        [InlineData(150)]
        [InlineData(30)]
        public void PilarDeMuitosLadosTemFaceEmTodaAVolta(double raioMm)
        {
            // com 2.000 lados, cada corda tem menos de 0,5 mm e nenhum vértice passa de 0,1 mm da linha entre os vizinhos
            GeradorDeCandidatos gerador = GeradorCom(Contorno("P1", CategoriaDoPrisma.Pilar, Redondo(CentroDoPilar, 2000, raioMm)));
            for (int oitavo = 0; oitavo < 8; oitavo++)
            {
                LocalDeShaft local = gerador.DoUsuario(NoCirculo(CentroDoPilar, raioMm + 50, oitavo * Math.PI / 4), Lado210);
                Assert.Equal("P1", local.Apoio);
                AssertLivre(gerador.Verificar(local));
            }
        }

        [Fact]
        public void LascaNaoDerrubaOGerador()
        {
            // parede e porta com 0,05 mm de espessura: têm área para valer como região, mas sobram com dois cantos
            GeradorDeCandidatos gerador = GeradorCom(
                Contorno("W1", CategoriaDoPrisma.ParedeLeve, new Ponto(3000, 6000, 0), new Ponto(6000, 6000, 0), new Ponto(4500, 6000.05, 0)),
                Contorno("J1", CategoriaDoPrisma.PortaOuJanela, new Ponto(1000, 7000, 0), new Ponto(1900, 7000, 0), new Ponto(1500, 7000.05, 0)));
            Assert.NotEmpty(gerador.Gerar(Lado210));
        }

        [Fact]
        public void CantoQuaseRepetidoNaoDerrubaOGerador()
        {
            string[] Locais(Prisma pilar) => GeradorCom(pilar).Gerar(Lado210).Select(l => $"{l.Face}: {Caixa(l)}").ToArray();
            string[] doPilarLimpo = Locais(Bloco("P1", CategoriaDoPrisma.Pilar, 0, 0, 300, 600));
            Assert.Equal(10, doPilarLimpo.Length);
            Assert.Equal(doPilarLimpo, Locais(PilarComCantoQuaseRepetido()));
        }

        [Fact]
        public void MeuPontoNaoEncostaEmFaceDeMenosDeUmDecimo()
        {
            // o canto nordeste tem um chanfro de 0,07 mm, que a barriga de 0,08 mm da face leste não deixa sair do contorno
            GeradorDeCandidatos gerador = GeradorCom(Contorno("P1", CategoriaDoPrisma.Pilar,
                new Ponto(3000, 2000, 0), new Ponto(3300, 2000, 0), new Ponto(3300.08, 2300, 0), new Ponto(3300, 2599.95, 0),
                new Ponto(3299.95, 2600, 0), new Ponto(3000, 2600, 0)));
            LocalDeShaft local = gerador.DoUsuario(new Ponto(3450, 2700, 0), Lado210);
            Assert.Equal(0, local.Direcao.X, 6); // paralelo à face leste, e não a 45°
            Assert.Equal(1, local.Direcao.Y, 6);
            Assert.Equal("3300 2390 3510 2600", Caixa(local));
        }

        [Fact]
        public void MeuPontoEncostaNoChanfroDeDoisDecimos()
        {
            // o mesmo canto, com 0,2 mm em cada lado do chanfro: é face de verdade, e o clique sai a 45°
            GeradorDeCandidatos gerador = GeradorCom(Contorno("P1", CategoriaDoPrisma.Pilar,
                new Ponto(3000, 2000, 0), new Ponto(3300, 2000, 0), new Ponto(3300.08, 2300, 0), new Ponto(3300, 2599.8, 0),
                new Ponto(3299.8, 2600, 0), new Ponto(3000, 2600, 0)));
            LocalDeShaft local = gerador.DoUsuario(new Ponto(3450, 2700, 0), Lado210);
            Assert.Equal(-0.7071, local.Direcao.X, 4);
            Assert.Equal(0.7071, local.Direcao.Y, 4);
            Assert.Equal(3374.2, local.Centro.X, 1);
            Assert.Equal(2674.0, local.Centro.Y, 1);
        }

        [Theory]
        [InlineData(2620, 530, "2550 2150 3080 2360")]
        [InlineData(2700, 530, "2550 2150 3080 2360")]
        [InlineData(2620, 1170, "2550 2150 3720 2360")]
        public void CliqueNoCantoNaoAtravessaParedeEmAreaSemShaft(double x, double larguraMm, string caixa)
        {
            // o ambiente a oeste da W2 está marcado até o eixo dela: centrado no clique, o shaft pega a área antes da parede
            var area = new RegiaoEmPlanta(PredioFicticio.Retangulo(500, 2150, 2475, 5000));
            GeradorDeCandidatos gerador = Gerador(PredioFicticio.Com(W1(), W2()), areasSemShaft: new[] { area });
            LocalDeShaft local = gerador.DoUsuario(new Ponto(x, 2210, 0), new DimensoesDoShaft(larguraMm, 210));
            Assert.Equal(caixa, Caixa(local));
            AssertLivre(gerador.Verificar(local));
        }

        [Fact]
        public void CliqueLivreNaoDesliza()
        {
            // sobram 35 mm até a W2
            GeradorDeCandidatos gerador = GeradorCom(W1(), W2());
            LocalDeShaft local = gerador.DoUsuario(new Ponto(2690, 2210, 0), Lado210);
            Assert.Equal("2585 2150 2795 2360", Caixa(local));
            AssertLivre(gerador.Verificar(local));
        }

        [Fact]
        public void CliqueJuntoAPilarSalienteUsaAParede()
        {
            // o clique fica a 60 mm da lateral do pilar, de 200 mm, e a 100 mm da parede
            GeradorDeCandidatos gerador = GeradorCom(W1(), PilarNaW1("P2", 1230));
            LocalDeShaft local = gerador.DoUsuario(new Ponto(1590, 2250, 0), Fila530);
            Assert.Equal("W1", local.Apoio);
            Assert.Equal("1530 2150 2060 2360", Caixa(local));
            AssertLivre(gerador.Verificar(local));
        }

        [Theory]
        [InlineData(-600, 0, MotivoDeDescarte.VigaDoPiso)]
        [InlineData(1000, 1300, MotivoDeDescarte.Obstruido)] // no meio do pavimento
        public void CliqueSobreVigaNaoDesliza(double fundoMm, double topoMm, MotivoDeDescarte motivo)
        {
            GeradorDeCandidatos gerador = GeradorCom(W1(), Bloco("V9", CategoriaDoPrisma.Viga, 2000, 0, 2200, 8000, fundoMm, topoMm));
            LocalDeShaft local = gerador.DoUsuario(new Ponto(2100, 2210, 0), Fila530);
            Assert.Equal("1835 2150 2365 2360", Caixa(local));
            AssertDescarte(motivo, "V9", gerador.Verificar(local));
        }

        [Fact]
        public void VigaNoMeioDoPavimentoNaoDeslocaOClique()
        {
            // há lugar livre a leste da viga, ao alcance do clique: o shaft fica no clique, porque ela só impede a descida
            GeradorDeCandidatos gerador = GeradorCom(W1(), Bloco("V9", CategoriaDoPrisma.Viga, 2000, 0, 2200, 8000, 1000, 1300));
            LocalDeShaft local = gerador.DoUsuario(new Ponto(2300, 2210, 0), Fila530);
            Assert.Equal("2035 2150 2565 2360", Caixa(local));
            AssertLivre(gerador.Verificar(local)); // ela entra 165 mm sob o shaft e fica a 45 mm do tubo
        }

        [Fact]
        public void CliqueNaoAtravessaParede()
        {
            GeradorDeCandidatos gerador = GeradorCom(Contorno("W1", CategoriaDoPrisma.ParedeEstrutural, ParedeEmU));
            LocalDeShaft local = gerador.DoUsuario(new Ponto(3000, 2215, 0), Fila530); // entre os braços
            Assert.Equal("2735 2150 3265 2360", Caixa(local));
            AssertDescarte(MotivoDeDescarte.Obstruido, "W1", gerador.Verificar(local));
            // do lado de fora, a 215 mm do clique, o mesmo lugar está livre
            LocalDeShaft deFora = gerador.DoUsuario(new Ponto(3000, 1950, 0), Fila530);
            Assert.Equal("2735 1790 3265 2000", Caixa(deFora));
            AssertLivre(gerador.Verificar(deFora));
        }

        [Theory]
        [InlineData(false, 2600, 5000, "2070 2150 2600 2360")] // rente à área, ainda sobre o clique
        [InlineData(true, 2600, 5000, "2070 2150 2600 2360")]
        [InlineData(false, 2440, 2550, "2550 2150 3080 2360")] // a área cobre o clique: vale o lugar mais próximo fora dela
        public void MeuPontoPulaOLugarEmAreaSemShaft(bool comoEscada, double x0, double x1, string caixa)
        {
            GeradorDeCandidatos gerador = comoEscada
                ? GeradorCom(W1(), Bloco("E1", CategoriaDoPrisma.Escada, x0, 2150, x1, 3000))
                : Gerador(PredioFicticio.Com(W1()), areasSemShaft: new[] { new RegiaoEmPlanta(PredioFicticio.Retangulo(x0, 2150, x1, 3000)) });
            LocalDeShaft local = gerador.DoUsuario(new Ponto(2500, 2250, 0), Fila530);
            Assert.Equal(caixa, Caixa(local));
            AssertLivre(gerador.Verificar(local));
        }

        [Theory]
        [InlineData(1890, "W1", "2250 1800 2750 2000")] // entre as duas paredes: sobre a fina, e não do outro lado dela
        [InlineData(1830, "W8", "2250 1630 2750 1830")] // na face sul da fina: a borda do shaft também cobre o clique
        public void MeuPontoTentaAntesOsLugaresQueCobremOClique(double y, string apoio, string caixa)
        {
            GeradorDeCandidatos gerador = GeradorCom(W1(), FinaAoLadoDaW1());
            LocalDeShaft local = gerador.DoUsuario(new Ponto(2500, y, 0), new DimensoesDoShaft(500, 200));
            Assert.Equal(apoio, local.Apoio);
            Assert.Equal(caixa, Caixa(local));
            AssertLivre(gerador.Verificar(local));
            Assert.Equal(apoio == "W1" ? new[] { SobreParedeFina } : new string[0], gerador.Verificar(local).Avisos);
        }

        [Fact]
        public void SemLugarForaDaAreaMeuPontoFicaNoPrimeiroSemObstaculo()
        {
            var area = new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 5000, 3000));
            GeradorDeCandidatos gerador = Gerador(PredioFicticio.Com(W1(), FinaAoLadoDaW1()), areasSemShaft: new[] { area });
            LocalDeShaft local = gerador.DoUsuario(new Ponto(2500, 1890, 0), new DimensoesDoShaft(500, 200));
            Assert.Equal("2250 1630 2750 1830", Caixa(local)); // o que cobre o clique só tem a vez fora da área
            AssertDescarte(MotivoDeDescarte.AreaSemShaft, null, gerador.Verificar(local));
        }

        [Fact]
        public void ParedeFinaNaoEscondeOClique()
        {
            // junto à ponta da W1, o shaft desliza para caber, e a parede fina passa entre o clique e o centro dele
            GeradorDeCandidatos gerador = GeradorCom(W1(), Bloco("W8", CategoriaDoPrisma.ParedeLeve, 650, 2150, 695, 5000));
            LocalDeShaft local = gerador.DoUsuario(new Ponto(560, 2200, 0), Fila530);
            Assert.Equal("500 2150 1030 2360", Caixa(local));
            AssertLivre(gerador.Verificar(local));
            Assert.Equal(new[] { SobreParedeFina }, gerador.Verificar(local).Avisos);
        }

        [Fact]
        public void CliqueComCotaFicaEmPlanta()
        {
            LocalDeShaft local = Gerador().DoUsuario(new Ponto(5950, 4000, 2750), Lado210);
            Assert.Equal(new Ponto(5950, 4000, 0), local.Centro);
            Assert.All(local.Retangulo, canto => Assert.Equal(0, canto.Z));
        }

        [Fact]
        public void SemPrumadaNaoHaGerador()
        {
            ArgumentException erro = Assert.Throws<ArgumentException>(() => new GeradorDeCandidatos(PredioFicticio.Padrao(), null,
                comDestino: false, new RegiaoEmPlanta[0], new ShaftExistente[0], new PrumadaDeEntrada[0]));
            Assert.Equal("prumadas", erro.ParamName);
        }

        [Theory]
        [InlineData(SituacaoDoShaft.Aprovado)]
        [InlineData(SituacaoDoShaft.Sugerido)]
        public void ShaftExistenteRecusaRetanguloInvalido(SituacaoDoShaft situacao)
        {
            ArgumentException erro = Assert.Throws<ArgumentException>(() =>
                new ShaftExistente("SH-09", situacao, new[] { new Ponto(2050, 2050, 0), new Ponto(2400, 2400, 0) }));
            Assert.Contains("SH-09", erro.Message);
        }

        [Fact]
        public void MudarAListaRecebidaNaoMudaOsAvisos()
        {
            var avisos = new List<string> { Solto };
            var verificacao = new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, avisos);
            avisos.Clear();
            Assert.Equal(new[] { Solto }, verificacao.Avisos);
        }

        [Fact]
        public void DescartaForaDaLaje()
        {
            // fora das duas lajes, vale a do pavimento, que o shaft atravessa
            GeradorDeCandidatos gerador = Gerador();
            AssertDescarte(MotivoDeDescarte.ForaDaLaje, DoPavimento, gerador.Verificar(gerador.DoUsuario(new Ponto(50, 50, 0), Lado210)));
            AssertLivre(gerador.Verificar(gerador.DoUsuario(new Ponto(160, 160, 0), Lado210)));
        }

        [Fact]
        public void LadoDeForaDaFachadaEhForaDaLaje()
        {
            // a laje do piso vai até x = 10000; a do teto para em 8000, na face de fora da parede
            GeradorDeCandidatos gerador = GeradorCom(Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 8000, 8000, 3000, 3150),
                Bloco("W1", CategoriaDoPrisma.ParedeEstrutural, 7850, 2000, 8000, 4000));
            LocalDeShaft[] locais = NoApoio(gerador.Gerar(Lado210), "W1").ToArray();
            LocalDeShaft[] deFora = locais.Where(l => l.Centro.X > 8000).ToArray();
            LocalDeShaft[] deDentro = locais.Where(l => l.Centro.X < 7850).ToArray();
            Assert.Equal(9, deFora.Length);
            Assert.Equal(9, deDentro.Length);
            Assert.All(deFora, l => AssertDescarte(MotivoDeDescarte.ForaDaLaje, DoTeto, gerador.Verificar(l)));
            Assert.All(deDentro, l => AssertLivre(gerador.Verificar(l)));
        }

        [Fact]
        public void LajeDoPisoMenorQueADoTetoDeixaForaDaLaje()
        {
            // a laje do teto cobre o prédio inteiro; a do piso começa em x = 3000
            GeradorDeCandidatos gerador = GeradorCom(Bloco("L0", CategoriaDoPrisma.Laje, 3000, 0, 10000, 8000, -150, 0));
            AssertDescarte(MotivoDeDescarte.ForaDaLaje, DoPavimento, NoAmbienteDe(gerador));
            AssertLivre(gerador.Verificar(gerador.DoUsuario(new Ponto(4000, 2000, 0), Lado210)));
        }

        [Fact]
        public void ReentranciaMaisEstreitaQueOShaftEhForaDaLaje()
        {
            // recorte de 150 mm na laje do piso, do sul até y = 1960: os cantos e o centro do local ficam sobre a laje, e o
            // meio do lado sul, dentro do recorte, a mais de 50 mm da borda dele
            var laje = new Prisma("L0", CategoriaDoPrisma.Laje, new RegiaoEmPlanta(new[]
            {
                new Ponto(0, 0, 0), new Ponto(1925, 0, 0), new Ponto(1925, 1960, 0), new Ponto(2075, 1960, 0),
                new Ponto(2075, 0, 0), new Ponto(10000, 0, 0), new Ponto(10000, 8000, 0), new Ponto(0, 8000, 0),
            }), -150, 0);
            AssertDescarte(MotivoDeDescarte.ForaDaLaje, DoPavimento, NoAmbienteDe(GeradorCom(laje)));
        }

        [Fact]
        public void AberturaExistenteSoAvisa()
        {
            var lajeComFuro = new Prisma("L0", CategoriaDoPrisma.Laje, new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 10000, 8000),
                new[] { PredioFicticio.Retangulo(1500, 1500, 2000, 2000) }), -150, 0);
            VerificacaoDoLocal verificacao = NoAmbienteDe(GeradorCom(lajeComFuro));
            AssertLivre(verificacao);
            Assert.Equal(new[] { Abertura, Solto }, verificacao.Avisos);
        }

        /// <summary>O piso que pode ser laje, sem outra no lugar, é laje em tudo: aqui, na abertura e no contorno.</summary>
        [Fact]
        public void AberturaDaLajeSupostaTambemSoAvisa()
        {
            Prisma ComFuro(string referencia, double fundoMm) => new Prisma(referencia, CategoriaDoPrisma.LajeSuposta,
                new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 10000, 8000), new[] { PredioFicticio.Retangulo(1500, 1500, 2500, 2500) }),
                fundoMm, fundoMm + 150);
            VerificacaoDoLocal verificacao = NoAmbienteDe(GeradorCom(ComFuro("L0", -150), ComFuro("L1", 3000)));
            AssertLivre(verificacao);
            Assert.Equal(new[] { Abertura, Solto }, verificacao.Avisos);
        }

        [Theory]
        [InlineData("L0", -150, DoPavimento)]
        [InlineData("L1", 3000, DoTeto)]
        public void ParteForaDoContornoDaLajeSupostaEhForaDaLaje(string referencia, double fundoMm, string esperado)
        {
            // a laje começa em x = 2000, no meio do local
            GeradorDeCandidatos gerador = GeradorCom(
                Bloco(referencia, CategoriaDoPrisma.LajeSuposta, 2000, 0, 10000, 8000, fundoMm, fundoMm + 150));
            AssertDescarte(MotivoDeDescarte.ForaDaLaje, esperado, NoAmbienteDe(gerador));
        }

        [Fact]
        public void LajeEmPaineisNaoDescarta()
        {
            // o pilar fica no vão entre os painéis do teto, sob a viga
            GeradorDeCandidatos gerador = Gerador(PredioFicticio.LajeEmPaineis());
            IReadOnlyList<LocalDeShaft> locais = gerador.Gerar(Lado210);
            Assert.Equal(8, locais.Count);
            Assert.All(locais, l =>
            {
                AssertLivre(gerador.Verificar(l));
                Assert.Empty(gerador.Verificar(l).Avisos);
            });
        }

        [Fact]
        public void DescartaAreaSemShaft()
        {
            var area = new RegiaoEmPlanta(PredioFicticio.Retangulo(2100, 2100, 3000, 3000));
            AssertDescarte(MotivoDeDescarte.AreaSemShaft, null, NoAmbienteDe(Gerador(areasSemShaft: new[] { area })));
        }

        [Fact]
        public void AreaSemShaftEncostadaNaoDescarta()
        {
            var area = new RegiaoEmPlanta(PredioFicticio.Retangulo(2105, 1000, 3000, 3000));
            AssertLivre(NoAmbienteDe(Gerador(areasSemShaft: new[] { area })));
        }

        [Theory]
        [InlineData(210, 0, MotivoDeDescarte.AreaSemShaft)]
        [InlineData(210, 20, MotivoDeDescarte.Nenhum)]
        [InlineData(260, 20, MotivoDeDescarte.AreaSemShaft)] // o recuo não cresce com o shaft, ao contrário do avanço da viga
        public void ShaftEntraNaBordaDaVagaSoAteORecuoDela(double ladoMm, double recuoMm, MotivoDeDescarte motivo)
        {
            // o contorno da vaga já vem recuado; sem o recuo, o shaft de 210 entra 4 mm nela, e o de 260, 29
            var vaga = new RegiaoEmPlanta(PredioFicticio.Retangulo(2101 + recuoMm, 500 + recuoMm, 4601 - recuoMm, 5500 - recuoMm));
            Assert.Equal(motivo, NoAmbienteDe(Gerador(areasSemShaft: new[] { vaga }), new DimensoesDoShaft(ladoMm, ladoMm)).Motivo);
        }

        [Fact]
        public void EscadaContaComoAreaSemShaft()
        {
            Prisma DoNivel(double nivelMm) => Bloco("E1", CategoriaDoPrisma.Escada, 1900, 1900, 2100, 2100, nivelMm, nivelMm + 3000);
            AssertDescarte(MotivoDeDescarte.AreaSemShaft, "E1", NoAmbienteDe(GeradorCom(DoNivel(0))));
            AssertDescarte(MotivoDeDescarte.AreaSemShaft, "E1", NoAmbienteDe(Gerador(abaixo: Abaixo(DoNivel(-3150)))));
        }

        [Fact]
        public void EscadaQueEntra10mmDescarta()
        {
            AssertDescarte(MotivoDeDescarte.AreaSemShaft, "E1",
                NoAmbienteDe(GeradorCom(Bloco("E1", CategoriaDoPrisma.Escada, 2095, 1000, 3000, 3000))));
        }

        [Fact]
        public void DescartaObstruido()
        {
            AssertDescarte(MotivoDeDescarte.Obstruido, "W2",
                NoAmbienteDe(GeradorCom(Bloco("W2", CategoriaDoPrisma.ParedeLeve, 2050, 0, 2150, 8000))));
            // a mureta não serve de apoio, mas ocupa o lugar
            AssertDescarte(MotivoDeDescarte.Obstruido, "M1",
                NoAmbienteDe(GeradorCom(Bloco("M1", CategoriaDoPrisma.NaoClassificado, 2050, 0, 2150, 8000, 0, 1100))));
        }

        [Fact]
        public void PilarRenteAParedeNaoObstrui()
        {
            // a parede passa na face norte do pilar P1
            GeradorDeCandidatos gerador = GeradorCom(Bloco("W1", CategoriaDoPrisma.ParedeLeve, 3000, 4150, 7000, 4300));
            LocalDeShaft[] noPilar = NoApoio(gerador.Gerar(Lado210), "P1").ToArray();
            LocalDeShaft noCanto = noPilar.Single(l => Caixa(l) == "5150 3940 5360 4150"); // encostado no pilar e na parede
            AssertLivre(gerador.Verificar(noCanto));
            Assert.All(noPilar.Where(l => l.Centro.Y > 4150), l => AssertDescarte(MotivoDeDescarte.Obstruido, "W1", gerador.Verificar(l)));
        }

        [Fact]
        public void ApoioEmUObstrui()
        {
            GeradorDeCandidatos gerador = GeradorCom(Contorno("W1", CategoriaDoPrisma.ParedeEstrutural, ParedeEmU));
            LocalDeShaft[] locais = NoApoio(gerador.Gerar(Fila530), "W1").ToArray();
            LocalDeShaft[] entreOsBracos = locais.Where(l => l.Centro.Y > 2150 && l.Centro.Y < 2300).ToArray();
            Assert.Equal(14, entreOsBracos.Length);
            Assert.All(entreOsBracos, l => AssertDescarte(MotivoDeDescarte.Obstruido, "W1", gerador.Verificar(l)));
            Assert.Equal(14, locais.Length - entreOsBracos.Length);
            Assert.All(locais.Except(entreOsBracos), l => AssertLivre(gerador.Verificar(l)));
        }

        [Fact]
        public void AprovadoObstrui()
        {
            VerificacaoDoLocal verificacao = NoAmbienteDe(Gerador(existentes: new[] { Existente("SH-01", SituacaoDoShaft.Aprovado) }));
            AssertDescarte(MotivoDeDescarte.Obstruido, "SH-01", verificacao);
            Assert.Null(verificacao.JaInserido);
        }

        [Fact]
        public void AprovadoQueEntra10mmDescarta()
        {
            var aprovado = new ShaftExistente("SH-01", SituacaoDoShaft.Aprovado, PredioFicticio.Retangulo(2095, 1000, 3000, 3000));
            AssertDescarte(MotivoDeDescarte.Obstruido, "SH-01", NoAmbienteDe(Gerador(existentes: new[] { aprovado })));
        }

        [Fact]
        public void AprovadoNaoEhTratadoComoSugerido()
        {
            VerificacaoDoLocal verificacao = NoAmbienteDe(Gerador(existentes: new[] { NoMesmoLugar("SH-01", SituacaoDoShaft.Aprovado) }));
            AssertDescarte(MotivoDeDescarte.Obstruido, "SH-01", verificacao);
            Assert.Null(verificacao.JaInserido);
            Assert.Equal(new[] { Solto }, NoAmbienteDe(Gerador(existentes: new[] { Existente("SH-01", SituacaoDoShaft.Aprovado) })).Avisos);
        }

        [Fact]
        public void SugeridoMarcaJaInserido()
        {
            VerificacaoDoLocal verificacao = NoAmbienteDe(Gerador(existentes: new[] { NoMesmoLugar("SH-02", SituacaoDoShaft.Sugerido) }));
            AssertLivre(verificacao);
            Assert.Equal("SH-02", verificacao.JaInserido);
            Assert.Equal(new[] { Solto }, verificacao.Avisos);
        }

        [Theory]
        [InlineData(0.5, true)]
        [InlineData(2, false)]
        public void SugeridoAMenosDe1mmDoLocalEhOMesmoLugar(double deslocadoMm, bool mesmoLugar)
        {
            VerificacaoDoLocal verificacao =
                NoAmbienteDe(Gerador(existentes: new[] { NoMesmoLugar("SH-02", SituacaoDoShaft.Sugerido, deslocadoMm) }));
            AssertLivre(verificacao);
            Assert.Equal(mesmoLugar ? "SH-02" : null, verificacao.JaInserido);
            Assert.Equal(mesmoLugar ? new[] { Solto } : new[] { Solto, SobrepoeOutro }, verificacao.Avisos);
        }

        [Fact]
        public void SugeridoComUmCantoAMaisNaoEhOMesmoLugar()
        {
            var sugerido = new ShaftExistente("SH-02", SituacaoDoShaft.Sugerido, new[]
            {
                new Ponto(1895, 1895, 0), new Ponto(2105, 1895, 0), new Ponto(2105, 2105, 0), new Ponto(2000, 2400, 0),
                new Ponto(1895, 2105, 0),
            });
            VerificacaoDoLocal verificacao = NoAmbienteDe(Gerador(existentes: new[] { sugerido }));
            Assert.Null(verificacao.JaInserido);
            Assert.Equal(new[] { Solto, SobrepoeOutro }, verificacao.Avisos);
        }

        [Fact]
        public void DeDoisSugeridosNoMesmoLugarValeOPrimeiroDaLista()
        {
            // com os códigos fora de ordem: vale a ordem da lista recebida, e não a do código
            VerificacaoDoLocal verificacao = NoAmbienteDe(Gerador(existentes: new[]
                { NoMesmoLugar("SH-07", SituacaoDoShaft.Sugerido), NoMesmoLugar("SH-02", SituacaoDoShaft.Sugerido) }));
            Assert.Equal("SH-07", verificacao.JaInserido);
            Assert.Equal(new[] { Solto }, verificacao.Avisos);
        }

        [Fact]
        public void SugeridoQueSoSobrepoeAvisa()
        {
            VerificacaoDoLocal verificacao = NoAmbienteDe(Gerador(existentes: new[] { Existente("SH-02", SituacaoDoShaft.Sugerido) }));
            AssertLivre(verificacao);
            Assert.Null(verificacao.JaInserido);
            Assert.Equal(new[] { Solto, SobrepoeOutro }, verificacao.Avisos);

            // O código pode ter sido apagado na família.
            Assert.Contains("Sobrepõe um shaft sugerido. Se este local vale, marque o outro como Descartado.",
                NoAmbienteDe(Gerador(existentes: new[] { Existente("", SituacaoDoShaft.Sugerido) })).Avisos);
        }

        [Fact]
        public void SugeridoLongeNaoAvisa()
        {
            var longe = new ShaftExistente("SH-09", SituacaoDoShaft.Sugerido, PredioFicticio.Retangulo(7000, 7000, 7210, 7210));
            VerificacaoDoLocal verificacao = NoAmbienteDe(Gerador(existentes: new[] { longe }));
            Assert.Null(verificacao.JaInserido);
            Assert.Equal(new[] { Solto }, verificacao.Avisos);
        }

        [Fact]
        public void DescartadoEhIgnorado()
        {
            VerificacaoDoLocal verificacao = NoAmbienteDe(Gerador(existentes: new[] { Existente("SH-03", SituacaoDoShaft.Descartado) }));
            AssertLivre(verificacao);
            Assert.Null(verificacao.JaInserido);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DescartaPortaOuJanela(bool aoLongoDeY)
        {
            // a 599 mm, dos dois lados
            AssertDescarte(MotivoDeDescarte.PortaOuJanela, "J1", NoAmbienteDe(GeradorCom(Porta(2704, aoLongoDeY))));
            AssertDescarte(MotivoDeDescarte.PortaOuJanela, "J1", NoAmbienteDe(GeradorCom(Porta(1196, aoLongoDeY))));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PortaA601NaoDescarta(bool aoLongoDeY)
        {
            AssertLivre(NoAmbienteDe(GeradorCom(Porta(2706, aoLongoDeY))));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AoLadoDaPortaNaoDescarta(bool aoLongoDeY)
        {
            AssertLivre(NoAmbienteDe(GeradorCom(Vao(2110, 1950, 2910, 2050, aoLongoDeY))));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APontaDoVaoTambemDescarta(bool aoLongoDeY)
        {
            // o local só pega os últimos 5 mm da largura do vão: na análise de hoje, a frente não recua nas pontas
            AssertDescarte(MotivoDeDescarte.PortaOuJanela, "J1", NoAmbienteDe(GeradorCom(Vao(2100, 2200, 2900, 2300, aoLongoDeY))));
        }

        [Fact]
        public void VerticeAlinhadoNaoMudaAFrenteDoVao()
        {
            // janela de 200 × 150 mm a 500 mm do local, com o lado maior dividido em trechos de 50 mm
            Prisma janela = Contorno("J1", CategoriaDoPrisma.PortaOuJanela,
                new Ponto(1900, 2605, 0), new Ponto(1950, 2605, 0), new Ponto(2000, 2605, 0), new Ponto(2050, 2605, 0),
                new Ponto(2100, 2605, 0), new Ponto(2100, 2755, 0), new Ponto(2050, 2755, 0), new Ponto(2000, 2755, 0),
                new Ponto(1950, 2755, 0), new Ponto(1900, 2755, 0));
            AssertDescarte(MotivoDeDescarte.PortaOuJanela, "J1", NoAmbienteDe(GeradorCom(janela)));
        }

        [Fact]
        public void DescartaVigaDoPiso()
        {
            AssertDescarte(MotivoDeDescarte.VigaDoPiso, "V9", NoAmbienteDe(GeradorCom(VigaDoPiso(25))));
        }

        [Theory]
        [InlineData(20, MotivoDeDescarte.Nenhum)]
        [InlineData(21, MotivoDeDescarte.VigaDoPiso)]
        public void VigaDoPisoAte20mmNaoDescarta(double avancoMm, MotivoDeDescarte esperado)
        {
            Assert.Equal(esperado, NoAmbienteDe(GeradorCom(VigaDoPiso(avancoMm))).Motivo);
        }

        [Theory]
        [InlineData(500, 800, 21, MotivoDeDescarte.Obstruido)] // logo acima da faixa do piso
        [InlineData(1000, 1300, 21, MotivoDeDescarte.Obstruido)]
        [InlineData(1800, 2099, 21, MotivoDeDescarte.Obstruido)] // logo abaixo de 2/3 da altura, de onde ela é do teto
        [InlineData(1000, 1300, 20, MotivoDeDescarte.Nenhum)]
        public void VigaNoMeioDoPavimentoImpedeADescida(double fundoMm, double topoMm, double avancoMm, MotivoDeDescarte esperado)
        {
            // a de patamar ou de mezanino, que não é do piso nem do teto
            Prisma viga = Bloco("V5", CategoriaDoPrisma.Viga, 2105 - avancoMm, 0, 2300, 8000, fundoMm, topoMm);
            AssertDescarte(esperado, esperado == MotivoDeDescarte.Nenhum ? null : "V5", NoAmbienteDe(GeradorCom(viga)));
        }

        [Theory]
        [InlineData(1950, true)]
        [InlineData(2105, false)] // só encosta no shaft
        public void LajeNoMeioDoPavimentoAvisa(double inicioMm, bool avisa)
        {
            VerificacaoDoLocal verificacao =
                NoAmbienteDe(GeradorCom(Bloco("L5", CategoriaDoPrisma.Laje, inicioMm, 0, 4000, 8000, 1500, 1650)));
            AssertLivre(verificacao);
            Assert.Equal(avisa ? new[] { "Laje no meio do pavimento: L5. Combine o furo com a estrutura.", Solto } : new[] { Solto },
                verificacao.Avisos);
        }

        [Theory]
        [InlineData(15, MotivoDeDescarte.VigaDoPiso)]
        [InlineData(0, MotivoDeDescarte.VigaDoPiso)] // encostada, a 10 mm do tubo
        [InlineData(-19, MotivoDeDescarte.VigaDoPiso)]
        [InlineData(-20, MotivoDeDescarte.Nenhum)] // a 30 mm do tubo
        public void ShaftJustoNaoToleraVigaDoPiso(double avancoMm, MotivoDeDescarte esperado)
        {
            // profundidade 130 com tubo de 110: ele fica a (130 − 110) / 2 = 10 mm da borda norte do local, em 2065, e faltam 20 mm
            // para os 30 de folga
            GeradorDeCandidatos gerador = GeradorCom(Bloco("V9", CategoriaDoPrisma.Viga, 0, 2065 - avancoMm, 8000, 2300, -600, 0));
            Assert.Equal(esperado, NoAmbienteDe(gerador, new DimensoesDoShaft(210, 130)).Motivo);
        }

        [Theory]
        [InlineData(25, 210, MotivoDeDescarte.VigaDoPiso)]
        [InlineData(25, 300, MotivoDeDescarte.Nenhum)]
        [InlineData(65, 300, MotivoDeDescarte.Nenhum)]
        [InlineData(66, 300, MotivoDeDescarte.VigaDoPiso)]
        public void VigaDoPisoSobAParedePedeShaftMaisFundo(double passaDaFaceMm, double profundidadeMm, MotivoDeDescarte esperado)
        {
            // a viga acompanha a W1 e passa das duas faces dela: o shaft de 300 aceita (300 − 110) / 2 − 30 = 65 mm
            GeradorDeCandidatos gerador = GeradorCom(W1(),
                Bloco("V9", CategoriaDoPrisma.Viga, 0, 2000 - passaDaFaceMm, 10000, 2150 + passaDaFaceMm, -600, 0));
            LocalDeShaft[] locais = NaFaceNorteDaW1(gerador, new DimensoesDoShaft(210, profundidadeMm));
            Assert.NotEmpty(locais);
            Assert.All(locais, l => Assert.Equal(esperado, gerador.Verificar(l).Motivo));
        }

        [Theory]
        [InlineData(true, 115, MotivoDeDescarte.Nenhum)]
        [InlineData(true, 116, MotivoDeDescarte.VigaDoPiso)]
        [InlineData(false, -20, MotivoDeDescarte.Nenhum)]
        [InlineData(false, -19, MotivoDeDescarte.VigaDoPiso)]
        [InlineData(false, 5, MotivoDeDescarte.VigaDoPiso)]
        public void CadaDirecaoTemOSeuAvanco(bool pelaLargura, double avancoMm, MotivoDeDescarte esperado)
        {
            // shaft de 400 × 130, de 1800 a 2200 e de 1935 a 2065: o tubo fica a 145 mm da borda na largura, e a viga avança até
            // 115; na profundidade, a (130 − 110) / 2 = 10 mm, e ela fica a 20 mm da borda
            Prisma viga = pelaLargura
                ? Bloco("V9", CategoriaDoPrisma.Viga, 2200 - avancoMm, 0, 2400, 8000, -600, 0)
                : Bloco("V9", CategoriaDoPrisma.Viga, 0, 2065 - avancoMm, 8000, 2300, -600, 0);
            Assert.Equal(esperado, NoAmbienteDe(GeradorCom(viga), new DimensoesDoShaft(400, 130)).Motivo);
        }

        [Fact]
        public void DescartaEstruturaAbaixo()
        {
            AssertDescarte(MotivoDeDescarte.EstruturaAbaixo, "P7",
                NoAmbienteDe(Gerador(abaixo: Abaixo(Bloco("P7", CategoriaDoPrisma.Pilar, 1900, 1900, 2100, 2100, -3150, -150)))));
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Pilar, -300, 0)]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural, -450, 0)]
        [InlineData(CategoriaDoPrisma.NaoClassificado, -500, 0)]
        [InlineData(CategoriaDoPrisma.NaoClassificado, -400, -150)]
        public void DescartaEstruturaNaEspessuraDoPiso(CategoriaDoPrisma categoria, double fundoMm, double topoMm)
        {
            AssertDescarte(MotivoDeDescarte.EstruturaAbaixo, "X7", NoAmbienteDe(
                Gerador(abaixo: Abaixo(Bloco("X7", categoria, 1900, 1900, 2100, 2100, fundoMm, topoMm)))));
        }

        [Theory]
        [InlineData(false, MotivoDeDescarte.EstruturaAbaixo)] // a prumada continua descendo e bate nela
        [InlineData(true, MotivoDeDescarte.Nenhum)] // o tubo sai no entreforro, e a rota é que passa por ela
        public void VigaDoPavimentoDeBaixoSoDescartaSemDestino(bool comDestino, MotivoDeDescarte esperado)
        {
            Prisma viga = Bloco("V7", CategoriaDoPrisma.Viga, 1900, 0, 2100, 8000, -2300, -2000);
            Assert.Equal(esperado, NoAmbienteDe(Gerador(abaixo: Abaixo(viga), comDestino: comDestino)).Motivo);
        }

        [Theory]
        [InlineData(20, MotivoDeDescarte.Nenhum)]
        [InlineData(21, MotivoDeDescarte.EstruturaAbaixo)]
        public void EstruturaAbaixoAte20mmNaoDescarta(double avancoMm, MotivoDeDescarte esperado)
        {
            Prisma parede = Bloco("W7", CategoriaDoPrisma.ParedeEstrutural, 2105 - avancoMm, 0, 2300, 8000, -3150, -150);
            Assert.Equal(esperado, NoAmbienteDe(Gerador(abaixo: Abaixo(parede))).Motivo);
        }

        [Fact]
        public void ParedeLeveAbaixoSoAvisa()
        {
            VerificacaoDoLocal verificacao =
                NoAmbienteDe(Gerador(abaixo: Abaixo(Bloco("W9", CategoriaDoPrisma.ParedeLeve, 1950, 0, 2050, 8000, -3150, -150))));
            AssertLivre(verificacao);
            Assert.Equal(new[] { ParedeEmbaixo, Solto }, verificacao.Avisos);
        }

        [Theory]
        [InlineData(15, false)]
        [InlineData(25, true)]
        public void ParedeLeveAbaixoAte20mmNaoAvisa(double avancoMm, bool avisa)
        {
            Prisma parede = Bloco("W9", CategoriaDoPrisma.ParedeLeve, 2105 - avancoMm, 0, 2300, 8000, -3150, -150);
            Assert.Equal(avisa, NoAmbienteDe(Gerador(abaixo: Abaixo(parede))).Avisos.Contains(ParedeEmbaixo));
        }

        [Theory]
        [InlineData(5355, 4000, false, true, false)] // borda a 100 mm do pilar, na largura
        [InlineData(5356, 4000, false, true, true)]
        [InlineData(5000, 4355, false, true, false)] // e na profundidade
        [InlineData(5000, 4356, false, true, true)]
        [InlineData(5356, 4000, true, true, false)] // com destino, a prumada não continua descendo ali
        [InlineData(5356, 4000, false, false, false)] // sem pavimento de baixo lido, não se sabe
        public void SemApoioAte100mmEmbaixoSoAvisa(double x, double y, bool comDestino, bool comPavimentoDeBaixo, bool avisa)
        {
            // o pilar só existe no pavimento de baixo, e vai até x = 5150 e y = 4150
            PavimentoLido abaixo = comPavimentoDeBaixo
                ? Abaixo(Bloco("P1", CategoriaDoPrisma.Pilar, 4850, 3850, 5150, 4150, -3150, -150)) : null;
            GeradorDeCandidatos gerador = Gerador(PredioFicticio.Sem("P1"), abaixo, comDestino: comDestino);

            VerificacaoDoLocal verificacao = gerador.Verificar(gerador.DoUsuario(new Ponto(x, y, 0), Lado210));

            AssertLivre(verificacao);
            Assert.Equal(avisa ? new[] { Solto, SemApoioEmbaixo } : new[] { Solto }, verificacao.Avisos);
        }

        [Fact]
        public void ParedeBaixaEmbaixoNaoContaComoApoio()
        {
            // a parede para em 1150 mm, antes de 2/3 da altura do pavimento de baixo
            Prisma baixa = Bloco("W9", CategoriaDoPrisma.ParedeLeve, 2205, 0, 2355, 8000, -3150, -2000);
            Assert.Contains(SemApoioEmbaixo, NoAmbienteDe(Gerador(abaixo: Abaixo(baixa))).Avisos);
        }

        [Fact]
        public void ParedeFinaEmbaixoContaComoApoio()
        {
            Prisma fina = Bloco("W9", CategoriaDoPrisma.ParedeLeve, 2205, 0, 2250, 8000, -3150, -150);
            Assert.DoesNotContain(SemApoioEmbaixo, NoAmbienteDe(Gerador(abaixo: Abaixo(fina))).Avisos);
        }

        [Theory]
        [InlineData(MotivoDeDescarte.ForaDaLaje, MotivoDeDescarte.AreaSemShaft)]
        [InlineData(MotivoDeDescarte.AreaSemShaft, MotivoDeDescarte.Obstruido)]
        [InlineData(MotivoDeDescarte.Obstruido, MotivoDeDescarte.PortaOuJanela)]
        [InlineData(MotivoDeDescarte.PortaOuJanela, MotivoDeDescarte.VigaDoPiso)]
        [InlineData(MotivoDeDescarte.VigaDoPiso, MotivoDeDescarte.EstruturaAbaixo)]
        public void ValeOPrimeiroMotivoNaOrdem(MotivoDeDescarte primeiro, MotivoDeDescarte segundo)
        {
            // cada motivo com a sua causa sobre o local do ambiente
            MotivoDeDescarte Com(params MotivoDeDescarte[] motivos)
            {
                var causas = new Dictionary<MotivoDeDescarte, Prisma>
                {
                    [MotivoDeDescarte.ForaDaLaje] = Bloco("L0", CategoriaDoPrisma.Laje, 3000, 0, 10000, 8000, -150, 0),
                    [MotivoDeDescarte.Obstruido] = Bloco("W2", CategoriaDoPrisma.ParedeLeve, 2050, 0, 2150, 8000),
                    [MotivoDeDescarte.PortaOuJanela] = Porta(2200),
                    [MotivoDeDescarte.VigaDoPiso] = VigaDoPiso(100),
                };
                return NoAmbienteDe(Gerador(
                    PredioFicticio.Com(motivos.Where(causas.ContainsKey).Select(m => causas[m]).ToArray()),
                    motivos.Contains(MotivoDeDescarte.EstruturaAbaixo)
                        ? Abaixo(Bloco("P7", CategoriaDoPrisma.Pilar, 1900, 1900, 2100, 2100, -3150, -150)) : null,
                    motivos.Contains(MotivoDeDescarte.AreaSemShaft)
                        ? new[] { new RegiaoEmPlanta(PredioFicticio.Retangulo(2100, 2100, 3000, 3000)) } : null)).Motivo;
            }

            Assert.Equal(segundo, Com(segundo));
            Assert.Equal(primeiro, Com(primeiro, segundo));
        }

        [Fact]
        public void SemPavimentoAbaixoNaoFalha()
        {
            GeradorDeCandidatos gerador = Gerador(abaixo: null);
            AssertLivre(NoAmbienteDe(gerador));
            Assert.All(gerador.Gerar(Lado210), l => AssertLivre(gerador.Verificar(l)));
        }
    }
}
