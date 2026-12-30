using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;
using static TrichesMEP.Hidro.Core.Tests.Shafts.TravessiasDoDesvioTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Uma cena para cada fato: a análise chega a ele, e ele chega à classe do lugar. O fato novo sem cena falha aqui.</summary>
    public sealed class CenaDeCadaFatoTests
    {
        private static readonly Dictionary<string, Func<ClassificacaoDeShaft>> Cenas = new Dictionary<string, Func<ClassificacaoDeShaft>>
        {
            // O lugar no pavimento de origem.
            ["LugarReprovado"] = () => NoPonto(PredioFicticio.Bloco("V9", CategoriaDoPrisma.Viga, 7000, 0, 7200, 8000, -600, 0)),
            ["SoltoNoAmbiente"] = () => NoPonto(),
            ["LajeNoMeio"] = () => NoPonto(PredioFicticio.Bloco("L5", CategoriaDoPrisma.Laje, 6500, 500, 7500, 1500, 1500, 1650)),
            ["SobreParedeFina"] = () => NoPonto(PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 6000, 1160, 8000, 1310, 0, 3000),
                PredioFicticio.Bloco("W8", CategoriaDoPrisma.ParedeLeve, 6000, 990, 8000, 1035, 0, 3000)),
            ["SemApoioEmbaixo"] = () => NoPonto(new PavimentoLido(-3150, 0, Array.Empty<Prisma>()), null),
            ["SobrepoeSugerido"] = () => NoPonto(null, new ShaftExistente("SH-02", SituacaoDoShaft.Sugerido, PredioFicticio.Retangulo(7050, 1000, 7300, 1300))),
            ["DescidaNaoConferida"] = () => NoPonto(),
            ["QuedaDaRota"] = () => NoPonto(PredioFicticio.Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 2750, 2800)),
            ["EmCimaDePeca"] = () => Unica(Padrao().Com(Tipo3, CenarioDoTipo.Chuveiro(), Peca(TipoDePeca.Bancada, 1000, 1750, 1750, 2550))),
            ["SobreArmario"] = () => Unica(RecuosTests.ComArmario(new Ponto(0, -1, 0))),
            ["ConfirmarVao"] = () => Unica(CenarioDoTipo.NoCanto()),
            ["AberturaExistente"] = () => De(QuadroDeShaftsTests.ComAberturas(QuadroDeShaftsTests.Retas())),
            ["InseridoAConferir"] = SoParteInserida,
            ["ReservaDeslocada"] = AlemDoBox,
            ["AvisoDoLugar"] = AvisoSoEmTexto,

            // A descida.
            ["NaoDesce"] = () => Unica(ReservaNaLajeTests.CantosBloqueados()),
            // A viga do Tipo 2 para a prumada, e nele não há parede nem pilar em que outro shaft se apoie.
            ["SemProposta"] = () => De(Torre().So(Tipo2, Laje(), Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 9000, 2700, -500, 0))),
            ["DesvioSemSaida"] = () => De(LugarInteiroTests.ReservaQuePara()),
            ["ContinuaEmOutraReserva"] = () => De(LugarInteiroTests.ReservaQuePara(LugarInteiroTests.Continuacao(Primeiro))),
            ["TuboForaDaReserva"] = ReservaEstreita,
            ["VigaNaSaida"] = VigaNoSolo,
            ["PertoDaViga"] = () => LugarInteiroTests.Classe(NaPrumada.Com(Terreo, LugarInteiroTests.Viga(82, 730))),
            ["BordaDaLaje"] = () => LugarInteiroTests.Classe(NaPrumada.Com(Terreo, LajeAte(900))),
            ["LajeSemFuro"] = () => LugarInteiroTests.Classe(NaPrumada.Com(Terreo, LajeAte(5000))),
            ["VazioGrande"] = () => LugarInteiroTests.Classe(NaPrumada.Com(Terreo, LajeAte(5000, PredioFicticio.Retangulo(-500, -1500, 3500, 2500)))),
            ["LajeSuposta"] = () => LugarInteiroTests.Classe(NaPrumada.Com(Terreo,
                Elemento(CategoriaDoPrisma.LajeSuposta, 85, 700, -300, 1300, 300, -150, 0))),
            ["ParedeNaDescida"] = () => LugarInteiroTests.Classe(NaPrumada.Com(Primeiro,
                Elemento(CategoriaDoPrisma.ParedeLeve, 84, 800, -150, 1070, 150, 0, 2850))),
            ["TuboNaArquitetura"] = () => LugarInteiroTests.Classe(NaPrumada.Com(Terreo, Peca(TipoDePeca.Bancada, 900, -50, 1100, 300))),
            ["ReservaNaArquitetura"] = () => LugarInteiroTests.Classe(NaPrumada.Com(Terreo, Peca(TipoDePeca.Bancada, 900, 120, 1100, 300))),
            ["LeituraIncompleta"] = () => De(QuadroDeShaftsTests.SemEstruturaNoPrimeiro(QuadroDeShaftsTests.Retas())),
            ["LeituraDoLugar"] = () => De(QuadroDeShaftsTests.SemVigasSoNoDesvio()),
            ["LeituraPendente"] = () => De(Planejar(ComPendencia(Pedido(QuadroDeShaftsTests.Retas())))),

            // O desvio.
            ["TubosSeCruzam"] = () => Classificar(DoisTubos(new Ponto(400, -500, 8700), chegadas: 2)),
            ["MontagemComAviso"] = () => Classificar(DoisTubos(new Ponto(0, 130, 8700), chegadas: 1)),
            ["SemRotaAteAReserva"] = ReservaForaDoPredio,
            ["SemMontagem"] = CurvasQueNaoCabem,
            ["TracadoInicial"] = () => De(Torre()),
            ["ForroBaixa"] = () => Classificar(Transicao(SemContato(), -153.5, 8500)),
            ["ForroSuposto"] = () => Classificar(Transicao(SemContato(), -153.5, 8500), new AlturasInformadas(2600, null, false, false)),
            ["FolgaCurta"] = () => Classificar(Transicao(SemContato(), 5, 8500)),
            ["CurvaEmParede"] = () => Classificar(Transicao(SemContato(Parede("Parede 7", 960, y: 950)), 50, 8500, new Ponto(1000, 900, 8600))),
            ["PassagemEmParede"] = () => Classificar(Transicao(SemContato(Parede("Parede 7", 450)), 50, 8500)),
            ["PisoDaArquitetura"] = () => Classificar(Transicao(SemContato(
                new Prisma("Piso 7", CategoriaDoPrisma.Piso, Regiao(750, -100, 830, 100), 0, 2590)), 50, 8500)),
            ["PrumadaNaPeca"] = () => NoPlano(OrigemParada.De(AvisosDoEstudoNoPlanoTests.Torre(AvisosDoEstudoNoPlanoTests.Pilar).Caminho(Tipo2),
                1, AvisosDoEstudoNoPlanoTests.Partida)),
            ["TuboNoCaminho"] = () => NoPlano(OrigemParada.De(TuboNoCaminhoTests.Caminho(), 1, new Ponto(1375, 2490, 0), 1,
                TuboNoCaminhoTests.Pluvial(1487, 2490))),
            ["PrumadaPendente"] = OutraSemProposta,
            ["CruzaComOutro"] = () => De(CruzamentoNoPlanoTests.Movendo(Torre(), "Chuveiro 1", 3300))
        };

        [Theory]
        [MemberData(nameof(RegraDosFatosTests.Fatos), MemberType = typeof(RegraDosFatosTests))]
        public void OFatoChegaAClasseDoLugar(string fato)
        {
            Assert.True(Cenas.TryGetValue(fato, out var cena), $"Escreva uma cena em que a análise chega a {fato}.");
            var classe = cena();
            Assert.True(RegraDosFatosTests.Tem(classe, fato), classe.Detalhes);
            var (doFato, _, deTodos) = RegraDosFatosTests.Regra(fato);
            if (!deTodos) Assert.True(classe.Classe >= doFato, classe.Detalhes);
        }

        private static PredioEmTorre NaPrumada => LugarInteiroTests.Torre();

        // A laje de sempre, até este x e com estas aberturas.
        private static Prisma LajeAte(double x, params Ponto[][] aberturas) => new Prisma(Laje().Referencia, CategoriaDoPrisma.Laje,
            new RegiaoEmPlanta(PredioFicticio.Retangulo(-2000, -2000, x, 5000), aberturas), -150, 0);

        // O ponto do usuário, longe de qualquer face, com uma prumada a 4 m dele.
        private static ClassificacaoDeShaft NoPonto(params Prisma[] elementos) => NoPonto(null, null, elementos);

        private static ClassificacaoDeShaft NoPonto(PavimentoLido abaixo, ShaftExistente sugerido, params Prisma[] elementos)
        {
            var vazio = Array.Empty<RegiaoEmPlanta>();
            var prumadas = new[] { new PrumadaDeEntrada("TQ-1", RedeDaPrumada.Esgoto, new Ponto(3050, 1050, 0), 100, 110, 1) };
            var r = AnaliseDeShafts.Executar(new PedidoDeAnalise(PredioFicticio.Com(elementos), abaixo, null, null, prumadas,
                DimensoesDoShaft.Sugerir(prumadas), AnaliseDeShafts.DescidaPadraoMm, vazio, vazio, vazio,
                sugerido == null ? Array.Empty<ShaftExistente>() : new[] { sugerido }, new[] { new Ponto(7050, 1050, 0) },
                Array.Empty<string>()), null, CancellationToken.None);
            return Reta(r.Locais.Concat(r.Descartados).Single(l => l.Local.DoUsuario));
        }

        private const BindingFlags Internos = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static Type Interno(string nome) => typeof(ClassificacaoDeShaft).Assembly.GetType("TrichesMEP.Hidro.Core.Shafts." + nome, true);

        // O lugar sem desvio, como o quadro do plano o lê.
        internal static ClassificacaoDeShaft Reta(LocalAnalisado linha) => (ClassificacaoDeShaft)Activator.CreateInstance(
            typeof(ClassificacaoDeShaft), Internos, null, new[]
            {
                "Lugar", Interno("FatosDoLugar").GetMethod("SemTransicao", Internos).Invoke(null, new object[] { linha, true, "" }), "", ""
            }, null);

        private static ClassificacaoDeShaft De(PredioEmTorre torre) => De(Planejar(Pedido(torre)));

        private static ClassificacaoDeShaft De(ResultadoDaAnalise r) => r.Classificacao(Origem(r, "Chuveiro 1"));

        private static ClassificacaoDeShaft Unica(PredioEmTorre torre) => Assert.Single(Planejar(Pedido(torre)).Quadro.Classificacoes);

        // Com o que o conjunto dos desvios acrescenta à primeira.
        private static ClassificacaoDeShaft NoPlano(params LocalAnalisado[] origens)
        {
            var plano = OrigemParada.Planejar(origens);
            var opcao = plano.Para(origens[0]);
            var fatos = ((IEnumerable)typeof(PlanoDeTransicoes).GetMethod("Fatos", Internos).Invoke(plano, new object[] { origens[0] }))
                .Cast<object>().ToArray();
            var lista = Array.CreateInstance(Interno("FatoDoShaft"), fatos.Length);
            fatos.CopyTo(lista, 0);
            return (ClassificacaoDeShaft)typeof(ClassificacaoDeShaft).GetMethod("Com", Internos).Invoke(Classificar(opcao), new object[] { lista });
        }

        // O segundo tubo parte de outro lugar e chega 130 mm ao lado do primeiro.
        private static OpcaoDeTransicao DoisTubos(Ponto partida, int chegadas)
        {
            var um = Transicao(SemContato(), 50, 8690);
            var rota = new Rota(new[] { partida, new Ponto(1000, 130, 8690) }, 1000, 50, Array.Empty<string>(), Array.Empty<string>());
            var d = um.Local.Descida;
            var descida = new DescidaReta(d.Caminho, d.Situacao, d.Vencidos, null, null, d.Avisos,
                d.Tubos.Append(new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 100, new Ponto(1000, 130, 0))).Take(chegadas).ToList(), -1,
                Array.Empty<TuboPedido>(), 450);
            return new OpcaoDeTransicao(um.Origens, 0, new LocalAnalisado(um.Local.Local, um.Local.Verificacao, um.Local.Trecho1.Append(rota).ToList(),
                null, Array.Empty<string>(), 2, descida), um.Prumadas.Append(new PrumadaDeEntrada("Esgoto 2", RedeDaPrumada.Esgoto, partida,
                100, 100, 1)).ToList(), 80);
        }

        private static PedidoPorAparelho ComPendencia(PedidoPorAparelho p) => new PedidoPorAparelho(p.Caminho, p.Clicados, p.LarguraMm,
            p.ProfundidadeMm, p.TubosDeEsgoto, p.TubosDePluvial, p.Existentes, p.PontosDoUsuario, p.Alturas,
            new[] { "Um vínculo não foi lido." }, p.AvisosDaLeitura);

        private static ClassificacaoDeShaft ReservaForaDoPredio()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            return De(Planejar(pedido, NoModelo(antes.Plano.Para(Origem(antes, "Chuveiro 1")), "SH-10", dx: 20000)));
        }

        // A ventilação não cabe nos 130 mm.
        private static ClassificacaoDeShaft ReservaEstreita() => Reta(CenarioDoTipo.Analisar(Padrao()
            .Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310)).Com(Tipo2, Peca(TipoDePeca.Bacia, 600, 700, 900, 1100)),
            larguraMm: 130, profundidadeMm: 120, pluvial: 0).Locais.First());

        private static ClassificacaoDeShaft VigaNoSolo()
        {
            // O último andar conferido é o da saída: a viga do piso dele é baldrame.
            var torre = Padrao().Com(Tipo3, CenarioDoTipo.Chuveiro())
                .Com(Terreo, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0));
            var p = Pedido(torre);
            return Assert.Single(Planejar(new PedidoPorAparelho(torre.Caminho(Terreo, noSolo: true), p.Clicados, p.LarguraMm, p.ProfundidadeMm,
                p.TubosDeEsgoto, p.TubosDePluvial, p.Existentes, p.PontosDoUsuario, p.Alturas, p.PendenciasDaLeitura, p.AvisosDaLeitura))
                .Quadro.Classificacoes);
        }

        private static ClassificacaoDeShaft SoParteInserida()
        {
            (TipoDeAparelho, Ponto) pia = (TipoDeAparelho.Pia, new Ponto(1300, 2400, 0)),
                servico = (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0));
            var antes = CenarioDoTipo.Analisar(Padrao(), clicados: new[] { servico });
            var shaft = ShaftsInseridosTests.NoModelo(ShaftsInseridosTests.Inserir(antes, antes.Locais[0]).Single());
            return Reta(CenarioDoTipo.Analisar(Padrao(), clicados: new[] { pia, servico }, existentes: new[] { shaft }).Locais[0]);
        }

        // A segunda leva pluviais demais para a única parede e fica sem proposta, no caminho do desvio da primeira.
        private static ClassificacaoDeShaft OutraSemProposta()
        {
            var caminho = TuboNoCaminhoTests.Caminho();
            return NoPlano(OrigemParada.De(caminho, 1, new Ponto(1375, 2490, 0)), OrigemParada.De(caminho, 2, new Ponto(2742, 1900, 0), 1,
                Enumerable.Range(0, 14).Select(_ => TuboNoCaminhoTests.Pluvial(300, 3800)).ToArray()));
        }

        private static ClassificacaoDeShaft CurvasQueNaoCabem()
        {
            var plano = DesviosSemMontagemTests.SemMontagem();
            return Assert.Single(plano.Refinar(null, default).Classificacoes(plano));
        }

        private static ClassificacaoDeShaft AlemDoBox()
        {
            var estudo = Planejar(Pedido(ReservaNaLajeTests.ComBox(2900, 100, 2200))).BuscarAlternativas(null, default);
            return De(estudo.Aplicar(estudo.Alteracoes));
        }

        // Quem monta a linha por fora só tem o texto.
        private static ClassificacaoDeShaft AvisoSoEmTexto()
        {
            var l = CenarioDoTipo.Analisar(Padrao().Com(Tipo3, CenarioDoTipo.Chuveiro())).Locais.First();
            return Reta(new LocalAnalisado(l.Local, l.Verificacao, l.Trecho1, null, new[] { "Confira a cota do lugar." }, 1, l.Descida, l.Lugar));
        }
    }
}
