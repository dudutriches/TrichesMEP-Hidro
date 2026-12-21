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
        private readonly Dictionary<string, Delegate> _manipuladores = new Dictionary<string, Delegate>(StringComparer.Ordinal);

        /// <summary>Associa um comando a um manipulador; registrar o mesmo comando de novo substitui o anterior.</summary>
        public void Registrar(string cmd, Func<JObject, ResultadoOperacao> manipulador) => Associar(cmd, manipulador);

        /// <summary>Registra operações que aguardam arquivos ou WebView; não bloqueia a thread da janela.</summary>
        public void RegistrarAsync(string cmd, Func<JObject, Task<ResultadoOperacao>> manipulador) => Associar(cmd, manipulador);

        private void Associar(string cmd, Delegate manipulador)
        {
            if (string.IsNullOrWhiteSpace(cmd))
                throw new ArgumentException("Informe o nome do comando.", nameof(cmd));
            _manipuladores[cmd] = manipulador ?? throw new ArgumentNullException(nameof(manipulador));
        }

        public async Task<JObject> DespacharAsync(string json)
        {
            var (cmd, mensagem, manipulador, erro) = Resolver(json);
            if (erro != null) return erro;
            if (!(manipulador is Func<JObject, Task<ResultadoOperacao>> executar))
                return ExecutarSincrono(cmd, mensagem, manipulador);

            try { return Resposta(cmd, await executar(mensagem)); }
            catch (Exception ex) { return Resposta(cmd, FalhaDoManipulador(cmd, ex)); }
        }

        public JObject Despachar(string json)
        {
            var (cmd, mensagem, manipulador, erro) = Resolver(json);
            return erro ?? ExecutarSincrono(cmd, mensagem, manipulador);
        }

        private static JObject ExecutarSincrono(string cmd, JObject mensagem, Delegate manipulador)
        {
            if (!(manipulador is Func<JObject, ResultadoOperacao> executar))
                return Resposta(cmd, ResultadoOperacao.Falha("Comando desconhecido: " + cmd));

            ResultadoOperacao resultado;
            try { resultado = executar(mensagem); }
            catch (Exception ex) { resultado = FalhaDoManipulador(cmd, ex); }
            return Resposta(cmd, resultado);
        }

        private (string Cmd, JObject Mensagem, Delegate Manipulador, JObject Erro) Resolver(string json)
        {
            JObject mensagem;
            try { mensagem = LerObjeto(json); }
            catch (JsonException ex)
            {
                Log.Erro("Mensagem inválida recebida da página.", ex);
                return ("", null, null, Resposta("", ResultadoOperacao.Falha("Mensagem inválida: " + ex.Message)));
            }

            JToken token = mensagem["cmd"];
            string cmd = token?.Type == JTokenType.String ? (string)token : null;
            if (string.IsNullOrWhiteSpace(cmd))
                return ("", null, null, Resposta("", ResultadoOperacao.Falha("Mensagem sem o campo \"cmd\".")));

            _manipuladores.TryGetValue(cmd, out var manipulador);
            return (cmd, mensagem, manipulador, null);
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
            resultado ??= ResultadoOperacao.Falha($"O comando {cmd} não devolveu resultado.");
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
