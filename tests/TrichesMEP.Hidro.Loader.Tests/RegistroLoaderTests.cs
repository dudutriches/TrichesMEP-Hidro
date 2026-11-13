using System;
using System.Globalization;
using System.IO;
using TrichesMEP.Hidro.Loader;
using Xunit;

namespace TrichesMEP.Hidro.Loader.Tests
{
    // Mesma coleção do VersaoAtivaTests: os dois trocam RegistroLoader.PastaLogs (estático) e não podem rodar juntos.
    [Collection("RegistroLoader")]
    public sealed class RegistroLoaderTests : IDisposable
    {
        readonly PastaTemporaria temp = new PastaTemporaria();
        readonly string pastaOriginal = RegistroLoader.PastaLogs;

        public void Dispose()
        {
            RegistroLoader.PastaLogs = pastaOriginal;
            temp.Dispose();
        }

        [Fact]
        public void Erro_GravaMensagemEExcecaoNoArquivoDoDia()
        {
            RegistroLoader.PastaLogs = Path.Combine(temp.Caminho, "logs");

            RegistroLoader.Erro("Falha de teste", new InvalidOperationException("detalhe da exceção"));

            Assert.Equal(Path.Combine(temp.Caminho, "logs", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log"), RegistroLoader.ArquivoDeHoje);
            var texto = File.ReadAllText(RegistroLoader.ArquivoDeHoje);
            Assert.Contains("[ERRO] [loader] Falha de teste", texto);
            Assert.Contains("detalhe da exceção", texto);
        }

        [Fact]
        public void Info_AcrescentaLinhaSemApagarAsAnteriores()
        {
            RegistroLoader.PastaLogs = Path.Combine(temp.Caminho, "logs");

            RegistroLoader.Info("primeira");
            RegistroLoader.Info("segunda");

            var linhas = File.ReadAllLines(RegistroLoader.ArquivoDeHoje);
            Assert.Equal(2, linhas.Length);
            Assert.EndsWith("[INFO] [loader] primeira", linhas[0]);
            Assert.EndsWith("[INFO] [loader] segunda", linhas[1]);
        }

        [Fact]
        public void Erro_PastaDeLogsImpossivel_NaoLanca()
        {
            var arquivoNoCaminho = Path.Combine(temp.Caminho, "sou-um-arquivo");
            File.WriteAllText(arquivoNoCaminho, "x");
            RegistroLoader.PastaLogs = Path.Combine(arquivoNoCaminho, "logs");

            var ex = Record.Exception(() => RegistroLoader.Erro("não pode lançar"));

            Assert.Null(ex);
        }
    }
}
