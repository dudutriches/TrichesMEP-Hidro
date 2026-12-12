using System;
using System.IO;
using System.Windows.Media;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Janelas
{
    // Bricolage Grotesque, a fonte dos títulos dos Estudos Preliminares, para as janelas WPF do plugin.
    internal static class FonteDasJanelas
    {
        // Nome de família gravado nos arquivos estáticos do Google Fonts, com os pesos 400, 600 e 700.
        private const string Nome = "Bricolage Grotesque 96pt ExtraBold 14pt";

        internal static readonly FontFamily Familia = Carregar();

        private static FontFamily Carregar()
        {
            try
            {
                var versao = Caminhos.PastaVersao ?? Path.GetDirectoryName(typeof(FonteDasJanelas).Assembly.Location);
                var pasta = Path.Combine(versao ?? "", "Fonts");
                if (Directory.Exists(pasta))
                    return new FontFamily(new Uri(pasta + Path.DirectorySeparatorChar), "./#" + Nome + ", Segoe UI");
            }
            catch (Exception ex)
            {
                Log.Erro("Falha ao carregar a fonte das janelas. Usando Segoe UI.", ex);
            }
            // Sem a pasta de fontes, as janelas continuam legíveis com a fonte do sistema.
            return new FontFamily("Segoe UI");
        }
    }
}
