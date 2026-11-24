using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Core.Config
{
    public sealed class RepositorioPreferencias
    {
        /// <summary>Chave do tema no arquivo de preferências; a carga inicial das janelas leva o tema com o mesmo nome.</summary>
        public const string ChaveDoTemaEscuro = "IsDarkTheme";

        private static readonly object TravaGravacao = new object();
        private readonly string _arquivo;

        public RepositorioPreferencias(Caminhos caminhos)
        {
            if (caminhos == null) throw new ArgumentNullException(nameof(caminhos));
            _arquivo = Path.Combine(caminhos.PastaConfig, "UserPreferences.json");
        }

        public bool LerTemaEscuro()
        {
            try
            {
                JToken tema = Ler()?[ChaveDoTemaEscuro];
                return tema?.Type != JTokenType.Boolean || (bool)tema;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Log.Erro("Falha ao ler o tema de TrichesMEP Hidro.", ex);
                return true;
            }
        }

        /// <summary>Grava o tema pedido pela página; recusa o que não for booleano.</summary>
        public ResultadoOperacao GravarTema(JToken escuro)
        {
            if (escuro?.Type != JTokenType.Boolean)
                return ResultadoOperacao.Falha("Informe um valor booleano para o tema.");

            lock (TravaGravacao)
            {
                try
                {
                    if (File.Exists(_arquivo) && (File.GetAttributes(_arquivo) & FileAttributes.ReadOnly) != 0)
                        return ResultadoOperacao.Falha("O arquivo de preferências está marcado como somente leitura.");

                    var dados = Ler() ?? new JObject();
                    dados[ChaveDoTemaEscuro] = (bool)escuro;
                    JsonArquivo.GravarAtomico(_arquivo, dados);
                    // A página já mostra o tema que pediu: a resposta não devolve o arquivo de preferências.
                    return ResultadoOperacao.Sucesso();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
                {
                    Log.Erro("Falha ao gravar o tema de TrichesMEP Hidro.", ex);
                    return ResultadoOperacao.Falha("Não foi possível gravar o tema: " + ex.Message);
                }
            }
        }

        private JObject Ler()
        {
            if (!File.Exists(_arquivo)) return null;
            if (JsonArquivo.Ler(_arquivo) is JObject dados) return dados;
            throw new JsonReaderException("O arquivo de preferências precisa conter um objeto JSON.");
        }
    }
}
