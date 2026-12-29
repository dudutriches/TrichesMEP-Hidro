using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    // Com o pool ocupado pelos outros testes, o .NET calcula o estudo na própria thread que o espera, e não há o que espiar.
    [CollectionDefinition(ImplantacoesEmParaleloTests.Sozinho, DisableParallelization = true)]
    public class ImplantacoesEmParaleloSozinho { }

    // Cada posição da caixa é um estudo à parte. A lista de destinos é lida em todos, e serve de espia.
    [Collection(Sozinho)]
    public class ImplantacoesEmParaleloTests
    {
        internal const string Sozinho = "Implantações em paralelo";

        private sealed class Destinos : IReadOnlyList<DestinoSanitario>
        {
            internal Action AoLer = () => { };
            internal DestinoSanitario[] Lista = new DestinoSanitario[0];
            public int Count { get { AoLer(); return Lista.Length; } }
            public DestinoSanitario this[int i] => Lista[i];
            public IEnumerator<DestinoSanitario> GetEnumerator() { AoLer(); return Lista.AsEnumerable().GetEnumerator(); }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);

        private static IReadOnlyList<ImplantacaoSanitaria> Gerar(Action aoLer, CancellationToken cancelar = default)
        {
            Ponto[] Retangulo(double dx, double dy) => new[] { P(-dx, -dy), P(dx, -dy), P(dx, dy), P(-dx, dy) };
            var vaso = new GeometriaPecaImplantacao(1, TipoPecaSanitaria.Bacia, P(0, 0))
                { AmbienteId = "banheiro", ContornoMm = Retangulo(225, 325), Frente = P(0, 1) };
            var caixa = new GeometriaPecaImplantacao(2, TipoPecaSanitaria.CaixaSifonada, P(800, 800, -100)) { AmbienteId = "banheiro", RaioMm = 75 };
            var pecas = new[]
            {
                new PecaSanitaria(1, vaso.Tipo, vaso.CentroMm, 100) { DirecaoSaida = P(0, 0, -1) },
                new PecaSanitaria(2, caixa.Tipo, caixa.CentroMm, 50) { DirecaoSaida = P(0, -1) }
            };
            return GeradorImplantacoes.Gerar(pecas, new ContextoImplantacao
            {
                Ambientes = new[] { new AmbienteImplantacao("banheiro", new[] { Retangulo(2000, 1800) }, Array.Empty<ParedeImplantacao>()) },
                Geometrias = new[] { vaso, caixa }, Destinos = new Destinos { AoLer = aoLer }
            }, cancelar);
        }

        [Fact]
        public void AsPosicoesSaoEstudadasAoMesmoTempo()
        {
            int daTela = Thread.CurrentThread.ManagedThreadId;
            var estudando = new HashSet<int>();
            using (var juntos = new ManualResetEventSlim())
            {
                Gerar(() =>
                {
                    int este = Thread.CurrentThread.ManagedThreadId;
                    if (este == daTela) return;
                    lock (estudando) if (estudando.Add(este) && estudando.Count == 2) juntos.Set();
                    // O primeiro estudo só segue quando outro também começou.
                    juntos.Wait(TimeSpan.FromSeconds(20));
                });
                Assert.True(juntos.IsSet);
            }
        }

        [Fact]
        public void AOrdemNaoDependeDeQuemTerminaPrimeiro()
        {
            string[] Nomes(Action aoLer) => Gerar(aoLer).Select(o => o.Nome + string.Join(" ", o.Posicoes.Select(p => $"{p.CentroPropostoMm.X:0.0}/{p.RotacaoGraus:0}"))).ToArray();
            var semEspera = Nomes(() => { });
            var sorteio = new Random(5);
            Assert.Equal(semEspera, Nomes(() => { int ms; lock (sorteio) ms = sorteio.Next(12); Thread.Sleep(ms); }));
        }

        [Fact]
        public void OErroDoEstudoChegaComOProprioTipo()
        {
            int daTela = Thread.CurrentThread.ManagedThreadId;
            Assert.Throws<InvalidOperationException>(() =>
                Gerar(() => { if (Thread.CurrentThread.ManagedThreadId != daTela) throw new InvalidOperationException("defeito"); }));
        }

        [Fact]
        public void CanceladoAntesDeComecarNenhumaPosicaoEEstudada()
        {
            int daTela = Thread.CurrentThread.ManagedThreadId, lidas = 0;
            Assert.ThrowsAny<OperationCanceledException>(() => Gerar(() =>
            {
                if (Thread.CurrentThread.ManagedThreadId != daTela) Interlocked.Increment(ref lidas);
            }, new CancellationToken(true)));
            Assert.Equal(0, lidas);
        }

        // Com muitos núcleos, todas as posições já começaram quando o projetista cancela. O estudo em andamento também tem de parar,
        // com o banheiro sozinho, com a cozinha junto e com a cozinha junto sem destino, só com o rumo da saída.
        [Theory]
        [InlineData(false, true)]
        [InlineData(true, true)]
        [InlineData(true, false)]
        public void OEstudoJaComecadoParaAoCancelar(bool comCozinha, bool comDestino)
        {
            var pecas = new List<PecaSanitaria>
            {
                new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(0, 0), 50) { DirecaoSaida = P(0, 1) },
                new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(635.3, -37, 331.6), 100) { DirecaoSaida = P(0, 0, -1) }
            };
            if (comCozinha) pecas.Add(new PecaSanitaria(3, TipoPecaSanitaria.PiaCozinha, P(-2134.8, 2277.3, 350.1), 50) { DirecaoSaida = P(0, -1) });
            var destinos = new Destinos();
            if (comDestino) destinos.Lista = new[] { new DestinoSanitario(4, 0, TipoTrechoSanitario.Esgoto, P(-121.8, 1256.7, -285.9), P(-1, 0), 100) };
            // Sem ambiente, só a implantação atual é estudada.
            var contexto = new ContextoImplantacao { Destinos = destinos, DirecaoSaidaPreferida = comDestino ? (Ponto?)null : P(0, 1) };
            int leituras = 0;
            destinos.AoLer = () => Interlocked.Increment(ref leituras);
            Assert.NotEmpty(GeradorImplantacoes.Gerar(pecas, contexto));

            using (var corte = new CancellationTokenSource())
            {
                // A última leitura é a do estudo, já dentro do cálculo.
                destinos.AoLer = () => { if (Interlocked.Decrement(ref leituras) == 0) corte.Cancel(); };
                Assert.ThrowsAny<OperationCanceledException>(() => GeradorImplantacoes.Gerar(pecas, contexto, corte.Token));
            }
        }
    }
}
