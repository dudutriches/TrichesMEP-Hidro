using System;
using System.IO;

namespace TrichesMEP.Hidro.Core.Tests.Apoio
{
    public sealed class PastaTemporaria : IDisposable
    {
        public PastaTemporaria()
        {
            Caminho = Path.Combine(Path.GetTempPath(), "TrichesMEP_testes", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Caminho);
        }

        public string Caminho { get; }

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
