using System;
using System.IO;

namespace TrichesMEP.Hidro.Core.Servicos
{
    /// <summary>Por que a janela WebView2 não abriu (seção 9 da spec e Review Focus 1).</summary>
    public enum FalhaWebView2
    {
        RuntimeAusente,
        PerfilSemPermissao,
        Outra
    }

    /// <summary>
    /// Decisões da abertura do WebView2 que não dependem do SDK nem do Revit, para ter teste automático.
    /// A exceção de runtime ausente é reconhecida pelo nome do tipo (WebView2RuntimeNotFoundException).
    /// </summary>
    public static class DiagnosticoWebView2
    {
        private const int AcessoNegado = unchecked((int)0x80070005);

        public static FalhaWebView2 Classificar(Exception ex)
        {
            for (Exception atual = ex; atual != null; atual = atual.InnerException)
            {
                if (atual.GetType().Name == "WebView2RuntimeNotFoundException")
                    return FalhaWebView2.RuntimeAusente;
                if (atual is UnauthorizedAccessException || atual.HResult == AcessoNegado)
                    return FalhaWebView2.PerfilSemPermissao;
                if (atual is AggregateException agregada)
                {
                    foreach (Exception interna in agregada.InnerExceptions)
                    {
                        FalhaWebView2 falha = Classificar(interna);
                        if (falha != FalhaWebView2.Outra)
                            return falha;
                    }
                }
            }
            return FalhaWebView2.Outra;
        }

        /// <summary>Cria a pasta se preciso, grava e apaga um arquivo de teste. Nunca lança exceção.</summary>
        public static bool PastaGravavel(string pasta)
        {
            if (string.IsNullOrWhiteSpace(pasta))
                return false;
            try
            {
                Directory.CreateDirectory(pasta);
                string teste = Path.Combine(pasta, "teste-escrita-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(teste, "ok");
                File.Delete(teste);
                return true;
            }
            catch (Exception)
            {
                // Qualquer falha (permissão, caminho inválido, arquivo no lugar da pasta) significa "não gravável".
                return false;
            }
        }
    }
}
