#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace TrichesMEP.Hidro.Core.Infra
{
    /// <summary>
    /// Texto da versão em uso, mostrado em Estudos Preliminares.
    /// "TrichesMEP Hidro 1.0.1 · 15/10/2026 · e099ddf" (pasta da versão &lt;numero&gt;_&lt;aaaammdd&gt; e commit da compilação).
    /// O sufixo opcional _r01.._r99 identifica o pacote internamente e não altera a versão pública exibida.
    /// </summary>
    public static class VersaoPlugin
    {
        private static readonly Regex NomePasta = new Regex(@"^(\d+\.\d+\.\d+)_(\d{8})(?:_r(?:0[1-9]|[1-9]\d))?$");

        /// <summary>Texto da versão ativa: pasta informada pelo loader e versão informativa deste assembly ("1.0.1+&lt;sha&gt;").</summary>
        public static string Texto() => Montar(
            Caminhos.PastaVersao,
            typeof(VersaoPlugin).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

        /// <summary>
        /// Sem pasta: "TrichesMEP Hidro (desenvolvimento)"; nome de pasta fora do padrão: o nome como está.
        /// O commit (7 primeiros caracteres depois do "+") entra só quando existe.
        /// </summary>
        public static string Montar(string? pastaVersao, string? versaoInformativa)
        {
            string nome = pastaVersao == null || string.IsNullOrWhiteSpace(pastaVersao)
                ? "" : Path.GetFileName(pastaVersao.TrimEnd('\\', '/'));
            string texto = "TrichesMEP Hidro " + (nome.Length == 0 ? "(desenvolvimento)" : NumeroEData(nome));

            if (versaoInformativa == null) return texto;
            int mais = versaoInformativa.IndexOf('+');
            string commit = mais < 0 ? "" : versaoInformativa.Substring(mais + 1);
            if (commit.Length > 7) commit = commit.Substring(0, 7);
            return commit.Length == 0 ? texto : texto + " · " + commit;
        }

        private static string NumeroEData(string nome)
        {
            Match m = NomePasta.Match(nome);
            DateTime data;
            if (!m.Success || !DateTime.TryParseExact(m.Groups[2].Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out data))
                return nome;
            return m.Groups[1].Value + " · " + data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }
    }
}
