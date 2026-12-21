using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

const int maxDecisoes = 25, maxLinhas = 140;
const string hidro = "TrichesMEP.Hidro";
const string saida = ".local/arquitetura";
const string referencia = "tests/arquitetura/limites.tsv";
var problemas = new List<string>();
var metodos = new List<Metodo>();
var limites = File.ReadLines(referencia).Skip(1).Select(l => l.Split('\t'))
    .ToDictionary(c => c[0], c => (Decisoes: int.Parse(c[1]), Linhas: int.Parse(c[2])));

foreach (var projeto in new[] { hidro, hidro + ".Core", hidro + ".Loader" })
{
    var pasta = Path.Combine("src", projeto);
    VerificarReferencias(projeto, pasta);
    var arquivos = Directory.EnumerateFiles(pasta, "*.cs", SearchOption.AllDirectories)
        .Select(p => p.Replace('\\', '/')).Where(p => !p.Contains("/obj/") && !p.Contains("/bin/")).Order().ToArray();
    if (arquivos.Length == 0) problemas.Add($"Projeto sem fontes: {projeto}");
    foreach (var arquivo in arquivos) Analisar(projeto, arquivo);
}

var excessos = metodos.Where(m => m.Decisoes > maxDecisoes || m.Linhas > maxLinhas).OrderBy(m => m.Chave, StringComparer.Ordinal).ToList();
Directory.CreateDirectory(saida);
File.WriteAllLines($"{saida}/medidas.tsv", excessos.Select(m => $"{m.Chave}\t{m.Decisoes}\t{m.Linhas}").Prepend("Método\tDecisões\tLinhas"));
foreach (var m in excessos)
{
    var teto = limites.GetValueOrDefault(m.Chave);
    if (m.Decisoes > Math.Max(maxDecisoes, teto.Decisoes) || m.Linhas > Math.Max(maxLinhas, teto.Linhas))
        problemas.Add($"{m.Chave} excedeu o limite com {m.Decisoes} decisões e {m.Linhas} linhas.");
}
var resumo = new List<string> {
    "## Revisão de arquitetura do Hidro", "",
    $"{metodos.Count} métodos e construtores. {excessos.Count} acima de {maxDecisoes} decisões ou {maxLinhas} linhas. {problemas.Count} violações.", "",
    "| Métodos com mais decisões | Arquivo | Decisões | Linhas |", "|---|---|---:|---:|"
};
foreach (var m in metodos.OrderByDescending(m => m.Decisoes).ThenByDescending(m => m.Linhas).Take(12))
{
    var partes = m.Chave.Split('#');
    resumo.Add($"| `{partes[1].Split('(')[0]}` | `{Path.GetFileName(partes[0])}:{m.Linha}` | {m.Decisoes} | {m.Linhas} |");
}
resumo.Add("");
resumo.AddRange(problemas.Select(p => "- " + p));
File.WriteAllLines($"{saida}/resumo.md", resumo);
Console.WriteLine(string.Join(Environment.NewLine, resumo));
return problemas.Count == 0 ? 0 : 1;

void VerificarReferencias(string projeto, string pasta)
{
    var xml = XDocument.Load(Path.Combine(pasta, projeto + ".csproj"));
    foreach (var item in xml.Descendants().Where(x => x.Name.LocalName is "ProjectReference" or "Reference" or "PackageReference"))
    {
        var nome = ((string?)item.Attribute("Include") ?? "").Replace('\\', '/').Split('/').Last().Split(',')[0];
        var proibida = item.Name.LocalName == "ProjectReference"
            ? projeto != hidro || nome != hidro + ".Core.csproj"
            : Proibido(projeto, nome) || (projeto == hidro + ".Core" && nome is
                "RevitAPI" or "RevitAPIUI" or "AdWindows" or "PresentationCore"
                or "PresentationFramework" or "WindowsBase" or "System.Xaml");
        if (proibida) problemas.Add($"{projeto}.csproj referencia {nome}");
    }
}

void Analisar(string projeto, string arquivo)
{
    var arvore = CSharpSyntaxTree.ParseText(File.ReadAllText(arquivo), path: arquivo);
    problemas.AddRange(arvore.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()));
    var raiz = arvore.GetRoot();
    foreach (var uso in raiz.DescendantNodes().OfType<UsingDirectiveSyntax>())
    {
        var nome = uso.Name?.ToString().Replace("global::", "") ?? "";
        if (Proibido(projeto, nome) || arquivo.Contains("/Revit/") && Prefixo(nome, hidro + ".Comandos"))
            problemas.Add($"{arquivo}:{Linha(uso)} importa {nome}");
    }

    foreach (var m in raiz.DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
    {
        var nome = m switch
        {
            MethodDeclarationSyntax metodo => metodo.Identifier.Text,
            ConstructorDeclarationSyntax ctor => ctor.Identifier.Text,
            _ => null
        };
        if (nome == null || m.Body == null && m.ExpressionBody == null) continue;
        var tipo = string.Join(".", m.Ancestors().OfType<TypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.Text));
        var parametros = string.Join(",", m.ParameterList.Parameters.Select(p => NormalizarTipo(p.Type?.ToString() ?? "")));
        var chave = $"{arquivo}#{tipo}.{nome}({parametros})";
        var linhas = m.GetLocation().GetLineSpan().EndLinePosition.Line + 2 - Linha(m);
        metodos.Add(new(chave, Linha(m), m.DescendantNodes().Count(Decisao), linhas));
    }
}

static string NormalizarTipo(string texto) => Regex.Replace(Regex.Replace(texto, @"\s+", " ").Trim(), @" ?([^\w]) ?", "$1");
static bool Prefixo(string nome, string prefixo) => nome == prefixo || nome.StartsWith(prefixo + ".", StringComparison.Ordinal);
static bool Proibido(string projeto, string nome) => projeto switch
{
    hidro + ".Core" => Prefixo(nome, "Autodesk") || Prefixo(nome, "System.Windows") || Prefixo(nome, "Microsoft.Web.WebView2")
        || Prefixo(nome, hidro) && !Prefixo(nome, projeto),
    hidro + ".Loader" => Prefixo(nome, hidro) && !Prefixo(nome, projeto),
    _ => Prefixo(nome, hidro + ".Loader")
};
static int Linha(SyntaxNode no) => no.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
static bool Decisao(SyntaxNode no) => no.Kind() is
    SyntaxKind.IfStatement or SyntaxKind.ConditionalExpression or SyntaxKind.CatchClause
    or SyntaxKind.ForStatement or SyntaxKind.ForEachStatement or SyntaxKind.ForEachVariableStatement
    or SyntaxKind.WhileStatement or SyntaxKind.DoStatement or SyntaxKind.CaseSwitchLabel
    or SyntaxKind.CasePatternSwitchLabel or SyntaxKind.SwitchExpressionArm
    or SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression;

record Metodo(string Chave, int Linha, int Decisoes, int Linhas);
