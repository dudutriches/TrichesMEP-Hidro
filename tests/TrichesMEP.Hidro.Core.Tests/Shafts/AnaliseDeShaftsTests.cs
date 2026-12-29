using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Prumadas DN 100, com 110 mm por fora, a 1%, e descida de 80 mm na curva. No prédio fictício, o eixo parte de
    /// 2865 e não pode descer de 2635. O pavimento de baixo é o mesmo prédio, do nível −3150 ao 0.</summary>
    [Collection(EstudoDeReferenciaTests.ForaDoTesteDeDesempenho)]
    public sealed class AnaliseDeShaftsTests
    {
        private const double AlturaDoPavimentoMm = 3150;
        private const string SemPisoAcabado = "Onde não há piso acabado lido, as alturas partem da cota do nível. Confira se ela é a do " +
            "piso acabado.";

        private static readonly Ponto NoAmbiente = new Ponto(4000, 1000, 0);
        private static readonly Ponto[] FachadaLeste = PredioFicticio.Retangulo(9000, 0, 10000, 8000);
        private static readonly Ponto[] DestinoNoMeio = PredioFicticio.Retangulo(8000, 3000, 9000, 4000);
        private static readonly Ponto NoDestinoDoMeio = new Ponto(8550, 3550, 0); // no centro de uma célula: o trecho 2 tem 0 mm
        private static readonly Ponto[] SemTuboNoMeio = PredioFicticio.Retangulo(4000, 1000, 6000, 3000);
        private static readonly Ponto NoCanto = new Ponto(2655, 2255, 0);

        private static PrumadaDeEntrada Prumada(string nome, double x, double y, double dnMm = 100, double? declividadePercentual = null,
            RedeDaPrumada rede = RedeDaPrumada.Esgoto, double? externoMm = null) =>
            new PrumadaDeEntrada(nome, rede, new Ponto(x, y, 0), dnMm, externoMm, declividadePercentual);

        /// <summary>O prédio padrão, ou o recebido, um pavimento abaixo.</summary>
        private static PavimentoLido Abaixo(PavimentoLido predio = null) => new PavimentoLido(-AlturaDoPavimentoMm, 0,
            (predio ?? PredioFicticio.Padrao()).Elementos.Select(e => new Prisma(e.Referencia, e.Categoria, e.Regiao,
                e.FundoMm - AlturaDoPavimentoMm, e.TopoMm - AlturaDoPavimentoMm)).ToList());

        /// <summary>O prédio com viga no teto e no piso, junto à fachada leste: nenhuma leitura da estrutura fica vazia.</summary>
        private static PavimentoLido ComEstruturaCompleta() => PredioFicticio.Com(
            PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 9700, 0, 9900, 8000, 2950, 3150),
            PredioFicticio.Bloco("V0", CategoriaDoPrisma.Viga, 9700, 0, 9900, 8000, -500, 0));

        private static PavimentoLido Sem(PavimentoLido predio, string referencia) => new PavimentoLido(predio.NivelMm,
            predio.NivelAcimaMm, predio.Elementos.Where(e => e.Referencia != referencia).ToList());

        private static Prisma ParedeAoNorte() => PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 2000, 6000, 8000, 6150, 0, 3000);

        private static Prisma Forro(double topoMm) =>
            PredioFicticio.Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, topoMm - 50, topoMm);

        /// <summary>Uma prumada em (1000, 4000) no prédio padrão, com o shaft sugerido para as prumadas, quando nada é dito.</summary>
        private static PedidoDeAnalise Pedido(PavimentoLido analisado = null, PavimentoLido abaixo = null,
            AlturasInformadas alturas = null, AlturasInformadas alturasDoAbaixo = null, PrumadaDeEntrada[] prumadas = null,
            DimensoesDoShaft dimensoes = null, double descidaDaCurvaMm = AnaliseDeShafts.DescidaPadraoMm, Ponto[][] semShaft = null,
            Ponto[][] semTubo = null, Ponto[][] destinos = null, Ponto[] usuario = null, string[] pendencias = null,
            ShaftExistente[] existentes = null, string[] avisosDaLeitura = null, CaminhoDaDescida descida = null)
        {
            prumadas = prumadas ?? new[] { Prumada("A", 1000, 4000) };
            return new PedidoDeAnalise(analisado ?? PredioFicticio.Padrao(), abaixo, alturas ?? AlturasInformadas.Nenhuma,
                alturasDoAbaixo ?? AlturasInformadas.Nenhuma, prumadas, dimensoes ?? DimensoesDoShaft.Sugerir(prumadas),
                descidaDaCurvaMm, Regioes(semShaft), Regioes(semTubo), Regioes(destinos), existentes ?? new ShaftExistente[0],
                usuario ?? new Ponto[0],
                pendencias ?? new string[0], avisosDaLeitura, descida);
        }

        /// <summary>As paredes em T dos testes do gerador: em <see cref="NoCanto"/>, o mesmo retângulo de 210 × 210 encosta nas
        /// duas.</summary>
        private static PedidoDeAnalise ComParedesEmT(Ponto prumada, params Ponto[] usuario) => Pedido(
            PredioFicticio.Com(GeradorDeCandidatosTests.W1(), GeradorDeCandidatosTests.W2()),
            prumadas: new[] { Prumada("A", prumada.X, prumada.Y) }, usuario: usuario);

        private static string[] Caixas(ResultadoDaAnalise resultado) =>
            resultado.Locais.Select(l => GeradorDeCandidatosTests.Caixa(l.Local)).ToArray();

        /// <summary>O pilar do prédio e mais cinco ao norte dele, com quatro faces cada um.</summary>
        private static PavimentoLido ComVinteEQuatroFaces() => PredioFicticio.Com(Enumerable.Range(0, 5).Select(i =>
            PredioFicticio.Bloco("P" + (i + 2), CategoriaDoPrisma.Pilar, 1000 + 1800 * i, 6000, 1300 + 1800 * i, 6300, 0, 3000)).ToArray());

        /// <summary>Cinco prumadas pedem um shaft de 850 × 210, que só cabe nas duas faces compridas da parede.</summary>
        private static ResultadoDaAnalise AnalisarParedeDe6m(params ShaftExistente[] existentes) => Analisar(Pedido(
            PredioFicticio.Com(ParedeAoNorte()), existentes: existentes,
            prumadas: Enumerable.Range(1, 5).Select(i => Prumada("TQ-" + i, 1000, 800 + 200 * i)).ToArray()));

        private static AlturasInformadas Informadas(double? peDireitoMm = null, double? alturaAteALajeMm = null,
            bool peDireitoEmTodoOPavimento = false) =>
            new AlturasInformadas(peDireitoMm, alturaAteALajeMm, peDireitoEmTodoOPavimento, lajeEmTodoOPavimento: false);

        private static RegiaoEmPlanta[] Regioes(Ponto[][] contornos) =>
            (contornos ?? new Ponto[0][]).Select(c => new RegiaoEmPlanta(c)).ToArray();

        private static ResultadoDaAnalise Analisar(PedidoDeAnalise pedido) => AnaliseDeShafts.Executar(pedido, null, CancellationToken.None);

        private static LocalAnalisado DoUsuario(ResultadoDaAnalise resultado) => resultado.Locais.Single(l => l.Local.DoUsuario);

        private static LocalAnalisado ViavelDoUsuario(PedidoDeAnalise pedido)
        {
            LocalAnalisado local = DoUsuario(Analisar(pedido));
            Assert.True(local.Viavel, $"{local.Verificacao.Motivo} {local.Verificacao.Referencia}");
            return local;
        }

        private static IEnumerable<LocalAnalisado> Achados(ResultadoDaAnalise resultado) => resultado.Locais.Where(l => !l.Local.DoUsuario);

        private static string RebaixoNosAvisos(LocalAnalisado local) => local.Avisos.SingleOrDefault(a => a.StartsWith("O forro"));

        /// <summary>Local com uma rota só, para conferir a ordem sem rodar a análise.</summary>
        private static LocalAnalisado ComRota(double comprimentoMm, double sobraMm, double x = 0, double y = 0) => new LocalAnalisado(
            new LocalDeShaft(new Ponto(x, y, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(210, 210), null, -1, doUsuario: false),
            new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]),
            new[] { new Rota(new Ponto[0], comprimentoMm, sobraMm, new string[0], new string[0]) }, null, new string[0], redes: 1);

        /// <summary>O mesmo, com a descida nesta situação.</summary>
        private static LocalAnalisado ComDescida(SituacaoDaDescida situacao, double comprimentoMm, double sobraMm, int vencidos = 1,
            double? folgaMm = null)
        {
            LocalAnalisado local = ComRota(comprimentoMm, sobraMm);
            var avisos = folgaMm.HasValue
                ? new[] { new ObstaculoDaDescida(MotivoDaDescida.PoucaFolga, "Viga", folgaMm, "Intermediário") }
                : Array.Empty<ObstaculoDaDescida>();
            return new LocalAnalisado(local.Local, local.Verificacao, local.Trecho1, null, local.Avisos, redes: 1, new DescidaReta(null,
                situacao, vencidos, null, null, avisos, new TuboDaDescida[0], 0, new TuboPedido[0], 0));
        }

        private static string[] Retrato(IEnumerable<LocalAnalisado> locais) => locais.Select(l => FormattableString.Invariant(
            $"{l.Local.Apoio} {l.Local.Face} {l.Local.Centro.X:R} {l.Local.Centro.Y:R} {l.Verificacao.Motivo} {l.ComprimentoMm:R} {l.SobraMm:R}"))
            .ToArray();

        private static string Recusa(PedidoDeAnalise pedido) => Assert.Throws<InvalidOperationException>(() => Analisar(pedido)).Message;

        private static void AssertRecusa(string trechoDoTexto, PedidoDeAnalise pedido) => Assert.Contains(trechoDoTexto, Recusa(pedido));

        private static void AssertAnalisa(PedidoDeAnalise pedido) => Assert.Null(Record.Exception(() => Analisar(pedido)));

        [Fact]
        public void SemPrumadaComRotaNaoAnalisa() => AssertRecusa("prumada",
            Pedido(prumadas: new[] { Prumada("V", 1000, 4000, 75, rede: RedeDaPrumada.Ventilacao) }));

        [Fact]
        public void SoPluvialERecusada() => Assert.Equal(
            "Indique ao menos uma prumada de esgoto, gordura ou serviço. A de ventilação e a pluvial só ocupam espaço no shaft.",
            Recusa(Pedido(prumadas: new[] { Prumada("Pluvial 2", 1000, 4000, rede: RedeDaPrumada.Pluvial) })));

        [Fact]
        public void SemPeDireitoNaoAnalisa() =>
            AssertRecusa("Há lugar sem forro lido no pavimento analisado. Informe o pé-direito.", Pedido(PredioFicticio.SemForro()));

        [Fact]
        public void SemLajeNemAlturaInformadaNaoAnalisa() => AssertRecusa("até a laje", Pedido(PredioFicticio.SemLajeDoTeto()));

        [Fact]
        public void ForroAcimaDaLajeNaoAnalisa() => AssertRecusa("acima",
            Pedido(alturas: Informadas(peDireitoMm: 3100, peDireitoEmTodoOPavimento: true)));

        [Fact]
        public void SemContornoNaoAnalisa()
        {
            var soOPilar = new PavimentoLido(0, AlturaDoPavimentoMm, new[]
                { PredioFicticio.Bloco("P1", CategoriaDoPrisma.Pilar, 4850, 3850, 5150, 4150, 0, 3000) });
            AssertRecusa("contorno", Pedido(soOPilar));
        }

        [Theory]
        [InlineData(220, 110, false)] // os dois tubos de 110 encostados
        [InlineData(219, 110, true)]
        [InlineData(220, 109, true)]
        public void ShaftMenorQueOsTubosNaoAnalisa(double larguraMm, double profundidadeMm, bool recusa)
        {
            PedidoDeAnalise pedido = Pedido(prumadas: new[] { Prumada("A", 1000, 4000), Prumada("B", 1000, 6000) },
                dimensoes: new DimensoesDoShaft(larguraMm, profundidadeMm));

            if (recusa) AssertRecusa("O mínimo, com eles encostados, é 220 × 110 mm.", pedido);
            else AssertAnalisa(pedido);
        }

        [Theory]
        [InlineData(363.2, false)]
        [InlineData(363.1, true)]
        public void ShaftNoMinimoExatoAnalisa(double larguraMm, bool recusa)
        {
            // 101,6 + 160 + 101,6: em ponto flutuante, a soma passa de 363,2.
            PedidoDeAnalise pedido = Pedido(prumadas: new[]
            {
                Prumada("A", 1000, 3000, externoMm: 101.6), Prumada("B", 1000, 4000, dnMm: 150, externoMm: 160),
                Prumada("C", 1000, 5000, externoMm: 101.6),
            }, dimensoes: new DimensoesDoShaft(larguraMm, 160), usuario: new[] { NoAmbiente });

            if (recusa)
                AssertRecusa("Os tubos não cabem no shaft de 363,1 × 160 mm. O mínimo, com eles encostados, é 363,2 × 160 mm.", pedido);
            else Assert.Equal(3, ViavelDoUsuario(pedido).Trecho1.Count);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(double.NaN)]
        public void DescidaDaCurvaInvalidaNaoAnalisa(double descidaDaCurvaMm) =>
            AssertRecusa("descida da curva", Pedido(descidaDaCurvaMm: descidaDaCurvaMm));

        [Fact]
        public void DeclividadeAcimaDaNormaNaoAnalisa()
        {
            PrumadaDeEntrada noLimite = Prumada("A", 1000, 4000, declividadePercentual: 5);
            // A ventilação não tem rota: a declividade dela não entra.
            PrumadaDeEntrada ventilacao = Prumada("CV-3", 1000, 5000, 75, 6, RedeDaPrumada.Ventilacao);

            AssertRecusa("Declividade acima de 5%, o máximo da NBR 8160 para subcoletor e coletor (4.2.5.2), usado aqui também no desvio: " +
                "TQ-7.", Pedido(prumadas: new[] { noLimite, Prumada("TQ-7", 1000, 6000, declividadePercentual: 5.01), ventilacao }));
            AssertAnalisa(Pedido(prumadas: new[] { noLimite, ventilacao }));
        }

        [Fact]
        public void DestinoSemPavimentoDeBaixoNaoAnalisa() => AssertRecusa("pavimento de baixo", Pedido(destinos: new[] { FachadaLeste }));

        [Fact]
        public void DestinoSemContornoEmbaixoNaoAnalisa()
        {
            PavimentoLido soAParede = Abaixo(new PavimentoLido(0, AlturaDoPavimentoMm, new[] { ParedeAoNorte() }));
            AssertRecusa("Nenhuma laje do teto, piso ou forro foi lido no pavimento de baixo: falta o contorno do prédio.",
                Pedido(abaixo: soAParede, alturasDoAbaixo: Informadas(2500, 3000), destinos: new[] { FachadaLeste }));
        }

        [Fact]
        public void DestinoSemPeDireitoEmbaixoNaoAnalisa()
        {
            AssertRecusa("Há lugar sem forro lido no pavimento de baixo. Informe o pé-direito.",
                Pedido(abaixo: Sem(Abaixo(), "F1"), destinos: new[] { FachadaLeste }));
        }

        [Fact]
        public void PavimentoDeBaixoSemDestinoNaoPrecisaDeAlturas() => AssertAnalisa(Pedido(abaixo: Sem(Abaixo(), "F1")));

        [Fact]
        public void PavimentoDeBaixoSemForroUsaOPeDireitoInformadoParaEle()
        {
            Rota trecho2 = ViavelDoUsuario(Pedido(abaixo: Sem(Abaixo(), "F1"), alturasDoAbaixo: Informadas(peDireitoMm: 2400),
                destinos: new[] { FachadaLeste }, usuario: new[] { NoAmbiente })).Trecho2;

            // O eixo sai em −285 e desce 50 mm em 5 m. O forro informado tem o topo em −700, e o tubo fica a 85 mm ou mais dele.
            Assert.InRange(trecho2.SobraMm, 279, 281);
        }

        [Fact]
        public void PilarSoNoPavimentoDeBaixoDescartaOLocalSobreEle()
        {
            PavimentoLido comPilar = PredioFicticio.Com(
                PredioFicticio.Bloco("P7", CategoriaDoPrisma.Pilar, 3900, 900, 4100, 1100, 0, 3000));

            VerificacaoDoLocal verificacao = DoUsuario(Analisar(Pedido(abaixo: Abaixo(comPilar), usuario: new[] { NoAmbiente })))
                .Verificacao;

            Assert.Equal(MotivoDeDescarte.EstruturaAbaixo, verificacao.Motivo);
            Assert.Equal("P7", verificacao.Referencia);
        }

        [Fact]
        public void PrumadaPresaENomeada()
        {
            string texto = Recusa(Pedido(prumadas: new[] { Prumada("TQ-7", 5000, 2000) }, semTubo: new[] { SemTuboNoMeio }));
            Assert.Contains("TQ-7", texto);
            Assert.Contains("presa", texto);
        }

        [Fact]
        public void PrumadaLivreHojeNaoContaComoPresa()
        {
            // O bloco em volta da prumada para em 2400, abaixo do forro de hoje e acima dele 300 mm mais baixo.
            ResultadoDaAnalise resultado = Analisar(Pedido(PredioFicticio.Com(
                PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeEstrutural, 300, 3300, 1700, 4700, 0, 2400))));

            Assert.Contains(resultado.Locais, l => l.Viavel);
        }

        [Fact]
        public void PrumadasPresasSaemJuntasAntesDasRotas()
        {
            var avancos = new Avancos();
            PedidoDeAnalise pedido = Pedido(semTubo: new[] { SemTuboNoMeio },
                prumadas: new[] { Prumada("TQ-9", 5000, 2000), Prumada("A", 1000, 4000), Prumada("TQ-7", 5500, 2500) });

            string texto = Assert.Throws<InvalidOperationException>(
                () => AnaliseDeShafts.Executar(pedido, avancos, CancellationToken.None)).Message;

            Assert.Equal("Prumada presa, sem espaço livre para o tubo por perto: TQ-9, TQ-7. Confira ali a laje, o forro, viga, pilar, " +
                "parede estrutural, modelo genérico, escada, área sem tubo e shaft aprovado.", texto);
            // Das cinco etapas, só a grade foi feita: faltaram o gerador e as três buscas.
            Assert.Equal(new[] { 1.0 / 5 }, avancos.Fracoes);
        }

        [Theory]
        [InlineData(100, 2850, new[] { 108, 110, 110, 116 })]
        [InlineData(150, 2800, new[] { 107, 110, 112, 116 })] // na última, mais 100 mm de rota até mais perto do centro pediriam 117
        public void EntreforroQueNaoDaPartidaPedeRebaixoDoForro(double dnMm, double topoDoForroMm, int[] rebaixosMm)
        {
            // Nenhuma célula do pavimento é livre: faltam 70 mm já na saída, e mais 10 por metro até cada face do pilar.
            ResultadoDaAnalise resultado = Analisar(Pedido(PredioFicticio.Com(Forro(topoDoForroMm)),
                prumadas: new[] { Prumada("TQ-7", 1000, 4000, dnMm) }));

            Assert.All(resultado.Locais, l => Assert.True(l.Viavel));
            Assert.Equal(rebaixosMm.Select(mm => $"O forro teria de baixar {mm} mm."), resultado.Locais.Select(RebaixoNosAvisos));
            Assert.Empty(resultado.Descartados);
        }

        [Fact]
        public void SemDescidaDaCurvaOTuboAindaGuardaAFolgaDaLaje()
        {
            // Entreforro de 160 mm: o tubo de 110 pede 30 mm de folga em cima e 30 embaixo, mesmo sem descida.
            string texto = Recusa(Pedido(abaixo: Abaixo(PredioFicticio.Com(Forro(2840))), destinos: new[] { DestinoNoMeio },
                descidaDaCurvaMm: 0));

            Assert.Contains("160 mm", texto);
            Assert.Contains("170 mm", texto);
        }

        [Fact]
        public void PrumadaComRotaFicaComElaQuandoOForroTeriaDeBaixar()
        {
            // A TQ-1 contorna a viga, e a TQ-2 sai sob a laje rebaixada e falha por 5 mm. Se o forro mais baixo valesse também
            // para a TQ-1, ela passaria sob a viga, por um caminho mais curto que pede 160 mm.
            PavimentoLido predio = PredioFicticio.Com(
                PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 8500, 8000, 3000, 3150),
                PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, 8500, 0, 10000, 8000, 2785, 3150),
                PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 3000, 0, 3200, 6000, 2600, 3150));

            LocalAnalisado local = ViavelDoUsuario(Pedido(predio, dimensoes: new DimensoesDoShaft(370, 210),
                prumadas: new[] { Prumada("TQ-1", 1050, 1050), Prumada("TQ-2", 9050, 1050) }, usuario: new[] { new Ponto(7050, 1050, 0) }));

            Assert.InRange(local.ComprimentoMm.Value, 14860, 14862);
            Assert.Equal(-5, local.SobraMm.Value, 6);
            Assert.Equal("O forro teria de baixar 5 mm.", RebaixoNosAvisos(local));
        }

        [Fact]
        public void RebaixoEhODaRotaQuePedeMenos()
        {
            // O forro pede o eixo em 2705. Sob a viga, a rota reta de 8,7 m pediria 226 mm: o eixo é 2605 em x = 2850 e cai 126 até o
            // shaft. Em volta dela são 70,7 mm até o centro da célula, 8600 e mais 911,3 dos desvios: a queda, desde 2865, é de 191,6.
            PavimentoLido predio = PredioFicticio.Com(Forro(2620),
                PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 3000, 3000, 3200, 5000, 2690, 3150),
                PredioFicticio.Bloco("P1", CategoriaDoPrisma.Pilar, 9300, 3850, 9600, 4150, 0, 3000));

            LocalAnalisado local = ViavelDoUsuario(Pedido(predio,
                prumadas: new[] { Prumada("A", 500, 4000, declividadePercentual: 2) }, usuario: new[] { new Ponto(9195, 4000, 0) }));

            Assert.Equal("O forro teria de baixar 32 mm.", RebaixoNosAvisos(local));
            Assert.Equal(9582, local.ComprimentoMm.Value, 0);
            Assert.Empty(local.Vigas);
        }

        [Theory]
        [InlineData(2850, 2791, 2970.71, "240 mm")] // a volta pouparia 93,52 mm
        [InlineData(2850, 2790, 7647.63, "147 mm")] // 94,52 mm
        [InlineData(2850.5711, 2790, 7647.63, "148 mm")] // a mesma, rente ao degrau: a conta dá 0,00000000000003 mm a menos
        public void CadaMetroAMaisDeRotaTemDePoupar20mmDeRebaixo(double topoDoForroMm, double fundoDaVigaMm, double comprimentoMm,
            string rebaixo)
        {
            // O forro pede o eixo 85 mm acima dele. Sob a viga, o eixo fica 85 abaixo do fundo dela, em x = 2850, e cai mais 11 até o
            // shaft. A volta pela ponta dela anda 4676,92 mm a mais, que têm de poupar 93,54, e chega em 2865 − 76,48.
            LocalAnalisado local = ViavelDoUsuario(Pedido(PredioFicticio.Com(Forro(topoDoForroMm),
                PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 3000, 0, 3200, 4000, fundoDaVigaMm, 3150)),
                prumadas: new[] { Prumada("A", 1000, 1000) }, usuario: new[] { NoAmbiente }));

            Assert.Equal(comprimentoMm, local.ComprimentoMm.Value, 2);
            Assert.Equal($"O forro teria de baixar {rebaixo}.", RebaixoNosAvisos(local));
        }

        [Theory]
        [InlineData(6150, true)] // a célula de x = 6050: 50 mm na saída e 5 m a 5%
        [InlineData(6250, false)]
        public void OForroBaixaNoMaximo300mm(double xDoPontoMm, bool viavel)
        {
            LocalAnalisado local = DoUsuario(Analisar(Pedido(PredioFicticio.Com(Forro(2830)),
                prumadas: new[] { Prumada("A", 1050, 1050, declividadePercentual: 5) }, usuario: new[] { new Ponto(xDoPontoMm, 1050, 0) })));

            Assert.Equal(viavel ? MotivoDeDescarte.Nenhum : MotivoDeDescarte.SemQueda, local.Verificacao.Motivo);
            Assert.Equal(viavel ? "O forro teria de baixar 300 mm." : null, RebaixoNosAvisos(local));
        }

        [Theory]
        [InlineData(2784.1, "5 mm")] // 4,4 mm: com 4, ainda faltaria
        [InlineData(2784.7, "5 mm")] // 5 mm exatos, que a conta dá como 5,00000000000006
        public void RebaixoArredondaParaCima(double topoDoForroMm, string rebaixo)
        {
            // Do nível −3150 ao 0, com 30 mm de rota até o centro da célula.
            LocalAnalisado local = ViavelDoUsuario(Pedido(Abaixo(PredioFicticio.Com(Forro(topoDoForroMm))),
                prumadas: new[] { Prumada("A", 1020, 1050) }, usuario: new[] { new Ponto(1050, 1050, 0) }));

            Assert.Equal($"O forro teria de baixar {rebaixo}.", RebaixoNosAvisos(local));
        }

        [Fact]
        public void ComOForroMaisBaixoContaOQueFicaAcimaDele()
        {
            // A parede para em 2700, abaixo do forro de hoje e acima dele 300 mm mais baixo.
            LocalAnalisado AtrasDa(CategoriaDoPrisma parede, double oesteMm = 2000, double lesteMm = 2150) => DoUsuario(Analisar(Pedido(
                PredioFicticio.Com(Forro(2830), PredioFicticio.Bloco("W1", parede, oesteMm, 0, lesteMm, 8000, 0, 2700)),
                usuario: new[] { NoAmbiente })));

            Assert.Equal(new[] { "W1" }, AtrasDa(CategoriaDoPrisma.ParedeLeve).Travessias);
            // Na partida também: a parede fica entre a prumada, em x 1000, e o centro da célula de onde a rota sai, em x 1050.
            Assert.Equal(new[] { "W1" }, AtrasDa(CategoriaDoPrisma.ParedeLeve, 1010, 1040).Travessias);
            // A estrutural fecha a segunda busca, e o motivo continua o da primeira.
            Assert.Equal(MotivoDeDescarte.SemQueda, AtrasDa(CategoriaDoPrisma.ParedeEstrutural).Verificacao.Motivo);
        }

        [Fact]
        public void OForroDeBaixoNaoBaixa()
        {
            // Os dois forros ficam a 170 mm da laje. O trecho 1 passaria com o do analisado mais baixo; o trecho 2 reprova.
            PavimentoLido predio = PredioFicticio.Com(Forro(2830));
            LocalAnalisado local = DoUsuario(Analisar(Pedido(predio, Abaixo(predio), destinos: new[] { DestinoNoMeio },
                usuario: new[] { NoDestinoDoMeio })));

            Assert.Equal(MotivoDeDescarte.SemQueda, local.Verificacao.Motivo);
            Assert.Equal("destino", local.Verificacao.Referencia);
            Assert.Null(RebaixoNosAvisos(local));
        }

        [Theory]
        [InlineData(RedeDaPrumada.Esgoto, 1)]
        [InlineData(RedeDaPrumada.Gordura, 2)]
        public void SomaOsTrechosDeTodasAsPrumadasComOTrecho2UmaVezPorRede(RedeDaPrumada redeDaSegunda, int redes)
        {
            LocalAnalisado local = ViavelDoUsuario(Pedido(abaixo: Abaixo(),
                prumadas: new[] { Prumada("A", 1000, 1000), Prumada("B", 1000, 6000, rede: redeDaSegunda) },
                destinos: new[] { FachadaLeste }, usuario: new[] { NoAmbiente }));

            // As rotas e a sobra são as mesmas com uma ou duas redes: só o comprimento muda.
            Assert.Equal(2, local.Trecho1.Count);
            Assert.InRange(local.Trecho1[0].ComprimentoMm, 2970, 2972);
            Assert.InRange(local.Trecho1[1].ComprimentoMm, 6271, 6273);
            Assert.InRange(local.Trecho2.ComprimentoMm, 4999, 5001);
            Assert.Equal(local.Trecho1.Sum(r => r.ComprimentoMm) + redes * local.Trecho2.ComprimentoMm, local.ComprimentoMm.Value, 6);
            Assert.Equal(local.Trecho1.Append(local.Trecho2).Min(r => r.SobraMm), local.SobraMm.Value, 6);
            Assert.InRange(local.SobraMm.Value, 167, 168);
        }

        [Fact]
        public void Trecho2UsaOMaiorDnEAMaiorDeclividade()
        {
            // O maior DN é de uma prumada, e a maior declividade, da outra.
            Rota trecho2 = ViavelDoUsuario(Pedido(abaixo: Abaixo(),
                prumadas: new[] { Prumada("A", 1000, 1000, declividadePercentual: 2), Prumada("B", 1000, 6000, dnMm: 150) },
                destinos: new[] { FachadaLeste }, usuario: new[] { NoAmbiente })).Trecho2;

            // DN 150 tem 160 mm por fora: o eixo sai 80 + 80 mm abaixo da laje de baixo, que tem o fundo em −150. O tubo desce a até
            // 80 mm do centro do shaft, e a rota começa numa célula a 50 mm dele em cada direção: 139 mm, a 2%.
            Assert.Equal(-310 - Math.Sqrt(130 * 130 + 50 * 50) * 2 / 100, trecho2.Pontos[0].Z, 6);
            Assert.Equal(trecho2.ComprimentoMm * 2 / 100, trecho2.Pontos[0].Z - trecho2.Pontos[trecho2.Pontos.Count - 1].Z, 6);
        }

        [Fact]
        public void DescidaDaCurvaBaixaASaidaDoTrecho2()
        {
            Rota Trecho2(double descidaDaCurvaMm) => ViavelDoUsuario(Pedido(abaixo: Abaixo(), descidaDaCurvaMm: descidaDaCurvaMm,
                destinos: new[] { FachadaLeste }, usuario: new[] { NoAmbiente })).Trecho2;

            // A laje de baixo tem o fundo em −150, e o tubo, 55 mm de raio. Do lugar dele à célula são 70,7 mm, a 1%.
            double ateACelulaMm = 50 * Math.Sqrt(2);
            Assert.Equal(-285 - ateACelulaMm / 100, Trecho2(80).Pontos[0].Z, 6);
            Assert.Equal(-325 - ateACelulaMm / 100, Trecho2(120).Pontos[0].Z, 6);
        }

        [Fact]
        public void SaidaDoTrecho2DesceDaLajeMaisBaixaSobreAFila()
        {
            // Três tubos, a 160 mm um do outro. A faixa rebaixada da laje, com o fundo em −300, passa só sobre o do meio, que sai com
            // o eixo em −435. Do lugar mais distante à célula em que a rota começa são 210 mm numa direção e 50 na outra.
            PavimentoLido abaixo = Abaixo(PredioFicticio.Com(
                PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, 4950, 5000, 5050, 7000, 2850, 3150)));
            Rota trecho2 = ViavelDoUsuario(Pedido(abaixo: abaixo,
                prumadas: new[] { Prumada("A", 1000, 1000), Prumada("B", 1000, 2000), Prumada("C", 1000, 3000) },
                destinos: new[] { FachadaLeste }, usuario: new[] { new Ponto(5000, 6000, 0) })).Trecho2;
            Assert.Equal(-435 - Math.Sqrt(210 * 210 + 50 * 50) / 100, trecho2.Pontos[0].Z, 6);
        }

        [Fact]
        public void SaidaDoShaftNoTrecho2ContaADescidaDaCurva()
        {
            // Entre a laje e o forro de baixo há 200 mm. Com os 80 da descida, o tubo de 110 fica a 10 mm do forro, menos que a
            // folga de 30. Sem a descida, só com a folga da laje, ficaria a 60.
            VerificacaoDoLocal verificacao = DoUsuario(Analisar(Pedido(abaixo: Abaixo(PredioFicticio.Com(Forro(2800))),
                destinos: new[] { DestinoNoMeio }, usuario: new[] { NoDestinoDoMeio }))).Verificacao;

            Assert.Equal(MotivoDeDescarte.SemQueda, verificacao.Motivo);
            Assert.Equal("destino", verificacao.Referencia);
        }

        [Theory]
        [InlineData(0, 2915)] // laje em 3000, menos os 55 mm do raio e os 30 da folga
        [InlineData(30, 2915)]
        [InlineData(80, 2865)]
        public void ASaidaDaPrumadaGuardaAFolgaDaLaje(double descidaDaCurvaMm, double eixoMm) => Assert.Equal(eixoMm,
            ViavelDoUsuario(Pedido(descidaDaCurvaMm: descidaDaCurvaMm, usuario: new[] { NoAmbiente })).Trecho1[0].Pontos[0].Z, 6);

        [Fact]
        public void VigasETravessiasDaLinhaVemDosDoisTrechosSemRepetir()
        {
            // As duas prumadas atravessam a parede W1 e passam sob a viga V1; embaixo, o trecho 2 passa sob a V2.
            PavimentoLido analisado = PredioFicticio.Com(
                PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 2000, 0, 2150, 8000, 0, 3000),
                PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 3000, 0, 3200, 8000, 2800, 3150));
            PavimentoLido abaixo = Abaixo(PredioFicticio.Com(
                PredioFicticio.Bloco("V2", CategoriaDoPrisma.Viga, 6000, 0, 6200, 8000, 2800, 3150)));

            LocalAnalisado local = ViavelDoUsuario(Pedido(analisado, abaixo,
                prumadas: new[] { Prumada("A", 1000, 1000), Prumada("B", 1000, 3000) }, destinos: new[] { FachadaLeste },
                usuario: new[] { NoAmbiente }));

            Assert.Equal(new[] { "V1", "V2" }, local.Vigas);
            Assert.Equal(new[] { "W1" }, local.Travessias);
        }

        // A viga acaba em y = 4000.
        private static IReadOnlyList<Rota> PertoDaVigaComDoisDiametros(double topoDoForroMm) => ViavelDoUsuario(Pedido(
            PredioFicticio.Com(Forro(topoDoForroMm), PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 3000, 0, 3200, 4000, 2750, 3150)),
            prumadas: new[] { Prumada("A", 1000, 1000), Prumada("B", 1000, 2000, dnMm: 150) }, usuario: new[] { NoAmbiente })).Trecho1;

        [Fact]
        public void CadaPrumadaUsaAGradeDoSeuDiametro()
        {
            // Entre o forro e a viga sobram 200 mm: o tubo de 110 passa com as folgas de 30 mm, e o de 160 contorna a viga.
            IReadOnlyList<Rota> rotas = PertoDaVigaComDoisDiametros(topoDoForroMm: 2550);

            Assert.Equal(new[] { "V1" }, rotas[0].Vigas);
            Assert.InRange(rotas[0].ComprimentoMm, 2800, 3100);
            Assert.Empty(rotas[1].Vigas);
            Assert.True(rotas[1].ComprimentoMm > 6000);
        }

        [Fact]
        public void ComOForroMaisBaixoCadaPrumadaUsaAGradeDoSeuDiametro()
        {
            // As duas só passam com o forro mais baixo, e o de 110 também contorna a viga: sob ela, ele pediria 280 mm.
            IReadOnlyList<Rota> rotas = PertoDaVigaComDoisDiametros(topoDoForroMm: 2850);

            Assert.All(rotas, r => Assert.Empty(r.Vigas));
            // Em volta da ponta da viga, pelos centros em y = 4150: 70,71 + 1200 + 19 × 141,42 + 300 + 7 × 141,42 + 2400. O de 160 anda
            // 1000 mm a menos.
            Assert.Equal(7647.63, rotas[0].ComprimentoMm, 2);
            Assert.Equal(6647.63, rotas[1].ComprimentoMm, 2);
            // Da laje, em 3000, o eixo sai 80 mm e o raio abaixo, e cai 1%. O forro pede o raio e mais 30 mm.
            Assert.Equal(2865 - 2935 - 0.01 * rotas[0].ComprimentoMm, rotas[0].SobraMm, 6);
            Assert.Equal(2840 - 2960 - 0.01 * rotas[1].ComprimentoMm, rotas[1].SobraMm, 6);
        }

        [Fact]
        public void OrdenaPorFaixaDepoisSobra()
        {
            LocalAnalisado curtoEApertado = ComRota(10100, 40), folgado = ComRota(10400, 90), longo = ComRota(10600, 200);
            Assert.Equal(new[] { folgado, curtoEApertado, longo }, AnaliseDeShafts.Ordenar(new[] { longo, curtoEApertado, folgado }));
        }

        [Fact]
        public void OQuePedeRebaixoFicaEntreOsViaveisEOsReprovados()
        {
            // Sobra zero passa com o forro de hoje e fica com os viáveis.
            // Entre os que pedem rebaixo, a ordem é a mesma: a faixa de comprimento e, nela, o menor rebaixo.
            LocalAnalisado longo = ComRota(9000, 5), semSobra = ComRota(9500, 0), menorRebaixo = ComRota(1400, -10),
                maiorRebaixo = ComRota(1100, -20), outraFaixa = ComRota(1600, -5), reprovado = new LocalAnalisado(longo.Local,
                    new VerificacaoDoLocal(MotivoDeDescarte.SemQueda, "A", null, new string[0]), new Rota[0], null, new string[0],
                    redes: 1);

            Assert.Equal(new[] { longo, semSobra, menorRebaixo, maiorRebaixo, outraFaixa, reprovado },
                AnaliseDeShafts.Ordenar(new[] { reprovado, outraFaixa, maiorRebaixo, semSobra, menorRebaixo, longo }));
        }

        [Fact]
        public void RuidoDaContaNaoDecideAOrdem()
        {
            LocalAnalisado aLeste = ComRota(10200, 90 + 1e-12, x: 2000), aOeste = ComRota(10200 + 1e-12, 90, x: 1000);
            Assert.Equal(new[] { aOeste, aLeste }, AnaliseDeShafts.Ordenar(new[] { aLeste, aOeste }));
        }

        [Fact]
        public void NoEmpateValeOMenorComprimentoDepoisAPosicao()
        {
            // Todos na faixa de 1000 a 1500 mm e com a mesma sobra. O mais curto fica mais a leste que os outros.
            LocalAnalisado curto = ComRota(1200, 90, x: 3000), aOeste = ComRota(1400, 90, x: 1000, y: 2000),
                aoSul = ComRota(1400, 90, x: 2000, y: 1000), aoNorte = ComRota(1400, 90, x: 2000, y: 2000);
            Assert.Equal(new[] { curto, aOeste, aoSul, aoNorte }, AnaliseDeShafts.Ordenar(new[] { aoNorte, aoSul, aOeste, curto }));
        }

        [Fact]
        public void QuemChegaVemAntes()
        {
            LocalAnalisado curtoQuePara = ComDescida(SituacaoDaDescida.Para, 1000, 90),
                longoQueChega = ComDescida(SituacaoDaDescida.ChegaAoFim, 9000, 5);
            Assert.Equal(new[] { longoQueChega, curtoQuePara }, AnaliseDeShafts.Ordenar(new[] { curtoQuePara, longoQueChega }));
        }

        [Fact]
        public void PrefereContinuarMaisAndaresAntesDoProximoDesvio()
        {
            LocalAnalisado chega = ComDescida(SituacaoDaDescida.ChegaAoFim, 9000, 5),
                curta = ComDescida(SituacaoDaDescida.NaoConferida, 1000, 90, vencidos: 1),
                para = ComDescida(SituacaoDaDescida.Para, 2000, 90, vencidos: 2),
                longa = ComDescida(SituacaoDaDescida.NaoConferida, 3000, 90, vencidos: 3),
                continua = ComDescida(SituacaoDaDescida.Para, 4000, 90, vencidos: 3),
                bloqueada = ComDescida(SituacaoDaDescida.NaoDesce, 500, 100, vencidos: 0);
            Assert.Equal(new[] { chega, continua, para, longa, curta, bloqueada },
                AnaliseDeShafts.Ordenar(new[] { bloqueada, longa, para, curta, chega, continua }));
        }

        [Fact]
        public void NaTransicaoEvitaAPrumadaQuaseEncostadaNaViga()
        {
            var rente = ComDescida(SituacaoDaDescida.ChegaAoFim, 1010, 80, folgaMm: 0.2);
            var estreita = ComDescida(SituacaoDaDescida.ChegaAoFim, 1100, 60, folgaMm: 10);
            var livre = ComDescida(SituacaoDaDescida.ChegaAoFim, 1380, 50);
            Assert.Equal(new[] { livre, estreita, rente }, AnaliseDeShafts.Ordenar(new[] { rente, estreita, livre }));
        }

        [Fact]
        public void EntreDesviosCompletosEvitaGrandeRebaixoMasNaoDaAVoltaPorUmMilimetro()
        {
            var curto = ComDescida(SituacaoDaDescida.ChegaAoFim, 920, -160.8);
            var equilibrado = ComDescida(SituacaoDaDescida.ChegaAoFim, 3110, -17.7);
            var volta = ComDescida(SituacaoDaDescida.ChegaAoFim, 7700, -16.7);
            var travado = ComDescida(SituacaoDaDescida.NaoDesce, 300, 40, vencidos: 0);
            Assert.Equal(new[] { equilibrado, volta, curto, travado },
                AnaliseDeShafts.Ordenar(new[] { travado, curto, volta, equilibrado }));
        }

        [Fact]
        public void SoQuemTemDescidaENaoChegaVaiParaTras()
        {
            LocalAnalisado chega = ComDescida(SituacaoDaDescida.ChegaAoFim, 9000, 5),
                naoDesce = ComDescida(SituacaoDaDescida.NaoDesce, 1000, 90, vencidos: 0),
                semDescida = ComRota(9500, 5);
            Assert.Equal(new[] { chega, semDescida, naoDesce }, AnaliseDeShafts.Ordenar(new[] { naoDesce, semDescida, chega }));
        }

        [Fact]
        public void ForroContinuaVindoAntesDaDescida()
        {
            LocalAnalisado cabeEPara = ComDescida(SituacaoDaDescida.Para, 9000, 5),
                pedeRebaixoEChega = ComDescida(SituacaoDaDescida.ChegaAoFim, 1000, -10);
            Assert.Equal(new[] { cabeEPara, pedeRebaixoEChega }, AnaliseDeShafts.Ordenar(new[] { pedeRebaixoEChega, cabeEPara }));
        }

        [Fact]
        public void MesmaEntradaMesmoResultado()
        {
            PavimentoLido predio = PredioFicticio.Com(ParedeAoNorte());
            var embaralhado = new PavimentoLido(predio.NivelMm, predio.NivelAcimaMm, predio.Elementos.Reverse().ToList());
            var semShaft = new[] { PredioFicticio.Retangulo(4000, 3000, 5000, 5000) };
            ResultadoDaAnalise primeiro = Analisar(Pedido(predio, semShaft: semShaft)),
                segundo = Analisar(Pedido(predio, semShaft: semShaft)), doEmbaralhado = Analisar(Pedido(embaralhado, semShaft: semShaft));

            Assert.NotEmpty(primeiro.Locais);
            Assert.NotEmpty(primeiro.Descartados);
            Assert.Equal(Retrato(primeiro.Locais), Retrato(segundo.Locais));
            Assert.Equal(Retrato(primeiro.Locais), Retrato(doEmbaralhado.Locais));
            Assert.Equal(Retrato(primeiro.Descartados), Retrato(doEmbaralhado.Descartados));
        }

        [Fact]
        public void PilarComCantoQuaseRepetidoAnalisa()
        {
            ResultadoDaAnalise Com(Prisma pilar) => Analisar(Pedido(PredioFicticio.Com(pilar)));
            ResultadoDaAnalise doLimpo = Com(PredioFicticio.Bloco("P1", CategoriaDoPrisma.Pilar, 0, 0, 300, 600, 0, 3000)),
                doSujo = Com(GeradorDeCandidatosTests.PilarComCantoQuaseRepetido());

            Assert.NotEmpty(doLimpo.Locais);
            Assert.Equal(Caixas(doLimpo), Caixas(doSujo));
            Assert.Equal(doLimpo.Descartados.Count, doSujo.Descartados.Count);
        }

        [Fact]
        public void FicaUmLocalPorFace()
        {
            // São 58 locais viáveis em seis faces: as quatro do pilar e as duas compridas da parede.
            List<LocalAnalisado> achados = Achados(Analisar(Pedido(PredioFicticio.Com(ParedeAoNorte()),
                prumadas: new[] { Prumada("A", 1000, 1000) }))).ToList();

            Assert.Equal(6, achados.Count);
            Assert.Equal(6, achados.Select(a => (a.Local.Apoio, a.Local.Face)).Distinct().Count());
        }

        [Fact]
        public void FacesDeMesmoIndiceEmOutroApoioFicam()
        {
            // Dois pilares iguais a 50 mm um do outro: as faces sul têm o mesmo índice.
            LocalDeShaft[] aoSul = Achados(Analisar(Pedido(PredioFicticio.Com(
                PredioFicticio.Bloco("P1", CategoriaDoPrisma.Pilar, 4000, 4000, 4300, 4300, 0, 3000),
                PredioFicticio.Bloco("P2", CategoriaDoPrisma.Pilar, 4350, 4000, 4650, 4300, 0, 3000)))))
                .Select(l => l.Local).Where(l => l.Centro.Y < 4000).OrderBy(l => l.Centro.X).ToArray();

            Assert.Equal(new[] { "P1", "P2" }, aoSul.Select(l => l.Apoio));
            Assert.Equal(aoSul[0].Face, aoSul[1].Face);
        }

        [Theory]
        [InlineData(300, 1)] // o shaft tem 210 de profundidade: entre os pilares só cabe um
        [InlineData(420, 2)] // cabem dois encostados, e encostar não é sobrepor
        public void LocalQueSobrepoeOutroDaListaSai(double entreOsPilaresMm, int noVao)
        {
            // Pilares de 300 mm, a largura do shaft: cada face tem um local só, e as que dão para o vão são de apoios diferentes.
            double doOutroMm = 4300 + entreOsPilaresMm;
            IEnumerable<LocalAnalisado> achados = Achados(Analisar(Pedido(PredioFicticio.Com(
                PredioFicticio.Bloco("P1", CategoriaDoPrisma.Pilar, 4000, 4000, 4300, 4300, 0, 3000),
                PredioFicticio.Bloco("P2", CategoriaDoPrisma.Pilar, doOutroMm, 4000, doOutroMm + 300, 4300, 0, 3000)),
                dimensoes: new DimensoesDoShaft(300, 210))));

            Assert.Equal(noVao, achados.Count(l => l.Local.Centro.X > 4300 && l.Local.Centro.X < doOutroMm));
        }

        [Theory]
        [InlineData(4000, 1000, false)] // entre os achados
        [InlineData(9700, 300, true)] // depois dos 20 achados
        public void PontoDoUsuarioNaoContaNoLimiteDaLista(double x, double y, bool noFim)
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(ComVinteEQuatroFaces(), usuario: new[] { new Ponto(x, y, 0) }));

            Assert.Equal(20, Achados(resultado).Count());
            Assert.Equal(21, resultado.Locais.Count);
            Assert.Equal(noFim, resultado.Locais.Last().Local.DoUsuario);
        }

        [Fact]
        public void CantoDeDuasParedesDaUmaLinha()
        {
            // Duas faces de cada parede e quatro do pilar. Na W1, a face norte já tem o local mais perto da prumada.
            string[] caixas = Caixas(Analisar(ComParedesEmT(new Ponto(1000, 1000, 0))));

            Assert.Single(caixas, c => c == "2550 2150 2760 2360");
            Assert.Single(caixas, c => c == "2190 2150 2400 2360");
            Assert.Equal(8, caixas.Length);
        }

        [Fact]
        public void FaceComOCantoOcupadoFicaComAProximaLivre()
        {
            // Com a prumada no canto, ele é o primeiro local das duas paredes: fica com a W1, e a W2 segue 250 mm adiante.
            string[] caixas = Caixas(Analisar(ComParedesEmT(NoCanto)));

            Assert.Equal(new[] { "2550 2150 2760 2360", "2550 2400 2760 2610" }, caixas.Take(2));
            Assert.Equal(8, caixas.Length);
        }

        [Fact]
        public void ComASaidaAFaceFicaComOLugarQueChega()
        {
            // O lugar da parede mais perto da prumada não chega: há um pilar embaixo dele.
            PavimentoLido predio = PredioFicticio.Com(ParedeAoNorte()), abaixo = Abaixo(PredioFicticio.Com(ParedeAoNorte(),
                PredioFicticio.Bloco("P2", CategoriaDoPrisma.Pilar, 2000, 5700, 2300, 6000, 0, 3000)));
            PavimentoDaDescida NaDescida(string nome, PavimentoLido pavimento) =>
                new PavimentoDaDescida(nome, pavimento, Regioes(null), Regioes(null), new PecaLida[0]);
            var caminho = new CaminhoDaDescida(NaDescida("Tipo", predio), new[] { NaDescida("Térreo", abaixo) },
                new SaidaDoEsgoto("Subsolo", -2 * AlturaDoPavimentoMm, noSolo: false), Regioes(null));
            LocalAnalisado NaFaceSul(CaminhoDaDescida descida) => Analisar(Pedido(predio, descida: descida)).Locais
                .Single(l => l.Local.Apoio == "W1" && l.Local.Centro.Y < 6000);

            LocalAnalisado maisPerto = NaFaceSul(null), queChega = NaFaceSul(caminho);
            Assert.True(queChega.Descida.ChegaAoFim);
            Assert.True(queChega.ComprimentoMm > maisPerto.ComprimentoMm);
        }

        [Fact]
        public void AchadoNoLugarDeMeuPontoNaoRepete()
        {
            ResultadoDaAnalise resultado = Analisar(ComParedesEmT(NoCanto, NoCanto));

            LocalAnalisado noCanto = Assert.Single(resultado.Locais, l => GeradorDeCandidatosTests.Caixa(l.Local) == "2550 2150 2760 2360");
            Assert.True(noCanto.Local.DoUsuario);
            // O achado que cedeu a linha continua a contar como mantido: a lista é a mesma de sem o clique.
            Assert.Equal(Caixas(Analisar(ComParedesEmT(NoCanto))).OrderBy(c => c), Caixas(resultado).OrderBy(c => c));
        }

        [Theory]
        [InlineData(5250, 4000, 5450, 4000, "5150 3895 5360 4105")] // na mesma face do pilar
        [InlineData(2600, 2165, 2565, 2200, "2550 2150 2760 2360")] // no canto, cada clique junto de uma parede
        [InlineData(2560, 3000, 2750, 3000, "2550 2895 2760 3105")] // no nicho, de costas um para o outro
        public void DoisCliquesNoMesmoLugarDaoUmaLinha(double x, double y, double outroX, double outroY, string caixa)
        {
            // As paredes em T e outra a 210 mm da W2, a profundidade do shaft.
            PavimentoLido predio = PredioFicticio.Com(GeradorDeCandidatosTests.W1(), GeradorDeCandidatosTests.W2(),
                PredioFicticio.Bloco("W3", CategoriaDoPrisma.ParedeLeve, 2760, 2150, 2910, 5000, 0, 3000));
            var cliques = new[] { new Ponto(x, y, 0), new Ponto(outroX, outroY, 0) };
            LocalAnalisado unico = ViavelDoUsuario(Pedido(predio, prumadas: new[] { Prumada("A", 8000, 4000) }, usuario: cliques));

            Assert.Equal(caixa, GeradorDeCandidatosTests.Caixa(unico.Local));
        }

        [Fact]
        public void CliquesQueSoSeSobrepoemFicamOsDois() => Assert.Equal(2, Analisar(ComParedesEmT(new Ponto(1000, 1000, 0),
            new Ponto(3500, 2255, 0), new Ponto(3600, 2255, 0))).Locais.Count(l => l.Local.DoUsuario && l.Viavel));

        [Fact]
        public void PontoDoUsuarioReprovadoFicaNaLista()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(abaixo: Abaixo(), destinos: new[] { DestinoNoMeio },
                usuario: new[] { NoAmbiente }, semShaft: new[] { PredioFicticio.Retangulo(3000, 0, 5000, 2000) }));

            LocalAnalisado doUsuario = resultado.Locais.Last();
            Assert.True(doUsuario.Local.DoUsuario);
            Assert.Equal(MotivoDeDescarte.AreaSemShaft, doUsuario.Verificacao.Motivo);
            Assert.Null(doUsuario.ComprimentoMm);
            Assert.Null(doUsuario.SobraMm);
            Assert.Empty(doUsuario.Trecho1);
            Assert.Null(doUsuario.Trecho2);
            Assert.All(Achados(resultado), l => Assert.True(l.Viavel));
            Assert.NotEmpty(Achados(resultado));
            Assert.DoesNotContain(resultado.Descartados, l => l.Local.DoUsuario);
        }

        [Fact]
        public void DescartadosSoTemLocaisAchadosEReprovados()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(semShaft: new[] { PredioFicticio.Retangulo(4000, 3000, 5000, 5000) }));

            Assert.NotEmpty(resultado.Descartados);
            Assert.All(resultado.Descartados, l =>
            {
                Assert.Equal(MotivoDeDescarte.AreaSemShaft, l.Verificacao.Motivo);
                Assert.Null(l.ComprimentoMm);
            });
            Assert.All(resultado.Locais, l => Assert.True(l.Viavel));
        }

        [Fact]
        public void LocalReprovadoNaoAceitaRota()
        {
            LocalAnalisado viavel = ComRota(1000, 100);
            Assert.Throws<ArgumentException>(() => new LocalAnalisado(viavel.Local,
                new VerificacaoDoLocal(MotivoDeDescarte.SemQueda, "A", null, new string[0]), viavel.Trecho1, null, new string[0],
                redes: 1));
        }

        [Theory]
        [InlineData(2550, true)]
        [InlineData(2830, false)] // a 170 mm da laje, sem queda até o destino: a marca tem de passar pela reprovação
        public void ShaftSugeridoContinuaMarcadoDepoisDasRotas(double topoDoForroDeBaixoMm, bool viavel)
        {
            LocalAnalisado local = DoUsuario(Analisar(Pedido(abaixo: Abaixo(PredioFicticio.Com(Forro(topoDoForroDeBaixoMm))),
                destinos: new[] { DestinoNoMeio }, usuario: new[] { NoAmbiente }, existentes: new[]
                    { new ShaftExistente("SH-01", SituacaoDoShaft.Sugerido, PredioFicticio.Retangulo(3895, 895, 4105, 1105)) })));

            Assert.Equal(viavel, local.Viavel);
            Assert.Equal("SH-01", local.Verificacao.JaInserido);
        }

        [Fact]
        public void SoOLugarDoShaftInseridoSaiMarcado()
        {
            LocalDeShaft primeiro = AnalisarParedeDe6m().Locais[0].Local;

            ResultadoDaAnalise resultado = AnalisarParedeDe6m(new ShaftExistente("SH-01", SituacaoDoShaft.Sugerido, primeiro.Retangulo));

            // O marcado, o do outro lado da parede e o próximo livre da mesma face.
            Assert.Equal(new[] { "2000 5790 2850 6000", "2000 6150 2850 6360", "3000 5790 3850 6000" }, Caixas(resultado));
            Assert.Equal(new[] { "SH-01", null, null }, resultado.Locais.Select(l => l.Verificacao.JaInserido));
        }

        [Theory]
        [InlineData(3000, "SH-01")] // no mesmo lugar de um local, que sai marcado
        [InlineData(3100, null)] // só sobrepõe o local, que sai com o aviso
        public void LocalQueBateEmShaftInseridoEntraMesmoComAFaceOcupada(double bordaOesteMm, string jaInserido)
        {
            ResultadoDaAnalise resultado = AnalisarParedeDe6m(new ShaftExistente("SH-01", SituacaoDoShaft.Sugerido,
                PredioFicticio.Retangulo(bordaOesteMm, 5790, bordaOesteMm + 850, 6000)));

            // Os dois primeiros ocupam as duas faces da parede.
            Assert.Equal(new[] { "2000 5790 2850 6000", "2000 6150 2850 6360", "3000 5790 3850 6000" }, Caixas(resultado));
            Assert.Equal(new[] { null, null, jaInserido }, resultado.Locais.Select(l => l.Verificacao.JaInserido));
            Assert.Equal(jaInserido == null, resultado.Locais[2].Avisos.Contains(
                "Sobrepõe o shaft sugerido SH-01. Se este local vale, marque o outro como Descartado."));
        }

        [Fact]
        public void LocalDoShaftInseridoFicaMesmoComVizinhoMaisBemColocado()
        {
            ResultadoDaAnalise resultado = AnalisarParedeDe6m(new ShaftExistente("SH-01", SituacaoDoShaft.Sugerido,
                PredioFicticio.Retangulo(2500, 5790, 3350, 6000)));

            // Os vizinhos que sobrepõem o marcado saem; a face dele ainda recebe o próximo lugar livre.
            Assert.Equal(new[] { "2500 5790 3350 6000", "2000 6150 2850 6360", "3500 5790 4350 6000" }, Caixas(resultado));
            Assert.Equal(new[] { "SH-01", null, null }, resultado.Locais.Select(l => l.Verificacao.JaInserido));
        }

        [Fact]
        public void ShaftDescartadoNaoPoeOutroLocalNaFace() =>
            Assert.Equal(2, AnalisarParedeDe6m(new ShaftExistente("SH-01", SituacaoDoShaft.Descartado,
                PredioFicticio.Retangulo(3000, 5790, 3850, 6000))).Locais.Count);

        [Theory]
        [InlineData(1000, 5790, 0)] // no primeiro local da lista
        [InlineData(7990, 6000, 19)] // numa face que, sem ele, o limite deixa de fora
        public void LocalQueBateEmShaftInseridoContaNoLimiteDaLista(double oesteMm, double sulMm, int linha)
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(ComVinteEQuatroFaces(), existentes: new[] { new ShaftExistente("SH-01",
                SituacaoDoShaft.Sugerido, PredioFicticio.Retangulo(oesteMm, sulMm, oesteMm + 210, sulMm + 210)) }));

            Assert.Equal("SH-01", resultado.Locais[linha].Verificacao.JaInserido);
            Assert.Equal(20, resultado.Locais.Count);
        }

        [Fact]
        public void PontoDoUsuarioNaoSaiPorVizinhanca()
        {
            // O clique encosta na face oeste do pilar, a 50 mm de um local achado nela.
            ResultadoDaAnalise resultado = Analisar(Pedido(usuario: new[] { new Ponto(4645, 3995, 0) }));

            LocalAnalisado doUsuario = DoUsuario(resultado);
            Assert.True(doUsuario.Viavel);
            Assert.Contains(Achados(resultado), l => l.Local.Apoio == doUsuario.Local.Apoio && l.Local.Face == doUsuario.Local.Face &&
                Math.Abs(l.Local.Centro.Y - doUsuario.Local.Centro.Y) <= 100 && Math.Abs(l.Local.Centro.X - doUsuario.Local.Centro.X) < 1);
        }

        [Fact]
        public void PontoDoUsuarioNaoTiraOLocalVizinho()
        {
            // O clique encosta na parede em frente à prumada, no meio de dois locais achados, e é o primeiro da lista.
            LocalDeShaft[] lista = Analisar(Pedido(PredioFicticio.Com(
                PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 2070, 6000, 8070, 6150, 0, 3000)),
                prumadas: new[] { Prumada("A", 5050, 5250) }, usuario: new[] { new Ponto(5050, 5990, 0) })).Locais
                .Select(l => l.Local).ToArray();

            Assert.True(lista[0].DoUsuario);
            Assert.Equal((lista[0].Apoio, lista[0].Face), (lista[1].Apoio, lista[1].Face));
            Assert.Equal(125, Math.Abs(lista[0].Centro.X - lista[1].Centro.X), 6);
        }

        [Theory]
        [InlineData(2715, 15, "só 15 mm")]
        [InlineData(2710.03, 19.97, "só 19,9 mm")] // truncada: quem lê 20 mm não entende o aviso
        [InlineData(2710.3, 19.7, "só 19,7 mm")] // a conta dá 19,69999...: truncada com o ruído, sairia 19,6
        [InlineData(2710, 20, null)]
        [InlineData(2730, 0, "só 0 mm")] // rente ao mínimo: o forro não precisa baixar
        public void SobraPequenaAvisa(double peDireitoMm, double sobraMm, string noAviso)
        {
            // A prumada e o clique no centro de uma célula: a rota tem comprimento zero.
            var noCentroDaCelula = new Ponto(1050, 1050, 0);
            LocalAnalisado local = ViavelDoUsuario(Pedido(PredioFicticio.SemForro(), alturas: Informadas(peDireitoMm),
                prumadas: new[] { Prumada("A", noCentroDaCelula.X, noCentroDaCelula.Y) }, usuario: new[] { noCentroDaCelula }));

            Assert.Equal(sobraMm, local.SobraMm.Value, 6);
            string aviso = local.Avisos.SingleOrDefault(a => a.StartsWith("Sobra de queda"));
            if (noAviso == null) Assert.Null(aviso);
            else Assert.StartsWith($"Sobra de queda de {noAviso}:", aviso);
            Assert.Contains("Solto no ambiente: pede aval da ARQ", local.Avisos);
        }

        [Fact]
        public void SobraPequenaSoNoTrecho2Avisa()
        {
            // O forro de baixo fica a 235 mm da laje: menos os 80 da descida, os 110 do tubo e os 30 da folga, sobram 15.
            LocalAnalisado local = ViavelDoUsuario(Pedido(abaixo: Abaixo(PredioFicticio.Com(Forro(2765))),
                destinos: new[] { DestinoNoMeio }, usuario: new[] { NoDestinoDoMeio }));

            Assert.True(local.Trecho1[0].SobraMm > 50);
            Assert.Equal(15, local.SobraMm.Value, 6);
            Assert.Contains(local.Avisos, a => a.StartsWith("Sobra de queda de só 15 mm:"));
        }

        [Fact]
        public void SemApoioEmbaixoAvisaSemMudarALista()
        {
            const string aviso = GeradorDeCandidatosTests.SemApoioEmbaixo;
            PavimentoLido semPilar = Abaixo(PredioFicticio.Sem("P1"));
            ResultadoDaAnalise semDestino = Analisar(Pedido(abaixo: semPilar));
            ResultadoDaAnalise comDestino = Analisar(Pedido(abaixo: semPilar, destinos: new[] { DestinoNoMeio }));

            Assert.All(semDestino.Locais, l => Assert.Equal(new[] { aviso }, l.Avisos));
            Assert.All(comDestino.Locais, l => Assert.DoesNotContain(aviso, l.Avisos));
            Assert.Equal(Retrato(Analisar(Pedido()).Locais), Retrato(semDestino.Locais));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ComAEstruturaLidaEhConferido(bool comDestino)
        {
            ResultadoDaAnalise resultado = Analisar(comDestino
                ? Pedido(ComEstruturaCompleta(), Abaixo(ComEstruturaCompleta()), destinos: new[] { DestinoNoMeio })
                : Pedido(ComEstruturaCompleta()));
            Assert.True(resultado.Conferido);
            Assert.Empty(resultado.Pendencias);
            Assert.DoesNotContain(resultado.Avisos, a => a.Contains("viga"));
            Assert.NotEmpty(resultado.Locais);
        }

        [Theory]
        [InlineData("L1", "laje do teto")]
        [InlineData("L0", "laje do piso")]
        public void SemLajeLidaNaoEhConferido(string faltando, string oQueFalta)
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(Sem(ComEstruturaCompleta(), faltando),
                alturas: Informadas(alturaAteALajeMm: 3000)));

            Assert.False(resultado.Conferido);
            string pendencia = Assert.Single(resultado.Pendencias);
            Assert.StartsWith($"Nenhuma {oQueFalta} lida: ", pendencia);
            Assert.EndsWith(" Se há laje ali, confira o vínculo da estrutura.", pendencia);
        }

        /// <summary>A estrutura completa mais estes elementos.</summary>
        private static PavimentoLido Completo(params Prisma[] mais) =>
            new PavimentoLido(0, AlturaDoPavimentoMm, ComEstruturaCompleta().Elementos.Concat(mais).ToList());

        /// <summary>Balcão a leste do prédio, no teto ou no piso, que o modelo não diz ser laje.</summary>
        private static Prisma Balcao(string referencia, int i, double fundoMm = 3000) => PredioFicticio.Bloco(referencia,
            CategoriaDoPrisma.LajeSuposta, 10500, 1300 * i, 12000, 1300 * i + 1200, fundoMm, fundoMm + 150);

        [Theory]
        [InlineData(6, "Laje 1, Laje 2, Laje 3, Laje 4, Laje 5…")]
        [InlineData(5, "Laje 1, Laje 2, Laje 3, Laje 4, Laje 5")]
        [InlineData(1, "Laje 1")]
        public void PisoContadoComoLajeSemOModeloDizerNaoEhConferido(int quantos, string quais)
        {
            Prisma[] balcoes = Enumerable.Range(1, quantos).Select(i => Balcao("Laje " + i, i - 1)).ToArray();
            ResultadoDaAnalise resultado = Analisar(Pedido(Completo(balcoes), alturas: Informadas(peDireitoMm: 2500)));

            Assert.False(resultado.Conferido);
            Assert.Equal($"Pisos que podem não ser laje, contados como laje por falta de outra no lugar: {quantos} ({quais}). " +
                "Confira neles o fundo da laje e o contorno. Se são lajes de 70 mm ou mais, marque-os como estruturais no modelo de " +
                "origem.", Assert.Single(resultado.Pendencias));
        }

        [Fact]
        public void PendenciaDosPisosContaElementosENaoAsPartesDeles()
        {
            // a laje 7 tem duas partes no teto; a 8 é o piso daqui e o teto do pavimento de baixo; a 9, só ele leu
            PavimentoLido analisado = Completo(Balcao("Laje 7 (EST)", 0), Balcao("Laje 7, parte 2 (EST)", 1),
                Balcao("Laje 8 (EST)", 0, fundoMm: -150)), abaixo = Abaixo(Completo(Balcao("Laje 8 (EST)", 0), Balcao("Laje 9 (EST)", 1)));
            string PendenciaCom(params Ponto[][] destinos) => Assert.Single(Analisar(Pedido(analisado, abaixo,
                alturas: Informadas(peDireitoMm: 2500), alturasDoAbaixo: Informadas(peDireitoMm: 2500), destinos: destinos)).Pendencias);

            Assert.Contains(": 3 (Laje 7 (EST), Laje 8 (EST), Laje 9 (EST)).", PendenciaCom(DestinoNoMeio));
            Assert.Contains(": 2 (Laje 7 (EST), Laje 8 (EST)).", PendenciaCom()); // sem destino, nada corre no teto de baixo
        }

        [Fact]
        public void PisoQueALajeCobreNaoMarcaOResultado()
        {
            Assert.True(Analisar(Pedido(Completo(
                PredioFicticio.Bloco("Laje 9", CategoriaDoPrisma.LajeSuposta, 0, 0, 10000, 8000, 3150, 3230)))).Conferido);
        }

        /// <summary>O painel do meio do teto não chegou à leitura, e o forro continua embaixo dele.</summary>
        [Theory]
        [InlineData(false, 8000, "16", "pavimento analisado")]
        [InlineData(true, 8000, "16", "pavimento de baixo")]
        [InlineData(false, 6150, "0,8", "pavimento analisado")] // uma fila de células de 100 mm já marca o resultado
        public void ForroSemLajeLidaEmCimaNaoEhConferido(bool noDeBaixo, double ateMm, string areaM2, string onde)
        {
            PavimentoLido completo = ComEstruturaCompleta(), semOMeio = new PavimentoLido(0, AlturaDoPavimentoMm,
                Sem(completo, "L1").Elementos
                    .Append(PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 5000, 8000, 3000, 3150))
                    .Append(PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, ateMm, 0, 10000, 8000, 3000, 3150)).ToList());
            ResultadoDaAnalise resultado = Analisar(noDeBaixo
                ? Pedido(completo, Abaixo(semOMeio), destinos: new[] { DestinoNoMeio }) : Pedido(semOMeio, Abaixo(completo)));

            Assert.False(resultado.Conferido);
            Assert.Equal($"Parte do forro do {onde}, {areaM2} m² (F1), não tem laje lida em cima, e o entreforro ali não foi conferido. " +
                "Confira o vínculo da estrutura. Se ali não há laje, como sob beiral ou marquise, nada falta.",
                Assert.Single(resultado.Pendencias));
        }

        /// <summary>Prédio de laje plana não tem viga, e a análise não sabe se ela faltou na leitura: quem responde é o usuário.
        /// </summary>
        [Theory]
        [InlineData("V1", "Nenhuma viga do teto lida: as rotas não foram conferidas contra vigas.")]
        [InlineData("V0", "Nenhuma viga do piso lida: a descida do shaft não foi conferida contra vigas.")]
        public void SemVigaLidaNaoEhConferido(string faltando, string pendencia)
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(Sem(ComEstruturaCompleta(), faltando)));

            Assert.False(resultado.Conferido);
            Assert.Equal(pendencia + " Se o prédio tem vigas, confira o vínculo da estrutura.", Assert.Single(resultado.Pendencias));
            Assert.DoesNotContain(resultado.Avisos, a => a.Contains("viga"));
        }

        /// <summary>Uma peça da arquitetura no pavimento basta para dizer que ela foi lida.</summary>
        [Theory]
        [InlineData(null)]
        [InlineData(CategoriaDoPrisma.ParedeLeve)]
        [InlineData(CategoriaDoPrisma.PortaOuJanela)]
        [InlineData(CategoriaDoPrisma.Forro)]
        public void SemArquiteturaLidaNaoEhConferido(CategoriaDoPrisma? daArquitetura)
        {
            // Laje, viga, pilar e parede estrutural vêm da estrutura. O piso acabado fica, e não conta.
            List<Prisma> lidos = Sem(ComEstruturaCompleta(), "F1").Elementos
                .Append(PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeEstrutural, 2000, 6000, 8000, 6150, 0, 3000)).ToList();
            if (daArquitetura.HasValue) lidos.Add(PredioFicticio.Bloco("X1", daArquitetura.Value, 2000, 1000, 3000, 1150, 2500, 2550));

            ResultadoDaAnalise resultado = Analisar(Pedido(new PavimentoLido(0, AlturaDoPavimentoMm, lidos),
                alturas: Informadas(peDireitoMm: 2500)));

            Assert.Equal(daArquitetura.HasValue ? new string[0] : new[]
            {
                "Nenhuma parede, porta nem forro da arquitetura foi lido: os locais e as rotas não foram conferidos contra eles. Se o " +
                    "prédio tem arquitetura, confira o vínculo dela.",
            }, resultado.Pendencias);
            Assert.Equal(daArquitetura.HasValue, resultado.Conferido);
            Assert.DoesNotContain(resultado.Avisos, a => a.Contains("arquitetura"));
        }

        [Fact]
        public void ComDestinoAEstruturaEntreOsPavimentosEhLidaPelosDoisLados()
        {
            // O analisado está completo; no de baixo faltam a laje e a viga do teto, que são o piso do analisado.
            PavimentoLido completo = ComEstruturaCompleta();
            ResultadoDaAnalise resultado = Analisar(Pedido(completo, Abaixo(Sem(Sem(completo, "L1"), "V1")),
                alturasDoAbaixo: Informadas(alturaAteALajeMm: 3000), destinos: new[] { DestinoNoMeio }));

            Assert.Equal(new[]
            {
                "Nenhuma laje do piso lida: a borda e as aberturas da laje sob o shaft não foram conferidas, e a rota até o " +
                    "destino não foi conferida contra ela. Se há laje ali, confira o vínculo da estrutura.",
                "Nenhuma viga do piso lida: a descida do shaft e a rota até o destino não foram conferidas contra vigas. Se o " +
                    "prédio tem vigas, confira o vínculo da estrutura.",
            }, resultado.Pendencias);
        }

        [Fact]
        public void SemDestinoOPavimentoDeBaixoNaoGeraPendenciaNemAviso()
        {
            PavimentoLido completo = ComEstruturaCompleta();
            ResultadoDaAnalise resultado = Analisar(Pedido(completo, Abaixo(Sem(Sem(completo, "L1"), "V1"))));

            Assert.Empty(resultado.Pendencias);
            Assert.DoesNotContain(resultado.Avisos, a => a.Contains("viga"));
        }

        [Fact]
        public void SemLajeUsaAAlturaInformada()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(PredioFicticio.SemLajeDoTeto(), alturas: Informadas(alturaAteALajeMm: 2900)));

            // Dois locais viáveis em cada face do pilar, a 90 mm um do outro: fica um por face.
            Assert.Equal(4, resultado.Locais.Count);
            Assert.InRange(resultado.Locais[0].ComprimentoMm.Value, 3770, 3772);
            Assert.InRange(resultado.Locais[0].SobraMm.Value, 92, 93);
            Assert.False(resultado.Conferido);
            Assert.Contains(resultado.Pendencias, p => p.Contains("laje do teto"));
        }

        [Fact]
        public void NoAmbienteSemForroValeOInformadoENaoOForroAoLado()
        {
            // O forro lido, com o topo em 2400, acaba em x = 5000, a 195 mm do centro do shaft. Dali em diante o pé-direito informado põe
            // o topo em 2750 e pede o eixo em 2835. O tubo entra sob a viga em 2615, em x = 2850, e cai mais 23 mm até x = 5150.
            PavimentoLido predio = PredioFicticio.Com(
                PredioFicticio.Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 5000, 8000, 2350, 2400),
                PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 3000, 0, 3200, 8000, 2700, 3150),
                PredioFicticio.Bloco("P1", CategoriaDoPrisma.Pilar, 5300, 3850, 5600, 4150, 0, 3000));

            LocalAnalisado local = ViavelDoUsuario(Pedido(predio, alturas: Informadas(peDireitoMm: 2700),
                prumadas: new[] { Prumada("A", 500, 4000) }, usuario: new[] { new Ponto(5195, 4000, 0) }));

            Assert.Equal(2592 - 2835, local.SobraMm.Value, 3);
            Assert.Equal("O forro teria de baixar 243 mm.", RebaixoNosAvisos(local));
        }

        [Fact]
        public void SobAParedeEntreDoisForrosLidosOInformadoNaoVale()
        {
            // Os dois forros, com o topo em 2400, pedem o eixo em 2485 e param nas faces da parede. O pé-direito informado é o da faixa sem
            // forro, ao norte. O tubo parte de 2865 e anda 70,7 mm até o centro da primeira célula e mais 6,3 m até x = 6850.
            PavimentoLido predio = PredioFicticio.Com(
                PredioFicticio.Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 5060, 6000, 2350, 2400),
                PredioFicticio.Bloco("F2", CategoriaDoPrisma.Forro, 5260, 0, 10000, 6000, 2350, 2400),
                PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 5060, 0, 5260, 6000, 0, 3000),
                PredioFicticio.Bloco("P1", CategoriaDoPrisma.Pilar, 7000, 2850, 7300, 3150, 0, 3000));

            LocalAnalisado local = ViavelDoUsuario(Pedido(predio, alturas: Informadas(peDireitoMm: 2700),
                prumadas: new[] { Prumada("A", 500, 3000) }, usuario: new[] { new Ponto(6895, 3000, 0) }));

            Assert.Equal(2865 - 63.707 - 2485, local.SobraMm.Value, 2);
        }

        [Fact]
        public void PendenciaDaLeituraMarcaOResultado()
        {
            const string pendencia = "Vínculo \"EST\" descarregado: vigas não conferidas";
            ResultadoDaAnalise resultado = Analisar(Pedido(ComEstruturaCompleta(), pendencias: new[] { pendencia }));
            Assert.False(resultado.Conferido);
            Assert.Equal(new[] { pendencia }, resultado.Pendencias);
        }

        [Fact]
        public void AvisoDaLeituraNaoMarcaOResultado()
        {
            const string aviso = "Viga 1234 inclinada: lida pela envoltória";
            ResultadoDaAnalise resultado = Analisar(Pedido(ComEstruturaCompleta(), avisosDaLeitura: new[] { aviso }));

            Assert.True(resultado.Conferido);
            Assert.Equal(Analisar(Pedido(ComEstruturaCompleta())).Avisos.Prepend(aviso), resultado.Avisos);
        }

        [Fact]
        public void TextoQueAsLeiturasDosDoisPavimentosRepetemSaiUmaVez()
        {
            const string pendencia = "Vínculo \"EST\" descarregado: vigas não conferidas", outra = "Pilar 1234 ilegível";
            const string aviso = "Viga 1234 inclinada: lida pela envoltória";
            ResultadoDaAnalise resultado = Analisar(Pedido(ComEstruturaCompleta(),
                pendencias: new[] { pendencia, outra, pendencia }, avisosDaLeitura: new[] { aviso, aviso }));

            Assert.Equal(new[] { pendencia, outra }, resultado.Pendencias);
            Assert.Single(resultado.Avisos, aviso);
        }

        /// <summary>O piso acabado e o fundo da laje num ponto do ambiente: dizem de que pavimento são as alturas.</summary>
        private static (double PisoMm, double LajeMm, OrigemDaMedida DaLaje) NoPonto(AlturasDoPavimento alturas) =>
            (alturas.PisoAcabado(NoAmbiente).ValorMm, alturas.FundoDaLaje(NoAmbiente).ValorMm, alturas.FundoDaLaje(NoAmbiente).Origem);

        [Fact]
        public void ResultadoTrazAsAlturasQueAAnaliseMediu()
        {
            PavimentoLido analisado = PredioFicticio.Com(
                PredioFicticio.Bloco("A1", CategoriaDoPrisma.Piso, 0, 0, 10000, 8000, -50, 30),
                PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 10000, 8000, 2980, 3150));
            ResultadoDaAnalise semDestino = Analisar(Pedido(analisado, Abaixo()));
            ResultadoDaAnalise comDestino = Analisar(Pedido(analisado, Abaixo(), destinos: new[] { DestinoNoMeio }));

            Assert.Equal((30, 2980, OrigemDaMedida.Lida), NoPonto(semDestino.AlturasDoAnalisado));
            Assert.Null(semDestino.AlturasDoAbaixo);
            Assert.Equal((30, 2980, OrigemDaMedida.Lida), NoPonto(comDestino.AlturasDoAnalisado));
            Assert.Equal((-3150, -150, OrigemDaMedida.Lida), NoPonto(comDestino.AlturasDoAbaixo));
        }

        [Fact]
        public void AlturaInformadaSaiNoResultadoComAOrigem() => Assert.Equal((0, 2900, OrigemDaMedida.Informada),
            NoPonto(Analisar(Pedido(PredioFicticio.SemLajeDoTeto(), alturas: Informadas(alturaAteALajeMm: 2900))).AlturasDoAnalisado));

        [Fact]
        public void DestinoInalcancavelDizQueEDestino()
        {
            var cerca = new[]
            {
                PredioFicticio.Retangulo(7400, 2400, 9600, 2600), PredioFicticio.Retangulo(7400, 4400, 9600, 4600),
                PredioFicticio.Retangulo(7400, 2400, 7600, 4600), PredioFicticio.Retangulo(9400, 2400, 9600, 4600),
            };
            LocalAnalisado local = DoUsuario(Analisar(Pedido(abaixo: Abaixo(), destinos: new[] { DestinoNoMeio }, semTubo: cerca,
                usuario: new[] { NoAmbiente })));

            Assert.Equal(MotivoDeDescarte.SemRota, local.Verificacao.Motivo);
            Assert.Equal("destino", local.Verificacao.Referencia);
            Assert.Empty(local.Trecho1);
            Assert.Null(local.ComprimentoMm);
        }

        [Fact]
        public void DestinoSemEspacoEhRecusado()
        {
            string texto = Recusa(Pedido(abaixo: Abaixo(), destinos: new[] { DestinoNoMeio },
                semTubo: new[] { PredioFicticio.Retangulo(7500, 2500, 9500, 4500) }, usuario: new[] { NoAmbiente }));
            Assert.Equal("Nenhum destino tem espaço livre para o tubo no pavimento de baixo. Aumente a área do destino ou mude-a " +
                "de lugar.", texto);
        }

        [Fact]
        public void DestinoSemEntreforroRecusaComOsNumeros()
        {
            string texto = Recusa(Pedido(abaixo: Abaixo(PredioFicticio.Com(Forro(2850))), destinos: new[] { DestinoNoMeio }));
            Assert.Equal("O tubo não cabe em nenhum destino. O maior entreforro do pavimento de baixo tem 150 mm. O tubo de 110 mm " +
                "precisa de 220 mm na saída e de mais 10 mm por metro de rota. Baixe o forro de lá ou tire o destino.", texto);
        }

        [Fact]
        public void ValeODestinoMaisProximo()
        {
            LocalAnalisado local = ViavelDoUsuario(Pedido(abaixo: Abaixo(),
                destinos: new[] { PredioFicticio.Retangulo(4400, 900, 4600, 1100), DestinoNoMeio },
                semTubo: new[] { PredioFicticio.Retangulo(4200, 700, 4900, 1300) }, usuario: new[] { new Ponto(3500, 1000, 0) }));

            Ponto chegada = local.Trecho2.Pontos[local.Trecho2.Pontos.Count - 1];
            Assert.InRange(chegada.X, 8000, 9000);
            Assert.InRange(chegada.Y, 3000, 4000);
            Assert.InRange(local.Trecho2.ComprimentoMm, 5327, 5329);
            Assert.InRange(local.Trecho1[0].ComprimentoMm, 4064, 4066);
        }

        [Theory]
        [InlineData(false, false, 5000)]
        [InlineData(true, false, 9280)] // 14 diagonais e 73 passos retos: a quina da área em duas curvas de 45 graus
        [InlineData(false, true, 5000)]
        public void AreaSemTuboValeNoPavimentoDeBaixo(bool semTubo, bool semShaft, double trecho2Mm)
        {
            var area = new[] { PredioFicticio.Retangulo(5500, 0, 6500, 6000) };
            LocalAnalisado local = ViavelDoUsuario(Pedido(abaixo: Abaixo(), prumadas: new[] { Prumada("A", 1000, 1000) },
                destinos: new[] { FachadaLeste }, semTubo: semTubo ? area : null, semShaft: semShaft ? area : null,
                usuario: new[] { NoAmbiente }));

            Assert.InRange(local.Trecho2.ComprimentoMm, trecho2Mm - 1, trecho2Mm + 1);
            Assert.InRange(local.Trecho1[0].ComprimentoMm, 2970, 2972);
        }

        [Fact]
        public void AreaSemTuboTambemEAreaSemShaft()
        {
            LocalAnalisado local = DoUsuario(Analisar(Pedido(usuario: new[] { NoAmbiente },
                semTubo: new[] { PredioFicticio.Retangulo(3900, 900, 4100, 1100) })));
            Assert.Equal(MotivoDeDescarte.AreaSemShaft, local.Verificacao.Motivo);
        }

        [Fact]
        public void VentilacaoAvisaQueNaoFoiTracada()
        {
            ResultadoDaAnalise Com(params PrumadaDeEntrada[] prumadas) => Analisar(Pedido(abaixo: Abaixo(), prumadas: prumadas,
                dimensoes: new DimensoesDoShaft(400, 210), destinos: new[] { DestinoNoMeio }, usuario: new[] { NoAmbiente }));
            PrumadaDeEntrada esgoto = Prumada("A", 1000, 4000), ventilacao = Prumada("CV-3", 1000, 6000, 75, rede: RedeDaPrumada.Ventilacao);
            ResultadoDaAnalise semEla = Com(esgoto), comEla = Com(esgoto, ventilacao);

            Assert.Contains("A ventilação e o pluvial não foram traçados e só ocupam espaço no shaft: CV-3.", comEla.Avisos);
            Assert.DoesNotContain(semEla.Avisos, a => a.Contains("ventilação"));
            Assert.Single(DoUsuario(comEla).Trecho1);
            Assert.Equal(DoUsuario(semEla).ComprimentoMm.Value, DoUsuario(comEla).ComprimentoMm.Value);
        }

        [Fact]
        public void PluvialSoOcupaEspaco()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(usuario: new[] { NoAmbiente }, prumadas: new[]
                { Prumada("Pluvial 2", 1000, 6000, rede: RedeDaPrumada.Pluvial), Prumada("Esgoto 1", 1000, 4000) }));

            Rota rota = Assert.Single(DoUsuario(resultado).Trecho1);
            Assert.InRange(rota.Pontos[0].Y, 3900, 4100); // sai do esgoto, e não do pluvial
            Assert.Contains("A ventilação e o pluvial não foram traçados e só ocupam espaço no shaft: Pluvial 2.",
                resultado.Avisos);
        }

        [Fact]
        public void EntreforroBaixoAvisaQuantoFalta()
        {
            // O forro a 170 mm da laje: lido, informado onde falta e informado no lugar do lido.
            var naPrumada = new[] { new Ponto(1000, 4000, 0) };
            foreach (PedidoDeAnalise pedido in new[]
            {
                Pedido(PredioFicticio.Com(Forro(2830)), usuario: naPrumada),
                Pedido(PredioFicticio.SemForro(), alturas: Informadas(2780), usuario: naPrumada),
                Pedido(alturas: Informadas(2780, peDireitoEmTodoOPavimento: true), usuario: naPrumada),
            })
            {
                ResultadoDaAnalise resultado = Analisar(pedido);
                LocalAnalisado local = DoUsuario(resultado);

                // Faltam 50 mm na saída, e a rota até o centro da célula tem 71.
                Assert.Equal(-50.71, local.SobraMm.Value, 2);
                Assert.Equal("O forro teria de baixar 51 mm.", RebaixoNosAvisos(local));
                Assert.DoesNotContain(local.Avisos, a => a.StartsWith("Sobra de queda"));
                Assert.DoesNotContain(resultado.Avisos, a => a.Contains("entreforro"));
            }
        }

        [Fact]
        public void EntreforroBaixoNoPavimentoDeBaixoAvisa()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(abaixo: Abaixo(PredioFicticio.Com(Forro(2830))),
                destinos: new[] { DestinoNoMeio }));

            Assert.Contains("O maior entreforro do pavimento de baixo tem 170 mm. O tubo de 110 mm precisa de 220 mm na saída e de " +
                "mais 10 mm por metro de rota. Baixe o forro de lá ou tire o destino.", resultado.Avisos);
            Assert.DoesNotContain(resultado.Avisos, a => a.Contains("pavimento analisado"));
        }

        [Fact]
        public void AvisoDoPavimentoDeBaixoUsaOTuboDoTrecho2()
        {
            // O maior diâmetro é de uma prumada, e a maior declividade, da outra.
            ResultadoDaAnalise resultado = Analisar(Pedido(abaixo: Abaixo(PredioFicticio.Com(Forro(2750))),
                destinos: new[] { DestinoNoMeio }, prumadas: new[]
                    { Prumada("A", 1000, 4000, declividadePercentual: 3), Prumada("B", 1000, 6000, dnMm: 150, declividadePercentual: 2) }));

            Assert.Contains("O maior entreforro do pavimento de baixo tem 250 mm. O tubo de 160 mm precisa de 270 mm na saída e de " +
                "mais 30 mm por metro de rota. Baixe o forro de lá ou tire o destino.", resultado.Avisos);
        }

        [Theory]
        [InlineData(2780, null)] // 220 mm, o que o tubo de 110 pede na saída
        [InlineData(2781, "O maior entreforro do pavimento de baixo tem 219 mm. O tubo de 110 mm precisa de 220 mm na saída e de mais " +
            "10 mm por metro de rota. Baixe o forro de lá ou tire o destino.")]
        public void EntreforroQueBastaNaSaidaNaoAvisa(double topoDoForroMm, string aviso) =>
            Assert.Equal(aviso, Analisar(Pedido(abaixo: Abaixo(PredioFicticio.Com(Forro(topoDoForroMm))),
                destinos: new[] { DestinoNoMeio })).Avisos.SingleOrDefault(a => a.Contains("entreforro")));

        [Theory]
        [InlineData(2550)]
        [InlineData(2778)] // o forro de hoje só deixa chegar aos locais mais próximos: as duas buscas partem dali
        [InlineData(2850)] // presa com o forro de hoje: a rota é a do forro mais baixo
        public void PartidaDeslocadaAvisa(double topoDoForroMm)
        {
            // A 20 mm da face oeste do pilar: a célula da prumada é bloqueada.
            ResultadoDaAnalise resultado = Analisar(Pedido(PredioFicticio.Com(Forro(topoDoForroMm)),
                prumadas: new[] { Prumada("TQ-7", 4830, 4000) }));

            // A célula livre mais próxima tem o centro 80 mm a oeste e 50 mm ao norte da prumada: 94,3 mm, escritos para cima.
            Assert.Equal("A prumada TQ-7 não tem espaço livre onde está: a folga de 30 mm só fica garantida depois de 95 mm de rota. " +
                "Afaste a prumada do obstáculo ou confira o começo da rota no lançamento.",
                Assert.Single(resultado.Avisos, a => a.Contains("TQ-7")));
            Assert.NotEmpty(resultado.Locais);
        }

        [Fact]
        public void AvisoDaPartidaCobreOShaftQueFicaNaPartidaMaisDistante()
        {
            // A 20 mm da face oeste do pilar, com 3 mm de queda sobre o forro. Até o centro livre ao sul do pilar o tubo anda 250 mm rente
            // à face e mais 20: 270 mm, com sobra de 2865 − 2,7 − 2862 = 0,3. Dali não sai mais um passo, e o shaft da face sul fica ali.
            ResultadoDaAnalise resultado = Analisar(Pedido(PredioFicticio.Com(Forro(2777)), prumadas: new[] { Prumada("TQ-7", 4830, 4000) }));

            Assert.Contains(resultado.Locais, l => l.SobraMm >= 0 && Math.Abs(l.Trecho1[0].ComprimentoMm - 270) < 1);
            Assert.Equal("A prumada TQ-7 não tem espaço livre onde está: a folga de 30 mm só fica garantida depois de 270 mm de rota. " +
                "Afaste a prumada do obstáculo ou confira o começo da rota no lançamento.",
                Assert.Single(resultado.Avisos, a => a.Contains("TQ-7")));
        }

        [Theory]
        [InlineData(2778, "A prumada TQ-7 não tem espaço livre onde está: a folga de 30 mm só fica garantida depois de 187 mm de rota. " +
            "Afaste a prumada do obstáculo ou confira o começo da rota no lançamento.")]
        [InlineData(2785, null)] // nenhum local tem rota com o forro de hoje, e com ele mais baixo a rota parte da prumada
        public void AvisoDaPartidaValeParaAsRotasDaLista(double topoDoForroMm, string aviso)
        {
            // A viga a 60 mm da prumada bloqueia a célula dela com o forro de hoje, e não com ele 300 mm mais baixo. A saída a 110 mm ao
            // lado e 150 ao longo, 186,01 mm, tem queda: 2865 − 1,86 − 2863 = 0,14. A grade não chega lá: da mais próxima, a 120,83 mm e
            // com 0,79 de sobra, um passo de 100 mm tira 1.
            ResultadoDaAnalise resultado = Analisar(Pedido(PredioFicticio.Com(Forro(topoDoForroMm),
                PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 4320, 0, 4480, 8000, 2700, 3150)),
                prumadas: new[] { Prumada("TQ-7", 4540, 4000) }));

            Assert.Equal(aviso, resultado.Avisos.SingleOrDefault(a => a.Contains("TQ-7")));
            Assert.Contains(resultado.Locais, l => l.SobraMm < 0);
            Assert.Equal(aviso != null, resultado.Locais.Any(l => l.SobraMm >= 0));
        }

        [Fact]
        public void SemFaceParaOShaftAvisa()
        {
            // O único apoio do prédio é o pilar de 300 mm, e o tubo tem 110.
            Assert.Contains("A maior face de pilar ou parede tem 300 mm, e o shaft pede 530 mm: diminua a largura do shaft ou use Meu ponto.",
                Analisar(Pedido(dimensoes: new DimensoesDoShaft(530, 210))).Avisos);
            Assert.DoesNotContain(Analisar(Pedido()).Avisos, a => a.Contains("face"));
        }

        [Fact]
        public void TamanhoJustoAvisa()
        {
            string Aviso(double profundidadeMm) => Analisar(Pedido(dimensoes: new DimensoesDoShaft(210, profundidadeMm))).Avisos
                .SingleOrDefault(a => a.StartsWith("Shaft justo"));

            Assert.EndsWith("use 0,17 × 0,17 m ou mais.", Aviso(169));
            Assert.Null(Aviso(170));
        }

        [Fact]
        public void DesvioMaiorQueAPrumadaAvisa()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(prumadas: new[]
            {
                Prumada("TG-1", 1000, 4000, 75, rede: RedeDaPrumada.Gordura), Prumada("A", 1000, 5000),
                Prumada("TS-2", 1000, 6000, 50, rede: RedeDaPrumada.Servico),
            }));

            Assert.Contains("Desvio e descida calculados em DN 100, o menor permitido para o desvio: TG-1, TS-2.", resultado.Avisos);
            Assert.DoesNotContain(Analisar(Pedido()).Avisos, a => a.Contains("Desvio"));
        }

        [Fact]
        public void UmaPrumadaSoComDesvioMaiorAvisa() =>
            Assert.Contains("Desvio e descida calculados em DN 100, o menor permitido para o desvio: TG-1.",
                Analisar(Pedido(prumadas: new[] { Prumada("TG-1", 1000, 4000, 75, rede: RedeDaPrumada.Gordura) })).Avisos);

        [Theory]
        [InlineData(RedeDaPrumada.Gordura, true, true)]
        [InlineData(RedeDaPrumada.Esgoto, true, false)]
        [InlineData(RedeDaPrumada.Gordura, false, false)]
        [InlineData(RedeDaPrumada.Ventilacao, true, false)]
        public void RedesDiferentesNoTrecho2Avisam(RedeDaPrumada redeDaSegunda, bool comDestino, bool avisa)
        {
            const string aviso = "Redes diferentes: o comprimento conta um tubo por rede até o destino. Confira se eles cabem lado a " +
                "lado no entreforro.";
            var prumadas = new[] { Prumada("A", 1000, 4000), Prumada("B", 1000, 6000, rede: redeDaSegunda) };

            ResultadoDaAnalise resultado = Analisar(comDestino
                ? Pedido(abaixo: Abaixo(), prumadas: prumadas, destinos: new[] { DestinoNoMeio }) : Pedido(prumadas: prumadas));

            Assert.Equal(avisa, resultado.Avisos.Contains(aviso));
        }

        [Fact]
        public void SemAreaSemTuboAvisa()
        {
            const string aviso = "Nenhuma área sem tubo foi marcada: a rota pode passar por elevador, antecâmara e o duto dela. Só a " +
                "escada modelada bloqueia sozinha: marque os outros em Sem shaft e sem tubo.";

            Assert.Contains(aviso, Analisar(Pedido()).Avisos);
            Assert.DoesNotContain(aviso, Analisar(Pedido(semTubo: new[] { SemTuboNoMeio })).Avisos);
        }

        [Fact]
        public void SemPavimentoDeBaixoAvisa()
        {
            const string aviso = "Nenhum pavimento de baixo lido: a descida não foi conferida contra pilar, parede, escada, vaga nem " +
                "fundação. Se há um, escolha o nível dele em De baixo.";

            Assert.Contains(aviso, Analisar(Pedido()).Avisos);
            Assert.DoesNotContain(aviso, Analisar(Pedido(abaixo: Abaixo())).Avisos);
        }

        [Fact]
        public void PisoNaCotaDoNivelAvisa() =>
            Assert.Contains(SemPisoAcabado, Analisar(Pedido(PredioFicticio.SemPiso())).Avisos);

        [Fact]
        public void AvisoDasAlturasDeBaixoDizOPavimento()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(abaixo: Sem(Abaixo(), "A1"), destinos: new[] { DestinoNoMeio }));

            Assert.Contains("No pavimento de baixo: " + SemPisoAcabado, resultado.Avisos);
            Assert.DoesNotContain(SemPisoAcabado, resultado.Avisos);
        }

        [Theory]
        [InlineData(2550)]
        [InlineData(2830)] // a segunda busca não é outra etapa
        public void ProgressoVaiAteOFim(double topoDoForroMm)
        {
            var avancos = new Avancos();
            AnaliseDeShafts.Executar(Pedido(PredioFicticio.Com(Forro(topoDoForroMm)), Abaixo(), destinos: new[] { FachadaLeste }),
                avancos, CancellationToken.None);

            Assert.Equal(avancos.Fracoes.OrderBy(f => f), avancos.Fracoes);
            Assert.Equal(1, avancos.Fracoes.Last(), 6);
            Assert.Equal(5, avancos.Fracoes.Count); // duas grades, o gerador e duas buscas
        }

        [Fact]
        public void CancelamentoInterrompe()
        {
            var cancelado = new CancellationTokenSource();
            cancelado.Cancel();
            Assert.Throws<OperationCanceledException>(() => AnaliseDeShafts.Executar(Pedido(), null, cancelado.Token));
        }

        [Fact]
        public void CancelamentoVenceARecusa()
        {
            var cancelado = new CancellationToken(true);
            PedidoDeAnalise comPrumadaPresa = Pedido(prumadas: new[] { Prumada("TQ-7", 5000, 2000) }, semTubo: new[] { SemTuboNoMeio });
            PedidoDeAnalise semPrumadaComRota = Pedido(prumadas: new[] { Prumada("V", 1000, 4000, 75, rede: RedeDaPrumada.Ventilacao) });

            Assert.Throws<OperationCanceledException>(() => AnaliseDeShafts.Executar(comPrumadaPresa, null, cancelado));
            Assert.Throws<OperationCanceledException>(() => AnaliseDeShafts.Executar(semPrumadaComRota, null, cancelado));
        }

        [Theory]
        [InlineData(false, 1)] // prumada presa: uma grade
        [InlineData(true, 2)] // destino sem espaço: duas grades
        public void CancelamentoNaUltimaGradeVenceARecusa(bool peloDestino, int grades)
        {
            PedidoDeAnalise pedido = peloDestino
                ? Pedido(abaixo: Abaixo(), destinos: new[] { DestinoNoMeio },
                    semTubo: new[] { PredioFicticio.Retangulo(7500, 2500, 9500, 4500) })
                : Pedido(prumadas: new[] { Prumada("TQ-7", 5000, 2000) }, semTubo: new[] { SemTuboNoMeio });
            var cancelar = new CancellationTokenSource();
            Assert.Throws<OperationCanceledException>(
                () => AnaliseDeShafts.Executar(pedido, new CancelaNoRelato(grades, cancelar), cancelar.Token));
        }

        /// <summary>Pavimento de 30 × 30 m com seis vigas de fachada a fachada, cada uma com um fundo, 16 pilares e 12 paredes.
        /// O de baixo é igual, e o destino fica junto à fachada leste.</summary>
        [Fact]
        public void PavimentoGrandeEmAteDezSegundos()
        {
            const double ladoMm = 30000, limiteS = 10;
            IEnumerable<Prisma> Elementos(double nivelMm)
            {
                Prisma Bloco(string referencia, CategoriaDoPrisma categoria, double x0, double y0, double x1, double y1, double fundoMm,
                    double topoMm) => PredioFicticio.Bloco(referencia, categoria, x0, y0, x1, y1, nivelMm + fundoMm, nivelMm + topoMm);
                yield return Bloco("L0", CategoriaDoPrisma.Laje, 0, 0, ladoMm, ladoMm, -150, 0);
                yield return Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, ladoMm, ladoMm, 3000, 3150);
                yield return Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, ladoMm, ladoMm, 2500, 2550);
                yield return Bloco("A1", CategoriaDoPrisma.Piso, 0, 0, ladoMm, ladoMm, -50, 0);
                for (int i = 0; i < 6; i++)
                    yield return Bloco($"V{i}", CategoriaDoPrisma.Viga, 4000 + 4400 * i, 0, 4200 + 4400 * i, ladoMm, 2800 + 20 * i, 3150);
                for (int i = 0; i < 16; i++)
                    yield return Bloco($"P{i}", CategoriaDoPrisma.Pilar, 2000 + 8000 * (i % 4), 2000 + 8000 * (i / 4),
                        2300 + 8000 * (i % 4), 2300 + 8000 * (i / 4), 0, 3000);
                for (int i = 0; i < 12; i++)
                    yield return Bloco($"W{i}", CategoriaDoPrisma.ParedeLeve, 5000 + 8000 * (i % 3), 6000 + 6000 * (i / 3),
                        9000 + 8000 * (i % 3), 6150 + 6000 * (i / 3), 0, 3000);
            }
            PrumadaDeEntrada[] prumadas = Enumerable.Range(0, 12)
                .Select(i => Prumada($"TQ-{i + 1}", 11050 + 1500 * (i % 4), 13050 + 1500 * (i / 4))).ToArray();
            PedidoDeAnalise pedido = Pedido(new PavimentoLido(0, AlturaDoPavimentoMm, Elementos(0).ToList()),
                new PavimentoLido(-AlturaDoPavimentoMm, 0, Elementos(-AlturaDoPavimentoMm).ToList()), prumadas: prumadas,
                destinos: new[] { PredioFicticio.Retangulo(27000, 12000, 29000, 16000) });

            var relogio = Stopwatch.StartNew();
            ResultadoDaAnalise resultado = Analisar(pedido);
            relogio.Stop();

            Assert.NotEmpty(resultado.Locais);
            Assert.All(resultado.Locais, l => Assert.Equal(12, l.Trecho1.Count));
            Assert.True(relogio.Elapsed.TotalSeconds <= limiteS, $"A análise levou {relogio.Elapsed.TotalSeconds:0.0} s.");
        }

        private sealed class Avancos : IProgress<double>
        {
            public List<double> Fracoes { get; } = new List<double>();
            public void Report(double fracao) => Fracoes.Add(fracao);
        }

        /// <summary>Pede o cancelamento num relato do progresso, contado a partir de 1.</summary>
        private sealed class CancelaNoRelato : IProgress<double>
        {
            private readonly CancellationTokenSource _cancelar;
            private int _faltam;
            public CancelaNoRelato(int relato, CancellationTokenSource cancelar) { _faltam = relato; _cancelar = cancelar; }
            public void Report(double fracao) { if (--_faltam == 0) _cancelar.Cancel(); }
        }
    }
}
