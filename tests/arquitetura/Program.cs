using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Versao;

const string hidro = "TrichesMEP.Hidro";
const string saida = ".local/arquitetura";
const string referencia = "tests/arquitetura/limites.tsv";
if (args is ["--autoteste"])
{
    Autoteste.Executar();
    return 0;
}
if (args.Length != 0 && (args is not ["--base", _] || string.IsNullOrWhiteSpace(args[1])))
{
    Console.Error.WriteLine("Uso: dotnet run --project tests/arquitetura -c Release -- [--base <raiz> | --autoteste]");
    return 2;
}

var problemas = new List<string>();
var atual = Ler("");
var metodos = atual.Metodos;
var excessos = metodos.Where(m => m.Excede(default)).OrderBy(m => m.Chave, StringComparer.Ordinal).ToList();
Directory.CreateDirectory(saida);
File.WriteAllLines($"{saida}/medidas.tsv", excessos.Select(m => $"{m.Chave}\t{m.Decisoes}\t{m.Linhas}").Prepend("Método\tDecisões\tLinhas"));
foreach (var m in excessos)
{
    var teto = atual.Limites.GetValueOrDefault(m.Chave);
    if (m.Excede(teto))
        problemas.Add($"{m.Chave} excedeu o limite com {m.Decisoes} decisões e {m.Linhas} linhas.");
}
var comparacao = args.Length == 0 ? null : atual.Comparar(Ler(args[1]), problemas);
var resumo = new List<string> {
    "## Revisão de arquitetura do Hidro", "",
    $"{metodos.Count} métodos e construtores. {excessos.Count} acima de {MaxDecisoes} decisões ou {MaxLinhas} linhas. {problemas.Count} violações.", "",
    "| Métodos com mais decisões | Arquivo | Decisões | Linhas |", "|---|---|---:|---:|"
};
foreach (var m in metodos.OrderByDescending(m => m.Decisoes).ThenByDescending(m => m.Linhas).Take(12))
{
    var partes = m.Chave.Split('#');
    resumo.Add($"| `{partes[1].Split('(')[0]}` | `{Path.GetFileName(partes[0])}:{m.Linha}` | {m.Decisoes} | {m.Linhas} |");
}
if (comparacao != null) resumo.AddRange(new[] { "", comparacao });
resumo.Add("");
resumo.AddRange(problemas.Select(p => "- " + p));
File.WriteAllLines($"{saida}/resumo.md", resumo);
Console.WriteLine(string.Join(Environment.NewLine, resumo));
return problemas.Count == 0 ? 0 : 1;

Versao Ler(string raiz)
{
    var versao = new Versao();
    foreach (var linha in File.ReadLines(Path.Combine(raiz, referencia)).Skip(1))
    {
        var c = linha.Split('\t');
        versao.Limites.Add(c[0], (int.Parse(c[1]), int.Parse(c[2])));
    }
    foreach (var projeto in new[] { hidro, hidro + ".Core", hidro + ".Loader" })
    {
        var pasta = Path.Combine(raiz, "src", projeto);
        if (raiz == "") VerificarReferencias(projeto, pasta);
        var arquivos = Directory.EnumerateFiles(pasta, "*.cs", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(pasta, p).Replace('\\', '/'))
            .Where(p => !p.Split('/').Any(d => d is "obj" or "bin")).Order().ToArray();
        if (arquivos.Length == 0) problemas.Add($"Projeto sem fontes: {projeto}");
        foreach (var arquivo in arquivos)
        {
            var arvore = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(pasta, arquivo)), path: $"src/{projeto}/{arquivo}");
            problemas.AddRange(arvore.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()));
            if (raiz == "") VerificarUsos(projeto, arvore);
            versao.Analisar(arvore);
        }
    }
    return versao;
}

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

void VerificarUsos(string projeto, SyntaxTree arvore)
{
    var arquivo = arvore.FilePath;
    var raiz = arvore.GetRoot();
    foreach (var uso in raiz.DescendantNodes().OfType<UsingDirectiveSyntax>())
    {
        var nome = uso.Name?.ToString().Replace("global::", "") ?? "";
        if (Proibido(projeto, nome) || arquivo.Contains("/Revit/") && Prefixo(nome, hidro + ".Comandos"))
            problemas.Add($"{arquivo}:{uso.GetLocation().GetLineSpan().StartLinePosition.Line + 1} importa {nome}");
    }
}

static bool Prefixo(string nome, string prefixo) => nome == prefixo || nome.StartsWith(prefixo + ".", StringComparison.Ordinal);
static bool Proibido(string projeto, string nome) => projeto switch
{
    hidro + ".Core" => Prefixo(nome, "Autodesk") || Prefixo(nome, "System.Windows") || Prefixo(nome, "Microsoft.Web.WebView2")
        || Prefixo(nome, hidro) && !Prefixo(nome, projeto),
    hidro + ".Loader" => Prefixo(nome, hidro) && !Prefixo(nome, projeto),
    _ => Prefixo(nome, hidro + ".Loader")
};
