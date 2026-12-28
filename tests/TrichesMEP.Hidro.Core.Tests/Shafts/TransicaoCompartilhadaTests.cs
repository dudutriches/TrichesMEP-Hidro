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

        private static (PedidoPorAparelho Pedido, IReadOnlyList<ShaftExistente>[] Existentes) PedidoDoPar(TipoDeAparelho central)
        {
            const CategoriaDoPrisma parede = CategoriaDoPrisma.ParedeLeve;
            var torre = Padrao()
                .So(Tipo3, Laje(), Elemento(parede, 11, 0, 0, 5100, 150, 0, 2850),
                    Elemento(parede, 14, 1650, 150, 1800, 2550, 0, 2850),
                    Elemento(parede, 15, 3300, 150, 3450, 2550, 0, 2850))
                .So(Tipo2, Laje(), Elemento(CategoriaDoPrisma.Viga, 90, 1700, 0, 5500, 700, -500, 0),
                    Elemento(parede, 21, 1000, 0, 1650, 150, 0, 2850),
                    Elemento(parede, 22, 3000, 1400, 3380, 1550, 0, 2850))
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
        public void GeraParCompartilhadoEntreEsgotoEServicoSemCruzamento()
        {
            var (pedido, existentes) = PedidoDoPar(TipoDeAparelho.Servico);
            var inicial = new SessaoDeTransicoes().Planejar(pedido, existentes, null, 80, null, default);
            var estudo = inicial.Refinar(null, default);
            var plano = estudo.Aplicar(estudo.Alteracoes).Plano;
            var par = Assert.Single(plano.Escolhidas);
            Assert.Equal(2, par.Origens.Count);
            Assert.Equal(new[] { RedeDaPrumada.Esgoto, RedeDaPrumada.Servico },
                par.Simulacao.Eixos.Select(e => e.Prumada.Rede).OrderBy(r => r));
            Assert.False(par.Simulacao.ComConflito);
            Assert.DoesNotContain(plano.Pendencias, texto => texto.Contains("Sem combinação até a saída"));
        }

        [Fact]
        public void DuasPrumadasDeMesmaRedeSimetricasNaoSeCruzamEDaoMesmoResultadoEmQualquerOrdem()
        {
            foreach (var (largura, externo) in new[] { (450, 101.6), (450, 110.0), (550, 101.6) })
                ConferirPrumadasSimetricas(largura, externo, RedeDaPrumada.Esgoto);
        }

        [Theory]
        [InlineData(RedeDaPrumada.Servico)]
        [InlineData(RedeDaPrumada.Gordura)]
        public void DuasPrumadasDeRedesDistintasComMesmoExternoNaoSeCruzamEmQualquerOrdem(RedeDaPrumada redeDireita)
            => ConferirPrumadasSimetricas(450, 101.6, redeDireita);

        private static void ConferirPrumadasSimetricas(int largura, double externo, RedeDaPrumada redeDireita)
        {
            var laje = Elemento(CategoriaDoPrisma.Laje, 1, -2400, -200, 2400, 2400, -150, 0);
            var caminho = Padrao().So(Tipo3, laje,
                Elemento(CategoriaDoPrisma.ParedeEstrutural, 11, -2000, -200, 2000, 0, 0, 2850),
                Elemento(CategoriaDoPrisma.Forro, 12, -2400, -200, 2400, 2400, 2300, 2350))
                .So("Cobertura", laje).Caminho(Tipo3);
            PrumadaDeEntrada Entrada(int x, RedeDaPrumada rede) => new PrumadaDeEntrada(x.ToString(), rede,
                new Ponto(x, 1200, 0), 100, externo, 1);
            var esquerda = Entrada(-1500, RedeDaPrumada.Esgoto);
            var direita = Entrada(1500, redeDireita);
            Assert.Equal(Conferir(esquerda, direita), Conferir(direita, esquerda));

            Ponto[] Conferir(params PrumadaDeEntrada[] lista)
            {
                var pedido = new PedidoDeAnalise(caminho.Analisado.Pavimento, null, null, null, lista,
                    new DimensoesDoShaft(largura, 200), 80, caminho.Analisado.AreasSemShaft, caminho.AreasSemTubo,
                    Array.Empty<RegiaoEmPlanta>(), Array.Empty<ShaftExistente>(), new[] { new Ponto(0, 100, 0) },
                    Array.Empty<string>(), descida: caminho);
                var locais = AnaliseDeShafts.Executar(pedido, null, default).Locais;
                Assert.Single(locais, l => l.Local.DoUsuario);
                Assert.Contains(locais, l => !l.Local.DoUsuario);
                Assert.All(locais, l =>
                {
                    Assert.True(l.Viavel);
                    var simulacao = SimulacaoDoDesvio.De(l, lista, 80);
                    Assert.Equal(lista, simulacao.Eixos.Select(e => e.Prumada));
                    Assert.Equal(lista.Select(p => p.Rede), l.Descida.Tubos.Select(t => t.Rede));
                    Assert.False(simulacao.TemInterferenciaInterna);
                    Assert.Equal(lista[0].Ponto.X > 0, l.Descida.Tubos[0].Centro.X > l.Descida.Tubos[1].Centro.X);
                });
                return locais.Where(l => !l.Local.DoUsuario).SelectMany(l => l.Local.Retangulo).ToArray();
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

        private PedidoDeAnalise Pedido(IEnumerable<TuboDaDescida> tubos, int indice = 1)
        {
            var caminho = new CaminhoDaDescida(_torre.Pavimentos[indice], _torre.Pavimentos.Skip(indice + 1).ToList(),
                _torre.Saida, _torre.AreasSemTubo);
            var prumadas = tubos.Select(t => new PrumadaDeEntrada(TextoDeShafts.DaRede(t.Rede), t.Rede, t.Centro,
                t.DnMm, t.ExternoMm, null)).ToList();
            return new PedidoDeAnalise(caminho.Analisado.Pavimento, null, new AlturasInformadas(2500, null, false, false),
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

        private OpcaoDeTransicao Opcao(LocalAnalisado origem, int indice, double x, double y, double sobra)
        {
            var caminho = new CaminhoDaDescida(_torre.Pavimentos[indice], _torre.Pavimentos.Skip(indice + 1).ToList(),
                _torre.Saida, _torre.AreasSemTubo);
            var ponto = new Ponto(x, y, 0);
            var local = new LocalDeShaft(ponto, new Ponto(1, 0, 0), new DimensoesDoShaft(200, 120), "Parede", 0, false);
            var inicio = origem.Local.Centro;
            double z = caminho.Analisado.Pavimento.NivelMm + 2700;
            double comprimento = Math.Sqrt(Math.Pow(inicio.X - x, 2) + Math.Pow(inicio.Y - y, 2));
            var rota = new Rota(new[] { new Ponto(inicio.X, inicio.Y, z), new Ponto(x, y, z - comprimento * 0.01) },
                comprimento, sobra, Array.Empty<string>(), Array.Empty<string>());
            var tubos = new[] { new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, ponto) };
            var descida = new DescidaReta(caminho, SituacaoDaDescida.ChegaAoFim, caminho.Pavimentos.Count + 1,
                null, null, Array.Empty<ObstaculoDaDescida>(), tubos, -1, Array.Empty<TuboPedido>(), 122);
            var opcao = new LocalAnalisado(local, origem.Verificacao, new[] { rota }, null, Array.Empty<string>(), 1, descida);
            var entradas = origem.Descida.Tubos.Where(t => t.Rede != RedeDaPrumada.Ventilacao || indice < origem.Descida.VentilacaoAte)
                .Select(t => new PrumadaDeEntrada("Tubo", t.Rede, t.Centro, t.DnMm, t.ExternoMm, null)).ToList();
            return new OpcaoDeTransicao(new[] { origem }, indice, opcao, entradas, 80);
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
