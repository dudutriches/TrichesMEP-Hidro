#nullable enable
using System;
using System.IO;

namespace TrichesMEP.Hidro.Core.Infra
{
    /// <summary>Calcula os caminhos locais de TrichesMEP Hidro.</summary>
    public sealed class Caminhos
    {
        public const string ChavePastaVersao = "TrichesMEP.Hidro.PastaVersao";
        private const string PastaProduto = "TrichesMEP.Hidro";

        public Caminhos(string pastaConfig, string pastaDadosLocais)
        {
            if (string.IsNullOrWhiteSpace(pastaConfig))
                throw new ArgumentException("Informe a pasta de configurações.", nameof(pastaConfig));
            if (string.IsNullOrWhiteSpace(pastaDadosLocais))
                throw new ArgumentException("Informe a pasta de dados locais.", nameof(pastaDadosLocais));

            PastaConfig = pastaConfig;
            PastaLogs = Path.Combine(pastaConfig, "logs");
            PastaWebView2 = Path.Combine(pastaDadosLocais, "WebView2");
        }

        public static Caminhos Padrao() => new Caminhos(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), PastaProduto),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), PastaProduto));

        public string PastaConfig { get; }
        public string PastaLogs { get; }
        public string PastaWebView2 { get; }

        /// <summary>Pasta informada pelo loader antes de executar o comando.</summary>
        public static string? PastaVersao => AppDomain.CurrentDomain.GetData(ChavePastaVersao) as string;
    }
}
