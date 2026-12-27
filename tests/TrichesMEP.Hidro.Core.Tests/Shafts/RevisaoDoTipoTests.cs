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
            CancellationToken cancelar = default, ShaftExistente reservado = null)
        {
            var existentes = pedido.Caminho.Pavimentos.Select(p => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToList();
            if (reservado != null) existentes[0] = new[] { reservado };
            return AnaliseDasTransicoes.Executar(pedido, existentes, null, 80, progresso, cancelar);
        }

        private static PredioEmTorre SemPartida => Torre.ComAreaSemTubo(Regiao(950, 0, 2800, 3000));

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
                if (valor > 0.96 && valor < 1) _cancelar.Cancel();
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
