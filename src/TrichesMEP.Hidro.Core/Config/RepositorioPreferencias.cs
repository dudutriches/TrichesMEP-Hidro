using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Core.Config
{
    public sealed class RepositorioPreferencias
    {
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
                JToken tema = Ler()?["IsDarkTheme"];
                return tema?.Type != JTokenType.Boolean || (bool)tema;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Log.Erro("Falha ao ler o tema de TrichesMEP Hidro.", ex);
                return true;
            }
        }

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
                    dados["IsDarkTheme"] = (bool)escuro;
                    JsonArquivo.GravarAtomico(_arquivo, dados);
                    return ResultadoOperacao.Sucesso(dados: dados);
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
