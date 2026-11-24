using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O harness nativo (tests\nativo) alcança o produto por reflexão e é compilado sem referência a ele.
    /// tests\nativo\contrato-do-produto.txt declara o que ele alcança; estes testes prendem a lista aos dois lados.</summary>
    public sealed class ContratoDoHarnessTests
    {
        private const BindingFlags Todos = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string ForaDoProduto = "fora do produto", Frase = "frase", Chave = "chave";
        private static readonly string Nativo = Path.Combine(Repositorio.Raiz, "tests", "nativo");
        private static readonly Membro[] Contrato = LerContrato(Path.Combine(Nativo, "contrato-do-produto.txt"));
        private static readonly string Fontes = Juntar("*.cs"), Scripts = Juntar("*.ps1");

        private sealed class Membro
        {
            public string Assembly, Tipo, Especie, Nome, Linha;
        }

        [Fact]
        public void CadaMembroDoContratoExisteNoProdutoComoDeclarado()
        {
            var divergem = new List<string>();
            foreach (Membro m in Contrato.Where(m => m.Assembly != ForaDoProduto))
            {
                Type tipo = Repositorio.Produto(m.Assembly).GetType(m.Tipo, false);
                string[] noProduto = tipo == null ? new string[0] : NoProduto(tipo, m).ToArray();
                // O harness acha os métodos só pelo nome: com uma sobrecarga, GetMethod lança AmbiguousMatchException.
                if (!noProduto.Contains(m.Linha) || (m.Especie == "metodo" && noProduto.Length > 1))
                    divergem.Add(m.Tipo + "\n    contrato: " + m.Linha + string.Concat(noProduto.Select(l => "\n    produto:  " + l))
                        + (noProduto.Length == 0 ? "\n    produto:  (ausente)" : ""));
            }
            Assert.True(divergem.Count == 0, "O harness nativo alcança estes membros pelo nome e eles não estão mais no produto como o " +
                "contrato declara. Desfaça a mudança ou atualize tests\\nativo (fontes, scripts e contrato-do-produto.txt):\n"
                + string.Join("\n", divergem));
        }

        [Fact]
        public void TudoOQueOHarnessAlcancaEstaNoContrato()
        {
            var nomes = new HashSet<string>(Contrato.Where(m => m.Especie != Frase && m.Especie != Chave).Select(m => m.Nome)
                .Concat(Contrato.Select(m => m.Tipo)), StringComparer.Ordinal);
            string[] foraDoContrato = NomesAlcancados().Where(n => !nomes.Contains(n))
                .Concat(Capturas(Fontes, @"\.Contains\(""([^""\r\n]+)""\)").Where(f => !Declara(Frase, f)).Select(f => Frase + " " + f))
                .Concat(Capturas(Scripts, @"\.sessao\.(\w+)").Where(c => !Declara(Chave, c)).Select(c => Chave + " " + c))
                .ToArray();
            Assert.True(foraDoContrato.Length == 0, "tests\\nativo alcança no produto o que contrato-do-produto.txt não declara:\n"
                + string.Join("\n", foraDoContrato));
        }

        [Fact]
        public void ContratoNaoGuardaOQueOHarnessDeixouDeUsar()
        {
            string[] semUso = Contrato.Where(m => m.Especie != "construtor" && !Usa(m))
                .Select(m => m.Tipo + ": " + m.Linha).ToArray();
            Assert.True(semUso.Length == 0, "contrato-do-produto.txt declara o que tests\\nativo não cita mais:\n"
                + string.Join("\n", semUso));
        }

        // As linhas do contrato que descreveriam o membro como ele está hoje no produto.
        private static IEnumerable<string> NoProduto(Type tipo, Membro m)
        {
            switch (m.Especie)
            {
                case "campo":
                    FieldInfo campo = tipo.GetField(m.Nome, Todos | BindingFlags.DeclaredOnly);
                    return campo == null ? new string[0] : new[] { "campo " + Estatico(campo.IsStatic) + campo.Name + " : " + Nome(campo.FieldType) };
                case "propriedade":
                    PropertyInfo p = tipo.GetProperty(m.Nome, Todos | BindingFlags.DeclaredOnly);
                    return p == null ? new string[0]
                        : new[] { "propriedade " + Estatico((p.GetMethod ?? p.SetMethod).IsStatic) + p.Name + " : " + Nome(p.PropertyType) };
                case "metodo":
                    return tipo.GetMethods(Todos | BindingFlags.DeclaredOnly).Where(x => x.Name == m.Nome)
                        .Select(x => "metodo " + Estatico(x.IsStatic) + x.Name + Parametros(x) + " : " + Nome(x.ReturnType));
                case "construtor":
                    return tipo.GetConstructors(Todos & ~BindingFlags.Static).Select(x => "construtor" + Parametros(x));
                case "valor":
                    return tipo.IsEnum && Enum.GetNames(tipo).Contains(m.Nome) ? new[] { "valor " + m.Nome } : new string[0];
                case "constante":
                    FieldInfo constante = tipo.GetField(m.Nome, Todos | BindingFlags.DeclaredOnly);
                    return constante == null || !constante.IsLiteral ? new string[0]
                        : new[] { "constante " + constante.Name + " = " + constante.GetRawConstantValue() };
                case Frase:
                    return Literais(FonteDe(tipo)).Any(l => l.Contains(m.Nome)) ? new[] { m.Linha } : new string[0];
                case Chave:
                    return Retrato(tipo).Contains("[\"" + m.Nome + "\"]") ? new[] { m.Linha } : new string[0];
                default: throw new InvalidDataException("Espécie desconhecida no contrato: " + m.Linha);
            }
        }

        private static string Estatico(bool estatico) => estatico ? "estatico " : "";

        private static string Parametros(MethodBase metodo) =>
            "(" + string.Join(", ", metodo.GetParameters().Select(p => Nome(p.ParameterType) + " " + p.Name)) + ")";

        private static string Nome(Type tipo)
        {
            if (tipo.IsByRef) return Nome(tipo.GetElementType()) + "&";
            if (tipo.IsArray) return Nome(tipo.GetElementType()) + "[]";
            if (!tipo.IsGenericType) return tipo.Name;
            return tipo.Name.Substring(0, tipo.Name.IndexOf('`')) + "<" + string.Join(", ", tipo.GetGenericArguments().Select(Nome)) + ">";
        }

        // Frases e chaves são texto dentro do código: a conferência é no fonte do tipo, que leva o nome dele.
        private static string FonteDe(Type tipo)
        {
            string arquivo = (tipo.DeclaringType ?? tipo).Name + ".cs";
            string[] achados = Directory.GetFiles(Path.Combine(Repositorio.Raiz, "src"), arquivo, SearchOption.AllDirectories)
                .Where(f => !f.Contains("\\bin\\") && !f.Contains("\\obj\\")).ToArray();
            return achados.Length == 1 ? File.ReadAllText(achados[0]) : "";
        }

        // Comentários e literais de texto e de caractere, na ordem em que aparecem no fonte.
        private const string Trechos = @"//[^\r\n]*|/\*.*?\*/|@""(?:[^""]|"""")*""|""(?:[^""\\\r\n]|\\.)*""|'(?:[^'\\\r\n]|\\.)*'";

        // Os literais de texto do fonte, sem os comentários: só um literal chega à mensagem.
        private static IEnumerable<string> Literais(string fonte) => Regex.Matches(fonte, Trechos, RegexOptions.Singleline)
            .Cast<Match>().Select(m => m.Value).Where(v => v.StartsWith("\"", StringComparison.Ordinal) || v.StartsWith("@", StringComparison.Ordinal));

        // O retrato da sessão viva, que os scripts leem, sem os comentários; o retrato sem sessão, em Diagnostico, não conta.
        private static string Retrato(Type tipo)
        {
            Match retrato = Regex.Match(FonteDe(tipo), @"\bJObject Snapshot\(\)\s*=>\s*new JObject\s*\{(.*?)\};", RegexOptions.Singleline);
            if (!retrato.Success) throw new InvalidDataException("Snapshot() não encontrado no fonte de " + tipo.Name + ".");
            return Regex.Replace(retrato.Groups[1].Value, Trechos, t => t.Value.StartsWith("/", StringComparison.Ordinal) ? "" : t.Value,
                RegexOptions.Singleline);
        }

        private static bool Declara(string especie, string nome) => Contrato.Any(m => m.Especie == especie && m.Nome == nome);

        private static bool Usa(Membro m)
        {
            switch (m.Especie)
            {
                case Chave: return Scripts.Contains(".sessao." + m.Nome);
                case "constante": return Fontes.Contains("\"" + m.Linha.Substring(m.Linha.IndexOf(" = ", StringComparison.Ordinal) + 3) + "\"");
                default: return Fontes.Contains("\"" + m.Nome + "\"");
            }
        }

        // Nomes dados a GetType, GetField, GetMethod, GetProperty e aos auxiliares F, P e D do harness, diretos ou como
        // último argumento depois de outra chamada; os das listas de campos lidos em laço; e os valores de enum passados
        // por nome a Enum.Parse e a pedirAcao ou comparados como texto com Pendente(...) e acao.
        private static IEnumerable<string> NomesAlcancados()
        {
            var nomes = new SortedSet<string>(StringComparer.Ordinal);
            nomes.UnionWith(Capturas(Fontes, @"(?:\b[FPD]\(|\.Get(?:Field|Method|Property|Type)\()\s*(?:[^,""()\r\n]*,\s*)?""([^""\r\n]+)"""));
            foreach (string linha in Fontes.Split('\n').Where(l => Regex.IsMatch(l, @"\b[FP]\(")))
                nomes.UnionWith(Capturas(linha, @"\),\s*""(\w+)""\)"));
            foreach (Match lista in Regex.Matches(Fontes, @"(?:new\[\]|string\[\] nomes =) \{((?:\s*""_\w+"",?)+)\s*\}"))
                nomes.UnionWith(Capturas(lista.Groups[1].Value, @"""(_\w+)"""));
            nomes.UnionWith(Capturas(Fontes, @"\bEnum\.Parse\([^;\r\n]*?,\s*""(\w+)""\)"));
            nomes.UnionWith(Capturas(Fontes, @"(?:\bpedirAcao\(\s*|\bPendente\([^()\r\n]*\)\s*[!=]=\s*|\bacao\s*[!=]=\s*)""(\w+)"""));
            return nomes;
        }

        private static IEnumerable<string> Capturas(string texto, string padrao) =>
            Regex.Matches(texto, padrao).Cast<Match>().Select(m => m.Groups[1].Value).Distinct();

        private static string Juntar(string padrao) => string.Join("\n",
            Directory.GetFiles(Nativo, padrao).OrderBy(f => f, StringComparer.Ordinal).Select(File.ReadAllText));

        private static Membro[] LerContrato(string arquivo)
        {
            var membros = new List<Membro>();
            string assembly = null, tipo = null;
            foreach (string bruta in File.ReadAllLines(arquivo))
            {
                string linha = bruta.TrimEnd();
                if (linha.Length == 0 || linha.TrimStart().StartsWith("#", StringComparison.Ordinal)) continue;
                if (linha.StartsWith("[", StringComparison.Ordinal)) { assembly = linha.Trim('[', ']'); tipo = null; continue; }
                if (!char.IsWhiteSpace(linha[0])) { tipo = linha; continue; }
                string membro = linha.Trim();
                if (assembly == ForaDoProduto)
                {
                    membros.Add(new Membro { Assembly = assembly, Tipo = "", Especie = "", Nome = membro, Linha = membro });
                    continue;
                }
                Match m = Regex.Match(membro, @"^(campo|propriedade|metodo|valor|constante|chave) (?:estatico )?(\w+)|^(construtor)\(|^(frase) (.+)$");
                if (!m.Success) throw new InvalidDataException("Linha do contrato não reconhecida: " + linha);
                membros.Add(new Membro
                {
                    Assembly = assembly, Tipo = tipo, Linha = membro,
                    Especie = m.Groups[1].Value + m.Groups[3].Value + m.Groups[4].Value,
                    Nome = m.Groups[2].Value + m.Groups[5].Value
                });
            }
            return membros.ToArray();
        }
    }
}
