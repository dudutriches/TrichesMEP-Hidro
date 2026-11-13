using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>
    /// Log do loader no mesmo arquivo diário do add-in (%APPDATA%\TrichesMEP.Hidro\logs\aaaa-mm-dd.log).
    /// O loader não usa o Core (que pertence a cada versão), por isso tem este registro próprio.
    /// Nunca lança exceção: falha de log é ignorada.
    /// </summary>
    public static class RegistroLoader
    {
        static readonly object trava = new object();

        static RegistroLoader()
        {
            PastaLogs = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrichesMEP.Hidro", "logs");
        }

        public static string PastaLogs { get; set; }

        public static string ArquivoDeHoje
        {
            get { return Path.Combine(PastaLogs, DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log"); }
        }

        public static void Info(string mensagem)
        {
            Escrever("INFO", mensagem, null);
        }

        public static void Erro(string mensagem, Exception ex = null)
        {
            Escrever("ERRO", mensagem, ex);
        }

        static void Escrever(string nivel, string mensagem, Exception ex)
        {
            try
            {
                var linha = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
                    + " [" + nivel + "] [loader] " + mensagem;
                if (ex != null) linha += Environment.NewLine + ex;
                lock (trava)
                {
                    Directory.CreateDirectory(PastaLogs);
                    File.AppendAllText(ArquivoDeHoje, linha + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch (Exception)
            {
                // Log é auxiliar: uma pasta sem permissão não pode derrubar o Revit.
            }
        }
    }
}
