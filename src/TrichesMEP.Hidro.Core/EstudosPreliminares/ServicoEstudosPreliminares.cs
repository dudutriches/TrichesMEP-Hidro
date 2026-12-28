using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Core.EstudosPreliminares
{
    /// <summary>
    /// O que os Estudos Preliminares guardam entre uma janela e outra, fora do RVT: o estudo que a página mandou por
    /// último, a prévia de uma leitura do modelo e se há alteração por gravar. Quem cria, completa e calcula o estudo
    /// é a página (ui/estudos-preliminares/documento.mjs); aqui ele é conferido, gravado e devolvido. Resultados
    /// recebidos não são evidência e não são persistidos.
    /// </summary>
    public sealed class ServicoEstudosPreliminares
    {
        // Identidade do arquivo e a referência de cálculo que esta versão aceita. A página declara os mesmos valores
        // em documento.mjs e catalogo.mjs; tests/ui/estudos-documento.test.mjs confere que os dois lados coincidem.
        private const string Tipo = "TrichesMEP.EstudosPreliminares";
        private const int Schema = 1;
        private const string ArquivoDaReferencia = "recalque-potavel_49.html";
        private const string Sha256DaReferencia = "FA254900C768E06D7499E555F09B2BAA9099F22BF726DF0206A97B0BA5297BA1";
        private const string TabelasDaReferencia = "recalque-49";
        private const int LimiteBytes = 32 * 1024 * 1024;
        private const int MaximoDeOrigens = 100;

        public const string MemorialIntegrado = "integrado";
        public const string MemorialDeResiduos = "residuos";

        /// <summary>Os comandos da página que <see cref="Executar"/> atende.</summary>
        public static readonly IReadOnlyList<string> Comandos = new[] { "salvar", "abrir", "coletar", "descrever", "fechar" };

        private readonly JArray _fontes;
        private readonly string _versao;
        private JObject _estudo;
        private JObject _previa;
        private JArray _selecoesPedidas;
        private string _descricaoPedida;
        // As que a página tinha ao fechar (leitura ou lista de parâmetros pedida) voltam na carga até uma prévia nova valer
        // por elas: se a leitura não termina, ou na volta da lista, a página não perde a escolha.
        private JArray _selecoesDaPagina;
        private JToken _aba;
        private bool _alteracoesPendentes;

        /// <summary>O estudo que a página mandou por último ou que foi aberto de arquivo; null enquanto não houver nenhum.</summary>
        public JObject Estudo => (JObject)_estudo?.DeepClone();

        /// <summary>A página pediu para fechar a janela (ou uma leitura, que só acontece com ela fechada).</summary>
        public bool Fechar { get; private set; }

        /// <param name="fontes">Origens de arquitetura do modelo aberto, como o coletor as descreve.</param>
        /// <param name="versao">Texto da versão do plugin que a janela mostra.</param>
        public ServicoEstudosPreliminares(JArray fontes = null, string versao = null)
        {
            _fontes = (JArray)(fontes?.DeepClone() ?? new JArray());
            _versao = versao;
        }

        /// <summary>Carga de uma janela que vai abrir. Começa um ciclo novo: nesta janela ninguém pediu para fechar.</summary>
        public JObject Carregar()
        {
            Fechar = false;
            return new JObject
            {
                ["tipo"] = "carregar", ["dados"] = new JObject
                {
                    // null: ainda não há estudo e a página começa um novo.
                    ["estudo"] = Estudo ?? (JToken)JValue.CreateNull(), ["fontes"] = _fontes.DeepClone(),
                    ["alteracoesPendentes"] = _alteracoesPendentes,
                    ["previa"] = _previa?.DeepClone() ?? JValue.CreateNull(),
                    ["versao"] = _versao ?? "",
                    // A aba em que a página estava ao pedir a leitura volta como veio; só ela conhece as abas.
                    ["aba"] = _aba?.DeepClone() ?? JValue.CreateNull(),
                    ["selecoes"] = _selecoesDaPagina?.DeepClone() ?? JValue.CreateNull()
                }
            };
        }

        /// <summary>
        /// Atende um dos <see cref="Comandos"/>. Na resposta, "estudo" só vai quando há um documento novo para a página
        /// mostrar (abrir); "alteracoesPendentes" vai quando a gravação ou a abertura aconteceu de fato.
        /// </summary>
        public ResultadoOperacao Executar(JObject mensagem, Func<string, string> salvar, Func<string> abrir)
        {
            try
            {
                switch ((string)mensagem["cmd"])
                {
                    case "salvar":
                        JObject candidato = ValidarDocumento(mensagem["estudo"]);
                        string destino = salvar?.Invoke("TrichesMEP-Estudos-Preliminares.json");
                        if (string.IsNullOrWhiteSpace(destino)) return ResultadoOperacao.Sucesso("Gravação cancelada.");
                        JsonArquivo.GravarAtomico(destino, candidato);
                        _estudo = candidato;
                        _alteracoesPendentes = false;
                        return ResultadoOperacao.Sucesso("Estudo salvo: " + destino, new JObject { ["alteracoesPendentes"] = false });
                    case "abrir":
                        string caminho = abrir?.Invoke();
                        if (string.IsNullOrWhiteSpace(caminho)) return ResultadoOperacao.Sucesso("Abertura cancelada.");
                        if (new FileInfo(caminho).Length > LimiteBytes) return ResultadoOperacao.Falha("O estudo excede 32 MB.");
                        JObject lido = ValidarDocumento(JsonArquivo.Ler(caminho));
                        ExigirRecoleta(lido);
                        _estudo = lido;
                        _alteracoesPendentes = false;
                        _previa = null;
                        // Eram do estudo anterior, como a prévia: a reabertura do descrever não as aplica ao aberto.
                        _selecoesDaPagina = null;
                        return ResultadoOperacao.Sucesso("Estudo aberto. Confira novamente a arquitetura e recalcule os resultados.",
                            new JObject { ["estudo"] = Estudo, ["alteracoesPendentes"] = false });
                    case "coletar":
                        JObject atual = ValidarDocumento(mensagem["estudo"]);
                        JArray selecoes = ValidarSelecoes(mensagem["selecoes"]);
                        GuardarPagina(atual, mensagem["aba"], (JArray)selecoes.DeepClone(), alterado: true);
                        _previa = null;
                        _selecoesPedidas = selecoes;
                        return ResultadoOperacao.Sucesso("Leitura da arquitetura solicitada.");
                    case "descrever":
                        // Lista os parâmetros de unidade de uma origem: como a leitura, só com a janela fechada. A prévia fica.
                        JObject estudo = ValidarDocumento(mensagem["estudo"]);
                        string fonteId = mensagem["fonteId"]?.Type == JTokenType.String ? (string)mensagem["fonteId"] : null;
                        if (!Origens(fonteId).Any(f => (bool?)f["carregado"] == true))
                            throw new ArgumentException("Escolha uma origem carregada para listar os parâmetros de unidade.");
                        // As seleções da página voltam com a janela; sem elas (página antiga), ficam as que havia.
                        JArray daPagina = mensagem["selecoes"] is JArray enviadas && enviadas.Count > 0 ? ValidarSelecoes(enviadas) : _selecoesDaPagina;
                        bool alterado = mensagem["alterado"]?.Type != JTokenType.Boolean || (bool)mensagem["alterado"];
                        GuardarPagina(estudo, mensagem["aba"], daPagina, alterado);
                        _descricaoPedida = fonteId;
                        return ResultadoOperacao.Sucesso("Leitura dos parâmetros de unidade solicitada.");
                    case "fechar":
                        Fechar = true;
                        return ResultadoOperacao.Sucesso();
                    default:
                        throw new ArgumentException("Comando de Estudos Preliminares desconhecido.");
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException
                || ex is ArgumentException || ex is InvalidOperationException || ex is OverflowException || ex is FormatException)
            {
                return ResultadoOperacao.Falha(ex.Message);
            }
        }

        // Validar todo o pedido antes de trocar o estudo que volta à janela em caso de cancelamento.
        private void GuardarPagina(JObject estudo, JToken aba, JArray selecoes, bool alterado)
        {
            _estudo = estudo;
            _aba = aba?.DeepClone();
            _selecoesDaPagina = selecoes;
            _alteracoesPendentes = alterado;
            Fechar = true;
        }

        /// <summary>As seleções da leitura que a página pediu antes de fechar, ou null. Entrega uma vez só.</summary>
        public JArray TomarPedidoDeColeta()
        {
            JArray pedido = _selecoesPedidas;
            _selecoesPedidas = null;
            return pedido;
        }

        /// <summary>A origem cujos parâmetros de unidade a página pediu antes de fechar, ou null. Entrega uma vez só.</summary>
        public string TomarPedidoDeDescricao()
        {
            string pedido = _descricaoPedida;
            _descricaoPedida = null;
            return pedido;
        }

        /// <summary>
        /// Troca a origem de mesmo id pela descrição completa, com "parametrosUnidade" lido. Ao abrir, as origens vêm sem
        /// essa lista (null), porque montá-la percorre todos os elementos da origem.
        /// </summary>
        public void ReceberDescricao(JObject fonte)
        {
            int indice = fonte == null ? -1 : _fontes.OfType<JObject>().ToList().FindIndex(f => (string)f["id"] == (string)fonte["id"]);
            if (indice < 0 || !(fonte["parametrosUnidade"] is JArray))
                throw new ArgumentException("A descrição não corresponde a uma origem desta janela.");
            _fontes[indice] = fonte.DeepClone();
        }

        public void ReceberPrevia(JObject previa)
        {
            if (!(previa?["ambientes"] is JArray) || !(previa["fontes"] is JArray))
                throw new ArgumentException("A leitura não devolveu ambientes e fontes válidos.");
            _previa = (JObject)previa.DeepClone();
            // A leitura terminou: vale a seleção que a prévia registrou, não a pedida.
            _selecoesDaPagina = null;
        }

        /// <summary>O pedido que a página recebe em window.prepararImpressaoRelatorio para montar o memorial.</summary>
        public JObject PrepararMemorial(JObject estudo, string memorial)
        {
            if (memorial != MemorialIntegrado && memorial != MemorialDeResiduos) throw new ArgumentException("Tipo de memorial inválido.");
            return new JObject
            {
                ["estudo"] = ValidarDocumento(estudo), ["memorial"] = memorial,
                ["emitidoUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
            };
        }

        /// <summary>Nome sugerido para o PDF do memorial: a obra ou, sem ela, o nome do estudo, sem os caracteres que o Windows recusa.</summary>
        public static string NomeDoPdf(JObject estudo, string memorial)
        {
            string nome = (string)estudo?.SelectToken("identificacao.obra");
            if (string.IsNullOrWhiteSpace(nome)) nome = (string)estudo?["nome"];
            if (string.IsNullOrWhiteSpace(nome)) nome = "Estudos Preliminares";
            char[] proibidos = Path.GetInvalidFileNameChars();
            return string.Concat(nome.Select(c => proibidos.Contains(c) ? '_' : c))
                + (memorial == MemorialDeResiduos ? "_residuos.pdf" : "_estudos_preliminares.pdf");
        }

        // O modelo pode ter mudado desde a gravação: nenhuma origem guardada vale sem nova leitura. A página só tira
        // de "fontesDesatualizadas" as origens que forem relidas (arquitetura.mjs, aplicarPrevia).
        private static void ExigirRecoleta(JObject estudo)
        {
            var coleta = (JObject)estudo["coleta"];
            var ambientes = (JArray)estudo["ambientes"];
            var fontes = (JArray)coleta["fontes"];
            coleta["revalidada"] = false;
            coleta["ocorrenciasDistintasConfirmadas"] = false;
            coleta["exigeRecoleta"] = ambientes.Count > 0 || fontes.Count > 0;
            coleta["fontesDesatualizadas"] = new JArray(fontes.OfType<JObject>().Select(f => (string)f["id"])
                .Concat(ambientes.OfType<JObject>().Select(a => (string)a.SelectToken("origem.fonteId")))
                .Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal));
        }

        private IEnumerable<JObject> Origens(string id) => _fontes.OfType<JObject>().Where(f => (string)f["id"] == id);

        private JArray ValidarSelecoes(JToken token)
        {
            if (!(token is JArray lista) || lista.Count == 0)
                throw new ArgumentException("Escolha pelo menos uma origem de arquitetura.");
            if (lista.Count > MaximoDeOrigens)
                throw new ArgumentException("Escolha no máximo " + MaximoDeOrigens + " origens de arquitetura.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JToken item in lista)
            {
                if (!(item is JObject selecao) || selecao["fonteId"]?.Type != JTokenType.String)
                    throw new ArgumentException("Seleção de origem inválida.");
                string id = (string)selecao["fonteId"];
                if (string.IsNullOrWhiteSpace(id) || !ids.Add(id) || (bool?)Origens(id).FirstOrDefault()?["carregado"] != true)
                    throw new ArgumentException("Escolha origens carregadas e disponíveis, sem repetição.");
                foreach (string campo in new[] { "faseId", "opcaoId", "parametroUnidade" })
                    if (selecao[campo] != null && selecao[campo].Type != JTokenType.Null && selecao[campo].Type != JTokenType.String)
                        throw new ArgumentException("Fase, opção e parâmetro de unidade devem identificar escolhas válidas.");
            }
            return (JArray)lista.DeepClone();
        }

        // Confere o envelope do arquivo; o conteúdo de cada seção é assunto da página, que completa o que faltar.
        private static JObject ValidarDocumento(JToken token)
        {
            if (!(token is JObject documento) || (string)documento["tipo"] != Tipo || documento["schema"]?.Type != JTokenType.Integer || (long)documento["schema"] != Schema)
                throw new ArgumentException("Use um estudo de Estudos Preliminares schema " + Schema + ".");
            if (Encoding.UTF8.GetByteCount(documento.ToString(Formatting.None)) > LimiteBytes)
                throw new ArgumentException("O estudo excede 32 MB.");
            var copia = (JObject)documento.DeepClone();
            // "resultado" é reservada pelo formato e nunca é gravada: o que vier nela é descartado.
            copia["resultado"] = JValue.CreateNull();
            foreach (string campo in new[] { "identificacao", "referencia", "coleta", "populacao", "consumo", "reservatorios", "residuos" })
                if (!(copia[campo] is JObject)) throw new ArgumentException("Objeto ausente ou inválido: " + campo);
            if (!(copia["ambientes"] is JArray ambientes) || !(copia["populacao"]["parcelas"] is JArray)
                || !(copia["coleta"]["fontes"] is JArray) || !(copia["consumo"]["complementos"] is JObject))
                throw new ArgumentException("Ambientes, parcelas, fontes ou complementos inválidos.");
            if ((string)copia["referencia"]["arquivo"] != ArquivoDaReferencia || (string)copia["referencia"]["sha256"] != Sha256DaReferencia
                || (string)copia["referencia"]["tabelasVersao"] != TabelasDaReferencia)
                throw new ArgumentException("A referência de cálculo deste estudo não corresponde ao Recalque 49 suportado.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JToken row in ambientes)
                if (!(row is JObject) || row["id"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)row["id"])
                    || !ids.Add((string)row["id"]) || !(row["origem"] is JObject) || !(row["lido"] is JObject) || !(row["adotado"] is JObject))
                    throw new ArgumentException("Há ambiente inválido ou com identidade repetida.");
            foreach (JValue valor in copia.DescendantsAndSelf().OfType<JValue>().Where(v => v.Type == JTokenType.Float || v.Type == JTokenType.Integer))
                if (!NumeroFinito(valor))
                    throw new ArgumentException("Há um valor numérico não finito no estudo.");
            return copia;
        }

        private static bool NumeroFinito(JValue valor) =>
            valor.Value is IConvertible numero && Medida.Finito(numero.ToDouble(CultureInfo.InvariantCulture));
    }
}
