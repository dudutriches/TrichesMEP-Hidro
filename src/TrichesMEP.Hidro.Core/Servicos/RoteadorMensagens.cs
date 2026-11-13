using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Core.Servicos
{
    /// <summary>
    /// Recebe o JSON de cada mensagem da página (um objeto com "cmd" e os campos do comando), chama o manipulador registrado
    /// para o comando e devolve sempre {"tipo":"resultado","cmd","ok","mensagem","erros","dados"}.
    /// JSON inválido, mensagem sem "cmd", comando desconhecido, manipulador que lança exceção ou que
    /// devolve null viram ok = false: nunca uma exceção para quem chamou.
    /// </summary>
    public sealed class RoteadorMensagens
    {
        private readonly Dictionary<string, Func<JObject, ResultadoOperacao>> _manipuladores =
            new Dictionary<string, Func<JObject, ResultadoOperacao>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Func<JObject, Task<ResultadoOperacao>>> _assincronos =
            new Dictionary<string, Func<JObject, Task<ResultadoOperacao>>>(StringComparer.Ordinal);

        /// <summary>Associa um comando a um manipulador; registrar o mesmo comando de novo substitui o anterior.</summary>
        public void Registrar(string cmd, Func<JObject, ResultadoOperacao> manipulador)
        {
            if (string.IsNullOrWhiteSpace(cmd))
                throw new ArgumentException("Informe o nome do comando.", nameof(cmd));
            _manipuladores[cmd] = manipulador ?? throw new ArgumentNullException(nameof(manipulador));
            _assincronos.Remove(cmd);
        }

        /// <summary>Registra operações que aguardam arquivos ou WebView; não bloqueia a thread da janela.</summary>
        public void RegistrarAsync(string cmd, Func<JObject, Task<ResultadoOperacao>> manipulador)
        {
            if (string.IsNullOrWhiteSpace(cmd)) throw new ArgumentException("Informe o nome do comando.", nameof(cmd));
            _assincronos[cmd] = manipulador ?? throw new ArgumentNullException(nameof(manipulador));
            _manipuladores.Remove(cmd);
        }

        public async Task<JObject> DespacharAsync(string json)
        {
            JObject mensagem;
            try { mensagem = LerObjeto(json); }
            catch (JsonException) { return Despachar(json); }
            JToken token = mensagem["cmd"];
            string cmd = token?.Type == JTokenType.String ? (string)token : null;
            if (string.IsNullOrWhiteSpace(cmd) || !_assincronos.TryGetValue(cmd, out var manipulador))
                return Despachar(json);
            try
            {
                ResultadoOperacao resultado = await manipulador(mensagem);
                return Resposta(cmd, resultado ?? ResultadoOperacao.Falha($"O comando {cmd} não devolveu resultado."));
            }
            catch (Exception ex) { return Resposta(cmd, FalhaDoManipulador(cmd, ex)); }
        }

        public JObject Despachar(string json)
        {
            JObject mensagem;
            try
            {
                mensagem = LerObjeto(json);
            }
            catch (JsonException ex)
            {
                Log.Erro("Mensagem inválida recebida da página.", ex);
                return Resposta("", ResultadoOperacao.Falha("Mensagem inválida: " + ex.Message));
            }

            JToken token = mensagem["cmd"];
            string cmd = token != null && token.Type == JTokenType.String ? (string)token : null;
            if (string.IsNullOrWhiteSpace(cmd))
                return Resposta("", ResultadoOperacao.Falha("Mensagem sem o campo \"cmd\"."));

            if (!_manipuladores.TryGetValue(cmd, out Func<JObject, ResultadoOperacao> manipulador))
                return Resposta(cmd, ResultadoOperacao.Falha("Comando desconhecido: " + cmd));

            ResultadoOperacao resultado;
            try
            {
                resultado = manipulador(mensagem)
                    ?? ResultadoOperacao.Falha($"O comando {cmd} não devolveu resultado.");
            }
            catch (Exception ex)
            {
                resultado = FalhaDoManipulador(cmd, ex);
            }
            return Resposta(cmd, resultado);
        }

        private static ResultadoOperacao FalhaDoManipulador(string cmd, Exception ex)
        {
            Log.Erro($"Erro ao executar o comando {cmd}.", ex);
            string log = Log.ArquivoDeHoje;
            return ResultadoOperacao.Falha($"Erro ao executar \"{cmd}\": {ex.Message}"
                + (log == null ? "" : " Detalhes no log: " + log));
        }

        /// <summary>Exatamente um objeto JSON; textos com formato de data continuam texto.</summary>
        private static JObject LerObjeto(string json)
        {
            if (JsonArquivo.Analisar(json) is JObject objeto)
                return objeto;
            throw new JsonReaderException("A mensagem não é um objeto JSON.");
        }

        private static JObject Resposta(string cmd, ResultadoOperacao resultado)
        {
            var erros = new JArray();
            foreach (ErroCampo erro in resultado.Erros ?? new List<ErroCampo>())
            {
                erros.Add(new JObject
                {
                    ["Arquivo"] = erro.Arquivo,
                    ["Campo"] = erro.Campo,
                    ["Mensagem"] = erro.Mensagem
                });
            }

            return new JObject
            {
                ["tipo"] = "resultado",
                ["cmd"] = cmd,
                ["ok"] = resultado.Ok,
                ["mensagem"] = resultado.Mensagem ?? "",
                ["erros"] = erros,
                ["dados"] = resultado.Dados?.DeepClone() ?? JValue.CreateNull()
            };
        }
    }
}
