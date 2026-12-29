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
            public int Count { get { AoLer(); return 0; } }
            public DestinoSanitario this[int i] => throw new ArgumentOutOfRangeException(nameof(i));
            public IEnumerator<DestinoSanitario> GetEnumerator() { AoLer(); return Enumerable.Empty<DestinoSanitario>().GetEnumerator(); }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private static IReadOnlyList<ImplantacaoSanitaria> Gerar(Action aoLer)
        {
            Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);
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
            });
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
    }
}
