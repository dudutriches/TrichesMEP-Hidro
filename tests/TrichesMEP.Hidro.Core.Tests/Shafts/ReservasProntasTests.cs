using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ShaftsInseridosTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Depois de inserir uma reserva de transição, o plano parte dela e só propõe o que falta.</summary>
    public sealed class ReservasProntasTests
    {
        private const string Pronta = "Nenhuma transição falta inserir.";

        // Três banheiros iguais, lado a lado, sobre uma viga que para as três prumadas no mesmo andar.
        internal static PredioEmTorre Torre(string daViga = Tipo2, double vigaAte = 9000, double chuveiro2 = 4400)
        {
            var torre = Padrao();
            foreach (string nivel in new[] { Tipo3, Tipo2, Primeiro, Terreo })
                torre = torre.Com(nivel, new[] { 3000.0, 6000 }.SelectMany(x => new[]
                {
                    Parede((int)x + 11, x, 0, x + 1900, 150), Parede((int)x + 12, x, 2550, x + 1900, 2700),
                    Parede((int)x + 13, x, 150, x + 150, 2550), Parede((int)x + 14, x + 1750, 150, x + 1900, 2550)
                }).ToArray());
            return torre.Com(Tipo3, Chuveiro(), Chuveiro(chuveiro2, id: 10), Chuveiro(7400, id: 11))
                .Com(daViga, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, vigaAte, 2700, -500, 0));
        }

        internal static PedidoPorAparelho Pedido(PredioEmTorre torre, double peDireitoMm = 2500) => new PedidoPorAparelho(torre.Caminho(),
            Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, 1, Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(),
            new AlturasInformadas(peDireitoMm, null, false, false), Array.Empty<string>(), Array.Empty<string>());

        internal static ResultadoDaAnalise Planejar(PedidoPorAparelho pedido, params (int Nivel, ShaftExistente Shaft)[] reservas) =>
            new SessaoDeTransicoes().Planejar(pedido, Existentes(pedido, reservas), null, 80, null, default);

        internal static IReadOnlyList<ShaftExistente>[] Existentes(PedidoPorAparelho pedido, (int Nivel, ShaftExistente Shaft)[] reservas) =>
            pedido.Caminho.Pavimentos.Select((_, i) =>
                (IReadOnlyList<ShaftExistente>)reservas.Where(r => r.Nivel == i).Select(r => r.Shaft).ToArray()).ToArray();

        // A reserva como a família a devolve na leitura seguinte.
        internal static (int Nivel, ShaftExistente Shaft) NoModelo(OpcaoDeTransicao opcao, string codigo,
            SituacaoDoShaft situacao = SituacaoDoShaft.Sugerido, double dx = 0, double dy = 0, int outroNivel = -1)
        {
            int nivel = outroNivel < 0 ? opcao.Indice : outroNivel;
            var identidade = IdentidadeDoShaft.Ler(TubosDaTransicao.DoPlano(opcao).Identidade(null).ToString());
            return (nivel, new ShaftExistente(codigo, situacao, opcao.Local.Local.Retangulo
                    .Select(p => new Ponto(p.X + dx, p.Y + dy, 0)).ToList(), identidade,
                opcao.Origens[0].Descida.Caminho.Pavimentos[nivel].Pavimento.NivelMm));
        }

        private static (int, ShaftExistente)[] Todas(ResultadoDaAnalise r) =>
            r.Plano.Escolhidas.Select((o, i) => NoModelo(o, $"SH-{i + 1:00}")).ToArray();

        private static OpcaoDeTransicao De(ResultadoDaAnalise r, string aparelho) => r.Plano.Para(Origem(r, aparelho));

        internal static LocalAnalisado Origem(ResultadoDaAnalise r, string aparelho) =>
            r.Locais.Single(l => !l.Lugar.SegundaLinha && l.Lugar.Aparelhos.Any(a => a.Nome == aparelho));

        private static void Iguais(OpcaoDeTransicao antes, OpcaoDeTransicao depois)
        {
            Assert.Equal(antes.Indice, depois.Indice);
            MesmoShaft(antes.Local, depois.Local);
            Assert.Equal(antes.RebaixoMm, depois.RebaixoMm);
        }

        [Fact]
        public void ComTodasInseridasNaoFaltaTransicaoEAAnaliseSeRepete()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            Assert.Equal(3, antes.Plano.Escolhidas.Count);
            var reservas = Todas(antes);
            for (int vez = 0; vez < 2; vez++)
            {
                var depois = Planejar(Pedido(Torre().Embaralhado(vez)), reservas);
                Assert.StartsWith("Já inseridas: Chuveiro 1 em SH-01, Chuveiro 2 em SH-02, Chuveiro 3 em SH-03. " + Pronta, depois.Plano.Resumo);
                foreach (var a in antes.Plano.Escolhidas)
                {
                    var d = De(depois, a.Origens[0].Lugar.Nome);
                    Iguais(a, d);
                    Assert.StartsWith("SH-", d.Local.Verificacao.JaInserido);
                    Assert.Contains(", já inserido. Percurso em planta de", d.Descricao);
                }
                Assert.DoesNotContain(depois.Plano.Pendencias, p => p.Contains("antes de inserir") || p.Contains("SH-0"));
            }
        }

        [Theory]
        [InlineData(0, SituacaoDoShaft.Sugerido)]
        [InlineData(0, SituacaoDoShaft.Aprovado)]
        [InlineData(500, SituacaoDoShaft.Sugerido)]
        public void AProntaFicaOndeEstaEAsVizinhasNaoMudam(double dx, SituacaoDoShaft situacao)
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            var pronta = NoModelo(De(antes, "Chuveiro 2"), "SH-10", situacao, dx);
            var depois = Planejar(pedido, pronta);
            Assert.StartsWith("Já inseridas: Chuveiro 2 em SH-10. 2 de 2 origens com proposta até a saída para esgoto, gordura " +
                "e serviço. O pluvial ainda precisa de rota até o shaft novo. 2 reservas de transição", depois.Plano.Resumo);
            var opcao = De(depois, "Chuveiro 2");
            Assert.Equal("SH-10", opcao.Local.Verificacao.JaInserido);
            MesmoRetangulo(pronta.Shaft.Retangulo, opcao.Local.Local.Retangulo);
            Assert.Single(opcao.Simulacao.Eixos);
            foreach (string vizinha in new[] { "Chuveiro 1", "Chuveiro 3" })
            {
                Iguais(De(antes, vizinha), De(depois, vizinha));
                Assert.Null(De(depois, vizinha).Local.Verificacao.JaInserido);
            }
        }

        /// <summary>A troca depois da busca melhora a ordem do plano, e a reserva do modelo só tem o lugar em que está.</summary>
        [Fact]
        public void UmaOpcaoMelhorNaoTiraAProntaDoPlano()
        {
            var pedido = Pedido(Torre());
            var livre = De(Planejar(pedido), "Chuveiro 2");
            var depois = Planejar(pedido, NoModelo(livre, "SH-10", dx: 500));
            var pronta = De(depois, "Chuveiro 2");
            Assert.True(livre.Simulacao.Eixos.Sum(e => e.PercursoMm) < pronta.Simulacao.Eixos.Sum(e => e.PercursoMm));
            var melhor = new OpcaoDeTransicao(pronta.Origens, livre.Indice, livre.Local, livre.Prumadas, 80);
            var plano = PlanejamentoDeShafts.Escolher(depois.Locais, new[] { melhor }.Concat(depois.Plano.Escolhidas).ToList(), default);
            Assert.Same(pronta, plano.Para(pronta.Origens[0]));
        }

        [Fact]
        public void OLugarEADescidaDaProntaSaoObstaculoParaAsOutras()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            // A reserva do segundo foi levada para o lugar que o plano daria ao primeiro.
            var pronta = NoModelo(De(antes, "Chuveiro 2"), "SH-10", dx: -3000);
            var depois = Planejar(pedido, pronta);
            var primeira = De(depois, "Chuveiro 1");
            Assert.NotNull(primeira);
            Assert.False(new RegiaoEmPlanta(primeira.Local.Local.Retangulo).Sobrepoe(pronta.Shaft.Retangulo));
            Assert.False(primeira.Simulacao.InterfereCom(De(depois, "Chuveiro 2").Simulacao));
            Iguais(De(antes, "Chuveiro 3"), De(depois, "Chuveiro 3"));
        }

        /// <summary>Movida, a reserva pode cair onde a prumada para de novo embaixo dela. Isso o plano diz, e não é cruzamento nem falta de
        /// rota: qualquer outra Sem saída é erro da escolha das rotas.</summary>
        private static void SoFicaSemSaidaQuemParaEmbaixoDaReserva(ResultadoDaAnalise r) =>
            Assert.All(r.Locais.Where(l => !l.Lugar.SegundaLinha), l =>
            {
                var classe = r.Classificacao(l);
                Assert.Equal(r.Plano.Para(l)?.Local.Descida.ChegaAoFim == false, classe.Classe == ClasseDeShaft.SemSaida);
                if (classe.Classe == ClasseDeShaft.SemSaida) Assert.StartsWith("O desvio não chega à saída.", classe.Motivo);
            });

        /// <summary>A reserva do modelo só tem um lugar, e a proposta ainda pode procurar outro. Por isso a rota até a reserva vem primeiro, e o
        /// Chuveiro 2, que estava no caminho, acha no tipo um canto de onde desce reto. Sem essa ordem, ele ficaria com um desvio a
        /// mais.</summary>
        [Fact]
        public void ARotaAteAReservaVemAntesDaPropostaQueEstaNoCaminho()
        {
            var pedido = Pedido(Torre(), peDireitoMm: 2550);
            var depois = Planejar(pedido, NoModelo(De(Planejar(pedido), "Chuveiro 1"), "SH-10", dx: 6000, dy: 2000));
            Assert.Single(De(depois, "Chuveiro 1").Simulacao.Eixos);
            Assert.True(Origem(depois, "Chuveiro 2").Descida.ChegaAoFim);
            Assert.Null(De(depois, "Chuveiro 2"));
            SoFicaSemSaidaQuemParaEmbaixoDaReserva(depois);
        }

        /// <summary>Só o lugar da reserva é fixo. Quando a rota mais curta de duas se cruza, uma dá a volta na outra, e a ordem em que o
        /// modelo devolve as reservas não muda quem dá.</summary>
        [Theory]
        [InlineData(3600, 0, 0, 0, 0)]
        [InlineData(4500, 0, 0, 0, 0)]
        [InlineData(0, 0, 3600, 0, 0)]
        [InlineData(0, 0, 5000, 0, 0)]
        [InlineData(5500, 250, -500, 1000, -750)] // quem tem volta não é quem ficou sem rota
        public void AsRotasAteAsReservasNaoSeCruzamQuandoHaVolta(double dx1, double dy1, double dx2, double dx3, double dy3)
        {
            var pedido = Pedido(Torre());
            var andou = new Dictionary<string, (double X, double Y)>
                { ["Chuveiro 1"] = (dx1, dy1), ["Chuveiro 2"] = (dx2, 0), ["Chuveiro 3"] = (dx3, dy3) };
            var reservas = Planejar(pedido).Plano.Escolhidas.Select((o, i) => (o, i, d: andou[o.Origens[0].Lugar.Nome]))
                .Select(t => NoModelo(t.o, $"SH-{t.i + 1:00}", dx: t.d.X, dy: t.d.Y)).ToArray();
            var depois = Planejar(pedido, reservas);
            var desvios = depois.Plano.Escolhidas;
            Assert.Equal(3, desvios.Count(o => o.Local.Verificacao.JaInserido != null && o.Simulacao.Eixos.Count == 1));
            Assert.All(desvios, a => Assert.All(desvios.Where(b => b != a), b => Assert.False(a.Simulacao.InterfereCom(b.Simulacao))));
            SoFicaSemSaidaQuemParaEmbaixoDaReserva(depois);
            var aoContrario = Planejar(pedido, reservas.Reverse().ToArray());
            Assert.All(desvios, a => Assert.Equal(a.Simulacao.Eixos.Select(e => e.Pontos),
                De(aoContrario, a.Origens[0].Lugar.Nome).Simulacao.Eixos.Select(e => e.Pontos)));
        }

        [Fact]
        public void ORebaixoDaProntaContaNoConjunto()
        {
            var pedido = Pedido(Torre(), peDireitoMm: 2550);
            var antes = Planejar(pedido);
            Assert.Contains("Maior rebaixo de 0 mm.", antes.Plano.Resumo);
            var depois = Planejar(pedido, NoModelo(De(antes, "Chuveiro 1"), "SH-10", dy: 5000));
            double rebaixo = De(depois, "Chuveiro 1").RebaixoMm;
            Assert.True(rebaixo > 0);
            Assert.All(new[] { "Chuveiro 2", "Chuveiro 3" }, n => Assert.Equal(0, De(depois, n).RebaixoMm));
            Assert.Contains($"Maior rebaixo de {rebaixo:0} mm.", depois.Plano.Resumo);
        }

        [Fact]
        public void OAvisoDoAndarContinuaDepoisDeInserirTodas()
        {
            var pedido = Pedido(Torre().Com(Tipo2, Elemento(CategoriaDoPrisma.Forro, 61, 12000, 5000, 13000, 7500, 2840, 2900),
                Elemento(CategoriaDoPrisma.Laje, 62, 12000, 5000, 13000, 7500, 2850, 3000)));
            const string aviso = "Tipo 2 · Em parte do pavimento, o forro fica acima do fundo da laje: confira as alturas.";
            var antes = Planejar(pedido);
            Assert.Contains(aviso, antes.Plano.Pendencias);
            Assert.Contains(aviso, Planejar(pedido, Todas(antes)).Plano.Pendencias);
        }

        [Fact]
        public void ADescartadaNaoContaEOLugarVoltaLivre()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            var depois = Planejar(pedido, NoModelo(De(antes, "Chuveiro 2"), "SH-10", SituacaoDoShaft.Descartado));
            Assert.Equal(antes.Plano.Resumo, depois.Plano.Resumo);
            Iguais(De(antes, "Chuveiro 2"), De(depois, "Chuveiro 2"));
        }

        [Fact]
        public void UmaReservaComumAtendeTodasAsOrigensDela()
        {
            var (pedido, _) = TransicaoCompartilhadaTests.PedidoDoPar(TipoDeAparelho.Chuveiro);
            var antes = Planejar(pedido);
            var comum = Assert.Single(antes.Plano.Escolhidas);
            var depois = Planejar(pedido, NoModelo(comum, "SH-05"));
            Assert.StartsWith("Já inseridas: Chuveiro 2 e Chuveiro 3 em SH-05. " + Pronta, depois.Plano.Resumo);
            var pronta = Assert.Single(depois.Plano.Escolhidas);
            Assert.Equal(2, pronta.Origens.Count);
            Iguais(comum, pronta);
        }

        [Fact]
        public void AReservaDeSoParteDoGrupoAvisaQuemFaltou()
        {
            var clique = (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0));
            var torre = Padrao().Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0));
            PedidoPorAparelho Clicados(params (TipoDeAparelho, Ponto)[] cliques) => new PedidoPorAparelho(torre.Caminho(), cliques, 450, 120,
                1, 0, Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            var antes = Planejar(Clicados(clique));
            var reserva = NoModelo(Assert.Single(antes.Plano.Escolhidas), "SH-02");
            var depois = Planejar(Clicados((TipoDeAparelho.Pia, new Ponto(1300, 2400, 0)), clique), reserva);
            Assert.StartsWith("Já inseridas: Pia 1 e Serviço 1 em SH-02. " + Pronta, depois.Plano.Resumo);
            Assert.Contains("SH-02 foi inserido só para Serviço 1. Confira se ele comporta também Pia 1.", depois.Plano.Pendencias);
        }

        [Fact]
        public void AReservaAbaixoDaParadaDeHojeNaoServeEOPlanoPropoeOutra()
        {
            var baixa = Planejar(Pedido(Torre(Primeiro)));
            var opcao = De(baixa, "Chuveiro 2");
            Assert.Equal(1, opcao.Indice);
            // A viga subiu um andar: a prumada para antes de chegar à reserva.
            var depois = Planejar(Pedido(Torre()), NoModelo(opcao, "SH-10"));
            Assert.Equal(0, De(depois, "Chuveiro 2").Indice);
            Assert.Null(De(depois, "Chuveiro 2").Local.Verificacao.JaInserido);
            Assert.Contains("A reserva SH-10, em Primeiro, fica abaixo da parada de hoje: Chuveiro 2 para em Tipo 2. " +
                "Se ela não vale mais, marque-a como Descartado.", depois.Plano.Pendencias);
            Assert.DoesNotContain("Já inseridas", depois.Plano.Resumo);
        }

        [Fact]
        public void AReservaAcimaDaParadaDeHojeContinuaServindo()
        {
            var alta = Planejar(Pedido(Torre()));
            var depois = Planejar(Pedido(Torre(Primeiro)), NoModelo(De(alta, "Chuveiro 2"), "SH-10"));
            Assert.Equal("SH-10", De(depois, "Chuveiro 2").Local.Verificacao.JaInserido);
            Assert.Contains("antes da parada em Primeiro", De(depois, "Chuveiro 2").Descricao);
        }

        [Fact]
        public void QuemPassouADescerRetoAvisaQueAReservaSobrou()
        {
            var antes = Planejar(Pedido(Torre()));
            var depois = Planejar(Pedido(Torre(vigaAte: 5000)), NoModelo(De(antes, "Chuveiro 3"), "SH-10"));
            Assert.True(Origem(depois, "Chuveiro 3").Descida.ChegaAoFim);
            Assert.Contains("A reserva SH-10, em Tipo 2, não é mais usada: Chuveiro 3 desce reto até a saída. " +
                "Se ela não vale mais, marque-a como Descartado.", depois.Plano.Pendencias);
        }

        [Fact]
        public void OAparelhoQueMudouNaArquiteturaGanhaPropostaEAReservaDeleEAvisada()
        {
            var antes = Planejar(Pedido(Torre()));
            var depois = Planejar(Pedido(Torre(chuveiro2: 4000)), NoModelo(De(antes, "Chuveiro 2"), "SH-10"));
            Assert.Null(De(depois, "Chuveiro 2").Local.Verificacao.JaInserido);
            Assert.Contains(depois.Plano.Pendencias, p => p.StartsWith("O aparelho de SH-10 (chuveiro) não foi encontrado"));
        }

        [Fact]
        public void AReservaDoBoxDeCantoQueAndaPoucoContinuaPronta()
        {
            PedidoPorAparelho Com(double folgaMm) => Pedido(Padrao().Com(Tipo3, BoxNoCanto(900, folgaMm))
                .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 9000, 2700, -500, 0)));
            var antes = Planejar(Com(0));
            var depois = Planejar(Com(2), NoModelo(Assert.Single(antes.Plano.Escolhidas), "SH-10"));
            Assert.StartsWith("Já inseridas: Chuveiro 1 em SH-10. " + Pronta, depois.Plano.Resumo);
            Assert.DoesNotContain(depois.Plano.Pendencias, p => p.Contains("não foi encontrado"));
        }

        [Fact]
        public void DuasReservasDaMesmaOrigemDizemOsDoisCodigos()
        {
            var pedido = Pedido(Torre());
            var opcao = De(Planejar(pedido), "Chuveiro 2");
            var depois = Planejar(pedido, NoModelo(opcao, "SH-10", dx: 500), NoModelo(opcao, "SH-11", SituacaoDoShaft.Aprovado));
            Assert.Equal("SH-11", De(depois, "Chuveiro 2").Local.Verificacao.JaInserido);
            Assert.Contains("Chuveiro 2 tem mais de uma reserva de transição no modelo: SH-11 e SH-10. " +
                "Fique com um só e marque o que sobra como Descartado.", depois.Plano.Pendencias);
        }

        [Fact]
        public void ACopiaEmOutroAndarNaoEReservaDeNinguem()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            var depois = Planejar(pedido, NoModelo(De(antes, "Chuveiro 2"), "SH-10", outroNivel: 1));
            Assert.Equal(antes.Plano.Resumo, depois.Plano.Resumo);
        }

        // Os mesmos banheiros no Tipo 2 e no Tipo 3: o projetista troca de andar no meio do trabalho.
        [Fact]
        public void AsReservasFeitasDeOutroAndarRepetidoSaemEmAviso()
        {
            var doTres = Pedido(Torre(Primeiro).Com(Tipo2, Chuveiro(id: 19), Chuveiro(4400, id: 20), Chuveiro(7400, id: 21)));
            var c = doTres.Caminho;
            PedidoPorAparelho DoDois(params ShaftExistente[] nele) => new PedidoPorAparelho(
                new CaminhoDaDescida(c.Pavimentos[0], c.Pavimentos.Skip(1).ToList(), c.Saida, c.AreasSemTubo), doTres.Clicados, 450, 120,
                1, 1, nele, Array.Empty<Ponto>(), doTres.Alturas, Array.Empty<string>(), Array.Empty<string>());
            string Aviso(string onde, string codigos) => $"Já há reservas feitas a partir {onde} para aparelhos que estão no mesmo lugar " +
                $"em planta: {codigos}. Se as prumadas são as mesmas, analise a partir dele ou marque essas reservas como Descartado " +
                "antes de inserir outras.";

            var doTipo2 = Todas(Planejar(DoDois())).Select(r => (r.Item1 + 1, r.Item2)).ToArray();
            Assert.Contains(Aviso("do pavimento Tipo 2", "SH-01, SH-02 e SH-03"), Planejar(doTres, doTipo2).Plano.Pendencias);
            // O chuveiro do meio fica em outro lugar no Tipo 3.
            Assert.Contains(Aviso("do pavimento Tipo 2", "SH-01 e SH-03"),
                Planejar(Pedido(Torre(Primeiro, chuveiro2: 5000)), doTipo2).Plano.Pendencias);
            // Com a viga no Tipo 2, as do Tipo 3 ficam nele, e a descida que parte dele não tem o nome do andar de cima.
            var doTipo3 = Todas(Planejar(Pedido(Torre())));
            Assert.All(doTipo3, r => Assert.Equal(0, r.Item1));
            Assert.Contains(Aviso("de outro pavimento", "SH-01, SH-02 e SH-03"),
                Planejar(DoDois(doTipo3.Select(r => r.Item2).ToArray())).Plano.Pendencias);

            var descartadas = doTipo2.Select(r => (r.Item1, new ShaftExistente(r.Item2.Codigo, SituacaoDoShaft.Descartado,
                r.Item2.Retangulo, r.Item2.Identidade, r.Item2.Identidade.NivelMm))).ToArray();
            Assert.DoesNotContain(Planejar(doTres, descartadas).Plano.Pendencias, p => p.Contains("reservas feitas a partir"));
        }

        [Fact]
        public void AProntaSemCaminhoContinuaNoConjuntoComAviso()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            // Fora do prédio: nenhuma rota chega lá.
            var depois = Planejar(pedido, NoModelo(De(antes, "Chuveiro 2"), "SH-10", dx: 20000));
            Assert.StartsWith("Já inseridas: Chuveiro 2 em SH-10. ", depois.Plano.Resumo);
            Assert.Contains("Sem rota até ele.", De(depois, "Chuveiro 2").Descricao);
            Assert.Contains(depois.Plano.Pendencias, p => p.StartsWith("Não encontrei caminho de Chuveiro 2 até SH-10. "));
            Iguais(De(antes, "Chuveiro 1"), De(depois, "Chuveiro 1"));
            var estudo = depois.Refinar(null, default);
            var refinado = estudo.Aplicar(estudo.Alteracoes);
            Assert.Equal("SH-10", De(refinado, "Chuveiro 2").Local.Verificacao.JaInserido);
            // Falta a rota, e não a montagem dela: o detalhe, a comparação e o plano dizem o mesmo motivo.
            Assert.Equal("", estudo.SemMontagem);
            Assert.DoesNotContain(refinado.Plano.Pendencias, p => p.Contains("bolsas e ângulos"));
            var classe = refinado.Classificacao(Origem(refinado, "Chuveiro 2"));
            Assert.Equal(ClasseDeShaft.SemSaida, classe.Classe);
            Assert.StartsWith("Sem rota até a reserva inserida. Confira o desvio em corte ou o lugar do shaft.", classe.Motivo);
        }

        /// <summary>O modelo guarda o lugar do shaft, e não o dos tubos dentro dele: a montagem que levou à inserção continua valendo.</summary>
        [Fact]
        public void InserirOQueFoiRefinadoNaoDeixaODesvioSemMontagem()
        {
            var pedido = Pedido(Torre());
            var estudo = Planejar(pedido).Refinar(null, default);
            Assert.Equal("", estudo.SemMontagem);
            Assert.Contains(estudo.Alteracoes, a => a.Motivo.Contains("Reposicionar os tubos"));
            var antes = estudo.Aplicar(estudo.Alteracoes);
            var depois = Planejar(pedido, Todas(antes)).Refinar(null, default);
            Assert.Equal("", depois.SemMontagem);
            Assert.NotEmpty(depois.Alteracoes);
            Assert.All(depois.Alteracoes, a => Assert.Matches(
                "^A reserva SH-0[1-3] fica no lugar em que está no modelo[.] Reposicionar os tubos em até .* mm dentro das reservas", a.Motivo));
            var refinado = depois.Aplicar(depois.Alteracoes);
            foreach (var a in antes.Plano.Escolhidas)
            {
                var d = De(refinado, a.Origens[0].Lugar.Nome);
                Iguais(a, d);
                Assert.Equal(antes.Classificacao(a.Origens[0]).Motivo, refinado.Classificacao(d.Origens[0]).Motivo);
            }
        }

        /// <summary>O que o refinamento tentou e não montou não é traçado a conferir: o plano repete a frase da janela.</summary>
        [Fact]
        public void OPlanoRefinadoDizOMesmoQueAJanelaDoDesvioSemMontagem()
        {
            var pedido = Pedido(Torre());
            var estudo = Planejar(pedido, NoModelo(De(Planejar(pedido), "Chuveiro 2"), "SH-10", dy: -300)).Refinar(null, default);
            Assert.Equal("1 desvio sem montagem com curvas de 45° e 90° · Chuveiro 2. Refaça o traçado deste desvio.", estudo.SemMontagem);
            var refinado = estudo.Aplicar(estudo.Alteracoes);
            Assert.Contains(estudo.SemMontagem, refinado.Plano.Pendencias);
            Assert.DoesNotContain(refinado.Plano.Pendencias, p => p.Contains("bolsas e ângulos"));
        }

        /// <summary>Só há lugar onde a reserva do vizinho já está: a causa dá o código dela, porque não há mais o que juntar.</summary>
        [Fact]
        public void QuemFicouSemLugarPorUmaReservaInseridaSabeQual()
        {
            var livre = Planejar(Pedido(Torre()));
            var lugar = De(livre, "Chuveiro 2").Local.Local.Retangulo;
            double x0 = lugar.Min(p => p.X) - 60, x1 = lugar.Max(p => p.X) + 60, y0 = lugar.Min(p => p.Y) - 5, y1 = lugar.Max(p => p.Y) + 5;
            var torre = Torre();
            foreach (var area in new[] { Regiao(-500, -500, x0, 12000), Regiao(x1, -500, 12000, 12000), Regiao(x0, -500, x1, y0), Regiao(x0, y1, x1, 12000) })
                torre = torre.ComAreaSemShaft(Tipo2, area).ComAreaSemShaft(Primeiro, area);
            Assert.NotNull(De(Planejar(Pedido(torre)), "Chuveiro 2"));
            var vizinha = NoModelo(De(livre, "Chuveiro 1"), "SH-10", dx: 3000 + 30);
            var depois = Planejar(Pedido(torre), vizinha);
            Assert.Null(De(depois, "Chuveiro 2"));
            Assert.Contains(depois.Plano.Pendencias, p => p.Contains("Chuveiro 2") && p.Contains("O lugar que serve já tem a reserva SH-10, " +
                "de Chuveiro 1. Estude outro lugar com Levar para a transição ou marque SH-10 como Descartado."));
        }

        [Fact]
        public void AEstreitadaNoRevitContinuaProntaComOTuboQueNaoCabe()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            var opcao = De(antes, "Chuveiro 2");
            var local = opcao.Local.Local;
            var estreito = new LocalDeShaft(local.Centro, local.Direcao, new DimensoesDoShaft(60, 200), null, -1, false);
            var identidade = TubosDaTransicao.DoPlano(opcao).Identidade(null);
            var depois = Planejar(pedido, (0, new ShaftExistente("SH-10", SituacaoDoShaft.Sugerido, estreito.Retangulo, identidade,
                identidade.NivelMm)));
            Assert.NotEmpty(De(depois, "Chuveiro 2").Local.Descida.DeFora);
            Assert.Contains(depois.Plano.Pendencias, p => p.StartsWith("SH-10: ") && p.Contains("fora"));
            var classe = depois.Classificacao(Origem(depois, "Chuveiro 2"));
            Assert.True(classe.Classe >= ClasseDeShaft.FaltaConferir, classe.Titulo);
            Assert.Contains("Falta conferir · Há tubos fora da reserva.", classe.Detalhes);
        }

        [Fact]
        public void AProntaQueParaMaisAbaixoPedeAContinuacao()
        {
            var pedido = Pedido(Torre().Com(Terreo, Elemento(CategoriaDoPrisma.Viga, 95, 4600, 2700, 5800, 3000, -500, 0)));
            var antes = Planejar(pedido);
            var depois = Planejar(pedido, NoModelo(De(antes, "Chuveiro 2"), "SH-10", dx: 700));
            var pronta = De(depois, "Chuveiro 2");
            Assert.Equal(SituacaoDaDescida.Para, pronta.Local.Descida.Situacao);
            Assert.Contains("SH-10: reto até o teto: Térreo (viga 95). Confira se a continuação já está no modelo.", depois.Plano.Pendencias);
        }

        [Fact]
        public void RefinarNaoTiraAProntaDoLugar()
        {
            var pedido = Pedido(Torre());
            var pronta = NoModelo(De(Planejar(pedido), "Chuveiro 2"), "SH-10", dx: 500);
            var estudo = Planejar(pedido, pronta).Refinar(null, default);
            foreach (var aceitas in new[] { estudo.Alteracoes, Array.Empty<AlteracaoDeShafts>() })
            {
                var resultado = estudo.Aplicar(aceitas);
                var opcao = De(resultado, "Chuveiro 2");
                Assert.Equal("SH-10", opcao.Local.Verificacao.JaInserido);
                MesmoRetangulo(pronta.Shaft.Retangulo, opcao.Local.Local.Retangulo);
                Assert.StartsWith("Já inseridas: Chuveiro 2 em SH-10. ", resultado.Plano.Resumo);
            }
        }

        [Fact]
        public void AProntaNaoVoltaParaATransicaoENemGanhaSegundaReserva()
        {
            var pedido = Pedido(Torre());
            var livre = De(Planejar(pedido), "Chuveiro 2");
            var pronta = NoModelo(livre, "SH-10");
            var recusa = Assert.Throws<InvalidOperationException>(() =>
                TubosDaTransicao.DoPlano(De(Planejar(pedido, pronta), "Chuveiro 2")));
            Assert.Equal("Esta descida já tem a reserva SH-10. Para trocar de lugar, marque SH-10 como Descartado e analise de novo.",
                recusa.Message);

            var daPrimeira = TubosDaTransicao.DoPlano(livre).Identidade(null);
            Assert.Equal(recusa.Message, Assert.Throws<InvalidOperationException>(() => Inserir(daPrimeira)).Message);
            // A reserva que continua a primeira é outra etapa da mesma descida.
            Assert.Equal(2, Inserir(TubosDaTransicao.De(DaTransicao(livre)).Identidade(daPrimeira)).Identidade.Transicao);

            ShaftAInserir Inserir(IdentidadeDoShaft atende) => ShaftAInserir.Preparar(new[] { livre.Local }, new[] { "SH-10" },
                Array.Empty<ShaftExistente>(), new AlturasDoPavimento(pedido.Caminho.Pavimentos[0].Pavimento, AlturasInformadas.Nenhuma), atende,
                new[] { pronta.Shaft }).Single();
        }

        // Um lugar da análise da transição que parou de novo, sem a linha do tipo.
        private static LocalAnalisado DaTransicao(OpcaoDeTransicao opcao)
        {
            var d = opcao.Local.Descida;
            var para = new DescidaReta(d.Caminho, SituacaoDaDescida.Para, 2, d.Caminho.Pavimentos[1].Nome,
                new ObstaculoDaDescida(MotivoDaDescida.Estrutura, "Viga 9", null, d.Caminho.Pavimentos[1].Nome),
                Array.Empty<ObstaculoDaDescida>(), d.Tubos, 0, Array.Empty<TuboPedido>(), 0);
            return new LocalAnalisado(opcao.Local.Local, opcao.Local.Verificacao, opcao.Local.Trecho1, null,
                Array.Empty<string>(), 1, para);
        }

        [Fact]
        public void AReservaGuardaOsAparelhosDaOrigemEOAndarEmQueEntrou()
        {
            var pedido = Pedido(Torre());
            var opcao = De(Planejar(pedido), "Chuveiro 2");
            var identidade = TubosDaTransicao.DoPlano(opcao).Identidade(null);
            Assert.Equal((1, 9000.0, 6000.0), (identidade.Transicao, identidade.TipoMm, identidade.NivelMm));
            Assert.Equal(TipoDeAparelho.Chuveiro, Assert.Single(identidade.Atende).Tipo);
            // Um ponto do usuário na análise da transição continua sendo a reserva destes tubos.
            var meu = new LocalAnalisado(new LocalDeShaft(opcao.Local.Local.Centro, new Ponto(1, 0, 0), new DimensoesDoShaft(450, 200), null,
                    -1, true), opcao.Local.Verificacao, opcao.Local.Trecho1, null, Array.Empty<string>(), 1, opcao.Local.Descida);
            var shaft = ShaftAInserir.Preparar(new[] { meu }, Array.Empty<string>(), Array.Empty<ShaftExistente>(),
                new AlturasDoPavimento(pedido.Caminho.Pavimentos[0].Pavimento, AlturasInformadas.Nenhuma), identidade, Array.Empty<ShaftExistente>()).Single();
            Assert.Equal(identidade.ToString(), shaft.Identidade.ToString());
        }
    }
}
