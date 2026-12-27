using System.Linq;
using System.Threading.Tasks;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    [Collection(EstudoDeReferenciaTests.ForaDoTesteDeDesempenho)]
    public sealed class AlturasDoPavimentoTests
    {
        [Fact]
        public void AlcanceMaiorQueAMargemEForroVizinhoEmOutraCelula()
        {
            var forros = Enumerable.Range(0, 12).Select(i => Forro($"F{i}", 3000 * i, 3000 * i + 200, 2450 + 10 * i));
            var pavimento = new PavimentoLido(0, 3150, forros.ToList());
            var alturas = Ler(pavimento);
            Assert.True(pavimento.SobOTeto(Em(-300)));
            Assert.False(pavimento.SobOTeto(Em(-1500)));
            AssertMedida(2500, OrigemDaMedida.Lida, alturas.TopoDoForro(Em(-300)));
            AssertMedida(2510, OrigemDaMedida.Lida, alturas.TopoDoForro(Em(0), 3000.01));
            Assert.Equal(OrigemDaMedida.Ausente, alturas.TopoDoForro(Em(1500)).Origem);
        }

        [Fact]
        public void LajeNaOutraCelulaContaAteMilMilimetros()
        {
            var lajes = Enumerable.Range(0, 12).Select(i => PredioFicticio.Bloco($"L{i}", CategoriaDoPrisma.Laje,
                3000 * i, 0, 3000 * i + 200, 1000, 3000 - 10 * i, 3150));
            var alturas = Ler(new PavimentoLido(0, 3150, lajes.ToList()));
            AssertMedida(3000, OrigemDaMedida.Lida, alturas.FundoDaLaje(Em(-1000, 500)));
            Assert.Equal(OrigemDaMedida.Ausente, alturas.FundoDaLaje(Em(-1000.01, 500)).Origem);
            AssertMedida(2990, OrigemDaMedida.Lida, alturas.FundoDaLaje(Em(0, 500), 3000.01));
        }

        private static AlturasDoPavimento Ler(PavimentoLido pavimento) => new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma);

        private static AlturasDoPavimento Informar(PavimentoLido pavimento, double? peDireitoMm = null, double? alturaAteALajeMm = null,
            bool peDireitoEmTodoOPavimento = false, bool lajeEmTodoOPavimento = false) => new AlturasDoPavimento(pavimento,
            new AlturasInformadas(peDireitoMm, alturaAteALajeMm, peDireitoEmTodoOPavimento, lajeEmTodoOPavimento));

        private static Ponto Em(double x, double y = 1000) => new Ponto(x, y, 0);

        private static Prisma Forro(string referencia, double x0, double x1, double fundoMm) =>
            PredioFicticio.Bloco(referencia, CategoriaDoPrisma.Forro, x0, 0, x1, 8000, fundoMm, fundoMm + 50);

        /// <summary>Forro do prédio inteiro com um vão quadrado, a partir de (inicioMm, inicioMm).</summary>
        private static Prisma ForroComVao(double inicioMm, double ladoMm) => new Prisma("F1", CategoriaDoPrisma.Forro,
            new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 10000, 8000),
                new[] { PredioFicticio.Retangulo(inicioMm, inicioMm, inicioMm + ladoMm, inicioMm + ladoMm) }), 2500, 2550);

        /// <summary>Pavimento no nível 6300. O piso acabado fica 20 mm abaixo do nível até x = 5000, com um piso de 2 mm no box, e
        /// não existe daí em diante. A viga cruza o box.</summary>
        private static PavimentoLido ComPisoRebaixado() => new PavimentoLido(6300, 9450, new[]
        {
            PredioFicticio.Bloco("A1", CategoriaDoPrisma.Piso, 0, 0, 5000, 8000, 6230, 6280),
            PredioFicticio.Bloco("A2", CategoriaDoPrisma.Piso, 1000, 2000, 2000, 3000, 6280, 6282),
            PredioFicticio.Bloco("F0", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 5650, 5700), // do pavimento de baixo
            PredioFicticio.Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 8800, 8850),
            PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 10000, 8000, 9300, 9450),
            PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 500, 2400, 2500, 2600, 9100, 9450),
        });

        private static void AssertMedida(double valorMm, OrigemDaMedida origem, MedidaDeAltura medida)
        {
            Assert.Equal(origem, medida.Origem);
            Assert.Equal(valorMm, medida.ValorMm, 3);
        }

        private static void AssertFaixa(double minimoMm, double maximoMm, OrigemDaMedida origem, FaixaDeAltura faixa)
        {
            Assert.Equal(origem, faixa.Origem);
            Assert.Equal(minimoMm, faixa.MinimoMm, 3);
            Assert.Equal(maximoMm, faixa.MaximoMm, 3);
        }

        [Fact]
        public void LeEntreforroEPeDireito()
        {
            AlturasDoPavimento a = Ler(PredioFicticio.Padrao());
            AssertFaixa(450, 450, OrigemDaMedida.Lida, a.Entreforro);
            AssertFaixa(2500, 2500, OrigemDaMedida.Lida, a.PeDireito);
            AssertFaixa(3000, 3000, OrigemDaMedida.Lida, a.AlturaLivreAteALaje);
            Assert.False(a.FaltaPeDireito);
            Assert.False(a.FaltaAlturaAteALaje);
            Assert.Empty(a.Avisos);
        }

        [Fact]
        public void SemForroPedePeDireito()
        {
            AlturasDoPavimento a = Ler(PredioFicticio.SemForro());
            Assert.True(a.FaltaPeDireito);
            Assert.Empty(a.Avisos);
            AssertFaixa(3000, 3000, OrigemDaMedida.Lida, a.AlturaLivreAteALaje);
            Assert.Null(a.PeDireito);
            Assert.Null(a.Entreforro);
            AlturasDoPavimento soLaje = Informar(PredioFicticio.SemForro(), alturaAteALajeMm: 2900);
            Assert.True(soLaje.FaltaPeDireito);
            Assert.Null(soLaje.Entreforro);
        }

        [Fact]
        public void InformadoPreencheSoOQueFalta()
        {
            AlturasDoPavimento a = Informar(PredioFicticio.Com(Forro("F1", 0, 5000, 2500)), peDireitoMm: 2600);
            AssertMedida(2550, OrigemDaMedida.Lida, a.TopoDoForro(Em(2000)));
            AssertMedida(2650, OrigemDaMedida.Informada, a.TopoDoForro(Em(8000)));
            AssertFaixa(2500, 2600, OrigemDaMedida.Informada, a.PeDireito);
            AssertFaixa(350, 450, OrigemDaMedida.Informada, a.Entreforro);
            Assert.False(a.FaltaPeDireito);
        }

        [Fact]
        public void InformadoVenceEmTodoOPavimento()
        {
            AlturasDoPavimento soPeDireito = Informar(PredioFicticio.Padrao(), peDireitoMm: 2600, peDireitoEmTodoOPavimento: true);
            AssertMedida(2650, OrigemDaMedida.Informada, soPeDireito.TopoDoForro(Em(2000)));
            AssertMedida(3000, OrigemDaMedida.Lida, soPeDireito.FundoDaLaje(Em(2000)));

            AlturasDoPavimento soLaje = Informar(PredioFicticio.Padrao(), alturaAteALajeMm: 2900, lajeEmTodoOPavimento: true);
            AssertMedida(2550, OrigemDaMedida.Lida, soLaje.TopoDoForro(Em(2000)));
            AssertMedida(2900, OrigemDaMedida.Informada, soLaje.FundoDaLaje(Em(2000)));
        }

        [Fact]
        public void PeDireitoEmTodoOPavimentoNaoTrocaALajeLida()
        {
            PavimentoLido comRebaixo = PredioFicticio.Com(
                PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 5000, 8000, 3000, 3150),
                PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, 5000, 0, 10000, 8000, 2800, 3150));

            AlturasDoPavimento a = Informar(comRebaixo, peDireitoMm: 2600, alturaAteALajeMm: 3000,
                peDireitoEmTodoOPavimento: true);

            AssertMedida(2650, OrigemDaMedida.Informada, a.TopoDoForro(Em(8000)));
            AssertMedida(2800, OrigemDaMedida.Lida, a.FundoDaLaje(Em(8000)));
        }

        [Fact]
        public void OpcaoDaLajeNaoTrocaOPeDireitoLido()
        {
            AssertFaixa(2500, 2500, OrigemDaMedida.Lida,
                Informar(PredioFicticio.Padrao(), peDireitoMm: 2600, lajeEmTodoOPavimento: true).PeDireito);
            AssertFaixa(2600, 2600, OrigemDaMedida.Informada,
                Informar(PredioFicticio.Padrao(), peDireitoMm: 2600, peDireitoEmTodoOPavimento: true).PeDireito);
        }

        [Fact]
        public void OpcaoMarcadaSemValorNaoApagaALeitura()
        {
            AlturasDoPavimento a = Informar(PredioFicticio.Padrao(), peDireitoEmTodoOPavimento: true, lajeEmTodoOPavimento: true);
            AssertMedida(2550, OrigemDaMedida.Lida, a.TopoDoForro(Em(2000)));
            AssertMedida(3000, OrigemDaMedida.Lida, a.FundoDaLaje(Em(2000)));
        }

        [Fact]
        public void SobParedeUsaOForroVizinho()
        {
            AlturasDoPavimento a = Ler(PredioFicticio.Com(Forro("F1", 0, 4675, 2500), Forro("F2", 4825, 10000, 2500),
                PredioFicticio.Bloco("X1", CategoriaDoPrisma.ParedeLeve, 4675, 0, 4825, 8000, 0, 3000)));
            AssertMedida(2550, OrigemDaMedida.Lida, a.TopoDoForro(Em(4750)));
            Assert.False(a.FaltaPeDireito);
        }

        [Fact]
        public void EntreForrosDiferentesValeOMaisProximo()
        {
            // O mais longe vem antes na lista. No meio do vão, as distâncias só diferem no arredondamento, e vale o mais alto.
            AlturasDoPavimento a = Ler(PredioFicticio.Com(Forro("F2", 0, 4675.1, 2300), Forro("F1", 4825.3, 10000, 2500)));
            AssertMedida(2350, OrigemDaMedida.Lida, a.TopoDoForro(Em(4700)));
            AssertMedida(2550, OrigemDaMedida.Lida, a.TopoDoForro(Em(4750.2)));
        }

        [Fact]
        public void ForrosSobrepostosSeparamRotaEPeDireito()
        {
            AlturasDoPavimento a = Ler(PredioFicticio.Com(Forro("F1", 0, 10000, 2500), Forro("F2", 5000, 10000, 2300)));
            AssertMedida(2550, OrigemDaMedida.Lida, a.TopoDoForro(Em(8000)));
            AssertFaixa(2300, 2500, OrigemDaMedida.Lida, a.PeDireito);
        }

        [Fact]
        public void NaAberturaUsaALajeProxima()
        {
            AlturasDoPavimento a = Ler(PredioFicticio.Com(PredioFicticio.LajeComFuro()));
            AssertMedida(3000, OrigemDaMedida.Lida, a.FundoDaLaje(Em(1500, 1500)));
        }

        [Fact]
        public void LongeDaLajeFicaAusente()
        {
            PavimentoLido furoDeTresMetros = PredioFicticio.Com(PredioFicticio.LajeComFuro(3000));
            Assert.Equal(OrigemDaMedida.Ausente, Ler(furoDeTresMetros).FundoDaLaje(Em(2500, 2500)).Origem);
            AssertMedida(2900, OrigemDaMedida.Informada, Informar(furoDeTresMetros, alturaAteALajeMm: 2900).FundoDaLaje(Em(2500, 2500)));
        }

        [Fact]
        public void VizinhoValeAteOLimite()
        {
            AlturasDoPavimento a = Ler(PredioFicticio.Com(Forro("F1", 5000, 10000, 2500), PredioFicticio.LajeComFuro(3000)));
            AssertMedida(2550, OrigemDaMedida.Lida, a.TopoDoForro(Em(4700)));
            Assert.Equal(OrigemDaMedida.Ausente, a.TopoDoForro(Em(4699)).Origem);
            AssertMedida(3000, OrigemDaMedida.Lida, a.FundoDaLaje(Em(2000, 2500)));
            Assert.Equal(OrigemDaMedida.Ausente, a.FundoDaLaje(Em(2001, 2500)).Origem);
        }

        /// <summary>O forro lido, com o topo em 2550, acaba em x = 5000. O informado tem 50 mm de espessura, e o tubo a 50 mm do lido
        /// ainda o alcança.</summary>
        [Theory]
        [InlineData(2550, 2600, OrigemDaMedida.Informada)]
        [InlineData(2450, 2550, OrigemDaMedida.Lida)]
        public void NaBordaDoForroLidoValeOMaisAltoDosDois(double peDireitoMm, double topoMm, OrigemDaMedida origem)
        {
            AlturasDoPavimento a = Informar(PredioFicticio.Com(Forro("F1", 0, 5000, 2500)), peDireitoMm);
            AssertMedida(topoMm, origem, a.TopoDoForro(Em(5050), 85));
            AssertMedida(peDireitoMm + 50, OrigemDaMedida.Informada, a.TopoDoForro(Em(5050)));
        }

        [Fact]
        public void PeDireitoDaFaixaEstreitaSemForroEhOInformado()
        {
            // A última amostra, em x = 9750, fica a 50 mm do forro lido.
            AssertFaixa(2500, 2600, OrigemDaMedida.Informada,
                Informar(PredioFicticio.Com(Forro("F1", 0, 9700, 2500)), peDireitoMm: 2600).PeDireito);
        }

        [Fact]
        public void AlcanceEnxergaODegrauDaLaje()
        {
            AlturasDoPavimento a = Ler(PredioFicticio.Com(
                PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 4000, 8000, 3000, 3150),
                PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, 4000, 0, 10000, 8000, 2800, 3150)));
            AssertMedida(3000, OrigemDaMedida.Lida, a.FundoDaLaje(Em(3950)));
            AssertMedida(3000, OrigemDaMedida.Lida, a.FundoDaLaje(Em(3950), 50));
            AssertMedida(2800, OrigemDaMedida.Lida, a.FundoDaLaje(Em(3950), 85));
        }

        [Fact]
        public void AlcanceEnxergaODegrauDoForro()
        {
            AlturasDoPavimento a = Ler(PredioFicticio.Com(Forro("F1", 0, 4000, 2300), Forro("F2", 4000, 10000, 2500)));
            AssertMedida(2350, OrigemDaMedida.Lida, a.TopoDoForro(Em(3950)));
            AssertMedida(2550, OrigemDaMedida.Lida, a.TopoDoForro(Em(3950), 85));
        }

        [Fact]
        public void AlturaSobVigaMostraAFaixa()
        {
            Assert.Null(Ler(PredioFicticio.Padrao()).AlturaSobViga);
            // A última é viga do piso e não conta.
            AlturasDoPavimento a = Ler(PredioFicticio.ComVigas((2600, 3150), (2800, 3150), (-500, 0)));
            AssertFaixa(2600, 2800, OrigemDaMedida.Lida, a.AlturaSobViga);
        }

        [Fact]
        public void SemLajeUsaAAlturaInformada()
        {
            AlturasDoPavimento informada = Informar(PredioFicticio.SemLajeDoTeto(), alturaAteALajeMm: 2900);
            AssertMedida(2900, OrigemDaMedida.Informada, informada.FundoDaLaje(Em(2000)));
            AssertFaixa(2900, 2900, OrigemDaMedida.Informada, informada.AlturaLivreAteALaje);
            AssertFaixa(350, 350, OrigemDaMedida.Informada, informada.Entreforro);
            Assert.False(informada.FaltaAlturaAteALaje);

            AlturasDoPavimento nadaInformado = Ler(PredioFicticio.SemLajeDoTeto());
            Assert.True(nadaInformado.FaltaAlturaAteALaje);
            Assert.Null(nadaInformado.AlturaLivreAteALaje);
            Assert.Null(nadaInformado.Entreforro);
            AssertFaixa(2500, 2500, OrigemDaMedida.Lida, nadaInformado.PeDireito);
        }

        [Fact]
        public void SemPisoAcabadoAdotaONivel()
        {
            AlturasDoPavimento a = Ler(PredioFicticio.SemPiso());
            AssertMedida(0, OrigemDaMedida.Lida, a.PisoAcabado(Em(2000)));
            Assert.Single(a.Avisos);
            Assert.False(a.FaltaPeDireito);
        }

        [Fact]
        public void PisoAcabadoMudaDentroDoPavimento()
        {
            AlturasDoPavimento a = Ler(ComPisoRebaixado());
            AssertMedida(6280, OrigemDaMedida.Lida, a.PisoAcabado(Em(4000)));
            AssertMedida(6282, OrigemDaMedida.Lida, a.PisoAcabado(Em(1500, 2500)));
            AssertMedida(6280, OrigemDaMedida.Lida, a.PisoAcabado(Em(5300)));
            AssertMedida(6300, OrigemDaMedida.Lida, a.PisoAcabado(Em(5301)));
            Assert.Single(a.Avisos);
        }

        [Fact]
        public void AlturasPartemDoPisoAcabadoDeCadaPonto()
        {
            AlturasDoPavimento lidas = Ler(ComPisoRebaixado());
            AssertFaixa(2500, 2520, OrigemDaMedida.Lida, lidas.PeDireito);
            AssertFaixa(3000, 3020, OrigemDaMedida.Lida, lidas.AlturaLivreAteALaje);
            AssertFaixa(2818, 2818, OrigemDaMedida.Lida, lidas.AlturaSobViga); // o meio da viga fica sobre o box

            AlturasDoPavimento informadas = Informar(ComPisoRebaixado(), 2600, 2900, peDireitoEmTodoOPavimento: true,
                lajeEmTodoOPavimento: true);
            AssertMedida(8930, OrigemDaMedida.Informada, informadas.TopoDoForro(Em(4000)));
            AssertMedida(8950, OrigemDaMedida.Informada, informadas.TopoDoForro(Em(8000)));
            AssertMedida(9180, OrigemDaMedida.Informada, informadas.FundoDaLaje(Em(4000)));
            AssertFaixa(2600, 2600, OrigemDaMedida.Informada, informadas.PeDireito);
            AssertFaixa(250, 250, OrigemDaMedida.Informada, informadas.Entreforro);
        }

        [Theory]
        [InlineData(1000)]
        [InlineData(1050)]
        [InlineData(1450)]
        public void FaixaEstreitaSemForroPedePeDireito(double inicioMm)
        {
            // Sobram 110 mm a mais de 300 mm do forro. Em qualquer posição, cabe neles o centro de uma célula de 100 mm.
            Prisma antes = Forro("F1", 0, inicioMm, 2500), depois = Forro("F2", inicioMm + 710, 10000, 2500);
            Assert.True(Ler(PredioFicticio.Com(antes, depois)).FaltaPeDireito);
        }

        [Fact]
        public void VigaNoFuroDoElevadorNaoPedePeDireito()
        {
            // Dois elevadores: a viga divisória fica fora da laje, onde não há forro nem piso para ler.
            var furo = new[] { PredioFicticio.Retangulo(1000, 1000, 3400, 3200) };
            Prisma ComFuro(string referencia, CategoriaDoPrisma categoria, double fundoMm, double topoMm) => new Prisma(referencia,
                categoria, new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 10000, 8000), furo), fundoMm, topoMm);
            PavimentoLido pavimento = PredioFicticio.Com(ComFuro("L1", CategoriaDoPrisma.Laje, 3000, 3150),
                ComFuro("F1", CategoriaDoPrisma.Forro, 2500, 2550), ComFuro("A1", CategoriaDoPrisma.Piso, -50, 0),
                PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 2100, 1000, 2300, 3200, 2800, 3150));

            AlturasDoPavimento lidas = Ler(pavimento);
            Assert.False(lidas.FaltaPeDireito);
            Assert.Empty(lidas.Avisos);
            AssertFaixa(450, 450, OrigemDaMedida.Lida, lidas.Entreforro);
            // Sobre a viga, o forro informado daria 350.
            AssertFaixa(450, 450, OrigemDaMedida.Lida, Informar(pavimento, peDireitoMm: 2600).Entreforro);
        }

        [Theory]
        [InlineData(1045, true)] // em volta do centro (1350, 1350)
        [InlineData(1095, false)] // entre quatro centros
        public void FaltaPeDireitoOlhaOsCentrosDasCelulasDaGrade(double inicioMm, bool falta)
        {
            // Sobram 10 × 10 mm a mais de 300 mm do forro.
            Assert.Equal(falta, Ler(PredioFicticio.Com(ForroComVao(inicioMm, 610))).FaltaPeDireito);
        }

        [Fact]
        public void AMalhaNaoParteDoCantoDaLaje()
        {
            // O centro (11050, 1050) é o único nesta laje de 50 mm, sem forro. A partir do canto dela, não haveria nenhum.
            Prisma solta = PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, 11030, 1030, 11080, 1080, 3000, 3150);
            Assert.True(Ler(PredioFicticio.Com(solta)).FaltaPeDireito);
        }

        [Theory]
        [InlineData(1245, 2300)] // no ponto (1250, 1250) da amostra
        [InlineData(1345, 2500)] // entre os pontos dela
        public void FaixasVemDeUmaAmostraACada500Mm(double inicioMm, double peDireitoMinimoMm)
        {
            double fimMm = inicioMm + 10;
            Prisma rebaixo = PredioFicticio.Bloco("F2", CategoriaDoPrisma.Forro, inicioMm, inicioMm, fimMm, fimMm, 2300, 2350);
            AssertFaixa(peDireitoMinimoMm, 2500, OrigemDaMedida.Lida, Ler(PredioFicticio.Com(rebaixo)).PeDireito);
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Pilar, false)]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural, false)]
        [InlineData(CategoriaDoPrisma.ParedeLeve, true)]
        [InlineData(CategoriaDoPrisma.Viga, true)]
        public void SoPilarEParedeEstruturalDispensamOForro(CategoriaDoPrisma categoria, bool falta)
        {
            Prisma noVao = PredioFicticio.Bloco("X1", categoria, 1000, 1000, 3000, 3000, 0, 3000);
            Assert.Equal(falta, Ler(PredioFicticio.Com(ForroComVao(1000, 2000), noVao)).FaltaPeDireito);
        }

        [Fact]
        public void AoLadoDoPilarOForroFazFalta()
        {
            // O pilar enche o vão, menos uma faixa que tem os centros em x = 2650.
            Prisma pilar = PredioFicticio.Bloco("X1", CategoriaDoPrisma.Pilar, 1000, 1000, 2600, 3000, 0, 3000);
            Assert.True(Ler(PredioFicticio.Com(ForroComVao(1000, 2000), pilar)).FaltaPeDireito);
        }

        [Fact]
        public void AberturaDaLajeDispensaOForro()
        {
            Assert.False(Ler(PredioFicticio.Com(ForroComVao(1000, 3000), PredioFicticio.LajeComFuro(3000))).FaltaPeDireito);
        }

        [Fact]
        public void SemLajeAAmostraFicaSobrePisoEForro()
        {
            AlturasDoPavimento lidas = Ler(PredioFicticio.EmLSemLaje());
            Assert.False(lidas.FaltaPeDireito);
            Assert.Empty(lidas.Avisos);
            AssertFaixa(2500, 2500, OrigemDaMedida.Lida, lidas.PeDireito);
            // No canto vazio, o forro informado daria 250.
            AssertFaixa(350, 350, OrigemDaMedida.Informada, Informar(PredioFicticio.EmLSemLaje(), 2600, 2900).Entreforro);
        }

        [Fact]
        public void SemLajePisoSemForroEForroSemPisoEntramNaAmostra()
        {
            AlturasDoPavimento a = Ler(new PavimentoLido(0, 3150, new[]
            {
                PredioFicticio.Bloco("A1", CategoriaDoPrisma.Piso, 0, 0, 5000, 8000, -50, 0), Forro("F1", 5000, 10000, 2500),
            }));
            Assert.True(a.FaltaPeDireito);
            Assert.Single(a.Avisos);
        }

        [Fact]
        public async Task ElementoLongeDoPredioNaoTravaALeitura()
        {
            // 100 mm de forro a 3 km do prédio em x e y.
            Prisma perdido = PredioFicticio.Bloco("F9", CategoriaDoPrisma.Forro, 3000000, 3000000, 3000100, 3000100, 2500, 2550);
            var pavimento = new PavimentoLido(0, 3150, PredioFicticio.EmLSemLaje().Elementos.Append(perdido).ToList());
            Task<AlturasDoPavimento> leitura = Task.Run(() => Informar(pavimento, alturaAteALajeMm: 2900));
            Assert.Same(leitura, await Task.WhenAny(leitura, Task.Delay(2000)));
            AlturasDoPavimento a = await leitura;
            AssertFaixa(350, 350, OrigemDaMedida.Informada, a.Entreforro);
            AssertFaixa(2500, 2500, OrigemDaMedida.Lida, a.PeDireito);
            AssertFaixa(2900, 2900, OrigemDaMedida.Informada, a.AlturaLivreAteALaje);
        }

        [Fact]
        public void ForroAcimaDaLajeAvisa()
        {
            PavimentoLido forroParcial = PredioFicticio.Com(Forro("F1", 0, 5000, 2500));
            // 3000 é a altura até a laje, digitada no lugar do pé-direito. Com 2950, o forro encosta nela.
            foreach (double peDireitoMm in new[] { 3000.0, 2950.0 })
                Assert.Equal("Em parte do pavimento, o forro fica acima do fundo da laje: confira as alturas.",
                    Assert.Single(Informar(forroParcial, peDireitoMm).Avisos));
            Assert.Empty(Informar(forroParcial, 2949).Avisos);
        }

        [Fact]
        public void SoParedesPedeAsAlturas()
        {
            var soParedes = new PavimentoLido(0, 3150, new[]
            {
                PredioFicticio.Bloco("X1", CategoriaDoPrisma.ParedeLeve, 0, 0, 10000, 150, 0, 3000),
                PredioFicticio.Bloco("X2", CategoriaDoPrisma.ParedeEstrutural, 0, 7850, 10000, 8000, 0, 3000),
                PredioFicticio.Bloco("P1", CategoriaDoPrisma.Pilar, 4850, 3850, 5150, 4150, 0, 3000),
            });
            AlturasDoPavimento nadaInformado = Ler(soParedes), comPeDireito = Informar(soParedes, peDireitoMm: 2600);
            Assert.True(nadaInformado.FaltaPeDireito);
            Assert.True(nadaInformado.FaltaAlturaAteALaje);
            Assert.False(comPeDireito.FaltaPeDireito);
            foreach (AlturasDoPavimento a in new[] { nadaInformado, comPeDireito })
                Assert.Contains("piso acabado", Assert.Single(a.Avisos));
        }

        [Fact]
        public void PavimentoSemElementosNaoFalha()
        {
            AlturasDoPavimento a = Ler(new PavimentoLido(0, 3150, new Prisma[0]));
            Assert.True(a.FaltaAlturaAteALaje);
            Assert.Null(a.PeDireito);
        }
    }
}
