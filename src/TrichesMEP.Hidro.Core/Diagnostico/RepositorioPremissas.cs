using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Core.Diagnostico
{
    /// <summary>Identidade externa por arquivo e documento. Não associa cópias pela central ou pelo título.</summary>
    public sealed class IdentidadeModelo
    {
        IdentidadeModelo() { }
        public bool Persistente { get; private set; }
        public string Caminho { get; private set; }
        public string UniqueId { get; private set; }
        public string Chave { get; private set; }
        public string Motivo { get; private set; }

        public static IdentidadeModelo Criar(string caminho, string uniqueId, bool destacado = false)
        {
            var modelo = new IdentidadeModelo { Caminho = caminho ?? "", UniqueId = uniqueId ?? "" };
            if (destacado)
                modelo.Motivo = "Modelo destacado: premissas temporárias, sem associação ao arquivo de origem.";
            else if (string.IsNullOrWhiteSpace(uniqueId))
                modelo.Motivo = "Identidade do documento indisponível: premissas temporárias.";
            else
            {
                string normalizado = NormalizarCaminho(caminho);
                if (normalizado == null)
                    modelo.Motivo = "Modelo sem caminho local ou UNC válido: premissas temporárias; o RVT não será salvo pelo diagnóstico.";
                else
                {
                    modelo.Caminho = normalizado;
                    using (var sha = SHA256.Create())
                        modelo.Chave = BitConverter.ToString(sha.ComputeHash(
                            Encoding.UTF8.GetBytes(normalizado + "\n" + uniqueId))).Replace("-", "").ToLowerInvariant();
                    modelo.Persistente = true;
                }
            }
            return modelo;
        }

        static string NormalizarCaminho(string caminho)
        {
            if (string.IsNullOrWhiteSpace(caminho)) return null;
            string valor = caminho.Replace('/', '\\');
            bool local = valor.Length >= 3 && ((valor[0] >= 'A' && valor[0] <= 'Z') || (valor[0] >= 'a' && valor[0] <= 'z'))
                && valor[1] == ':' && valor[2] == '\\';
            bool unc = valor.StartsWith(@"\\", StringComparison.Ordinal)
                && !valor.StartsWith(@"\\?\", StringComparison.Ordinal) && !valor.StartsWith(@"\\.\", StringComparison.Ordinal);
            if (!local && !unc) return null;
            string[] partes = valor.Substring(local ? 3 : 2).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < (local ? 1 : 3)) return null;
            foreach (string parte in partes)
            {
                if (parte == "." || parte == "..") continue;
                if (parte.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                    || parte.EndsWith(".", StringComparison.Ordinal) || parte.EndsWith(" ", StringComparison.Ordinal))
                    return null;
            }
            try
            {
                string completo = Path.GetFullPath(valor);
                if (string.IsNullOrEmpty(Path.GetFileName(completo))
                    || string.Equals(completo.TrimEnd('\\'), Path.GetPathRoot(completo).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    return null;
                return completo.ToUpperInvariant();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return null;
            }
        }
    }

    public sealed class LeituraPremissas
    {
        public PremissasDiagnostico Premissas { get; set; } = new PremissasDiagnostico();
        public bool PodeSalvar { get; set; }
        public bool Carregada { get; set; }
        public string Aviso { get; set; }
    }

    /// <summary>Um JSON por identidade; leitura nunca cria, corrige ou renomeia arquivos.</summary>
    public sealed class RepositorioPremissas
    {
        const int VersaoFormato = 1;
        const string CampoVersao = "versao", CampoIdentidade = "identidade", CampoCaminho = "caminho",
            CampoUniqueId = "uniqueId", CampoChave = "chave", CampoPremissas = "premissas";

        readonly string _pastaRaiz;

        public RepositorioPremissas(string pastaRaiz)
        {
            if (string.IsNullOrWhiteSpace(pastaRaiz)) throw new ArgumentException("Informe a pasta das premissas.", nameof(pastaRaiz));
            _pastaRaiz = pastaRaiz;
        }

        public LeituraPremissas Ler(IdentidadeModelo modelo)
        {
            if (modelo == null) throw new ArgumentNullException(nameof(modelo));
            if (!modelo.Persistente) return new LeituraPremissas { Aviso = modelo.Motivo };
            string caminho = Arquivo(modelo);
            try
            {
                if (Directory.Exists(caminho))
                    return Bloqueada("O caminho das premissas é uma pasta. Nenhum arquivo foi alterado.");
                if (!File.Exists(caminho)) return new LeituraPremissas { PodeSalvar = true };
                var premissas = LerValidado(caminho, modelo);
                bool somenteLeitura = (File.GetAttributes(caminho) & FileAttributes.ReadOnly) != 0;
                return new LeituraPremissas
                {
                    Premissas = premissas, Carregada = true, PodeSalvar = !somenteLeitura,
                    Aviso = somenteLeitura ? "O arquivo de premissas está marcado como somente leitura e foi preservado." : null
                };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                || ex is JsonException || ex is InvalidOperationException || ex is ArgumentException || ex is OverflowException)
            {
                return Bloqueada("Não foi possível carregar as premissas: " + ex.Message + " O arquivo foi preservado.");
            }
        }

        public void Salvar(IdentidadeModelo modelo, PremissasDiagnostico premissas)
        {
            if (modelo == null) throw new ArgumentNullException(nameof(modelo));
            if (premissas == null) throw new ArgumentNullException(nameof(premissas));
            if (!modelo.Persistente) throw new InvalidOperationException(modelo.Motivo);
            var erros = premissas.Validar();
            if (erros.Count > 0) throw new ArgumentException(string.Join(" ", erros), nameof(premissas));
            // Revalida imediatamente antes da gravação: a leitura feita ao abrir a janela pode estar desatualizada.
            var leitura = Ler(modelo);
            if (!leitura.PodeSalvar) throw new InvalidOperationException(leitura.Aviso);
            var envelope = new JObject
            {
                [CampoVersao] = VersaoFormato,
                [CampoIdentidade] = new JObject
                {
                    [CampoCaminho] = modelo.Caminho, [CampoUniqueId] = modelo.UniqueId, [CampoChave] = modelo.Chave
                },
                [CampoPremissas] = JObject.FromObject(premissas)
            };
            JsonArquivo.GravarAtomico(Arquivo(modelo), envelope);
        }

        string Arquivo(IdentidadeModelo modelo) => Path.Combine(_pastaRaiz, modelo.Chave + ".json");
        static LeituraPremissas Bloqueada(string aviso) => new LeituraPremissas { Aviso = aviso };

        static PremissasDiagnostico LerValidado(string caminho, IdentidadeModelo modelo)
        {
            var envelope = JsonArquivo.Ler(caminho) as JObject;
            if (envelope == null || envelope[CampoVersao]?.Type != JTokenType.Integer || (long)envelope[CampoVersao] != VersaoFormato)
                throw new InvalidOperationException("Formato ou versão de premissas incompatível.");
            var identidade = envelope[CampoIdentidade] as JObject;
            if (identidade == null || !TextoIgual(identidade[CampoCaminho], modelo.Caminho)
                || !TextoIgual(identidade[CampoUniqueId], modelo.UniqueId) || !TextoIgual(identidade[CampoChave], modelo.Chave))
                throw new InvalidOperationException("A identidade do arquivo não corresponde ao modelo aberto.");
            var dados = envelope[CampoPremissas] as JObject;
            // Conversões JSON permissivas não podem transformar texto ou número em uma escolha válida.
            if (dados == null
                || dados[nameof(PremissasDiagnostico.Padrao)]?.Type != JTokenType.Integer
                || dados[nameof(PremissasDiagnostico.AguaQuente)]?.Type != JTokenType.Integer
                || !TipoOuNulo(dados[nameof(PremissasDiagnostico.MaterialAF)], JTokenType.String)
                || !TipoOuNulo(dados[nameof(PremissasDiagnostico.MaterialAQ)], JTokenType.String)
                || !TipoOuNulo(dados[nameof(PremissasDiagnostico.Recirculacao)], JTokenType.Boolean))
                throw new InvalidOperationException("Campos ausentes ou tipos incompatíveis na ficha de premissas.");
            var premissas = dados.ToObject<PremissasDiagnostico>();
            var erros = premissas.Validar();
            if (erros.Count > 0) throw new InvalidOperationException(string.Join(" ", erros));
            return premissas;
        }

        static bool TextoIgual(JToken token, string esperado) =>
            token?.Type == JTokenType.String && string.Equals((string)token, esperado, StringComparison.Ordinal);
        static bool TipoOuNulo(JToken token, JTokenType tipo) => token != null && (token.Type == tipo || token.Type == JTokenType.Null);
    }
}
