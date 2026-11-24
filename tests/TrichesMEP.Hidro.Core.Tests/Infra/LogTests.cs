using System;
using System.Globalization;
using System.IO;
using System.Text;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Tests.Apoio;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Infra
{
    /// <summary>O Log é estático: os testes dele, e os que escrevem nele, rodam sozinhos, sem outras classes em paralelo.</summary>
    [CollectionDefinition("Log", DisableParallelization = true)]
    public sealed class ColecaoLog
    {
    }

    [Collection("Log")]
    public sealed class LogTests : IDisposable
    {
        private readonly PastaTemporaria _pasta = new PastaTemporaria();

        public void Dispose()
        {
            Log.Configurar(null);
            _pasta.Dispose();
        }

        [Fact]
        public void Configurar_CriaAPastaENomeiaOArquivoPelaData()
        {
            string pastaLogs = Path.Combine(_pasta.Caminho, "logs");

            Log.Configurar(pastaLogs);

            Assert.True(Directory.Exists(pastaLogs));
            string esperado = Path.Combine(pastaLogs, DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");
            Assert.Equal(esperado, Log.ArquivoDeHoje);
        }

        [Fact]
        public void Info_AcrescentaUmaLinhaPorMensagem()
        {
            Log.Configurar(Path.Combine(_pasta.Caminho, "logs"));

            Log.Info("Traçado gravado");
            Log.Info("segunda mensagem");

            string[] linhas = File.ReadAllLines(Log.ArquivoDeHoje, Encoding.UTF8);
            Assert.Equal(2, linhas.Length);
            Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} \[INFO\] Traçado gravado$", linhas[0]);
            Assert.EndsWith("[INFO] segunda mensagem", linhas[1]);
        }

        [Fact]
        public void Erro_IncluiTipoEMensagemDaExcecao()
        {
            Log.Configurar(Path.Combine(_pasta.Caminho, "logs"));

            Log.Erro("falha ao gravar", new InvalidOperationException("detalhe da falha"));

            string texto = File.ReadAllText(Log.ArquivoDeHoje, Encoding.UTF8);
            Assert.Contains("[ERRO] falha ao gravar", texto);
            Assert.Contains("System.InvalidOperationException: detalhe da falha", texto);
        }

        [Fact]
        public void ArquivoEmUtf8SemBom()
        {
            Log.Configurar(Path.Combine(_pasta.Caminho, "logs"));

            Log.Info("ação");

            byte[] bytes = File.ReadAllBytes(Log.ArquivoDeHoje);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        }

        [Fact]
        public void SemConfigurar_DescartaSemLancar()
        {
            Log.Configurar(null);

            Assert.Null(Log.ArquivoDeHoje);
            Log.Info("descartada");
            Log.Erro("descartada", new Exception("x"));
        }

        [Fact]
        public void PastaImpossivel_NaoLanca()
        {
            string ocupado = Path.Combine(_pasta.Caminho, "ocupado");
            File.WriteAllText(ocupado, "não é pasta");

            Log.Configurar(ocupado);
            Log.Info("não deve lançar");
            Log.Erro("também não", new Exception("x"));

            Assert.Equal("não é pasta", File.ReadAllText(ocupado));
        }

        [Fact]
        public void PastaComCaracterInvalido_NaoLanca()
        {
            // Path.Combine recusa '|' no .NET Framework; por isso a pasta inválida é montada por concatenação.
            string pastaInvalida = Path.Combine(_pasta.Caminho, "inv") + "|alida";

            Log.Configurar(pastaInvalida);
            string arquivo = Log.ArquivoDeHoje;
            Log.Info("não deve lançar");
            Log.Erro("também não", new Exception("x"));

            Assert.Null(arquivo);
            Assert.Null(Log.ArquivoDeHoje);
        }
    }
}
