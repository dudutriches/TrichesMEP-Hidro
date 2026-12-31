using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class TransicaoCompartilhadaTests
    {
        private readonly CaminhoDaDescida _torre = Padrao().Caminho();

        private LocalAnalisado Origem(int n, double x, string peca = "Viga 7", int parada = 2, int ventila = -1,
            bool segunda = false, bool manual = false, bool incompleta = false, Aparelho mesmo = null,
            RedeDaPrumada rede = RedeDaPrumada.Esgoto, double deslocamento = 0)
        {
            var ponto = new Ponto(x, 2490, 0);
            var local = new LocalDeShaft(ponto, new Ponto(1, 0, 0), new DimensoesDoShaft(450, 120), "Parede 1", 0, manual);
            var aparelho = mesmo ?? new Aparelho(TipoDeAparelho.Chuveiro, n, new[] { ponto }, 1, false);
            var lugar = new LugarNoTipo(aparelho.Nome, new[] { aparelho }, 0, segunda, false, null);
            var tubos = new List<TuboDaDescida> { new TuboDaDescida(rede, 100, 101.6, new Ponto(x + deslocamento, 2490, 0)) };
            if (ventila >= 0) tubos.Add(new TuboDaDescida(RedeDaPrumada.Ventilacao, 50, 50, new Ponto(x + 100, 2490, 0)));
            var fora = incompleta ? new[] { new TuboPedido(RedeDaPrumada.Pluvial, 100, 101.6, true) } : Array.Empty<TuboPedido>();
            string nivel = parada == 2 ? Primeiro : Tipo2;
            var descida = new DescidaReta(_torre, SituacaoDaDescida.Para, parada, nivel,
                new ObstaculoDaDescida(MotivoDaDescida.Estrutura, peca, null, nivel),
                Array.Empty<ObstaculoDaDescida>(), tubos, ventila, fora, 450);
            return new LocalAnalisado(local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                Array.Empty<Rota>(), null, Array.Empty<string>(), 1, descida, lugar);
        }

        internal static (PedidoPorAparelho Pedido, IReadOnlyList<ShaftExistente>[] Existentes) PedidoDoPar(
            TipoDeAparelho central, int yParede = 1400)
        {
            const CategoriaDoPrisma parede = CategoriaDoPrisma.ParedeLeve;
            var torre = Padrao()
                .So(Tipo3, Laje(), Elemento(parede, 11, 0, 0, 5100, 150, 0, 2850),
                    Elemento(parede, 14, 1650, 150, 1800, 2550, 0, 2850),
                    Elemento(parede, 15, 3300, 150, 3450, 2550, 0, 2850))
                .So(Tipo2, Laje(), Elemento(CategoriaDoPrisma.Viga, 90, 1700, 0, 5500, 700, -500, 0),
                    Elemento(parede, 21, 1000, 0, 1650, 150, 0, 2850),
                    Elemento(parede, 22, 3000, yParede, 3380, yParede + 150, 0, 2850))
                .ComAreaSemShaft(Tipo2, Regiao(2000, 1000, 10000, 1450));
            var cliques = new[] { 1270, 2200, 3900 }
                .Select(x => (x == 2200 ? central : TipoDeAparelho.Chuveiro, new Ponto(x, 520, 0))).ToArray();
            var pedido = new PedidoPorAparelho(torre.Caminho(Tipo2), cliques, 450, 120, 1, 0,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            var existentes = pedido.Caminho.Pavimentos.Select(_ =>
                (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray();
            return (pedido, existentes);
        }

        [Fact]
        public void GeraParCompartilhadoQuandoPrimeiraOpcaoIndividualAtingeDescidaReta()
        {
            var (pedido, existentes) = PedidoDoPar(TipoDeAparelho.Chuveiro);
            var linhas = AnalisePorAparelho.Executar(pedido, null, default).Locais.Where(l => !l.Lugar.SegundaLinha).ToArray();

            // Sem a primeira prumada, a segunda prefere justamente o espaço da descida reta.
            var livre = AnaliseDasTransicoes.Planejar(linhas.Skip(1).ToList(), existentes, 2500, null, 80, null, default);
            Assert.True(new RegiaoEmPlanta(linhas[0].Local.Retangulo).Sobrepoe(livre.Para(linhas[1]).Local.Local.Retangulo));
            Conferir(AnaliseDasTransicoes.Planejar(linhas, existentes, 2500, null, 80, null, default), linhas);
            var invertidas = new[] { linhas[0], linhas[2], linhas[1] };
            Conferir(AnaliseDasTransicoes.Planejar(invertidas, existentes, 2500, null, 80, null, default), invertidas);
            var sessao = new SessaoDeTransicoes().Planejar(pedido, existentes, null, 80, null, default);
            Conferir(sessao.Plano, sessao.Locais.Where(l => !l.Lugar.SegundaLinha).ToArray());

            void Conferir(PlanoDeTransicoes plano, IReadOnlyList<LocalAnalisado> origens)
            {
                Assert.True(origens[0].Descida.ChegaAoFim);
                var par = Assert.Single(plano.Escolhidas);
                Assert.Same(par, plano.Para(origens[1]));
                Assert.Same(par, plano.Para(origens[2]));
                Assert.Equal("Parede 22 (ARQ)", par.Local.Local.Apoio);
                Assert.False(par.Simulacao.TemInterferenciaInterna);
                Assert.DoesNotContain(plano.Pendencias, texto => texto.Contains("Sem combinação até a saída"));
            }
        }

        [Fact]
        public void GeraParCompartilhadoEntreEsgotoEServicoSemCruzamento() => ConferirParAplicado(1400);

        [Fact]
        public void AplicaReposicionamentoDosTubosSemPerderAsDuasOrigens()
        {
            // Na planta original não há alteração a aplicar. Mais 100 mm permitem acomodar as bolsas.
            var (antes, depois) = ConferirParAplicado(1500);
            Assert.False(antes.Local.Descida.Tubos.Select(t => t.Centro)
                .SequenceEqual(depois.Local.Descida.Tubos.Select(t => t.Centro)));
        }

        private static (OpcaoDeTransicao Antes, OpcaoDeTransicao Depois) ConferirParAplicado(int yParede)
        {
            var (pedido, existentes) = PedidoDoPar(TipoDeAparelho.Servico, yParede);
            var inicial = new SessaoDeTransicoes().Planejar(pedido, existentes, null, 80, null, default);
            var estudo = inicial.Refinar(null, default);
            var plano = estudo.Aplicar(estudo.Alteracoes).Plano;
            var par = Assert.Single(plano.Escolhidas);
            Assert.Equal(2, par.Origens.Count);
            Assert.All(par.Origens, origem => Assert.Same(par, plano.Para(origem)));
            Assert.Equal(TubosDaTransicao.DoPlano(par).Tubos.Select(t => (t.Rede, t.Centro)),
                par.Prumadas.Select(p => (p.Rede, p.Ponto)));
            Assert.Equal(new[] { RedeDaPrumada.Esgoto, RedeDaPrumada.Servico },
                par.Simulacao.Eixos.Select(e => e.Prumada.Rede).OrderBy(r => r));
            ConferirCorrespondencia(par.Local, par.Prumadas, par.Simulacao);
            Assert.True(par.Local.Descida.ChegaAoFim);
            Assert.False(par.Simulacao.ComConflito);
            Assert.DoesNotContain(plano.Pendencias, texto => texto.Contains("Sem combinação até a saída"));
            return (Assert.Single(inicial.Plano.Escolhidas), par);
        }

        [Fact]
        public void DuasPrumadasDeMesmaRedeSimetricasNaoSeCruzamEDaoMesmoResultadoEmQualquerOrdem()
        {
            foreach (var (largura, externo) in new[] { (450, 101.6), (450, 110.0), (550, 101.6) })
                ConferirPrumadasSimetricas(largura, externo, RedeDaPrumada.Esgoto, RedeDaPrumada.Esgoto);
        }

        [Theory]
        [InlineData(RedeDaPrumada.Esgoto, RedeDaPrumada.Servico)]
        [InlineData(RedeDaPrumada.Esgoto, RedeDaPrumada.Gordura)]
        [InlineData(RedeDaPrumada.Servico, RedeDaPrumada.Gordura)]
        public void DuasPrumadasDeRedesDistintasComMesmoExternoNaoSeCruzamEmQualquerOrdem(
            RedeDaPrumada redeEsquerda, RedeDaPrumada redeDireita)
            => ConferirPrumadasSimetricas(450, 101.6, redeEsquerda, redeDireita);

        private static IReadOnlyList<LocalAnalisado> AnalisarPrumadas(int largura, PrumadaDeEntrada[] lista)
        {
            var laje = Elemento(CategoriaDoPrisma.Laje, 1, -2400, -200, 2400, 2400, -150, 0);
            var torre = Padrao().So(Tipo3, laje,
                Elemento(CategoriaDoPrisma.ParedeEstrutural, 11, -2000, -200, 2000, 0, 0, 2850),
                Elemento(CategoriaDoPrisma.Forro, 12, -2400, -200, 2400, 2400, 2300, 2350))
                .So("Cobertura", laje);
            var caminho = lista.Any(p => p.Rede == RedeDaPrumada.Ventilacao)
                ? torre.So(Tipo2, laje).Com(Tipo2, Peca(TipoDePeca.Bacia, 500, 700, 800, 1100)).Caminho(Tipo2)
                : torre.Caminho(Tipo3);
            var pedido = new PedidoDeAnalise(caminho.Analisado.Pavimento, null, null, null, lista,
                new DimensoesDoShaft(largura, 200), 80, caminho.Analisado.AreasSemShaft, caminho.AreasSemTubo,
                Array.Empty<RegiaoEmPlanta>(), Array.Empty<ShaftExistente>(), new[] { new Ponto(0, 100, 0) },
                Array.Empty<string>(), descida: caminho);
            return AnaliseDeShafts.Executar(pedido, null, default).Locais;
        }

        private static void ConferirPrumadasSimetricas(int largura, double externo,
            RedeDaPrumada redeEsquerda, RedeDaPrumada redeDireita)
        {
            PrumadaDeEntrada Entrada(int x, RedeDaPrumada rede) => new PrumadaDeEntrada(x.ToString(), rede,
                new Ponto(x, 1200, 0), 100, externo, 1);
            var esquerda = Entrada(-1500, redeEsquerda);
            var direita = Entrada(1500, redeDireita);
            Assert.Equal(Conferir(esquerda, direita), Conferir(direita, esquerda));

            Ponto[] Conferir(params PrumadaDeEntrada[] lista)
            {
                var locais = AnalisarPrumadas(largura, lista);
                Assert.Single(locais, l => l.Local.DoUsuario);
                Assert.Contains(locais, l => !l.Local.DoUsuario);
                Assert.All(locais, l =>
                {
                    Assert.True(l.Viavel);
                    var simulacao = SimulacaoDoDesvio.De(l, lista, 80);
                    ConferirCorrespondencia(l, lista, simulacao);
                    ConferirDescida(l, lista);
                    Assert.False(simulacao.TemInterferenciaInterna);
                    Assert.Equal(lista[0].Ponto.X > 0, l.Descida.Tubos[0].Centro.X > l.Descida.Tubos[1].Centro.X);
                });
                return locais.Where(l => !l.Local.DoUsuario).SelectMany(l => l.Local.Retangulo).ToArray();
            }
        }

        private static void ConferirCorrespondencia(LocalAnalisado local, IReadOnlyList<PrumadaDeEntrada> lista,
            SimulacaoDoDesvio simulacao)
        {
            var entradas = lista.Where(p => p.TemRota).ToArray();
            var tubos = local.Descida.Tubos.Where(t => t.Rede != RedeDaPrumada.Ventilacao && t.Rede != RedeDaPrumada.Pluvial).ToArray();
            Assert.Equal(entradas.Length, local.Trecho1.Count);
            Assert.Equal(entradas.Length, simulacao.Eixos.Count);
            Assert.Equal(entradas.Length, tubos.Length);
            for (int i = 0; i < entradas.Length; i++)
            {
                var p = entradas[i];
                var eixo = simulacao.Eixos[i];
                var rota = local.Trecho1[i].Pontos;
                Assert.Same(p, eixo.Prumada);
                Assert.Equal((p.Rede, p.DnDoDesvioMm, p.DiametroExternoDoDesvioMm), (tubos[i].Rede, tubos[i].DnMm, tubos[i].ExternoMm));
                Assert.Equal((p.Ponto.X, p.Ponto.Y), (rota[0].X, rota[0].Y));
                Assert.Equal((p.Ponto.X, p.Ponto.Y), (eixo.Pontos[0].X, eixo.Pontos[0].Y));
                var fim = eixo.Pontos.Last();
                Assert.Equal(tubos[i].Centro.X, fim.X, 6);
                Assert.Equal(tubos[i].Centro.Y, fim.Y, 6);
            }
        }

        private static DescidaReta ConferirDescida(LocalAnalisado local, PrumadaDeEntrada[] lista)
        {
            var shaft = local.Local;
            var depois = local.Descida;
            var pedidos = lista.Select(p => new TuboPedido(p.Rede, p.DnDoDesvioMm, p.DiametroExternoDoDesvioMm, false)).ToArray();
            var antes = DescidaReta.NaMelhorPosicao(shaft, pedidos, shaft.Centro, depois.Caminho);
            var reconferida = DescidaReta.Conferir(shaft, depois.Tubos, depois.Caminho);
            Assert.Equal(antes.Tubos.Select(t => t.Centro).OrderBy(c => c.X), depois.Tubos.Select(t => t.Centro).OrderBy(c => c.X));
            foreach (var descida in new[] { depois, reconferida })
            {
                Assert.Equal(antes.Situacao, descida.Situacao);
                Assert.Equal(antes.Vencidos, descida.Vencidos);
                Assert.Equal(antes.Pavimento, descida.Pavimento);
                Assert.Equal(antes.Obstaculo?.Motivo, descida.Obstaculo?.Motivo);
                Assert.Equal(antes.VentilacaoAte, descida.VentilacaoAte);
                Assert.Equal(antes.ComprimentoParaTodosMm, descida.ComprimentoParaTodosMm);
                Assert.Equal(antes.Avisos.Select(a => (a.Motivo, a.Peca, a.Pavimento)),
                    descida.Avisos.Select(a => (a.Motivo, a.Peca, a.Pavimento)));
            }
            return antes;
        }

        [Theory]
        [InlineData(125, 140, 140)]
        [InlineData(100, 101.6, 110)]
        public void NaoTrocaCentrosQuandoApenasUmDosDiametrosCoincide(int dn, double externoA, double externoB)
        {
            foreach (int x in new[] { -1500, 1500 })
            {
                var entradas = new[]
                {
                    new PrumadaDeEntrada("A", RedeDaPrumada.Esgoto, new Ponto(x, 1200, 0), 100, externoA, 1),
                    new PrumadaDeEntrada("B", RedeDaPrumada.Servico, new Ponto(-x, 1200, 0), dn, externoB, 1)
                };
                var local = Assert.Single(AnalisarPrumadas(450, entradas), l => l.Local.DoUsuario);
                var antes = ConferirDescida(local, entradas);
                Assert.Equal(antes.Tubos.Select(t => t.Centro), local.Descida.Tubos.Select(t => t.Centro));
                ConferirCorrespondencia(local, entradas, local.Simulacao);
            }
        }

        [Fact]
        public void VentilacaoEPluvialConservamSeusCentrosAoPermutarOsDoisEsgotos()
        {
            PrumadaDeEntrada Entrada(int x, RedeDaPrumada rede) => new PrumadaDeEntrada(x.ToString(), rede,
                new Ponto(x, 1200, 0), 100, 101.6, 1);
            foreach (int x in new[] { -1500, 1500 })
            {
                var entradas = new[] { Entrada(x, RedeDaPrumada.Esgoto), Entrada(500, RedeDaPrumada.Ventilacao),
                    Entrada(-500, RedeDaPrumada.Pluvial), Entrada(-x, RedeDaPrumada.Esgoto) };
                var local = Assert.Single(AnalisarPrumadas(600, entradas), l => l.Local.DoUsuario);
                var antes = ConferirDescida(local, entradas);
                var tubos = local.Descida.Tubos;
                Assert.Equal(entradas.Select(p => p.Rede), tubos.Select(t => t.Rede));
                Assert.Equal(antes.Tubos[1].Centro, tubos[1].Centro);
                Assert.Equal(antes.Tubos[2].Centro, tubos[2].Centro);
                Assert.Equal(x > 0, tubos[0].Centro.X > tubos[3].Centro.X);
                ConferirCorrespondencia(local, entradas, local.Simulacao);
            }
        }

        [Fact]
        public void MesmaBarreiraAntesDaDistancia()
        {
            var a = Origem(1, 1000);
            var b = Origem(2, 5000);
            var c = Origem(3, 1800, "Viga 8");
            var d = Origem(4, 3000);
            var linhas = new[] { a, b, c, d, Origem(5, 5001), Origem(6, 1500, parada: 1), Origem(7, 1100),
                Origem(8, 2000, segunda: true), Origem(9, 2000, manual: true), Origem(10, 2000, incompleta: true),
                Origem(11, 2000, mesmo: a.Lugar.Aparelhos[0]), Origem(12, 2000, rede: RedeDaPrumada.Pluvial),
                new TransicaoCompartilhadaTests().Origem(13, 2500) };
            Assert.Equal(new[] { d, b, c }, TubosDaTransicao.Parceiras(a, linhas));
            Assert.Empty(TubosDaTransicao.Parceiras(null, linhas));
            Assert.Empty(TubosDaTransicao.Parceiras(Origem(14, 1600, segunda: true), linhas));
        }

        [Fact]
        public void NaoBastaCadaUmaSerVizinhaDaSelecionada()
        {
            var a = Origem(1, 3500);
            var b = Origem(2, 1000);
            var c = Origem(3, 6000);
            var trio = new[] { a, b, c };
            Assert.Equal(2, TubosDaTransicao.Parceiras(a, trio).Count);
            Assert.Equal(TubosDaTransicao.MotivoDoGrupo(trio),
                Assert.Throws<InvalidOperationException>(() => TubosDaTransicao.DoGrupo(trio)).Message);
            Assert.Throws<InvalidOperationException>(() => TubosDaTransicao.DoGrupo(new[] { a }));
            Assert.Throws<InvalidOperationException>(() => TubosDaTransicao.DoGrupo(new[] { a, b, b }));
        }

        [Fact]
        public void ConservaRedesRepetidasEConfereAVentilacaoEmCadaOrigem()
        {
            var a = Origem(1, 1000, ventila: 1);
            var b = Origem(2, 2000, ventila: 2);
            var c = Origem(3, 3000, rede: RedeDaPrumada.Servico);
            var linhas = new[] { a, b, c };
            var grupo = TubosDaTransicao.DoGrupo(linhas);
            Assert.Equal(TubosDaTransicao.De(a).Niveis, grupo.Niveis);
            Assert.Equal(new[] { RedeDaPrumada.Esgoto, RedeDaPrumada.Esgoto, RedeDaPrumada.Ventilacao, RedeDaPrumada.Servico },
                grupo.Tubos.Select(t => t.Rede));
            Assert.Equal(linhas.SelectMany(l => TubosDaTransicao.De(l).Tubos), grupo.Tubos);
            Assert.Equal(2, a.Descida.Tubos.Count);
        }

        private PedidoDeAnalise Pedido(IEnumerable<TuboDaDescida> tubos, int indice = 1, double peDireitoMm = 2500)
        {
            var caminho = new CaminhoDaDescida(_torre.Pavimentos[indice], _torre.Pavimentos.Skip(indice + 1).ToList(),
                _torre.Saida, _torre.AreasSemTubo);
            var prumadas = tubos.Select(t => new PrumadaDeEntrada(TextoDeShafts.DaRede(t.Rede), t.Rede, t.Centro,
                t.DnMm, t.ExternoMm, null)).ToList();
            return new PedidoDeAnalise(caminho.Analisado.Pavimento, null, new AlturasInformadas(peDireitoMm, null, false, false),
                null, prumadas, DimensoesDoShaft.Sugerir(prumadas), AnaliseDeShafts.DescidaPadraoMm,
                caminho.Analisado.AreasSemShaft, caminho.AreasSemTubo, Array.Empty<RegiaoEmPlanta>(),
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), Array.Empty<string>(), descida: caminho);
        }

        [Fact]
        public void ComparaNaMesmaPlantaSemDescartarTubos()
        {
            var grupo = TubosDaTransicao.DoGrupo(new[] { Origem(1, 650), Origem(2, 1800) });
            var resultado = grupo.Analisar(Pedido(grupo.Tubos), null, default);
            var primeira = resultado.Locais.First(l => l.Viavel && l.Descida.Vencidos > 0);
            Assert.Equal(2, primeira.Trecho1.Count);
            Assert.Equal(2, primeira.Descida.Tubos.Count);
            Assert.Contains("Chuveiro 1", resultado.Comparacao);
            Assert.Contains("Chuveiro 2", resultado.Comparacao);
            Assert.Contains("Um shaft", resultado.Comparacao);
            Assert.Contains("Em separado, 2 shafts", resultado.Comparacao);
            Assert.Contains("2 de 2", resultado.Comparacao);
        }

        // O forro do andar baixa uma vez só: os dois shafts separados pedem o rebaixo do pior deles, e não a soma.
        [Fact]
        public void ComparaORebaixoDoShaftComumComOPiorDosSeparados()
        {
            var grupo = TubosDaTransicao.DoGrupo(new[] { Origem(1, 650), Origem(2, 1800) });
            string texto = grupo.Analisar(Pedido(grupo.Tubos, peDireitoMm: 2650), null, default).Comparacao;
            Assert.Contains("rebaixo de 68 mm. Chega à saída.", texto);
            Assert.Contains("Em separado, 2 shafts · 0,25 m, rebaixo de 64 mm.", texto);
            Assert.Contains("O shaft comum exige mais 4 mm de rebaixo.", texto);
        }

        [Fact]
        public void MantemAComparacaoEProcuraReservasSeparadasQueNaoSeSobrepoem()
        {
            var grupo = TubosDaTransicao.DoGrupo(new[]
            {
                Origem(1, 950, deslocamento: 160), Origem(2, 1400, deslocamento: -160)
            });
            var resultado = grupo.Analisar(Pedido(grupo.Tubos), null, default);
            Assert.Contains("As reservas individuais se sobrepõem.", resultado.Comparacao);
            Assert.Contains("Separados sem sobreposição de reservas", resultado.Comparacao);
            var local = resultado.Locais.First(l => l.Viavel);
            var inserido = resultado.ComInseridos(new Dictionary<LocalAnalisado, string> { [local] = "SH-01" });
            Assert.Equal(resultado.Comparacao, inserido.Comparacao);
        }

        /// <summary>Cada prumada fica do lado da outra origem: o menor percurso de uma atravessa o da outra.</summary>
        [Theory]
        [InlineData(1900, 480, 160, true)]
        [InlineData(1900, 520, 200, true)]
        [InlineData(1900, 600, 220, true)]
        [InlineData(950, 450, 200, false)]
        public void SepararNaoRecomendaDesviosQueSeCruzam(double x, double entreOrigens, double deslocamento, bool haOutroPar)
        {
            var grupo = TubosDaTransicao.DoGrupo(new[] { Origem(1, x, deslocamento: deslocamento),
                Origem(2, x + entreOrigens, deslocamento: -deslocamento) });
            string recomendacao = grupo.Analisar(Pedido(grupo.Tubos), null, default).Comparacao.Split('\n').Last();
            Assert.StartsWith(haOutroPar ? "Separados sem" : "Sem combinação separada", recomendacao);
            if (!haOutroPar) return;
            var desvios = grupo.Tubos.Select((t, i) => AnaliseDeShafts.Executar(Pedido(new[] { t }), null, default).Locais
                .First(l => l.Viavel && l.Descida.ChegaAoFim &&
                    recomendacao.Contains($"Chuveiro {i + 1} em {TextoDeShafts.DoLocal(l.Local)}")).Simulacao).ToArray();
            Assert.False(desvios[0].InterfereCom(desvios[1]), recomendacao);
        }

        [Fact]
        public void DetalheMedeAReservaEOBordoDoTuboNaBancada()
        {
            var torre = Padrao().Com(Primeiro, Peca(TipoDePeca.Bancada, 100, 1900, 1800, 2450));
            var shaft = Origem(1, 1250).Local;
            var tubo = new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, shaft.Centro);
            var descida = DescidaReta.Conferir(shaft, new[] { tubo }, torre.Caminho());
            Assert.Contains(TextoDaDescida.Detalhes(descida, shaft), texto =>
                texto.Contains("20 mm na reserva") && texto.Contains("10,8 mm nos tubos"));
        }

        [Theory]
        [InlineData(0, 0, 500, 0, "0,50 m")]
        [InlineData(1400, 0, 100, 0, "0,90 m")]
        [InlineData(500, -500, 500, 500, null)]
        [InlineData(1000, 0, 1500, 0, null)]
        [InlineData(1000, 500, 1000, 0, "mesmo ponto")]
        [InlineData(0, 10, 1000, 10, null)]
        public void DistingueTrechoComumDeChegadaECruzamento(double x, double y, double u, double v, string esperado)
        {
            Rota Reta(Ponto a, Ponto b) => new Rota(new[] { a, b }, 1000, 55, Array.Empty<string>(), Array.Empty<string>());
            var linha = Origem(1, 1000);
            var rotas = new[] { Reta(new Ponto(0, 0, 0), new Ponto(1000, 0, -10)),
                Reta(new Ponto(x, y, -200), new Ponto(u, v, -210)) };
            var local = new LocalAnalisado(linha.Local, linha.Verificacao, rotas, null, Array.Empty<string>(), 2);
            string encontro = TextoDeShafts.EncontroDasRotas(local);
            if (esperado == null) Assert.Null(encontro);
            else Assert.Contains(esperado, encontro);
        }

        [Fact]
        public void ComparaOsAndaresELevaAVentilacaoAteOndeElaAindaPassa()
        {
            var origem = Origem(1, 600, ventila: 1);
            var naParada = Opcao(origem, 1, 600, 900, -45);
            var antes = Opcao(origem, 0, 600, 300, 20);
            var plano = PlanejamentoDeShafts.Escolher(new[] { origem }, new[] { naParada, antes }, default);
            Assert.Same(antes, plano.Para(origem));
            Assert.True(antes.Antecipada);
            Assert.Contains(Tipo2, antes.Descricao);
            var levar = TubosDaTransicao.DoPlano(antes);
            Assert.Equal(0, levar.Niveis.Analisado);
            Assert.Equal(-1, levar.Niveis.Acima);
            Assert.Contains(levar.Tubos, t => t.Rede == RedeDaPrumada.Ventilacao);
            Assert.Single(TubosDaTransicao.DoPlano(naParada).Tubos);
            Assert.Throws<ArgumentOutOfRangeException>(() => new OpcaoDeTransicao(new[] { origem }, 2,
                naParada.Local, naParada.Prumadas, 80));
        }

        /// <summary>Um percurso menor não tira a prumada da reta antes da hora. O rebaixo tira: é o teste de cima.</summary>
        [Fact]
        public void APrumadaSegueAteAParadaMesmoComPercursoMaior()
        {
            var origem = Origem(1, 600);
            var naParada = Opcao(origem, 1, 600, 900, 20);
            var antes = Opcao(origem, 0, 600, 1800, 20);
            Assert.True(antes.Local.ComprimentoMm < naParada.Local.ComprimentoMm);
            Assert.Same(naParada, PlanejamentoDeShafts.Escolher(new[] { origem }, new[] { antes, naParada }, default).Para(origem));
        }

        /// <summary>O maior rebaixo do plano conta de 10 em 10 mm: quatro milímetros a menos não tiram a prumada da reta.</summary>
        [Theory]
        [InlineData(-45, -41, false)]
        [InlineData(-45, -39, true)]
        [InlineData(-4, 0, true)]
        public void PoucosMilimetrosDeForroNaoAntecipamODesvio(double sobraNaParada, double sobraAntes, bool antecipa)
        {
            var origem = Origem(1, 600);
            var naParada = Opcao(origem, 1, 600, 900, sobraNaParada);
            var antes = Opcao(origem, 0, 600, 300, sobraAntes);
            Assert.Same(antecipa ? antes : naParada,
                PlanejamentoDeShafts.Escolher(new[] { origem }, new[] { naParada, antes }, default).Para(origem));
        }

        /// <summary>A outra origem impõe 45 mm. Baixar 20 mm no lugar desta não aumentaria o maior rebaixo, e mesmo assim o forro dela
        /// fica como está: é ele que decide antes da reta e do percurso. Com rebaixo nos dois lugares, vale a reta.</summary>
        [Theory]
        [InlineData(-20, 20, true)]
        [InlineData(-20, -10, false)]
        [InlineData(20, 20, false)]
        public void OForroQueServeFicaComoEstaMesmoQueOutraReservaBaixeODela(double sobraNaParada, double sobraAntes, bool antecipa)
        {
            var a = Origem(1, 600);
            var b = Origem(2, 1550);
            var naParada = Opcao(a, 1, 600, 900, sobraNaParada);
            var antes = Opcao(a, 0, 600, 300, sobraAntes);
            var plano = PlanejamentoDeShafts.Escolher(new[] { a, b }, new[] { naParada, antes, Opcao(b, 1, 1550, 900, -45) }, default);
            Assert.Equal(2, plano.Escolhidas.Count);
            Assert.Same(antecipa ? antes : naParada, plano.Para(a));
        }

        /// <summary>O rebaixo do plano é o maior de todos. Quando a última origem o impõe, baixar menos no lugar das outras com
        /// percurso maior perde o sentido, e a busca limitada já largou a escolha curta.</summary>
        [Fact]
        public void AEscolhaDescartadaCedoVoltaQuandoMelhoraOConjunto()
        {
            var a = Origem(1, 600);
            var b = Origem(2, 1550);
            var curta = Opcao(a, 1, 600, 1800, -20);
            var opcoes = Enumerable.Range(0, 120).Select(i => Opcao(a, 1, 600, 900 - i, -10)).Append(curta)
                .Concat(Enumerable.Range(0, 130).Select(i => Opcao(b, 1, 1550, 900 - i, -45))).ToList();
            var plano = PlanejamentoDeShafts.Escolher(new[] { a, b }, opcoes, default);
            Assert.Equal(2, plano.Escolhidas.Count);
            Assert.Same(curta, plano.Para(a));
        }

        [Fact]
        public void ReservasDistintasComTubosQueSeCruzamPedemOutraCombinacao()
        {
            var a = Origem(1, 600);
            var b = Origem(2, 1550);
            var cruzando = Opcao(a, 1, 1950, 600, 10);
            var reta = Opcao(b, 1, 1550, 200, 10);
            var livre = Opcao(a, 1, 400, 200, -10);
            Assert.True(cruzando.Simulacao.InterfereCom(reta.Simulacao));
            var plano = PlanejamentoDeShafts.Escolher(new[] { a, b }, new[] { cruzando, reta, livre }, default);
            Assert.Equal(2, plano.Escolhidas.Count);
            Assert.Same(livre, plano.Para(a));
            Assert.Same(reta, plano.Para(b));
            Assert.Empty(plano.Pendencias);
            var parcial = PlanejamentoDeShafts.Escolher(new[] { a, b }, new[] { cruzando, reta }, default);
            Assert.Single(parcial.Escolhidas);
            Assert.NotEmpty(parcial.Pendencias);
        }

        /// <summary>Todo caminho pede rebaixo, e o curto não passa do que a inserida já impõe. São mais combinações longas do que a
        /// busca guarda: se a inserida só entrasse na conta no fim, as curtas já teriam saído.</summary>
        [Fact]
        public void ORebaixoDaReservaInseridaContaDesdeOInicioDaBusca()
        {
            var origens = new[] { Origem(1, 600), Origem(2, 3000), Origem(3, 6000) };
            var inserida = Opcao(origens[0], 1, 600, 900, -60, "SH-01");
            OpcaoDeTransicao A(int origem, double y, double sobra) => Opcao(origens[origem], 1, origens[origem].Local.Centro.X, y, sobra);
            var curtas = new[] { A(1, 1990, -40), A(2, 1990, -40) };
            var longas = Enumerable.Range(0, 11).SelectMany(i => new[] { A(1, 900 - 20 * i, -10), A(2, 900 - 20 * i, -10) });
            var plano = PlanejamentoDeShafts.Escolher(origens, longas.Concat(curtas).Append(inserida).ToList(), default);
            Assert.Same(inserida, plano.Para(origens[0]));
            Assert.Same(curtas[0], plano.Para(origens[1]));
            Assert.Same(curtas[1], plano.Para(origens[2]));
            Assert.StartsWith("Já inseridas: Chuveiro 1 em SH-01. 2 de 2 origens com proposta até a saída.", plano.Resumo);
        }

        /// <summary>A busca limitada guarda só os desvios que cruzam o único lugar do vizinho. Isso não pode custar a proposta dele: quem
        /// bloqueia vai para o lugar em que os dois cabem, mesmo com mais rebaixo.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void QuemBloqueiaCedeOLugarAQuemFicouSemProposta(bool comInserida)
        {
            var a = Origem(1, 600);
            var b = Origem(2, 1550);
            var c = Origem(3, 6000);
            var terceira = Opcao(c, 1, 6000, 900, 10, comInserida ? "SH-01" : null);
            var livre = Opcao(a, 1, 400, 200, -10);
            var opcoes = Enumerable.Range(0, 100).Select(i => Opcao(a, 1, 1950, 600 - i, 10)).Append(livre)
                .Concat(Enumerable.Range(0, 110).Select(i => Opcao(b, 1, 1550, 200 - i, 10))).Append(terceira).ToList();
            var plano = PlanejamentoDeShafts.Escolher(new[] { a, b, c }, opcoes, default);
            Assert.Same(terceira, plano.Para(c));
            Assert.Same(livre, plano.Para(a));
            Assert.NotNull(plano.Para(b));
            Assert.StartsWith(comInserida ? "Já inseridas: Chuveiro 3 em SH-01. 2 de 2 origens com proposta até a saída."
                : "3 de 3 origens com proposta até a saída.", plano.Resumo);
        }

        /// <summary>As duas têm proposta, mas a segunda só baixa o forro porque a primeira cruza os lugares bons dela.</summary>
        [Fact]
        public void QuemBloqueiaTambemCedeQuandoOForroDaOutraDeixaDeBaixar()
        {
            var a = Origem(1, 600);
            var b = Origem(2, 1550);
            var longe = Opcao(a, 1, -2000, 200, 10);
            var opcoes = Enumerable.Range(0, 100).Select(i => Opcao(a, 1, 1950, 600 - i, 10)).Append(longe)
                .Concat(Enumerable.Range(0, 110).Select(i => Opcao(b, 1, 1550, 200 - i, 10))).Append(Opcao(b, 1, 3500, 900, -50)).ToList();
            var plano = PlanejamentoDeShafts.Escolher(new[] { a, b }, opcoes, default);
            Assert.Same(longe, plano.Para(a));
            Assert.Equal(0, plano.Para(b).RebaixoMm);
        }

        [Fact]
        public void AReservaInferiorNaoPodeCoincidirComOutraQueJaDesceDeCima()
        {
            var a = Origem(1, 600);
            var b = Origem(2, 1550);
            var superior = Opcao(a, 0, 900, 600, 10);
            var abaixo = Opcao(b, 1, 900, 600, 10);
            var outra = Opcao(b, 1, 1550, 150, 10);
            var plano = PlanejamentoDeShafts.Escolher(new[] { a, b }, new[] { superior, abaixo, outra }, default);
            Assert.Same(superior, plano.Para(a));
            Assert.Same(outra, plano.Para(b));
        }

        [Theory]
        [InlineData(2450, 106, false)]
        [InlineData(2450, 111, true)]
        [InlineData(1500, 106, true)]
        [InlineData(1500, 101, false)]
        public void ConsideraABolsaAoPassarPorUmaPrumadaReta(double y, double distancia, bool cabe)
        {
            var origem = Origem(1, 600);
            var desvio = Opcao(origem, 0, 600, 490, 10);
            var ponto = new Ponto(600 + distancia, y, 0);
            var local = new LocalDeShaft(ponto, new Ponto(1, 0, 0), new DimensoesDoShaft(200, 120), "Parede", 0, false);
            var tubos = new[] { new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, ponto) };
            var descida = new DescidaReta(_torre, SituacaoDaDescida.ChegaAoFim, _torre.Pavimentos.Count + 1,
                null, null, Array.Empty<ObstaculoDaDescida>(), tubos, -1, Array.Empty<TuboPedido>(), 122);
            var reta = new LocalAnalisado(local, origem.Verificacao, Array.Empty<Rota>(), null,
                Array.Empty<string>(), 1, descida, Origem(2, ponto.X).Lugar);
            var plano = PlanejamentoDeShafts.Escolher(new[] { origem, reta }, new[] { desvio }, default);
            Assert.Equal(cabe, plano.Para(origem) == desvio);
        }

        [Fact]
        public void OrigemFixaSemEspacoParaABolsaMantemAPropostaComRessalva()
        {
            var linha = Origem(1, 600, deslocamento: 172);
            var existentes = _torre.Pavimentos.Select(p => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToList();
            var plano = AnaliseDasTransicoes.Planejar(new[] { linha }, existentes, 2500, null, 80, null, default);
            Assert.Same(linha, Assert.Single(Assert.Single(plano.Escolhidas).Origens));
            Assert.Contains(plano.Pendencias, p => p.Contains("bolsas"));
        }

        [Fact]
        public void PlanejaNaTorreSemUsarAlturasDeLajeDeOutroAndar()
        {
            var linha = Origem(1, 600);
            var existentes = _torre.Pavimentos.Select(p => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToList();
            var plano = AnaliseDasTransicoes.Planejar(new[] { linha }, existentes, 2500, null, 80, null, default);
            var opcao = Assert.Single(plano.Escolhidas);
            Assert.True(opcao.Local.Descida.ChegaAoFim);
            Assert.Single(opcao.Simulacao.Eixos);
            var semForro = AnaliseDasTransicoes.Planejar(new[] { linha }, existentes, null, null, 80, null, default);
            Assert.Empty(semForro.Escolhidas);
            Assert.Contains(semForro.Pendencias, p => p.Contains("pé-direito"));
            Assert.Throws<OperationCanceledException>(() => AnaliseDasTransicoes.Planejar(new[] { linha }, existentes,
                2500, null, 80, null, new CancellationToken(true)));
        }

        private OpcaoDeTransicao Opcao(LocalAnalisado origem, int indice, double x, double y, double sobra, string inserida = null)
        {
            var caminho = new CaminhoDaDescida(_torre.Pavimentos[indice], _torre.Pavimentos.Skip(indice + 1).ToList(),
                _torre.Saida, _torre.AreasSemTubo);
            var ponto = new Ponto(x, y, 0);
            var local = new LocalDeShaft(ponto, new Ponto(1, 0, 0), new DimensoesDoShaft(200, 120), "Parede", 0, false);
            var inicio = origem.Descida.Tubos[0].Centro;
            double z = caminho.Analisado.Pavimento.NivelMm + 2700;
            double comprimento = Math.Sqrt(Math.Pow(inicio.X - x, 2) + Math.Pow(inicio.Y - y, 2));
            var rota = new Rota(new[] { new Ponto(inicio.X, inicio.Y, z), new Ponto(x, y, z - comprimento * 0.01) },
                comprimento, sobra, Array.Empty<string>(), Array.Empty<string>());
            var tubos = new[] { new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, ponto) };
            var descida = new DescidaReta(caminho, SituacaoDaDescida.ChegaAoFim, caminho.Pavimentos.Count + 1,
                null, null, Array.Empty<ObstaculoDaDescida>(), tubos, -1, Array.Empty<TuboPedido>(), 122);
            var verificacao = new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, inserida, Array.Empty<string>());
            var opcao = new LocalAnalisado(local, verificacao, new[] { rota }, null, Array.Empty<string>(), 1, descida);
            var entradas = origem.Descida.Tubos.Where(t => t.Rede != RedeDaPrumada.Ventilacao || indice < origem.Descida.VentilacaoAte)
                .Select(t => new PrumadaDeEntrada("Tubo", t.Rede, t.Centro, t.DnMm, t.ExternoMm, null)).ToList();
            return new OpcaoDeTransicao(new[] { origem }, indice, opcao, entradas, 80);
        }

        /// <summary>Uma reserva para as duas origens, com um tubo de cada. Ela baixa o forro uma vez, e as separadas, duas.</summary>
        private OpcaoDeTransicao Comum(LocalAnalisado a, LocalAnalisado b, double x, double y, double sobra, string inserida = null)
        {
            var modelo = Opcao(a, 1, x, y, sobra, inserida).Local;
            var tubos = new[] { a, b }.Select((o, i) => new TuboDaDescida(o.Descida.Tubos[0].Rede, 100, 101.6,
                new Ponto(x - 65 + 130 * i, y, 0))).ToArray();
            var rotas = new[] { a, b }.Select((o, i) => new Rota(new[] { new Ponto(o.Descida.Tubos[0].Centro.X, o.Local.Centro.Y, 5700),
                new Ponto(tubos[i].Centro.X, y, 5680) }, 1600, sobra, Array.Empty<string>(), Array.Empty<string>())).ToArray();
            var descida = new DescidaReta(modelo.Descida.Caminho, SituacaoDaDescida.ChegaAoFim, modelo.Descida.Vencidos, null, null,
                Array.Empty<ObstaculoDaDescida>(), tubos, -1, Array.Empty<TuboPedido>(), 122);
            var local = new LocalAnalisado(new LocalDeShaft(new Ponto(x, y, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(450, 120),
                "Parede", 0, false), modelo.Verificacao, rotas, null, Array.Empty<string>(), 2, descida);
            var entradas = new[] { a, b }.Select(o => o.Descida.Tubos[0])
                .Select(t => new PrumadaDeEntrada("Tubo", t.Rede, t.Centro, t.DnMm, t.ExternoMm, null)).ToList();
            return new OpcaoDeTransicao(new[] { a, b }, 1, local, entradas, 80);
        }

        private static void ConferirNasDuasOrdens(LocalAnalisado a, LocalAnalisado b, IReadOnlyList<OpcaoDeTransicao> separadas,
            OpcaoDeTransicao comum, bool junta)
        {
            foreach (var origens in new[] { new[] { a, b }, new[] { b, a } })
                foreach (var opcoes in new[] { separadas.Append(comum), separadas.Prepend(comum) })
                {
                    var plano = PlanejamentoDeShafts.Escolher(origens, opcoes.ToList(), default);
                    Assert.Equal(junta ? 1 : 2, plano.Escolhidas.Count);
                    Assert.All(origens, o => Assert.Equal(junta, plano.Para(o) == comum));
                }
        }

        /// <summary>A montagem da reserva comum não muda os tubos de lugar nos shafts de origem. Com a bolsa de um deles para fora do
        /// shaft, de um lado ou do outro, ela não monta, e o plano fica com as separadas, que baixam mais um forro. Com lugar para as
        /// bolsas, juntar vale. Na revisão a primeira origem tem mais lugares sem rebaixo do que a busca guarda, e a comum só volta
        /// em Melhorar.</summary>
        [Theory]
        [InlineData(0, 0, false, true)]
        [InlineData(165, 0, false, true)]
        [InlineData(172, 0, false, false)]
        [InlineData(-172, 0, false, false)]
        [InlineData(0, 172, false, false)]
        [InlineData(0, 0, true, true)]
        [InlineData(172, 0, true, false)]
        [InlineData(0, -172, true, false)]
        public void AReservaComumSoVenceComLugarParaAsBolsasNosShaftsDeOrigem(double foraEmA, double foraEmB, bool naRevisao, bool junta)
        {
            var a = Origem(1, 650, deslocamento: foraEmA);
            var b = Origem(2, 1800, deslocamento: foraEmB);
            var comum = Comum(a, b, 1225, 900, -20);
            Assert.False(comum.Simulacao.ComConflito);
            var separadas = naRevisao
                ? Enumerable.Range(0, 100).Select(i => Opcao(a, 1, 650, 900 - i, 10))
                    .Concat(Enumerable.Range(0, 110).Select(i => Opcao(b, 1, 1800, 900 - i, -45))).ToList()
                : new List<OpcaoDeTransicao> { Opcao(a, 1, 650, 900, -20), Opcao(b, 1, 1800, 900, -20) };
            ConferirNasDuasOrdens(a, b, separadas, comum, junta);
        }

        /// <summary>A separada com aviso de montagem ainda pode montar no refino. A comum sem lugar para as bolsas, não: nem dois avisos a
        /// trazem de volta.</summary>
        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void OAvisoDeMontagemNasSeparadasNaoTrazDeVoltaAComumQueNaoMonta(bool avisoEmA, bool avisoEmB)
        {
            var a = Origem(1, 650, deslocamento: 172);
            var b = Origem(2, 1800);
            var separadas = new[] { Opcao(a, 1, avisoEmA ? 872 : 650, avisoEmA ? 2440 : 900, -20),
                Opcao(b, 1, avisoEmB ? 1850 : 1800, avisoEmB ? 2440 : 900, -20) };
            Assert.Equal(new[] { avisoEmA, avisoEmB }, separadas.Select(o => o.Simulacao.ComConflito));
            ConferirNasDuasOrdens(a, b, separadas, Comum(a, b, 1225, 900, -20), junta: false);
        }

        /// <summary>Sem lugar próprio para a segunda origem, a reserva comum é o único caminho dela: fica no plano, e o refino avisa
        /// que não montou. Trocar esse aviso por uma origem sem proposta seria pior.</summary>
        [Fact]
        public void AReservaComumQueNaoMontaFicaQuandoEOUnicoCaminhoDeUmaOrigem()
        {
            var a = Origem(1, 650, deslocamento: 172);
            var b = Origem(2, 1800);
            var comum = Comum(a, b, 1225, 900, -20);
            var plano = PlanejamentoDeShafts.Escolher(new[] { a, b }, new[] { Opcao(a, 1, 650, 900, 10), comum }, default);
            Assert.Same(comum, Assert.Single(plano.Escolhidas));
            Assert.Empty(plano.Impedimentos);
        }

        /// <summary>A reserva comum que já está no modelo não sai do plano por faltar lugar para as bolsas: quem decide é o projetista.</summary>
        [Fact]
        public void AReservaComumJaInseridaFicaMesmoSemLugarParaAsBolsas()
        {
            var a = Origem(1, 650, deslocamento: 172);
            var b = Origem(2, 1800);
            var inserida = Comum(a, b, 1225, 900, -20, "SH-01");
            var plano = PlanejamentoDeShafts.Escolher(new[] { a, b },
                new[] { Opcao(a, 1, 650, 900, 10), Opcao(b, 1, 1800, 900, 10), inserida }, default);
            Assert.Same(inserida, Assert.Single(plano.Escolhidas));
            Assert.StartsWith("Já inseridas: Chuveiro 1 e Chuveiro 2 em SH-01.", plano.Resumo);
        }

        [Fact]
        public void RecusaTrocaDeNivelOuTubosECancelaSemResultadoParcial()
        {
            var grupo = TubosDaTransicao.DoGrupo(new[] { Origem(1, 650), Origem(2, 1800) });
            Assert.Throws<InvalidOperationException>(() => grupo.Analisar(Pedido(grupo.Tubos, 0), null, default));
            Assert.Throws<InvalidOperationException>(() => grupo.Analisar(Pedido(grupo.Tubos.Reverse()), null, default));
            Assert.Throws<OperationCanceledException>(() => grupo.Analisar(Pedido(grupo.Tubos), null, new CancellationToken(true)));
        }
    }
}
