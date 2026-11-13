using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TrichesMEP.Hidro.Core.Infra
{
    /// <summary>
    /// Primitivas de leitura e gravação de arquivos JSON, compartilhadas pelos repositórios do núcleo.
    /// Não decidem nada sobre o conteúdo: quem chama escolhe o que fazer com cada exceção.
    /// </summary>
    internal static class JsonArquivo
    {
        private static readonly UTF8Encoding Utf8SemBom = new UTF8Encoding(false);

        /// <summary>
        /// Lê o arquivo como UTF-8 (BOM aceito) e devolve o valor JSON, como <see cref="Analisar"/>.
        /// IOException e UnauthorizedAccessException se o arquivo não puder ser lido;
        /// JsonException se o conteúdo não for exatamente um valor JSON (vazio, inválido ou com conteúdo depois do valor).
        /// O chamador confere o tipo do valor devolvido (objeto, lista...).
        /// </summary>
        public static JToken Ler(string caminho)
        {
            return Analisar(File.ReadAllText(caminho, Encoding.UTF8));
        }

        /// <summary>
        /// Converte texto em valor JSON. Textos com formato de data continuam texto (DateParseHandling.None) e
        /// comentários // e /* */ são aceitos e descartados. JsonReaderException (com linha e posição) se o texto
        /// for vazio, inválido ou tiver conteúdo depois do valor. O chamador confere o tipo do valor devolvido.
        /// </summary>
        public static JToken Analisar(string texto)
        {
            using (var leitor = new JsonTextReader(new StringReader(texto ?? string.Empty)) { DateParseHandling = DateParseHandling.None })
            {
                JToken token = JToken.ReadFrom(leitor, new JsonLoadSettings { CommentHandling = CommentHandling.Ignore });
                while (leitor.Read())
                {
                    if (leitor.TokenType != JsonToken.Comment)
                        throw new JsonReaderException("Há conteúdo depois do valor JSON.");
                }
                return token;
            }
        }

        /// <summary>
        /// Grava o valor como JSON indentado, em UTF-8 sem BOM, de forma atômica: escreve em &lt;arquivo&gt;.tmp e troca com
        /// File.Replace, mantendo &lt;arquivo&gt;.bak com a versão anterior; se o arquivo ainda não existe, o .tmp é só renomeado
        /// (sem .bak). Cria a pasta do arquivo se preciso. Em qualquer falha apaga o .tmp, mantém o arquivo anterior intacto
        /// e relança a exceção (IOException ou UnauthorizedAccessException, na prática) para o chamador montar a mensagem.
        /// </summary>
        public static void GravarAtomico(string caminho, JToken conteudo)
        {
            if (conteudo == null)
                throw new ArgumentNullException(nameof(conteudo));

            string temporario = caminho + ".tmp";
            string copia = caminho + ".bak";
            bool substituindo = false;
            try
            {
                string pasta = Path.GetDirectoryName(caminho);
                if (!string.IsNullOrEmpty(pasta))
                    Directory.CreateDirectory(pasta);
                File.WriteAllText(temporario, conteudo.ToString(Formatting.Indented), Utf8SemBom);
                substituindo = File.Exists(caminho);
                if (substituindo)
                    File.Replace(temporario, caminho, copia, true);
                else
                    File.Move(temporario, caminho);
            }
            catch (Exception)
            {
                // File.Replace pode falhar depois de renomear o original para .bak (Win32 1177): devolve o nome antes de apagar o .tmp.
                if (substituindo && !File.Exists(caminho) && File.Exists(copia))
                    RestaurarSemFalhar(copia, caminho);
                ApagarSemFalhar(temporario);
                throw;
            }
        }

        private static void RestaurarSemFalhar(string copia, string caminho)
        {
            try
            {
                File.Move(copia, caminho);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Erro("Falha ao restaurar " + copia + " para " + caminho, ex);
            }
        }

        private static void ApagarSemFalhar(string caminho)
        {
            try
            {
                if (File.Exists(caminho))
                    File.Delete(caminho);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Erro("Falha ao apagar " + caminho, ex);
            }
        }
    }
}
