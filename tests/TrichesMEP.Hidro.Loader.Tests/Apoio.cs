using System;
using System.IO;

namespace TrichesMEP.Hidro.Loader.Tests
{
    /// <summary>Pasta temporária própria de cada teste, apagada no Dispose.</summary>
    public sealed class PastaTemporaria : IDisposable
    {
        public PastaTemporaria()
        {
            Caminho = Path.Combine(Path.GetTempPath(), "TrichesMEP.Hidro_testes", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Caminho);
        }

        public string Caminho { get; private set; }

        public void Dispose()
        {
            try { Directory.Delete(Caminho, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static class Repositorio
    {
        /// <summary>Sobe a partir da pasta do teste até achar tools/TrichesMEP.Hidro.addin.</summary>
        public static string Raiz()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tools/TrichesMEP.Hidro.addin"))) dir = dir.Parent;
            if (dir == null)
                throw new InvalidOperationException(
                    "tools/TrichesMEP.Hidro.addin não encontrado acima de " + AppDomain.CurrentDomain.BaseDirectory);
            return dir.FullName;
        }
    }
}
