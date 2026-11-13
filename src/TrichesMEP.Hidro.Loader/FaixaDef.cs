using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace TrichesMEP.Hidro.Loader
{
    /// <summary>Um botão da faixa. Formato: "grande" (ícone 32 px) ou "pequeno" (empilhado, ícone 16 px).</summary>
    public sealed class BotaoDef
    {
        public string Id, Painel, Texto, Dica, Icone, Comando, Formato;
    }

    /// <summary>
    /// Definição da aba lida do faixa.json da versão ativa. O loader leva embutido o próprio faixa-padrao.json
    /// (Padrao: mesma aba e botões, sem dicas) para criar a aba quando a versão ativa não pode ser lida.
    /// </summary>
    public sealed class FaixaDef
    {
        public const string FormatoGrande = "grande";
        public const string FormatoPequeno = "pequeno";
        public const string ArquivoFaixa = "faixa.json";
        public const string NomePastaIcones = "Icons";
        public const string RecursoEmbutido = "TrichesMEP.Hidro.Loader.faixa.json";
        public const string PrefixoComando = "TrichesMEP.Hidro.Comandos.";

        public string Aba;
        public List<string> Paineis = new List<string>();
        public List<BotaoDef> Botoes = new List<BotaoDef>();

        public static FaixaDef Ler(string caminhoJson)
        {
            return DeTexto(File.ReadAllText(caminhoJson));
        }

        public static FaixaDef DeTexto(string json)
        {
            object raiz;
            try
            {
                raiz = new JavaScriptSerializer().DeserializeObject(json ?? "");
            }
            catch (ArgumentException ex)
            {
                throw Invalido("o texto não é um JSON válido (" + ex.Message + ")");
            }
            catch (InvalidOperationException ex)
            {
                throw Invalido("o texto não é um JSON válido (" + ex.Message + ")");
            }
            var obj = raiz as Dictionary<string, object>;
            if (obj == null) throw Invalido("a raiz deve ser um objeto");

            var def = new FaixaDef { Aba = TextoObrigatorio(obj, "aba", "raiz") };

            foreach (var item in Lista(obj, "paineis", "raiz"))
            {
                var nome = item as string;
                if (string.IsNullOrWhiteSpace(nome)) throw Invalido("cada item de \"paineis\" deve ser um texto não vazio");
                if (def.Paineis.Contains(nome)) throw Invalido("painel repetido: " + nome);
                def.Paineis.Add(nome);
            }
            if (def.Paineis.Count == 0) throw Invalido("\"paineis\" está vazio");

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var itens = Lista(obj, "botoes", "raiz");
            for (int i = 0; i < itens.Length; i++)
            {
                var onde = "botoes[" + i + "]";
                var b = itens[i] as Dictionary<string, object>;
                if (b == null) throw Invalido(onde + " deve ser um objeto");
                var botao = new BotaoDef
                {
                    Id = TextoObrigatorio(b, "id", onde),
                    Painel = TextoObrigatorio(b, "painel", onde),
                    Texto = TextoObrigatorio(b, "texto", onde),
                    Dica = TextoOpcional(b, "dica", onde),
                    Icone = TextoOpcional(b, "icone", onde),
                    Comando = TextoObrigatorio(b, "comando", onde),
                    Formato = TextoObrigatorio(b, "formato", onde),
                };
                if (botao.Formato != FormatoGrande && botao.Formato != FormatoPequeno)
                    throw Invalido(onde + ".formato deve ser \"grande\" ou \"pequeno\" (veio \"" + botao.Formato + "\")");
                if (!def.Paineis.Contains(botao.Painel))
                    throw Invalido(onde + ".painel \"" + botao.Painel + "\" não está em \"paineis\"");
                if (!ids.Add(botao.Id)) throw Invalido("id repetido: " + botao.Id);
                def.Botoes.Add(botao);
            }
            return def;
        }

        /// <summary>src/TrichesMEP.Hidro.Loader/faixa-padrao.json, embutido no loader na compilação (sem dicas).</summary>
        public static FaixaDef Padrao()
        {
            using (var fluxo = typeof(FaixaDef).Assembly.GetManifestResourceStream(RecursoEmbutido))
            {
                if (fluxo == null)
                    throw new InvalidOperationException("Recurso " + RecursoEmbutido + " ausente no TrichesMEP.Hidro.Loader.dll.");
                using (var leitor = new StreamReader(fluxo))
                    return DeTexto(leitor.ReadToEnd());
            }
        }

        /// <summary>
        /// faixa.json da versão ativa e a pasta Icons dela. Se a versão não puder ser lida, devolve Padrao(),
        /// a exceção em erro e pastaIcones null (ou a pasta Icons da versão, quando só o faixa.json falhou).
        /// </summary>
        public static FaixaDef DaVersao(VersaoAtiva versao, out string pastaIcones, out Exception erro)
        {
            pastaIcones = null;
            erro = null;
            try
            {
                var pasta = versao.PastaDaVersao(versao.LerNome());
                pastaIcones = Path.Combine(pasta, NomePastaIcones);
                return Ler(Path.Combine(pasta, ArquivoFaixa));
            }
            catch (Exception ex)
            {
                erro = ex;
                return Padrao();
            }
        }

        /// <summary>
        /// Botões do painel na ordem do arquivo: cada grande sozinho; pequenos consecutivos em pilhas de até 3.
        /// </summary>
        public List<List<BotaoDef>> Grupos(string painel)
        {
            var grupos = new List<List<BotaoDef>>();
            List<BotaoDef> pilha = null;
            foreach (var botao in Botoes.Where(b => b.Painel == painel))
            {
                if (botao.Formato == FormatoPequeno)
                {
                    if (pilha == null || pilha.Count == 3)
                    {
                        pilha = new List<BotaoDef>();
                        grupos.Add(pilha);
                    }
                    pilha.Add(botao);
                }
                else
                {
                    pilha = null;
                    grupos.Add(new List<BotaoDef> { botao });
                }
            }
            return grupos;
        }

        /// <summary>Comando do botão com este Id; sem botão, "TrichesMEP.Hidro.Comandos." + id.</summary>
        public string ComandoDe(string id)
        {
            var botao = Botoes.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));
            return botao != null ? botao.Comando : PrefixoComando + id;
        }

        static InvalidDataException Invalido(string detalhe)
        {
            return new InvalidDataException("faixa.json inválido: " + detalhe + ".");
        }

        static bool Tentar(Dictionary<string, object> obj, string chave, out object valor)
        {
            foreach (var par in obj)
            {
                if (string.Equals(par.Key, chave, StringComparison.OrdinalIgnoreCase))
                {
                    valor = par.Value;
                    return true;
                }
            }
            valor = null;
            return false;
        }

        static string TextoObrigatorio(Dictionary<string, object> obj, string chave, string onde)
        {
            object valor;
            var texto = Tentar(obj, chave, out valor) ? valor as string : null;
            if (string.IsNullOrWhiteSpace(texto)) throw Invalido(onde + "." + chave + " ausente ou vazio");
            return texto;
        }

        static string TextoOpcional(Dictionary<string, object> obj, string chave, string onde)
        {
            object valor;
            if (!Tentar(obj, chave, out valor) || valor == null) return "";
            var texto = valor as string;
            if (texto == null) throw Invalido(onde + "." + chave + " deve ser um texto");
            return texto;
        }

        static object[] Lista(Dictionary<string, object> obj, string chave, string onde)
        {
            object valor;
            var lista = Tentar(obj, chave, out valor) ? valor as object[] : null;
            if (lista == null) throw Invalido(onde + "." + chave + " ausente ou não é uma lista");
            return lista;
        }
    }
}
