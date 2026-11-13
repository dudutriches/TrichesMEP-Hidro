using System;
using System.IO;
using System.Threading.Tasks;

namespace TrichesMEP.Hidro.Core.Infra
{
    /// <summary>Publica somente o arquivo completo, no diretório escolhido pelo usuário.</summary>
    public static class ArquivoExportado
    {
        public static async Task GravarAsync(string destino, bool substituir, Func<string, Task> produzir)
        {
            if (produzir == null) throw new ArgumentNullException(nameof(produzir));
            string absoluto = Path.GetFullPath(destino ?? throw new ArgumentNullException(nameof(destino)));
            string temporario = Path.Combine(Path.GetDirectoryName(absoluto), ".triches-" + Guid.NewGuid().ToString("N") + Path.GetExtension(absoluto));
            try
            {
                await produzir(temporario);
                if (!File.Exists(temporario) || new FileInfo(temporario).Length == 0)
                    throw new IOException("A exportação não produziu um arquivo completo.");
                if (substituir && File.Exists(absoluto)) File.Replace(temporario, absoluto, null);
                else File.Move(temporario, absoluto);
            }
            finally
            {
                if (File.Exists(temporario)) File.Delete(temporario);
            }
        }
    }
}
