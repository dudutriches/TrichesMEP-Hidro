#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace TrichesMEP.Hidro.Core.Infra
{
    /// <summary>
    /// Log diário em &lt;pasta&gt;\aaaa-mm-dd.log, em UTF-8 sem BOM.
    /// Nunca lança exceção. Antes de Configurar (ou depois de Configurar(null)) as mensagens são descartadas.
    /// </summary>
    public static class Log
    {
        private static readonly object Trava = new object();
        private static readonly UTF8Encoding Utf8SemBom = new UTF8Encoding(false);
        private static volatile string? _pasta;

        public static void Configurar(string? pastaLogs)
        {
            lock (Trava)
            {
                if (pastaLogs == null || string.IsNullOrWhiteSpace(pastaLogs))
                {
                    _pasta = null;
                    return;
                }
                _pasta = pastaLogs;
                try
                {
                    Directory.CreateDirectory(pastaLogs);
                }
                catch (Exception)
                {
                    // Sem pasta de log o add-in continua funcionando; cada escrita tenta de novo.
                }
            }
        }

        /// <summary>Arquivo do dia corrente; null quando o log não foi configurado ou a pasta configurada é inválida.</summary>
        public static string? ArquivoDeHoje => ArquivoDe(_pasta, DateTime.Now);

        public static void Info(string mensagem) => Escrever("INFO", mensagem, null);

        public static void Erro(string mensagem, Exception? ex = null) => Escrever("ERRO", mensagem, ex);

        private static string? ArquivoDe(string? pasta, DateTime momento)
        {
            if (pasta == null)
                return null;
            try
            {
                return Path.Combine(pasta, momento.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");
            }
            catch (Exception)
            {
                // Caminho com caractere inválido: o log fica sem arquivo, sem lançar.
                return null;
            }
        }

        private static void Escrever(string nivel, string mensagem, Exception? ex)
        {
            lock (Trava)
            {
                try
                {
                    DateTime agora = DateTime.Now;
                    string? pasta = _pasta;
                    if (pasta == null) return;
                    string? arquivo = ArquivoDe(pasta, agora);
                    if (arquivo == null)
                        return;

                    var texto = new StringBuilder();
                    texto.Append(agora.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
                    texto.Append(" [").Append(nivel).Append("] ");
                    texto.Append(mensagem ?? string.Empty);
                    texto.AppendLine();
                    if (ex != null)
                        texto.Append(ex).AppendLine();

                    Directory.CreateDirectory(pasta);
                    File.AppendAllText(arquivo, texto.ToString(), Utf8SemBom);
                }
                catch (Exception)
                {
                    // O log nunca derruba o add-in.
                }
            }
        }
    }
}
