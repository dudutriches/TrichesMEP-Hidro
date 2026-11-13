using System;
using System.IO;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Core.Tests.Apoio
{
    /// <summary>
    /// Pasta nova em %TEMP%\TrichesMEP_testes\&lt;guid&gt;, apagada no Dispose
    /// (inclusive arquivos marcados como somente leitura). Falha ao apagar não derruba o teste.
    /// </summary>
    public sealed class PastaTemporaria : IDisposable
    {
        public PastaTemporaria()
        {
            Caminho = Path.Combine(Path.GetTempPath(), "TrichesMEP_testes", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Caminho);
        }

        public string Caminho { get; }

        /// <summary>Caminhos com PastaConfig = &lt;pasta&gt;\config e dados locais em &lt;pasta&gt;\local (nenhuma das duas é criada).</summary>
        public Caminhos CriarCaminhos() =>
            new Caminhos(Path.Combine(Caminho, "config"), Path.Combine(Caminho, "local"));

        public void Dispose()
        {
            try
            {
                if (!Directory.Exists(Caminho))
                    return;
                foreach (string arquivo in Directory.GetFiles(Caminho, "*", SearchOption.AllDirectories))
                    File.SetAttributes(arquivo, FileAttributes.Normal);
                Directory.Delete(Caminho, true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Sobra em %TEMP% não invalida o teste.
            }
        }
    }
}
