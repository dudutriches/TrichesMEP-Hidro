using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ShaftsInseridosTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Os shafts do tipo e as reservas do plano entram juntos, e cada reserva entra como entraria pela transição.</summary>
    public sealed class LoteDoTipoTests
    {
        private static readonly string[] Pendencias = { "Vínculo ESG não carregado." }, Avisos = { "2 painéis lidos como porta." };

        private static ResultadoDaAnalise Refinado(ResultadoDaAnalise r)
        {
            var estudo = r.Refinar(null, default);
            return estudo.Aplicar(estudo.Alteracoes);
        }

        private static LocalAnalisado[] Principais(ResultadoDaAnalise r) => r.Locais.Where(l => !l.Lugar.SegundaLinha).ToArray();

        // O modelo na hora de gravar: os shafts de cada pavimento do caminho, com a cota lida, e os do tipo em -1.
        private static IReadOnlyList<ParteDoLote> Preparar(LoteDoTipo lote, params (int Nivel, ShaftExistente Shaft)[] noModelo) =>
            Preparar(lote, planta => CotaMm(lote, planta), noModelo);

        private static IReadOnlyList<ParteDoLote> Preparar(LoteDoTipo lote, Func<int, double?> cotaMm,
            params (int Nivel, ShaftExistente Shaft)[] noModelo) =>
            lote.Preparar(noModelo.Select(s => s.Shaft.Codigo), noModelo.Select(s => s.Shaft).ToList(), planta => (cotaMm(planta),
                noModelo.Where(s => s.Nivel == planta - 1).Select(s => s.Shaft).ToList()), _ => (Pendencias, Avisos));

        private static double CotaMm(LoteDoTipo lote, int planta)
        {
            var caminho = lote.Marcados[0].Descida.Caminho;
            return (planta == 0 ? caminho.Analisado : caminho.Pavimentos[planta - 1]).Pavimento.NivelMm;
        }

        // O caminho de uma em uma: Levar para a transição com a sugestão do pavimento, analisar, marcar a primeira linha e inserir.
        private static (ShaftAInserir Shaft, PedidoDeAnalise Pedido, ResultadoDaAnalise Resultado) Uma(OpcaoDeTransicao opcao, string codigo)
        {
            var caminho = opcao.Local.Descida.Caminho;
            var andar = caminho.Analisado;
            var pedido = new PedidoDeAnalise(andar.Pavimento, null, new AlturasInformadas(2500, null, false, false), null, opcao.Prumadas,
                DimensoesDoShaft.Sugerir(opcao.Prumadas), 80, andar.AreasSemShaft.Concat(andar.Vagas).ToList(), caminho.AreasSemTubo,
                Array.Empty<RegiaoEmPlanta>(), Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), Pendencias, Avisos, caminho);
            var tubos = TubosDaTransicao.DoPlano(opcao);
            var resultado = tubos.Analisar(pedido, null, default);
            var antes = Enumerable.Range(1, int.Parse(codigo.Substring(3)) - 1).Select(n => $"SH-{n:00}");
            return (ShaftAInserir.Preparar(new[] { resultado.Locais[0] }, antes, Array.Empty<ShaftExistente>(),
                resultado.AlturasDoAnalisado, tubos.Identidade(null), Array.Empty<ShaftExistente>()).Single(), pedido, resultado);
        }

        private static void ComoPelaTransicao(ParteDoLote parte, OpcaoDeTransicao opcao)
        {
            var doLote = Assert.Single(parte.Shafts);
            var (shaft, pedido, resultado) = Uma(opcao, doLote.Codigo);
            Assert.Equal(opcao.Indice + 1, parte.Planta);
            Assert.Equal(shaft.Codigo, doLote.Codigo);
            MesmoShaft(shaft.Analisado, doLote.Analisado);
            Assert.True(doLote.FicouEm(shaft.Base, shaft.Analisado.Local.Direcao));
            Assert.Equal((shaft.Analisado.Local.Dimensoes.LarguraMm, shaft.Analisado.Local.Dimensoes.ProfundidadeMm),
                (doLote.Analisado.Local.Dimensoes.LarguraMm, doLote.Analisado.Local.Dimensoes.ProfundidadeMm));
            Assert.Equal(shaft.AlturaMm, doLote.AlturaMm, 6);
            Assert.Equal(shaft.Analisado.ComprimentoMm.Value, doLote.Analisado.ComprimentoMm.Value, 3);
            Assert.Equal(TextoDeShafts.SobraInteiraMm(shaft.Analisado), TextoDeShafts.SobraInteiraMm(doLote.Analisado));
            Assert.Equal(TextoDeShafts.DasVigas(shaft.Analisado), TextoDeShafts.DasVigas(doLote.Analisado));
            Assert.Equal(TextoDeShafts.DasPrumadas(pedido.Prumadas), TextoDeShafts.DasPrumadas(parte.Prumadas));
            Assert.Equal(TextoDeShafts.DasObservacoes(shaft.Analisado, resultado).Split('\n'),
                TextoDeShafts.DasObservacoes(doLote.Analisado, parte.Resultado).Split('\n'));
            Assert.Equal(shaft.Identidade.ToString(), doLote.Identidade.ToString());
        }

        public static IEnumerable<object[]> Estudos() => from cena in new[] { "três", "em dois andares", "comum", "pilar na partida" }
            from refinar in new[] { false, true } select new object[] { cena, refinar };

        private static ResultadoDaAnalise Estudo(string cena, bool refinar)
        {
            var r = Planejar(cena == "comum" ? TransicaoCompartilhadaTests.PedidoDoPar(TipoDeAparelho.Chuveiro).Pedido
                : Pedido(TorreDe(cena)));
            return refinar ? Refinado(r) : r;
        }

        private static PedidoPorAparelho ComExistentes(PedidoPorAparelho p, IReadOnlyList<ShaftExistente> existentes) =>
            new PedidoPorAparelho(p.Caminho, p.Clicados, p.LarguraMm, p.ProfundidadeMm, p.TubosDeEsgoto, p.TubosDePluvial, existentes,
                p.PontosDoUsuario, p.Alturas, p.PendenciasDaLeitura, p.AvisosDaLeitura);

        private static PredioEmTorre TorreDe(string cena) => cena switch
        {
            "em dois andares" => Torre(vigaAte: 4000).Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 96, 4000, 1800, 9000, 2700, -500, 0)),
            "pilar na partida" => Torre().Com(Tipo2, AvisosDoEstudoNoPlanoTests.Pilar),
            _ => Torre()
        };

        [Theory]
        [MemberData(nameof(Estudos))]
        public void CadaReservaEntraComoPelaTransicao(string cena, bool refinar)
        {
            var tipo = Estudo(cena, refinar);
            var lote = new LoteDoTipo(tipo, Principais(tipo));
            Assert.NotEmpty(lote.Reservas);
            Assert.Equal(tipo.Plano.Escolhidas.Count, lote.Reservas.Count);
            var partes = Preparar(lote);
            Assert.Equal(0, partes[0].Planta);
            Assert.Equal(lote.Marcados, partes[0].Shafts.Select(s => s.Analisado));
            Assert.Equal(CodigoDeShaft.Proximos(new string[0], lote.Marcados.Count + lote.Reservas.Count),
                partes.SelectMany(p => p.Shafts).Select(s => s.Codigo));
            foreach (var (parte, opcao) in partes.Skip(1).Zip(lote.Reservas, (p, o) => (p, o))) ComoPelaTransicao(parte, opcao);
        }

        private static LocalAnalisado[] Linhas(ResultadoDaAnalise r, params string[] aparelhos) =>
            aparelhos.Select(a => Origem(r, a)).ToArray();

        /// <summary>Banheiros de costas: a vizinha tira do desvio a primeira montagem, e o cálculo de um só voltava a ela.</summary>
        [Fact]
        public void AMontagemQueAVizinhaMudouSeRepeteNaTransicao()
        {
            var torre = DeCostas(150, Chuveiro(700), Chuveiro(1000, 2800, id: 10));
            foreach (string nivel in new[] { Tipo2, Primeiro, Terreo })
                torre = torre.Com(nivel, Parede(12, 0, 2550, 1900, 2700), Parede(40, 0, 2700, 150, 5700), Parede(41, 1750, 2700, 1900, 5700),
                    Parede(42, 0, 5700, 1900, 5850));
            var tipo = Refinado(Planejar(Pedido(torre.Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 2300, 1900, 3000, -500, 0)))));
            var lote = new LoteDoTipo(tipo, Principais(tipo));
            Assert.Equal(2, lote.Reservas.Count);
            foreach (var (parte, opcao) in Preparar(lote).Skip(1).Zip(lote.Reservas, (p, o) => (p, o)))
            {
                ComoPelaTransicao(parte, opcao);
                Assert.Equal(opcao.Simulacao.Eixos.SelectMany(e => e.Pontos),
                    Uma(opcao, "SH-01").Shaft.Analisado.Simulacao.Eixos.SelectMany(e => e.Pontos));
            }
        }

        [Fact]
        public void OAvisoDaPartidaEntraComOMesmoTextoENoMesmoLugar()
        {
            var tipo = Estudo("pilar na partida", refinar: false);
            var lote = new LoteDoTipo(tipo, Linhas(tipo, "Chuveiro 1"));
            var parte = Preparar(lote)[1];
            string texto = TextoDeShafts.DasObservacoes(parte.Shafts[0].Analisado, parte.Resultado);
            Assert.Contains("não tem espaço livre onde está", texto.Split('\n').Last());
            Assert.DoesNotContain("primeira linha", texto); // fala da lista da janela
            ComoPelaTransicao(parte, lote.Reservas[0]);
        }

        [Fact]
        public void SoEntramOsDesviosDosMarcados()
        {
            var tipo = Planejar(Pedido(Torre()));
            var lote = new LoteDoTipo(tipo, Linhas(tipo, "Chuveiro 1", "Chuveiro 3"));
            Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 3" }, lote.Reservas.SelectMany(o => o.Origens).Select(l => l.Lugar.Nome));
            Assert.Equal("Inserir 2 shafts em Tipo 3 e 2 reservas de desvio (2 em Tipo 2)?", lote.Pergunta);
            Assert.Null(lote.Falta);
        }

        /// <summary>A comum pede as duas origens marcadas ou já inseridas.</summary>
        [Fact]
        public void AReservaComumEntraUmaVezEPedeAsDuasOrigens()
        {
            var tipo = Planejar(TransicaoCompartilhadaTests.PedidoDoPar(TipoDeAparelho.Chuveiro).Pedido);
            var ambas = new LoteDoTipo(tipo, Linhas(tipo, "Chuveiro 2", "Chuveiro 3"));
            Assert.Single(ambas.Reservas);
            Assert.Equal("Inserir 2 shafts em Tipo 3 e 1 reserva de desvio (1 em Tipo 2)?", ambas.Pergunta);
            Assert.Equal(new[] { "SH-01", "SH-02", "SH-03" }, Preparar(ambas).SelectMany(p => p.Shafts).Select(s => s.Codigo));

            var uma = new LoteDoTipo(tipo, Linhas(tipo, "Chuveiro 2"));
            Assert.Empty(uma.Reservas);
            Assert.Equal("A reserva comum de Chuveiro 2 e Chuveiro 3 fica de fora: Chuveiro 3 não está marcado.", uma.Falta);
            Assert.Contains(uma.Falta, uma.Pendente);
            Assert.Equal("Inserir 1 shaft em Tipo 3 e nenhuma reserva de desvio?", uma.Pergunta);

            var pronta = tipo.ComInseridos(new Dictionary<LocalAnalisado, string> { [Origem(tipo, "Chuveiro 3")] = "SH-07" });
            var resto = new LoteDoTipo(pronta, Linhas(pronta, "Chuveiro 2"));
            Assert.Single(resto.Reservas);
            Assert.Null(resto.Falta);
        }

        // O tipo entrou antes, sem os desvios.
        private static ResultadoDaAnalise ComOTipoNoModelo(ResultadoDaAnalise r, params LocalAnalisado[] linhas) =>
            r.ComInseridos(linhas.Select((l, i) => (l, i)).ToDictionary(p => p.l, p => $"SH-{p.i + 1:00}"));

        /// <summary>Quem inseriu os shafts do tipo antes leva depois só as reservas, com o mesmo resultado do lote inteiro.</summary>
        [Theory]
        [MemberData(nameof(Estudos))]
        public void ComOTipoNoModeloEntramSoAsReservas(string cena, bool refinar)
        {
            var tipo = Estudo(cena, refinar);
            var tudo = new LoteDoTipo(tipo, Principais(tipo));
            var codigos = Preparar(tudo).SelectMany(p => p.Shafts).Select(s => s.Codigo).ToList();
            var noModelo = ComOTipoNoModelo(tipo, Principais(tipo));
            var lote = new LoteDoTipo(noModelo, new LocalAnalisado[0]);

            Assert.Equal(tudo.Reservas, lote.Reservas);
            Assert.Null(lote.Falta);
            var doTipo = Preparar(tudo)[0].Shafts.Select(s => (-1, ShaftsInseridosTests.NoModelo(s))).ToArray();
            var partes = Preparar(lote, planta => CotaMm(tudo, planta), doTipo);
            Assert.Empty(partes[0].Shafts);
            foreach (var (parte, opcao) in partes.Skip(1).Zip(lote.Reservas, (p, o) => (p, o))) ComoPelaTransicao(parte, opcao);

            ResultadoDaAnalise depois = lote.Inserido(partes.SelectMany(p => p.Shafts).Select(s => s.Codigo).ToList()),
                doLoteInteiro = tudo.Inserido(codigos);
            Assert.Equal(doLoteInteiro.Plano.Resumo, depois.Plano.Resumo);
            Assert.Equal(doLoteInteiro.Plano.Pendencias, depois.Plano.Pendencias);
            IEnumerable<string> Tela(ResultadoDaAnalise r) => r.Locais.SelectMany(l => new[] { TextoDaDescida.MotivoNaLista(l, r),
                r.Classificacao(l)?.Titulo, r.Classificacao(l)?.Motivo, TextoDeShafts.DasObservacoes(l, r) });
            Assert.Equal(Tela(doLoteInteiro), Tela(depois));
        }

        [Fact]
        public void APerguntaSoDasReservasDizOQueEstaPendente()
        {
            var tipo = Planejar(Pedido(Torre(), peDireitoMm: 2700));
            var noModelo = ComOTipoNoModelo(tipo, Principais(tipo));
            var lote = new LoteDoTipo(noModelo, new LocalAnalisado[0]);
            Assert.Equal("Inserir 3 reservas de desvio (3 em Tipo 2)?", lote.Pergunta);
            Assert.Contains("\n3 a conferir. Falta conferir: Chuveiro 1; Chuveiro 2; Chuveiro 3.\n", lote.Pendente);
            // Com o tipo no modelo, Refinar soluções só volta em outra análise.
            Assert.Contains("As bolsas e as curvas ainda não foram conferidas. Para isso, analise de novo e use antes Refinar soluções.",
                lote.Pendente);
        }

        [Fact]
        public void AsReservasDeQuemJaEstaNoModeloVaoComAsDosMarcados()
        {
            var tipo = Planejar(Pedido(Torre()));
            var noModelo = ComOTipoNoModelo(tipo, Linhas(tipo, "Chuveiro 1"));
            var lote = new LoteDoTipo(noModelo, Linhas(noModelo, "Chuveiro 3"));
            Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 3" }, lote.Reservas.SelectMany(o => o.Origens).Select(l => l.Lugar.Nome));
            Assert.Equal("Inserir 1 shaft em Tipo 3 e 2 reservas de desvio (2 em Tipo 2)?", lote.Pergunta);
            Assert.Contains("2 a conferir. Falta conferir: Chuveiro 1; Chuveiro 3.", lote.Pendente); // Chuveiro 2 não entra

            // Quem já está no modelo não tem marca para tirar.
            string Recusa(string aparelho)
            {
                var ocupa = new ShaftExistente("SH-40", SituacaoDoShaft.Aprovado, noModelo.Plano.Para(Origem(noModelo, aparelho)).Local.Local.Retangulo);
                return Assert.Throws<InvalidOperationException>(() => Preparar(lote, (0, ocupa))).Message;
            }
            Assert.Equal("Desvio de Chuveiro 1, em Tipo 2: SH-40 já ocupa o lugar. Marque-o como Descartado ou analise de novo.", Recusa("Chuveiro 1"));
            Assert.EndsWith("Marque-o como Descartado ou desmarque este lugar.", Recusa("Chuveiro 3"));
        }

        [Fact]
        public void AReservaComumDeQuemJaEstaNoModeloPedeAsDuasOrigens()
        {
            var tipo = Planejar(TransicaoCompartilhadaTests.PedidoDoPar(TipoDeAparelho.Chuveiro).Pedido);
            var ambas = ComOTipoNoModelo(tipo, Linhas(tipo, "Chuveiro 2", "Chuveiro 3"));
            Assert.Single(new LoteDoTipo(ambas, new LocalAnalisado[0]).Reservas);
            var uma = new LoteDoTipo(ComOTipoNoModelo(tipo, Linhas(tipo, "Chuveiro 2")), new LocalAnalisado[0]);
            Assert.Empty(uma.Reservas);
            Assert.Equal("A reserva comum de Chuveiro 2 e Chuveiro 3 fica de fora: Chuveiro 3 não está marcado.", uma.Falta);
        }

        /// <summary>Outro dia, com o tipo lido do modelo e um dos shafts movido: vale a reserva que o plano de agora dá a cada um.</summary>
        [Fact]
        public void NaAnaliseSeguinteOLoteLevaAsReservasDoPlanoDeAgora()
        {
            var antes = Planejar(Pedido(Torre()));
            var tudo = new LoteDoTipo(antes, Principais(antes));
            var lidos = Preparar(tudo)[0].Shafts.Select((s, i) => ShaftsInseridosTests.NoModelo(s, deslocadoMm: i == 0 ? 60 : 0)).ToList();
            var pedido = ComExistentes(Pedido(Torre()), lidos);
            var agora = Planejar(pedido);
            Assert.All(Principais(agora), l => Assert.NotNull(l.Verificacao.JaInserido));
            var lote = new LoteDoTipo(agora, new LocalAnalisado[0]);
            Assert.NotEmpty(lote.Reservas);
            Assert.Equal(Principais(agora).Select(agora.Plano.Para).Where(o => o != null).Distinct().OrderBy(o => o.Indice), lote.Reservas);

            var partes = Preparar(lote, planta => CotaMm(tudo, planta), lidos.Select(s => (-1, s)).ToArray());
            var depois = Planejar(pedido, partes.Skip(1).Select(p => (p.Planta - 1, ShaftsInseridosTests.NoModelo(p.Shafts[0],
                nivelMm: CotaMm(tudo, p.Planta)))).ToArray());
            Assert.Empty(new LoteDoTipo(depois, new LocalAnalisado[0]).Reservas);
            Assert.Contains("Nenhuma transição falta inserir.", depois.Plano.Resumo);
        }

        // Como a 1.0.5 inseria: o shaft não guarda quem atende.
        private static ShaftExistente SemDado(ShaftAInserir s, double deslocadoMm = 0, SituacaoDoShaft situacao = SituacaoDoShaft.Sugerido) =>
            new ShaftExistente(s.Codigo, situacao, ShaftsInseridosTests.NoModelo(s, deslocadoMm: deslocadoMm).Retangulo);

        private static LoteDoTipo SoReservas(ResultadoDaAnalise r) => new LoteDoTipo(r, new LocalAnalisado[0]);

        /// <summary>Num projeto da 1.0.5, o lote não grava ao lado de cada reserva antiga outra igual.</summary>
        [Theory]
        [MemberData(nameof(Estudos))]
        public void AReservaQueJaPodeEstarNoModeloNaoEntraNoLote(string cena, bool refinar)
        {
            var antes = Estudo(cena, refinar);
            var tudo = new LoteDoTipo(antes, Principais(antes));
            var partes = Preparar(tudo);
            var pedido = ComExistentes(cena == "comum" ? TransicaoCompartilhadaTests.PedidoDoPar(TipoDeAparelho.Chuveiro).Pedido
                : Pedido(TorreDe(cena)), partes[0].Shafts.Select(s => SemDado(s)).ToList());
            ResultadoDaAnalise Analisar(Func<ShaftAInserir, ShaftExistente> reserva)
            {
                var r = Planejar(pedido, partes.Skip(1).Select(p => (p.Planta - 1, reserva(p.Shafts[0]))).ToArray());
                return refinar ? Refinado(r) : r;
            }

            var comReservas = Analisar(s => SemDado(s));
            var lote = SoReservas(comReservas);
            Assert.Empty(lote.Reservas);
            Assert.StartsWith("Fica de fora o desvio de ", lote.Falta);
            foreach (var p in partes.Skip(1))
            {
                Assert.Contains(p.Shafts[0].Codigo, lote.Pendente);
                Assert.Contains(comReservas.Plano.Pendencias, a => a.Contains(p.Shafts[0].Codigo) && a.Contains("já ser"));
            }

            // Sem reserva nenhuma embaixo, ou com ela descartada, não há o que repetir.
            Assert.NotEmpty(SoReservas(Analisar(s => SemDado(s, situacao: SituacaoDoShaft.Descartado))).Reservas);
            var soOTipo = SoReservas(Planejar(pedido));
            Assert.NotEmpty(soOTipo.Reservas);
            Assert.Null(soOTipo.Falta);
        }

        /// <summary>A reserva antiga pode estar em outro andar por onde a prumada passa. A cópia do shaft do tipo, no mesmo lugar do
        /// andar de baixo, é a própria prumada.</summary>
        [Fact]
        public void SoOShaftQuePodeSerAReservaSeguraOLote()
        {
            var torre = TorreDe("em dois andares");
            var antes = Planejar(Pedido(torre));
            Assert.Equal((1, 2), (Origem(antes, "Chuveiro 1").Descida.Vencidos, Origem(antes, "Chuveiro 3").Descida.Vencidos));
            var doTipo = Preparar(new LoteDoTipo(antes, Principais(antes)))[0].Shafts;
            var pedido = ComExistentes(Pedido(torre), doTipo.Select(s => SemDado(s)).ToList());
            string[] Entram(params (int, ShaftExistente)[] embaixo) => SoReservas(Planejar(pedido, embaixo)).Reservas
                .SelectMany(o => o.Origens).Select(l => l.Lugar.Nome).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var todos = new[] { "Chuveiro 1", "Chuveiro 2", "Chuveiro 3" };
            var solto = new ShaftExistente("SH-50", SituacaoDoShaft.Sugerido, Regiao(5200, 200, 5650, 320).Contorno);
            Assert.Equal(todos, Entram());
            Assert.Empty(Entram((0, solto)));
            Assert.Equal(todos.Take(1), Entram((1, solto))); // a prumada dele para antes
            Assert.Equal(todos, Entram((2, solto)));
            Assert.Equal(todos, Entram(doTipo.Select(s => (0, SemDado(s))).ToArray()));

            // Feita a partir de outro andar do tipo, ela tem o dado, e a origem continua sem dizer de quem é.
            var (_, deOutro) = NoModelo(antes.Plano.Para(Origem(antes, "Chuveiro 1")), "SH-60");
            var i = deOutro.Identidade;
            deOutro = new ShaftExistente("SH-60", SituacaoDoShaft.Sugerido, solto.Retangulo,
                new IdentidadeDoShaft(1, i.TipoMm + 3000, i.NivelMm, i.Atende), i.NivelMm);
            Assert.Empty(Entram((0, deOutro)));
        }

        [Fact]
        public void AMarcaLevaAReservaEAPerguntaDizOQuePodeJaExistir()
        {
            var tipo = Planejar(Pedido(Torre()));
            var antiga = SemDado(Preparar(new LoteDoTipo(tipo, Linhas(tipo, "Chuveiro 1")))[1].Shafts[0]);
            var agora = Planejar(Pedido(Torre()), (0, antiga));
            var lote = new LoteDoTipo(agora, Linhas(agora, "Chuveiro 3"));
            Assert.Single(lote.Reservas);
            Assert.Contains($"\nEm Tipo 2, {antiga.Codigo} pode já ser a reserva de uma destas prumadas. Confira antes.\n", lote.Pendente);
        }

        /// <summary>O shaft sem o dado encosta no lugar, mas os tubos do desvio sairiam de fora dele.</summary>
        [Fact]
        public void OShaftForaDoLugarNaoLevaAReserva()
        {
            var antes = Planejar(Pedido(Torre()));
            var shafts = Preparar(new LoteDoTipo(antes, Principais(antes)))[0].Shafts;
            var doTipo = shafts.Select(s => SemDado(s)).ToArray();
            ResultadoDaAnalise Com(ShaftExistente segundo) => Planejar(ComExistentes(Pedido(Torre()), new[] { doTipo[0], segundo, doTipo[2] }));
            void SoOsOutros(ResultadoDaAnalise r, string conferir)
            {
                var lote = SoReservas(r);
                Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 3" }, lote.Reservas.SelectMany(o => o.Origens).Select(l => l.Lugar.Nome));
                Assert.Equal("Fica de fora o desvio de Chuveiro 2. Confira e, se for o caso, use Levar para a transição.", lote.Falta);
                Assert.Contains($"\n{conferir}\n", lote.Pendente);
                Assert.Contains(conferir, Origem(r, "Chuveiro 2").Avisos);
            }
            Assert.Equal(3, SoReservas(Com(doTipo[1])).Reservas.Count);
            SoOsOutros(Com(SemDado(shafts[1], 440)),
                "SH-02 ocupa só parte do lugar de Chuveiro 2, e os tubos da proposta ficam fora dele. Confira se ele a atende.");
            var daReserva = TubosDaTransicao.DoPlano(antes.Plano.Para(Origem(antes, "Chuveiro 1"))).Identidade(null);
            SoOsOutros(Com(new ShaftExistente("SH-77", SituacaoDoShaft.Sugerido, doTipo[1].Retangulo,
                    new IdentidadeDoShaft(1, NivelDoTipoMm + 3000, NivelDoTipoMm, daReserva.Atende), NivelDoTipoMm)),
                "SH-77 ocupa o lugar de Chuveiro 2, mas não foi inserido para esta descida. Confira se ele a atende.");
        }

        // Do tubo ao lado mais perto do shaft: negativa quando parte dele fica do lado de fora.
        private static double SobraMm(ShaftExistente shaft, TuboDaDescida tubo) => Enumerable.Range(0, 4).Min(i =>
        {
            Ponto a = shaft.Retangulo[i], b = shaft.Retangulo[(i + 1) % 4], dentro = shaft.Retangulo[(i + 2) % 4];
            double x = b.X - a.X, y = b.Y - a.Y;
            double Altura(Ponto p) => (x * (p.Y - a.Y) - y * (p.X - a.X)) / Math.Sqrt(x * x + y * y);
            return Altura(tubo.Centro) * Math.Sign(Altura(dentro));
        }) - tubo.ExternoMm / 2;

        /// <summary>No shaft do tipo o tubo desce reto, e a bolsa mais alta do desvio fica abaixo do piso: vale a parede do tubo.</summary>
        [Theory]
        [InlineData(5, 3)]
        [InlineData(10, 3)]
        [InlineData(11, 0)]
        public void NoShaftDoTipoCabeOTuboSemABolsa(double deslocadoMm, int reservas)
        {
            var antes = Planejar(Pedido(Torre()));
            var doTipo = Preparar(new LoteDoTipo(antes, Principais(antes)))[0].Shafts.Select(s => SemDado(s, deslocadoMm)).ToList();
            foreach (bool refinar in new[] { false, true })
            {
                var r = Planejar(ComExistentes(Pedido(Torre()), doTipo));
                if (refinar) r = Refinado(r);
                Assert.Equal(reservas, SoReservas(r).Reservas.Count);
                Assert.Equal(3, r.Plano.Escolhidas.Count);
                foreach (var opcao in r.Plano.Escolhidas)
                foreach (var eixo in opcao.Simulacao.Eixos)
                    // O joelho de 90° do DN 100 sobe 109,8 mm do eixo à face da bolsa.
                    Assert.True(eixo.Pontos.Max(p => p.Z) + 109.8 < NivelDoTipoMm - 150);
            }
        }

        // O vazio da laje do tipo chama a fila para a ponta do lugar proposto, e o shaft de cada um está no modelo, deslocado.
        private static (PedidoPorAparelho Pedido, ResultadoDaAnalise Antes, List<ShaftExistente> DoTipo, Ponto DoVazio) ComVazioNaPonta(
            double graus, int lado, double paraOVazioMm, double paraDentroMm = 0)
        {
            var vazios = new[] { 0, 3000, 6000 }.Select(x => PredioFicticio.Retangulo(x + 1460, 2390, x + 1770, 2590)).ToArray();
            Ponto Mover(Ponto p) => Girado(new Ponto(lado * p.X, p.Y, 0), graus, default);
            var pedido = Pedido(Torre().Com(Tipo3, Laje(vazios)).Movido(Mover).Embaralhado(lado));
            var antes = Planejar(pedido);
            Ponto passo = Mover(new Ponto(paraOVazioMm, -paraDentroMm, 0));
            return (pedido, antes, Principais(antes).Select((l, i) => new ShaftExistente($"SH-{i + 1:00}", SituacaoDoShaft.Sugerido,
                l.Local.Retangulo.Select(p => new Ponto(p.X + passo.X, p.Y + passo.Y, 0)).ToList())).ToList(), Mover(new Ponto(1, 0, 0)));
        }

        // Quanto o primeiro tubo da origem andou para o lado do vazio.
        private static double AndouMm(ResultadoDaAnalise antes, LocalAnalisado origem, Ponto doVazio)
        {
            Ponto de = Origem(antes, origem.Lugar.Nome).Descida.Tubos[0].Centro, para = origem.Descida.Tubos[0].Centro;
            return (para.X - de.X) * doVazio.X + (para.Y - de.Y) * doVazio.Y;
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(30, true)]
        [InlineData(40, false)]
        [InlineData(90, false)]
        [InlineData(150, false)]
        public void RefinarNaoTiraOsTubosDoShaftDoModelo(double afastadoMm, bool cabeNoVazio)
        {
            foreach (double graus in new[] { 0, 90, 37 })
                foreach (int lado in new[] { 1, -1 })
                {
                    var (pedido, antes, doTipo, doVazio) = ComVazioNaPonta(graus, lado, -afastadoMm);
                    var origens = SoReservas(Refinado(Planejar(ComExistentes(pedido, doTipo)))).Reservas.SelectMany(o => o.Origens).ToList();
                    Assert.Equal(3, origens.Count);
                    foreach (var origem in origens)
                    {
                        var shaft = doTipo.Single(s => s.Codigo == origem.Verificacao.JaInserido);
                        Assert.All(origem.Descida.Tubos, t => Assert.InRange(SobraMm(shaft, t), -1e-6, 60));
                        Assert.Equal(cabeNoVazio, AndouMm(antes, origem, doVazio) > 160);
                    }
                }
        }

        /// <summary>O shaft já não comporta os tubos do plano. O refino ainda leva a fila ao vazio, e o aviso vale para os tubos de agora:
        /// some quando eles entram no shaft, e a reserva volta ao lote.</summary>
        [Theory]
        [InlineData(40, 0, true)]
        [InlineData(0, 10, false)]
        [InlineData(0, -10, false)]
        public void OAvisoDoShaftForaDoLugarSegueOsTubosDoRefino(double paraOVazioMm, double paraDentroMm, bool entram)
        {
            foreach (double graus in new[] { 0, 90, 37 })
                foreach (int lado in new[] { 1, -1 })
                {
                    var (pedido, antes, doTipo, doVazio) = ComVazioNaPonta(graus, lado, paraOVazioMm, paraDentroMm);
                    void Conferir(ResultadoDaAnalise r, bool dentro)
                    {
                        Assert.Equal(dentro ? 3 : 0, SoReservas(r).Reservas.Count);
                        Assert.All(Principais(r), l =>
                        {
                            var shaft = doTipo.Single(s => s.Codigo == l.Verificacao.JaInserido);
                            string aviso = $"{shaft.Codigo} ocupa só parte do lugar de {l.Lugar.Nome}, e os tubos da proposta ficam fora dele. " +
                                "Confira se ele a atende.";
                            Assert.Equal(dentro, l.Descida.Tubos.All(t => SobraMm(shaft, t) > -1e-6));
                            Assert.Equal(dentro ? 0 : 1, l.Avisos.Count(a => a == aviso));
                            Assert.Equal(!dentro, r.Classificacao(l).Detalhes.Contains(aviso));
                        });
                    }
                    var plano = Planejar(ComExistentes(pedido, doTipo));
                    Conferir(plano, false);
                    var estudo = plano.Refinar(null, default);
                    Assert.Empty(estudo.SemMontagem);
                    var refinado = estudo.Aplicar(estudo.Alteracoes);
                    Conferir(refinado, entram);
                    Assert.All(Principais(refinado), l => Assert.True(AndouMm(antes, l, doVazio) > 160));
                    // Recusar o refino devolve os tubos e o aviso.
                    Conferir(estudo.Aplicar(Array.Empty<AlteracaoDeShafts>()), false);
                }
        }

        /// <summary>Nada é gravado antes de o lote inteiro estar conferido: as reservas do andar valem a mesma leitura.</summary>
        [Theory]
        [InlineData("três", new[] { 0, 1 })]
        [InlineData("em dois andares", new[] { 0, 1, 2 })]
        public void CadaAndarELidoUmaVez(string cena, int[] plantas)
        {
            var tipo = Estudo(cena, refinar: false);
            var lote = new LoteDoTipo(tipo, Principais(tipo));
            var (niveis, notas) = (new List<int>(), new List<int>());
            IReadOnlyList<ParteDoLote> Lendo(params (int Nivel, ShaftExistente Shaft)[] noModelo)
            {
                niveis.Clear(); notas.Clear();
                return lote.Preparar(noModelo.Select(s => s.Shaft.Codigo), noModelo.Select(s => s.Shaft).ToList(), planta =>
                {
                    niveis.Add(planta);
                    return (CotaMm(lote, planta), noModelo.Where(s => s.Nivel == planta - 1).Select(s => s.Shaft).ToList());
                }, planta => { notas.Add(planta); return (new[] { $"Pendência da planta {planta}." }, Avisos); });
            }
            var partes = Lendo();
            Assert.Equal(3, lote.Reservas.Count);
            Assert.Equal(plantas, niveis);
            Assert.Equal(plantas.Skip(1), notas);
            Assert.All(partes.Skip(1), p => Assert.Contains($"Pendência da planta {p.Planta}.", p.Resultado.Pendencias));

            // A leitura única ainda recusa cada reserva que já entrou, e não só a primeira do andar.
            foreach (var (parte, opcao) in partes.Skip(1).Zip(lote.Reservas, (p, o) => (p, o)))
                Assert.StartsWith($"Desvio de {opcao.Origens[0].Lugar.Nome}, em ", Assert.Throws<InvalidOperationException>(() =>
                    Lendo((opcao.Indice, SemDado(parte.Shafts[0])))).Message);
        }

        /// <summary>O shaft de um aparelho, movido para o lugar de outro, passa a ser o dos dois: a reserva parte do lugar certo.</summary>
        [Fact]
        public void APerguntaDizOShaftFeitoSoParaParteDoGrupo()
        {
            var antes = Planejar(Pedido(Torre()));
            var shafts = Preparar(new LoteDoTipo(antes, Principais(antes)))[0].Shafts;
            var levado = new ShaftExistente("SH-01", SituacaoDoShaft.Sugerido, shafts[1].Analisado.Local.Retangulo,
                IdentidadeDoShaft.Ler(shafts[0].Identidade.ToString()), NivelDoTipoMm);
            var lote = SoReservas(Planejar(ComExistentes(Pedido(Torre()), new[] { levado })));
            Assert.Single(lote.Reservas);
            Assert.Contains("\nSH-01 foi inserido só para Chuveiro 1. Confira se ele comporta também Chuveiro 2.\n", lote.Pendente);
        }

        /// <summary>Falta o desvio de quem parou, e não o de outra linha do mesmo shaft.</summary>
        [Fact]
        public void DoQueJaEstaNoModeloSoFaltaODesvioDeQuemNaoTemNenhum()
        {
            var antes = Planejar(Pedido(Torre()));
            var centro = Origem(antes, "Chuveiro 2").Local.Centro;
            var p = ComExistentes(Pedido(Torre()), Preparar(new LoteDoTipo(antes, Principais(antes)))[0].Shafts.Select(s => SemDado(s)).ToList());
            var comPonto = Planejar(new PedidoPorAparelho(p.Caminho, p.Clicados, p.LarguraMm, p.ProfundidadeMm, p.TubosDeEsgoto, p.TubosDePluvial,
                p.Existentes, new[] { centro }, p.Alturas, p.PendenciasDaLeitura, p.AvisosDaLeitura));
            var ponto = comPonto.Locais.Single(l => l.Local.DoUsuario);
            Assert.Equal((SituacaoDaDescida.Para, "SH-02"), (ponto.Descida.Situacao, ponto.Verificacao.JaInserido));
            var lote = SoReservas(comPonto);
            Assert.Equal(3, lote.Reservas.Count);
            Assert.Null(lote.Falta);

            // Sem outra linha com desvio no mesmo shaft, ele falta.
            var torre = new[] { Regiao(2900, 0, 2990, 2800), Regiao(4910, 0, 5000, 2800), Regiao(2900, 2710, 5000, 2800) }
                .Aggregate(Torre(), (t, faixa) => t.ComAreaSemTubo(faixa));
            foreach (string nivel in new[] { Tipo2, Primeiro }) torre = torre.ComAreaSemShaft(nivel, Regiao(2990, 0, 4910, 2710));
            var preso = Planejar(Pedido(torre));
            Assert.Equal("Falta o desvio de Chuveiro 2.", SoReservas(ComOTipoNoModelo(preso, Principais(preso))).Falta);
        }

        [Fact]
        public void QuemNaoTemDesvioNaoImpedeOsOutros()
        {
            // Em volta do segundo banheiro não passa tubo, e dentro dele não cabe reserva.
            var torre = new[] { Regiao(2900, 0, 2990, 2800), Regiao(4910, 0, 5000, 2800), Regiao(2900, 2710, 5000, 2800) }
                .Aggregate(Torre(), (t, faixa) => t.ComAreaSemTubo(faixa));
            foreach (string nivel in new[] { Tipo2, Primeiro }) torre = torre.ComAreaSemShaft(nivel, Regiao(2990, 0, 4910, 2710));
            var tipo = Planejar(Pedido(torre));
            Assert.Null(tipo.Plano.Para(Origem(tipo, "Chuveiro 2")));
            var lote = new LoteDoTipo(tipo, Principais(tipo));
            Assert.Equal(2, lote.Reservas.Count);
            Assert.Equal("Falta o desvio de Chuveiro 2.", lote.Falta);
            Assert.Equal(3, Preparar(lote)[0].Shafts.Count);
        }

        [Fact]
        public void AConfirmacaoContaPorClasseEDizOPior()
        {
            var tipo = Refinado(Planejar(Pedido(Torre())));
            var lote = new LoteDoTipo(tipo, Principais(tipo));
            Assert.Equal(new[] { "Leitura incompleta em Tipo 2. Há pendências de leitura. Confira a laje, a estrutura e a arquitetura " +
                "antes de liberar os shafts.", "3 a conferir. Falta conferir: Chuveiro 1; Chuveiro 2; Chuveiro 3.",
                "Maior percurso de desvio: 0,31 m em Chuveiro 2.", "Entram todos ou nenhum. Um Ctrl+Z desfaz tudo." }, lote.Pendente.Split('\n'));
            var inicial = Planejar(Pedido(Torre(), peDireitoMm: 2700));
            string pendente = new LoteDoTipo(inicial, Principais(inicial)).Pendente;
            Assert.Contains("As bolsas e as curvas ainda não foram conferidas. Para isso, use antes Refinar soluções.", pendente);
            // Ninguém leu o forro desta torre.
            Assert.DoesNotContain("O forro baixa", pendente);
            Assert.Matches(@"\nPelo pé-direito informado, o forro não lido baixaria em 3 reservas: \d+ mm em Chuveiro \d, o maior\. Meça antes\.\n", pendente);
        }

        /// <summary>Só dos desvios que entram: o mais comprido do plano pode ser de quem não está marcado.</summary>
        [Fact]
        public void AConfirmacaoDizOMaiorPercurso()
        {
            var tipo = Estudo("pilar na partida", refinar: false);
            foreach (var (aparelho, metros, marcados) in new[] { ("Chuveiro 1", "1,00", Principais(tipo)),
                ("Chuveiro 2", "0,31", Linhas(tipo, "Chuveiro 2")) })
            {
                Assert.Contains($"Percurso em planta de {metros} m", tipo.Plano.Para(Origem(tipo, aparelho)).Descricao);
                Assert.Contains($"\nMaior percurso de desvio: {metros} m em {aparelho}.\n", new LoteDoTipo(tipo, marcados).Pendente);
            }
        }

        [Fact]
        public void SoOForroLidoContaNoQueBaixa()
        {
            // O forro lido cobre só o primeiro banheiro.
            var torre = Torre().Com(Tipo2, Elemento(CategoriaDoPrisma.Forro, 16, -100, -100, 2400, 3000, 2650, 2700));
            var r = Planejar(Pedido(torre, peDireitoMm: 2700));
            string pendente = new LoteDoTipo(r, Principais(r)).Pendente;
            Assert.StartsWith("Baixa o forro ", r.Classificacao(Origem(r, "Chuveiro 1")).Motivo);
            Assert.Matches(@"\nO forro baixa em 1 reserva: \d+ mm em Chuveiro 1\.\n", pendente);
            Assert.Matches(@"\nPelo pé-direito informado, o forro não lido baixaria em 2 reservas: \d+ mm em Chuveiro [23], o maior\. Meça antes\.\n", pendente);
        }

        /// <summary>A pergunta é a última tela antes de gravar. A leitura que falta não rebaixa a classe, e por isso não está na conta.</summary>
        [Fact]
        public void AConfirmacaoComecaPelaLeituraQueFalta()
        {
            string Pendente(ResultadoDaAnalise r) => new LoteDoTipo(r, Principais(r)).Pendente;
            Assert.StartsWith("Leitura incompleta em Tipo 2. Há pendências de leitura. Confira a laje, a estrutura e a arquitetura " +
                "antes de liberar os shafts.\n1 a conferir",
                Pendente(QuadroDeShaftsTests.SemVigasSoNoDesvio()));

            var p = Pedido(QuadroDeShaftsTests.SemEstruturaNoPrimeiro(QuadroDeShaftsTests.Retas()));
            var pendente = Planejar(new PedidoPorAparelho(p.Caminho, p.Clicados, p.LarguraMm, p.ProfundidadeMm, p.TubosDeEsgoto,
                p.TubosDePluvial, p.Existentes, p.PontosDoUsuario, p.Alturas, Pendencias, Avisos));
            Assert.StartsWith("Leitura incompleta em Primeiro. Há pendências de leitura. Confira a laje, a estrutura e a arquitetura " +
                "antes de liberar os shafts.\n3 só pedem o furo.\n", Pendente(pendente));
            Assert.StartsWith("3 só pedem o furo.\n", Pendente(Planejar(Pedido(QuadroDeShaftsTests.Retas()))));
        }

        [Fact]
        public void OQueMudouNoAndarRecusaOLoteComONomeDoLugar()
        {
            var tipo = Planejar(Pedido(Torre()));
            var lote = new LoteDoTipo(tipo, Principais(tipo));
            string Recusa(Func<IReadOnlyList<ParteDoLote>> preparar) => Assert.Throws<InvalidOperationException>(preparar).Message;
            var segunda = tipo.Plano.Para(Origem(tipo, "Chuveiro 2"));

            var ocupa = new ShaftExistente("SH-40", SituacaoDoShaft.Aprovado, segunda.Local.Local.Retangulo
                .Select(p => new Ponto(p.X + 100, p.Y, 0)).ToList());
            Assert.Equal("Desvio de Chuveiro 2, em Tipo 2: SH-40 já ocupa o lugar. Marque-o como Descartado ou desmarque este lugar.",
                Recusa(() => Preparar(lote, (0, ocupa))));
            Preparar(lote, (1, ocupa)); // em outro andar, não atrapalha
            Preparar(lote, (0, new ShaftExistente("SH-40", SituacaoDoShaft.Descartado, ocupa.Retangulo)));

            Assert.StartsWith("Desvio de Chuveiro 1, em Tipo 2: Esta descida já tem a reserva SH-41.", Recusa(() => Preparar(lote,
                NoModelo(tipo.Plano.Para(Origem(tipo, "Chuveiro 1")), "SH-41", dy: -1500))));
            foreach (double? cota in new double?[] { null, 6100 })
                Assert.Equal("Desvio de Chuveiro 1, em Tipo 2: O nível de Tipo 2 mudou de cota ou foi apagado. Analise de novo.",
                    Recusa(() => Preparar(lote, planta => planta == 1 ? cota : CotaMm(lote, planta))));
            Assert.Equal("O nível de Tipo 3 mudou de cota ou foi apagado. Analise de novo.",
                Recusa(() => Preparar(lote, _ => null)));
        }

        /// <summary>A lista continua com os códigos, sem analisar de novo, e outra análise não propõe nada para quem já tem.</summary>
        [Theory]
        [InlineData("três")]
        [InlineData("em dois andares")]
        [InlineData("comum")]
        public void DepoisDoLoteOutraAnaliseReconheceTudoENaoPropoeNada(string cena)
        {
            var antes = Estudo(cena, refinar: false);
            var lote = new LoteDoTipo(antes, Principais(antes));
            var partes = Preparar(lote);
            var codigos = partes.SelectMany(p => p.Shafts).Select(s => s.Codigo).ToList();
            var depois = lote.Inserido(codigos);
            Assert.All(Principais(depois), l => Assert.StartsWith("SH-", l.Verificacao.JaInserido));
            Assert.Contains("Nenhuma transição falta inserir.", depois.Plano.Resumo);
            Assert.Equal(lote.Reservas.Count, depois.Plano.Escolhidas.Count);
            Assert.All(depois.Plano.Escolhidas, o => Assert.Contains(o.Local.Verificacao.JaInserido, codigos.Skip(lote.Marcados.Count)));

            ShaftExistente Lido(ShaftAInserir s, int planta) => ShaftsInseridosTests.NoModelo(s, nivelMm: CotaMm(lote, planta));
            var pedido = cena == "comum" ? TransicaoCompartilhadaTests.PedidoDoPar(TipoDeAparelho.Chuveiro).Pedido : Pedido(TorreDe(cena));
            var outra = Planejar(ComExistentes(pedido, partes[0].Shafts.Select(s => Lido(s, 0)).ToList()),
                partes.Skip(1).Select(p => (p.Planta - 1, Lido(p.Shafts[0], p.Planta))).ToArray());
            Assert.Equal(Principais(depois).Select(l => l.Verificacao.JaInserido), Principais(outra).Select(l => l.Verificacao.JaInserido));
            Assert.Equal(depois.Plano.Resumo, outra.Plano.Resumo);
        }
    }
}
