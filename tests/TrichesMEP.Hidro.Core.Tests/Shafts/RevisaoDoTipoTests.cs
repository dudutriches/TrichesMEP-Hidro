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
    public sealed class RevisaoDoTipoTests
    {
        private static PredioEmTorre Torre => Padrao()
            .Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
            .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0));

        private static PedidoPorAparelho Pedido(PredioEmTorre torre, params ShaftExistente[] existentes) =>
            new PedidoPorAparelho(torre.Caminho(), Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, 1,
                existentes, Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());

        private static ResultadoDaAnalise Analisar(PedidoPorAparelho pedido, IProgress<double> progresso = null,
            CancellationToken cancelar = default, ShaftExistente reservado = null, SessaoDeTransicoes sessao = null,
            double? declividade = null, double curva = 80)
        {
            var existentes = pedido.Caminho.Pavimentos.Select(p => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToList();
            if (reservado != null) existentes[0] = new[] { reservado };
            return sessao == null
                ? AnaliseDasTransicoes.Executar(pedido, existentes, declividade, curva, progresso, cancelar)
                : sessao.Executar(pedido, existentes, declividade, curva, progresso, cancelar);
        }

        private static PredioEmTorre SemPartida => Torre.ComAreaSemTubo(Regiao(950, 0, 2800, 3000));

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ReabrirMantemOsEixosDoPlanoEscolhido(bool refinar)
        {
            var tipo = Pedido(SemPartida);
            var existentes = tipo.Caminho.Pavimentos.Select(p => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray();
            var inicial = new SessaoDeTransicoes().Planejar(tipo, existentes, null, 80, null, default);
            var ajuste = inicial.Refinar(null, default);
            var resultado = ajuste.Aplicar(refinar ? ajuste.Alteracoes : Array.Empty<AlteracaoDeShafts>());
            var opcao = Assert.Single(resultado.Plano.Escolhidas);
            var eixo = Assert.Single(opcao.Simulacao.Eixos);
            Assert.Same(opcao, resultado.Plano.Para(opcao.Origens.Single()));
            if (refinar)
            {
                Assert.NotEmpty(ajuste.Alteracoes);
                Assert.Equal(0, eixo.ComplementoMm, 6);
                Assert.Equal(eixo.PercursoMm, opcao.Local.ComprimentoMm.Value, 6);
            }
            var caminho = opcao.Local.Descida.Caminho;
            var pedido = new PedidoDeAnalise(caminho.Analisado.Pavimento, null,
                new AlturasInformadas(2500, null, false, false), null, opcao.Prumadas,
                DimensoesDoShaft.Sugerir(opcao.Prumadas), 80, caminho.Analisado.AreasSemShaft,
                caminho.AreasSemTubo, Array.Empty<RegiaoEmPlanta>(), Array.Empty<ShaftExistente>(),
                Array.Empty<Ponto>(), Array.Empty<string>(), descida: caminho);
            var reaberta = TubosDaTransicao.DoPlano(opcao).Analisar(pedido, null, default);
            Assert.Equal(eixo.Pontos, Assert.Single(reaberta.Locais.First().Simulacao.Eixos).Pontos);
            Assert.Contains("Posição planejada", reaberta.Avisos.First());
        }

        [Fact]
        public void CancelarARevisaoPreservaOsDesviosCompletosMasRenovaAOrigem()
        {
            var sessao = new SessaoDeTransicoes();
            var pedido = Pedido(SemPartida);
            var primeira = Assert.Single(Analisar(pedido, sessao: sessao).Plano.Escolhidas);
            using var cancelar = new CancellationTokenSource();
            Assert.Throws<OperationCanceledException>(() =>
                Analisar(pedido, new AoRever(cancelar), cancelar.Token, sessao: sessao, curva: 100));
            var resultado = Analisar(pedido, sessao: sessao);
            var revisada = Assert.Single(resultado.Plano.Escolhidas);
            Assert.Same(primeira.Local, revisada.Local);
            Assert.NotSame(primeira.Origens.Single(), revisada.Origens.Single());
            Assert.Same(resultado.Locais.First(), revisada.Origens.Single());
        }

        /// <summary>A janela lê as marcas da vista a cada análise: vêm com o mesmo desenho, em outros objetos.</summary>
        [Fact]
        public void MarcasRelidasComOMesmoDesenhoMantemOsDesviosCalculados()
        {
            PedidoPorAparelho Marcado(PedidoPorAparelho pedido, double fimDaMarcaMm)
            {
                RegiaoEmPlanta Marca() => new RegiaoEmPlanta(PredioFicticio.Retangulo(5000, 5000, fimDaMarcaMm, 7000),
                    new[] { PredioFicticio.Retangulo(5200, 5200, 5500, 5500) });
                PavimentoDaDescida Ler(PavimentoDaDescida piso) =>
                    new PavimentoDaDescida(piso.Nome, piso.Pavimento, new[] { Marca() }, new[] { Marca() }, piso.Pecas);
                var caminho = pedido.Caminho;
                return new PedidoPorAparelho(new CaminhoDaDescida(Ler(caminho.Analisado), caminho.Pavimentos.Select(Ler).ToList(),
                    caminho.Saida, new[] { Marca() }), pedido.Clicados, 450, 120, 1, 1, pedido.Existentes, pedido.PontosDoUsuario,
                    pedido.Alturas, Array.Empty<string>(), Array.Empty<string>());
            }
            var sessao = new SessaoDeTransicoes();
            var pedido = Pedido(Torre);
            LocalAnalisado Planejado(double fimDaMarcaMm) =>
                Assert.Single(Analisar(Marcado(pedido, fimDaMarcaMm), sessao: sessao).Plano.Escolhidas).Local;
            var primeiro = Planejado(6000);
            Assert.Same(primeiro, Planejado(6000));
            Assert.NotSame(primeiro, Planejado(6001));
        }

        /// <summary>A reanálise aproveita o cálculo do andar e, com outra curva, só a planta dele. A causa vem junto nos dois casos.</summary>
        [Theory]
        [InlineData(80)]
        [InlineData(100)]
        public void ReanaliseMantemACausaDaOrigemSemProposta(double curva)
        {
            var pedido = Pedido(Torre.ComAreaSemShaft(Tipo2, Regiao(-1000, -1000, 11000, 9000)));
            var sessao = new SessaoDeTransicoes();
            string Causa(double c) => Assert.Single(Analisar(pedido, sessao: sessao, curva: c).Plano.Pendencias,
                p => p.StartsWith("Sem combinação até a saída para "));
            string primeira = Causa(80);
            Assert.Contains("Tipo 2 · Nenhum lugar livre para a reserva.", primeira);
            Assert.Equal(primeira, Causa(curva));
        }

        [Theory]
        [InlineData(2450, null, 80)]
        [InlineData(2500, 2.0, 80)]
        [InlineData(2500, null, 100)]
        public void RefazAQuedaQuandoMudaAlturaDeclividadeOuCurva(double altura, double? declividade, double curva)
        {
            var sessao = new SessaoDeTransicoes();
            var original = Pedido(Torre);
            var anterior = Assert.Single(Analisar(original, sessao: sessao).Plano.Escolhidas);
            var novo = new PedidoPorAparelho(original.Caminho, original.Clicados, 450, 120, 1, 1, original.Existentes,
                original.PontosDoUsuario, new AlturasInformadas(altura, null, false, false), Array.Empty<string>(), Array.Empty<string>());
            var atual = Assert.Single(Analisar(novo, sessao: sessao, declividade: declividade, curva: curva).Plano.Escolhidas);
            var controle = Assert.Single(Analisar(novo, declividade: declividade, curva: curva).Plano.Escolhidas);
            Assert.NotSame(anterior.Local, atual.Local);
            Assert.Equal(controle.Local.Local.Centro, atual.Local.Local.Centro);
            Assert.Equal(controle.Local.SobraMm, atual.Local.SobraMm);
            Assert.Equal(controle.Descricao, atual.Descricao);
        }

        [Fact]
        public void ReservaAprovadaOuAreaMarcadaInvalidaATransicaoDaUltimaRodada()
        {
            var sessao = new SessaoDeTransicoes();
            var pedido = Pedido(Torre);
            var planta = Regiao(-1000, -1000, 10000, 10000);
            var reserva = new ShaftExistente("SH-03", SituacaoDoShaft.Aprovado, planta.Contorno);
            Assert.Single(Analisar(pedido, sessao: sessao).Plano.Escolhidas);
            Assert.Empty(Analisar(pedido, reservado: reserva, sessao: sessao).Plano.Escolhidas);
            Assert.Single(Analisar(pedido, sessao: sessao).Plano.Escolhidas);
            var caminho = pedido.Caminho;
            var bloqueado = new CaminhoDaDescida(caminho.Analisado, caminho.Pavimentos, caminho.Saida, new[] { planta });
            var novo = new PedidoPorAparelho(bloqueado, pedido.Clicados, 450, 120, 1, 1, pedido.Existentes, pedido.PontosDoUsuario,
                pedido.Alturas, Array.Empty<string>(), Array.Empty<string>());
            Assert.Empty(Analisar(novo, sessao: sessao).Plano.Escolhidas);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(29)]
        public void RecalculaNoOutroCantoQuandoNaoHaSaidaNaPrimeiraPosicao(double graus)
        {
            var pedido = Pedido(SemPartida.Movido(p => Girado(p, graus, default)));
            var antes = AnalisePorAparelho.Executar(pedido, null, default).Locais.First();
            Assert.True(Girado(antes.Local.Centro, -graus, default).X > 950);
            Assert.Equal(SituacaoDaDescida.Para, antes.Descida.Situacao);
            var resultado = Analisar(pedido);
            var nova = resultado.Locais.First();
            Assert.Contains(resultado.Plano.Pendencias, p => p.Contains("mudou"));
            Assert.True(Girado(nova.Local.Centro, -graus, default).X < 950, nova.Lugar.Nome + " " + resultado.Plano.Resumo);
            Assert.False(nova.Lugar.SegundaLinha);
            var opcao = Assert.Single(resultado.Plano.Escolhidas);
            Assert.Same(nova, Assert.Single(opcao.Origens));
            Assert.Equal(nova.Descida.Tubos, TubosDaTransicao.DoPlano(opcao).Tubos);
            var marcadas = resultado.ComInseridos(new Dictionary<LocalAnalisado, string> { [nova] = "SH-01" });
            Assert.Same(opcao, marcadas.Plano.Para(marcadas.Locais.First()));
            var antiga = Assert.Single(resultado.Locais, l => l.Lugar.Nome.Contains("posição anterior"));
            Assert.True(antiga.Lugar.SegundaLinha);
            Assert.Equal(antes.Local.Centro, antiga.Local.Centro);
            Assert.Null(resultado.Plano.Para(antiga));
            Assert.Same(antiga, resultado.Locais[1]);
            Assert.Single(resultado.Locais, l => l.Local.Centro.Equals(nova.Local.Centro));
        }

        [Fact]
        public void ProtegeOShaftJaAprovadoAteNaEntradaDoDesvio()
        {
            var pedido = Pedido(Torre.ComAreaSemTubo(Regiao(950, 1700, 2800, 3000)));
            var anterior = AnalisePorAparelho.Executar(pedido, null, default).Locais.First();
            var reservado = new ShaftExistente("SH-03", SituacaoDoShaft.Aprovado, Regiao(0, 0, 1900, 2700).Contorno);
            var resultado = Analisar(pedido, reservado: reservado);
            Assert.Equal(anterior.Local.Centro, resultado.Locais.First().Local.Centro);
            Assert.Empty(resultado.Plano.Escolhidas);
        }

        [Fact]
        public void ReservaDescartadaNaoImpedeANovaPartida()
        {
            var descartado = new ShaftExistente("SH-04", SituacaoDoShaft.Descartado, Regiao(0, 0, 930, 2700).Contorno);
            var resultado = Analisar(Pedido(SemPartida, descartado), reservado: descartado);
            Assert.Single(resultado.Plano.Escolhidas);
            Assert.Contains(resultado.Plano.Pendencias, p => p.Contains("mudou"));
        }

        [Fact]
        public void CancelaAntesDeRecalcularOOutroCanto()
        {
            using var cancelar = new CancellationTokenSource();
            var progresso = new AoRever(cancelar);
            Assert.Throws<OperationCanceledException>(() => Analisar(Pedido(SemPartida), progresso, cancelar.Token));
        }

        private sealed class AoRever : IProgress<double>
        {
            private readonly CancellationTokenSource _cancelar;
            internal AoRever(CancellationTokenSource cancelar) => _cancelar = cancelar;
            public void Report(double valor)
            {
                if (valor > 0.79 && valor < 1) _cancelar.Cancel();
            }
        }

        [Fact]
        public void PreservaORamalSemSaidaSeJaFoiInseridoOuSeOutroShaftOcupaOCanto()
        {
            var original = Pedido(SemPartida);
            var antes = AnalisePorAparelho.Executar(original, null, default).Locais.First();
            var inserido = new ShaftExistente("SH-01", SituacaoDoShaft.Sugerido, antes.Local.Retangulo);
            var ocupa = new ShaftExistente("SH-02", SituacaoDoShaft.Aprovado, Regiao(0, 0, 930, 2700).Contorno);
            foreach (var pedido in new[] { Pedido(SemPartida, inserido), Pedido(SemPartida, ocupa),
                Pedido(SemPartida.ComAreaSemShaft(Tipo3, Regiao(0, 0, 930, 2700))) })
            {
                var resultado = Analisar(pedido);
                Assert.Empty(resultado.Plano.Escolhidas);
                Assert.Equal(antes.Local.Centro, resultado.Locais.First().Local.Centro);
                Assert.Contains(resultado.Plano.Pendencias, p => p.Contains("Sem combinação"));
                Assert.DoesNotContain(resultado.Plano.Pendencias, p => p.Contains("mudou"));
            }
        }

        [Fact]
        public void AproveitaADescidaDiretaMesmoQuandoOCantoFicaMaisDistante()
        {
            var pedido = Pedido(Torre.ComAreaSemTubo(Regiao(950, 1700, 2800, 3000)));
            var antes = AnalisePorAparelho.Executar(pedido, null, default).Locais.First();
            Assert.Equal(SituacaoDaDescida.Para, antes.Descida.Situacao);
            var resultado = Analisar(pedido);
            var nova = resultado.Locais.First();
            Assert.True(nova.Descida.ChegaAoFim);
            Assert.True(nova.Lugar.DistanciaMm > antes.Lugar.DistanciaMm);
            Assert.Empty(resultado.Plano.Escolhidas);
            Assert.Contains(resultado.Plano.Pendencias, p => p.Contains("descer direto"));
            Assert.Contains("1 de 1", resultado.Plano.Resumo);
            Assert.Contains("descer reta", resultado.Plano.Resumo);
        }

        [Fact]
        public void NaoMudaSeJaHaDesvio()
        {
            var pedido = Pedido(Torre);
            var antes = AnalisePorAparelho.Executar(pedido, null, default).Locais.First();
            var resultado = Analisar(pedido);
            Assert.Single(resultado.Plano.Escolhidas);
            Assert.Equal(antes.Local.Centro, resultado.Locais.First().Local.Centro);
            Assert.DoesNotContain(resultado.Plano.Pendencias, p => p.Contains("mudou"));
        }
    }
}
