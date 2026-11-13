using System;
using System.Threading.Tasks;
using TrichesMEP.Hidro.Core.Infra;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Infra
{
    public sealed class EstadoProgressoTests
    {
        [Fact]
        public void Informar_NaoRegrideQuandoChegaUmCheckpointAnteriorOuMudaOTotal()
        {
            using (var estado = new EstadoProgresso())
            {
                Assert.Equal(25, estado.Informar(1, 4));
                Assert.Equal(25, estado.Informar(0, 4));
                Assert.Equal(25, estado.Informar(1, 10));
                Assert.Equal(75, estado.Informar(3, 4));
                Assert.Equal(100, estado.Informar(4, 4));
            }
        }

        [Fact]
        public void Cancelar_CongelaCheckpointESinalizaAoProcessamento()
        {
            using (var estado = new EstadoProgresso())
            {
                estado.Informar(1, 4);
                estado.Cancelar();
                estado.Cancelar();

                Assert.True(estado.Token.IsCancellationRequested);
                Assert.Throws<OperationCanceledException>(() => estado.Token.ThrowIfCancellationRequested());
                Assert.Equal(25, estado.Informar(4, 4));
            }
        }

        [Fact]
        public void Dispose_EncerraJanelaSemCancelarOperacaoConcluida()
        {
            var estado = new EstadoProgresso();
            var token = estado.Token;
            Assert.Equal(100, estado.Informar(4, 4));

            estado.Dispose();
            estado.Dispose();
            estado.Cancelar();

            Assert.False(token.IsCancellationRequested);
            Assert.Equal(100, estado.Informar(0, 4));
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(0, -1)]
        [InlineData(-1, 4)]
        [InlineData(5, 4)]
        public void Informar_RecusaContagemInvalida(int concluidos, int total)
        {
            using (var estado = new EstadoProgresso())
                Assert.Throws<ArgumentOutOfRangeException>(() => estado.Informar(concluidos, total));
        }

        [Fact]
        public void CheckpointsConcorrentes_NaoPerdemOAvancoMaior()
        {
            using (var estado = new EstadoProgresso())
            {
                Parallel.For(0, 101, i => estado.Informar(i, 100));
                Assert.Equal(100, estado.Informar(0, 100));
            }
        }
    }
}
