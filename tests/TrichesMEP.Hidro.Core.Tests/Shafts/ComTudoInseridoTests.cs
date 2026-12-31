using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ShaftsInseridosTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O caminho inteiro da janela: planejar, refinar ou buscar, inserir tudo e analisar de novo.</summary>
    public sealed class ComTudoInseridoTests
    {
        // Um banheiro sem canto livre, que só desce por uma alternativa, e com desvio no andar de baixo.
        internal static PredioEmTorre SoPorAlternativa() => ReservaNaLajeTests.CantosBloqueados()
            .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 99, 0, 780, 1900, 1870, -500, 0));

        internal static ResultadoDaAnalise Fazer(string fase, PedidoPorAparelho pedido, IProgress<double> progresso = null,
            CancellationToken cancelar = default, SessaoDeTransicoes sessao = null, params (int, ShaftExistente)[] reservas)
        {
            bool planejar = fase == "planejar";
            var plano = (sessao ?? new SessaoDeTransicoes()).Planejar(pedido, Existentes(pedido, reservas), null, 80,
                planejar ? progresso : null, planejar ? cancelar : default);
            if (planejar) return plano;
            var estudo = fase == "refinar" ? plano.Refinar(progresso, cancelar) : plano.BuscarAlternativas(progresso, cancelar);
            Assert.NotEmpty(estudo.Alteracoes);
            return estudo.Aplicar(estudo.Alteracoes);
        }

        private static PedidoPorAparelho Com(PedidoPorAparelho p, IReadOnlyList<ShaftExistente> noTipo) => new PedidoPorAparelho(p.Caminho,
            p.Clicados, p.LarguraMm, p.ProfundidadeMm, p.TubosDeEsgoto, p.TubosDePluvial, noTipo, p.PontosDoUsuario, p.Alturas,
            p.PendenciasDaLeitura, p.AvisosDaLeitura);

        [Theory]
        [InlineData("planejar")]
        [InlineData("refinar")]
        [InlineData("buscar")]
        public void ANovaAnaliseNaoOfereceOutroShaftParaQuemJaTem(string fase)
        {
            var pedido = Pedido(fase == "buscar" ? SoPorAlternativa() : Torre());
            var antes = Fazer(fase, pedido);
            var noTipo = Inserir(antes, antes.Locais.Where(l => !l.Lugar.SegundaLinha).ToArray()).Select(s => NoModelo(s)).ToArray();
            var reservas = antes.Plano.Escolhidas.Select((o, i) => NoModelo(o, $"SH-{i + 11}")).ToArray();
            Assert.Equal(noTipo.Length, reservas.Length);

            var depois = Fazer("planejar", Com(pedido, noTipo), reservas: reservas);
            Assert.Equal(noTipo.Select(s => s.Codigo), depois.Locais.Select(l => l.Verificacao.JaInserido));
            Assert.Equal(reservas.Select(r => r.Shaft.Codigo), depois.Plano.Escolhidas.Select(o => o.Local.Verificacao.JaInserido).OrderBy(c => c));
            Assert.Contains("Nenhuma transição falta inserir.", depois.Plano.Resumo);
            NoMesmoLugar(depois);
            if (depois.PodeBuscarAlternativas) Assert.DoesNotContain(depois.BuscarAlternativas(null, default).Alteracoes, a => a.RecuperaDescida);

            var estudo = depois.Refinar(null, default);
            NoMesmoLugar(estudo.Aplicar(estudo.Alteracoes));

            void NoMesmoLugar(ResultadoDaAnalise r)
            {
                foreach (var a in antes.Plano.Escolhidas)
                {
                    var origem = Origem(r, a.Origens[0].Lugar.Aparelhos[0].Nome);
                    MesmoRetangulo(a.Origens[0].Local.Retangulo, origem.Local.Retangulo);
                    Assert.Equal(a.Origens[0].Descida.Vencidos, origem.Descida.Vencidos);
                    var d = r.Plano.Para(origem);
                    Assert.Equal(a.Indice, d.Indice);
                    MesmoRetangulo(a.Local.Local.Retangulo, d.Local.Local.Retangulo);
                    Assert.Equal(a.Local.Descida.Vencidos, d.Local.Descida.Vencidos);
                }
            }
        }

        [Theory]
        [InlineData("planejar", false)]
        [InlineData("planejar", true)]
        [InlineData("refinar", false)]
        [InlineData("refinar", true)]
        [InlineData("buscar", false)]
        public void CancelarNoMeioParaAFaseENaoEstragaASessao(string fase, bool comReservas)
        {
            var pedido = Pedido(fase == "buscar" ? SoPorAlternativa() : Torre());
            var reservas = comReservas ? new[] { NoModelo(Fazer("planejar", pedido).Plano.Escolhidas[1], "SH-10") } : new (int, ShaftExistente)[0];
            var relatos = new List<double>();
            var certo = Fazer(fase, pedido, new Avanco(relatos.Add), reservas: reservas);
            Assert.True(relatos.Count > 2);
            foreach (int parte in new[] { 0, relatos.Count / 2, relatos.Count - 2 })
            {
                var sessao = new SessaoDeTransicoes();
                int n = 0;
                using (var fim = new CancellationTokenSource())
                    Assert.ThrowsAny<OperationCanceledException>(() => Fazer(fase, pedido, new Avanco(_ => { if (n++ == parte) fim.Cancel(); }),
                        fim.Token, sessao, reservas));
                Assert.InRange(n, parte + 1, parte + 3); // as outras duas origens do lote ainda podem relatar
                var refeito = Fazer(fase, pedido, sessao: sessao, reservas: reservas);
                Assert.Equal(certo.Plano.Resumo, refeito.Plano.Resumo);
                Assert.Equal(certo.Plano.Pendencias, refeito.Plano.Pendencias);
                Assert.Equal(certo.Plano.Escolhidas.Select(o => o.Descricao), refeito.Plano.Escolhidas.Select(o => o.Descricao));
            }
        }

        private sealed class Avanco : IProgress<double>
        {
            private readonly Action<double> _relatar;
            internal Avanco(Action<double> relatar) => _relatar = relatar;
            public void Report(double valor) { lock (this) _relatar(valor); }
        }
    }
}
