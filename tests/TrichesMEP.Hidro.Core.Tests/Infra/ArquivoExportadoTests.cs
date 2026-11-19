using System;
using System.IO;
using System.Threading.Tasks;
using TrichesMEP.Hidro.Core.Infra;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Infra
{
    public sealed class ArquivoExportadoTests : IDisposable
    {
        private readonly string _pasta = Path.Combine(Path.GetTempPath(), "triches-hidro-exportar-" + Guid.NewGuid().ToString("N"));
        public ArquivoExportadoTests() { Directory.CreateDirectory(_pasta); }

        [Fact]
        public async Task ProducaoFalha_PreservaDestinoELimpaSomenteTemporarioProprio()
        {
            string destino = Path.Combine(_pasta, "relatorio.pdf");
            File.WriteAllText(destino, "anterior");
            await Assert.ThrowsAsync<IOException>(() => ArquivoExportado.GravarAsync(destino, true, temporario =>
            {
                File.WriteAllText(temporario, "parcial");
                throw new IOException("falhou");
            }));
            Assert.Equal("anterior", File.ReadAllText(destino));
            Assert.Single(Directory.GetFiles(_pasta));
        }

        [Fact]
        public async Task ArquivoVazio_NaoSubstituiDestinoValido()
        {
            string destino = Path.Combine(_pasta, "relatorio.pdf");
            File.WriteAllText(destino, "anterior");
            await Assert.ThrowsAsync<IOException>(() => ArquivoExportado.GravarAsync(destino, true, temporario =>
            {
                File.WriteAllBytes(temporario, new byte[0]);
                return Task.CompletedTask;
            }));
            Assert.Equal("anterior", File.ReadAllText(destino));
            Assert.Single(Directory.GetFiles(_pasta));
        }

        [Fact]
        public async Task ArquivoProduzido_PublicaSomenteDepoisDaConclusao()
        {
            string destino = Path.Combine(_pasta, "relatorio.json");
            var liberar = new TaskCompletionSource<bool>();
            Task exportacao = ArquivoExportado.GravarAsync(destino, false, async temporario =>
            {
                File.WriteAllText(temporario, "conteudo final");
                await liberar.Task;
            });
            Assert.False(File.Exists(destino));
            liberar.SetResult(true);
            await exportacao;
            Assert.Equal("conteudo final", File.ReadAllText(destino));
            Assert.Single(Directory.GetFiles(_pasta));
        }

        [Fact]
        public async Task DestinoCriadoDuranteExportacao_SemAutorizacaoDeSobrescritaPreservaArquivo()
        {
            string destino = Path.Combine(_pasta, "relatorio.csv");
            await Assert.ThrowsAsync<IOException>(() => ArquivoExportado.GravarAsync(destino, false, temporario =>
            {
                File.WriteAllText(temporario, "novo");
                File.WriteAllText(destino, "outro processo");
                return Task.CompletedTask;
            }));
            Assert.Equal("outro processo", File.ReadAllText(destino));
            Assert.Single(Directory.GetFiles(_pasta));
        }

        public void Dispose() { Directory.Delete(_pasta, true); }
    }
}
