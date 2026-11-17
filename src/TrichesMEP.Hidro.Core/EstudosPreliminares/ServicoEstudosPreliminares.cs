using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Core.EstudosPreliminares
{
    /// <summary>Estado externo ao RVT. A página calcula; resultados recebidos não são evidência e não são persistidos.</summary>
    public sealed class ServicoEstudosPreliminares
    {
        private const string Tipo = "TrichesMEP.EstudosPreliminares";
        private const string Sha = "FA254900C768E06D7499E555F09B2BAA9099F22BF726DF0206A97B0BA5297BA1";
        private const int LimiteBytes = 32 * 1024 * 1024;
        private readonly JObject _contexto;
        private JObject _estudo;
        private JObject _previa;
        private bool _alteracoesPendentes;
        public JObject Estudo => (JObject)_estudo.DeepClone();
        public bool Fechar { get; private set; }
        public JObject PedidoColeta { get; private set; }

        public ServicoEstudosPreliminares(JObject contexto = null)
        {
            _contexto = (JObject)(contexto?.DeepClone() ?? new JObject());
            _estudo = NovoEstudo();
        }

        public static JObject NovoEstudo() => JObject.Parse(@"{
          'tipo':'TrichesMEP.EstudosPreliminares','schema':1,'nome':'',
          'identificacao':{'obra':'','cliente':'','responsavel':'','registro':'','art':'','endereco':'','revisao':''},
          'referencia':{'arquivo':'recalque-potavel_49.html','sha256':'FA254900C768E06D7499E555F09B2BAA9099F22BF726DF0206A97B0BA5297BA1','tabelasVersao':'recalque-49'},
          'coleta':{'fontes':[],'coletadoUtc':null,'revalidada':false,'exigeRecoleta':false,'fontesDesatualizadas':[],'ocorrenciasDistintasConfirmadas':false,'leituraParcialConfirmada':false,'justificativaLeitura':'','pendencias':[],'avisos':[]},
          'ambientes':[],'populacao':{'modo':'modelo','manual':{'pessoas':null,'perCap':null},'parcelas':[],'adotadaAgua':null,'adotadaResiduos':null},
          'consumo':{'complementos':{'areasComunsM2':0,'lojasM2':0,'lojasDivisor':7.5,'zeladores':0,'lavanderiaMaquinas':0,'lavanderiaLmaquina':3000},'complementosModelo':{'areasComunsM2':0,'lojasM2':0},'adotadoLdia':null},
          'reservatorios':{'dias':2,'inferiorPercentual':60,'rtiL':0,'configuracao':'dividido','adotados':{'inf':null,'sup':null,'unico':null}},
          'residuos':{'populacao':null,'justificativaPopulacao':'','unidades':{'u1':0,'u2':0,'u3':0,'u4':0},'unidadesModelo':{'u1':0,'u2':0,'u3':0,'u4':0},'unidadesEditadas':false,'frequencias':{'seco':1,'rejeito':3,'organico':2},'vidroIndicador':4,'regiaoNorte':false,'coletaSeletivaVidro':true,
            'comercial':{'ativo':false,'areaM2':0,'tipo':1,'frequencias':{'seco':1,'rejeito':6,'organico':2},'vidroL':0,'combinar':false},'testadaM':0,'alturaSacosM':1.2},
          'resultado':null
        }");

        public JObject Carregar(bool escuro)
        {
            Fechar = false;
            PedidoColeta = null;
            return new JObject
            {
                ["tipo"] = "carregar", ["dados"] = new JObject
                {
                    ["estudo"] = Estudo, ["fontes"] = _contexto["fontes"]?.DeepClone() ?? new JArray(),
                    ["alteracoesPendentes"] = _alteracoesPendentes,
                    ["previa"] = _previa?.DeepClone() ?? JValue.CreateNull(),
                    ["preferencias"] = new JObject { ["IsDarkTheme"] = escuro },
                    ["versao"] = _contexto["versao"]?.DeepClone() ?? "Estudos Preliminares",
                    ["aba"] = _contexto["aba"]?.DeepClone() ?? "origem"
                }
            };
        }

        public ResultadoOperacao Executar(JObject mensagem, Func<string, string> salvar, Func<string> abrir)
        {
            try
            {
                if (mensagem == null) return ResultadoOperacao.Falha("Mensagem vazia.");
                switch ((string)mensagem["cmd"])
                {
                    case "salvar":
                        JObject candidato = ValidarDocumento(mensagem["estudo"]);
                        string destino = salvar?.Invoke("TrichesMEP-Estudos-Preliminares.json");
                        if (string.IsNullOrWhiteSpace(destino)) return Cancelado("Gravação cancelada.");
                        JsonArquivo.GravarAtomico(destino, candidato);
                        _estudo = candidato;
                        _alteracoesPendentes = false;
                        return Sucesso("Estudo salvo: " + destino, destino);
                    case "abrir":
                        string caminho = abrir?.Invoke();
                        if (string.IsNullOrWhiteSpace(caminho)) return Cancelado("Abertura cancelada.");
                        if (new FileInfo(caminho).Length > LimiteBytes) return ResultadoOperacao.Falha("O estudo excede 32 MB.");
                        JObject lido = ValidarDocumento(JsonArquivo.Ler(caminho));
                        lido["coleta"]["revalidada"] = false;
                        lido["coleta"]["ocorrenciasDistintasConfirmadas"] = false;
                        lido["coleta"]["exigeRecoleta"] = ((JArray)lido["ambientes"]).Count > 0 || ((JArray)lido["coleta"]["fontes"]).Count > 0;
                        lido["coleta"]["fontesDesatualizadas"] = new JArray(((JArray)lido["coleta"]["fontes"]).OfType<JObject>()
                            .Select(f => (string)f["id"]).Concat(((JArray)lido["ambientes"]).OfType<JObject>().Select(a => (string)a.SelectToken("origem.fonteId")))
                            .Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal));
                        _estudo = lido;
                        _alteracoesPendentes = false;
                        _previa = null;
                        return Sucesso("Estudo aberto. Confira novamente a arquitetura e recalcule os resultados.", caminho);
                    case "coletar":
                        JObject atual = ValidarDocumento(mensagem["estudo"]);
                        JArray selecoes = ValidarSelecoes(mensagem["selecoes"]);
                        _estudo = atual;
                        _alteracoesPendentes = true;
                        _previa = null;
                        _contexto["aba"] = mensagem["aba"]?.Type == JTokenType.String ? mensagem["aba"].DeepClone() : "origem";
                        PedidoColeta = new JObject { ["selecoes"] = selecoes, ["aba"] = _contexto["aba"].DeepClone() };
                        Fechar = true;
                        return ResultadoOperacao.Sucesso("Leitura da arquitetura solicitada.");
                    case "fechar":
                        Fechar = true;
                        return ResultadoOperacao.Sucesso();
                    default:
                        return ResultadoOperacao.Falha("Comando de Estudos Preliminares desconhecido.");
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException
                || ex is ArgumentException || ex is InvalidOperationException || ex is OverflowException || ex is FormatException)
            {
                return ResultadoOperacao.Falha(ex.Message);
            }
        }

        public void ReceberPrevia(JObject previa)
        {
            if (!(previa?["ambientes"] is JArray) || !(previa["fontes"] is JArray))
                throw new ArgumentException("A leitura não devolveu ambientes e fontes válidos.");
            _previa = (JObject)previa.DeepClone();
        }

        public JObject PrepararMemorial(JObject estudo, string memorial)
        {
            if (memorial != "integrado" && memorial != "residuos") throw new ArgumentException("Tipo de memorial inválido.");
            return new JObject
            {
                ["estudo"] = ValidarDocumento(estudo), ["memorial"] = memorial,
                ["emitidoUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
            };
        }

        private JArray ValidarSelecoes(JToken token)
        {
            if (!(token is JArray lista) || lista.Count == 0 || lista.Count > 100)
                throw new ArgumentException("Escolha pelo menos uma origem de arquitetura.");
            var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            JArray fontes = _contexto["fontes"] as JArray ?? new JArray();
            foreach (JToken item in lista)
            {
                if (!(item is JObject selecao) || selecao["fonteId"]?.Type != JTokenType.String)
                    throw new ArgumentException("Seleção de origem inválida.");
                string id = (string)selecao["fonteId"];
                JObject fonte = fontes.OfType<JObject>().FirstOrDefault(f => (string)f["id"] == id);
                if (string.IsNullOrWhiteSpace(id) || !ids.Add(id) || fonte == null || (bool?)fonte["carregado"] != true)
                    throw new ArgumentException("Escolha origens carregadas e disponíveis, sem repetição.");
                foreach (string campo in new[] { "faseId", "opcaoId", "parametroUnidade" })
                    if (selecao[campo] != null && selecao[campo].Type != JTokenType.Null && selecao[campo].Type != JTokenType.String)
                        throw new ArgumentException("Fase, opção e parâmetro de unidade devem identificar escolhas válidas.");
            }
            return (JArray)lista.DeepClone();
        }

        private static JObject ValidarDocumento(JToken token)
        {
            if (!(token is JObject documento) || (string)documento["tipo"] != Tipo || documento["schema"]?.Type != JTokenType.Integer || (long)documento["schema"] != 1)
                throw new ArgumentException("Use um estudo de Estudos Preliminares schema 1.");
            if (Encoding.UTF8.GetByteCount(documento.ToString(Formatting.None)) > LimiteBytes)
                throw new ArgumentException("O estudo excede 32 MB.");
            var copia = (JObject)documento.DeepClone();
            copia["resultado"] = JValue.CreateNull();
            foreach (string campo in new[] { "identificacao", "referencia", "coleta", "populacao", "consumo", "reservatorios", "residuos" })
                if (!(copia[campo] is JObject)) throw new ArgumentException("Objeto ausente ou inválido: " + campo);
            if (!(copia["ambientes"] is JArray ambientes) || !(copia["populacao"]["parcelas"] is JArray)
                || !(copia["coleta"]["fontes"] is JArray) || !(copia["consumo"]["complementos"] is JObject))
                throw new ArgumentException("Ambientes, parcelas, fontes ou complementos inválidos.");
            if ((string)copia["referencia"]["arquivo"] != "recalque-potavel_49.html" || (string)copia["referencia"]["sha256"] != Sha
                || (string)copia["referencia"]["tabelasVersao"] != "recalque-49")
                throw new ArgumentException("A referência de cálculo deste estudo não corresponde ao Recalque 49 suportado.");
            var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (JToken row in ambientes)
                if (!(row is JObject) || row["id"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)row["id"])
                    || !ids.Add((string)row["id"]) || !(row["origem"] is JObject) || !(row["lido"] is JObject) || !(row["adotado"] is JObject))
                    throw new ArgumentException("Há ambiente inválido ou com identidade repetida.");
            foreach (JValue valor in copia.DescendantsAndSelf().OfType<JValue>().Where(v => v.Type == JTokenType.Float || v.Type == JTokenType.Integer))
            {
                double numero = Convert.ToDouble(valor.Value, CultureInfo.InvariantCulture);
                if (double.IsNaN(numero) || double.IsInfinity(numero)) throw new ArgumentException("Há um valor numérico não finito no estudo.");
            }
            return copia;
        }

        private ResultadoOperacao Sucesso(string mensagem, string caminho = null) => ResultadoOperacao.Sucesso(mensagem,
            new JObject { ["estudo"] = Estudo, ["caminho"] = caminho, ["alteracoesPendentes"] = _alteracoesPendentes });
        private static ResultadoOperacao Cancelado(string mensagem) => ResultadoOperacao.Sucesso(mensagem, new JObject { ["cancelado"] = true });
    }
}
