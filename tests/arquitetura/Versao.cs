using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

record Metodo(string Chave, int Linha, int Decisoes, int Linhas, SyntaxNode Corpo)
{
    internal bool Excede((int Decisoes, int Linhas) teto) =>
        Decisoes > Math.Max(Versao.MaxDecisoes, teto.Decisoes) || Linhas > Math.Max(Versao.MaxLinhas, teto.Linhas);
}

sealed class Versao
{
    internal const int MaxDecisoes = 25, MaxLinhas = 140;
    internal Dictionary<string, (int Decisoes, int Linhas)> Limites { get; } = new();
    internal List<Metodo> Metodos { get; } = new();
    private readonly List<SyntaxTree> _arvores = new();

    internal void Analisar(SyntaxTree arvore)
    {
        _arvores.Add(arvore);
        var raiz = arvore.GetRoot();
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
            var chave = $"{arvore.FilePath}#{tipo}.{nome}({parametros})";
            var linhas = m.GetLocation().GetLineSpan().EndLinePosition.Line + 2 - Linha(m);
            Metodos.Add(new(chave, Linha(m), m.DescendantNodes().Count(Decisao), linhas, m.Body ?? (SyntaxNode)m.ExpressionBody!));
        }
    }

    static string NormalizarTipo(string texto) => Regex.Replace(Regex.Replace(texto, @"\s+", " ").Trim(), @" ?([^\w]) ?", "$1");
    static int Linha(SyntaxNode no) => no.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
    static bool Decisao(SyntaxNode no) => no.Kind() is
        SyntaxKind.IfStatement or SyntaxKind.ConditionalExpression or SyntaxKind.CatchClause
        or SyntaxKind.ForStatement or SyntaxKind.ForEachStatement or SyntaxKind.ForEachVariableStatement
        or SyntaxKind.WhileStatement or SyntaxKind.DoStatement or SyntaxKind.CaseSwitchLabel
        or SyntaxKind.CasePatternSwitchLabel or SyntaxKind.SwitchExpressionArm
        or SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression;

    internal string Comparar(Versao anterior, List<string> problemas)
    {
        foreach (var (chave, teto) in Limites)
        {
            if (!anterior.Limites.TryGetValue(chave, out var antigo) ||
                teto.Decisoes > antigo.Decisoes || teto.Linhas > antigo.Linhas)
                problemas.Add($"limites.tsv cria ou amplia uma exceção para {chave}.");
        }

        var anteriores = anterior.Metodos.ToLookup(m => m.Chave);
        foreach (var m in Metodos.Where(m => m.Excede(default)))
        {
            if (m.Excede(Limites.GetValueOrDefault(m.Chave))) continue; // já reprovado pelo limite absoluto
            var medidas = anteriores[m.Chave];
            if (medidas.Any(a => !m.Excede((a.Decisoes, a.Linhas)))) continue;
            var antes = medidas.Any() ? string.Join(" ou ", medidas.Select(a => $"{a.Decisoes}/{a.Linhas}")) : "ausente";
            problemas.Add($"Excesso novo ou ampliado em {m.Chave} (decisões/linhas de {antes} para {m.Decisoes}/{m.Linhas}).");
        }

        var copias = ConferirCopias(anterior, problemas);
        var ciclos = ConferirCiclos(anterior, problemas);
        return $"Cópias adicionais de corpos de métodos = {copias}. Novas dependências em ciclos = {ciclos}.";
    }

    private int ConferirCopias(Versao anterior, List<string> problemas)
    {
        var antes = anterior.Corpos();
        var total = 0;
        foreach (var grupo in Corpos())
        {
            var aumento = grupo.Count() - Math.Max(1, antes[grupo.Key].Count());
            if (aumento <= 0) continue;
            total += aumento;
            problemas.Add("Duplicação de lógica em " + string.Join(" e ", grupo.Select(m => $"{m.Chave} (linha {m.Linha})")));
        }
        return total;
    }

    private const int MinimoDeTokens = 80;

    private ILookup<string, Metodo> Corpos() => Metodos
        .Where(m => m.Corpo.DescendantTokens().Skip(MinimoDeTokens - 1).Any())
        .ToLookup(m => string.Join('\0', m.Corpo.DescendantTokens().Select(t => t.Text)));

    private int ConferirCiclos(Versao anterior, List<string> problemas)
    {
        var antes = anterior.Dependencias();
        var agora = Dependencias();
        var destinos = agora.Keys.ToLookup(d => d.Origem, d => d.Destino);
        var total = 0;
        foreach (var (origem, destino) in agora.Keys.Except(antes.Keys))
        {
            var caminho = Volta(destinos, destino, origem);
            if (caminho == null) continue;
            total++;
            problemas.Add($"Ciclo em {agora[(origem, destino)]} por {origem} → {caminho}.");
        }
        return total;
    }

    private Dictionary<(string Origem, string Destino), string> Dependencias()
    {
        var referencias = new Dictionary<(string, string), string>();
        // Só símbolos resolvidos nas próprias fontes. A estação de CI não tem as DLLs licenciadas do Revit.
        var compilacao = CSharpCompilation.Create("Hidro", _arvores, new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) });
        foreach (var arvore in _arvores)
        {
            var modelo = compilacao.GetSemanticModel(arvore);
            foreach (var ns in arvore.GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
            {
                var origem = modelo.GetDeclaredSymbol(ns)!.ToDisplayString();
                var nos = ns.DescendantNodes(n => n == ns || n is not (UsingDirectiveSyntax or BaseNamespaceDeclarationSyntax));
                foreach (var uso in nos.OfType<SimpleNameSyntax>())
                {
                    var simbolo = modelo.GetSymbolInfo(uso).Symbol;
                    if (simbolo is null or INamespaceSymbol || !simbolo.Locations.Any(l => l.IsInSource)) continue;
                    var destino = simbolo.ContainingNamespace?.ToDisplayString();
                    if (destino != null && origem != destino)
                        referencias.TryAdd((origem, destino), $"{arvore.FilePath}:{Linha(uso)}");
                }
            }
        }
        return referencias;
    }

    private static string? Volta(ILookup<string, string> grafo, string inicio, string fim)
    {
        var fila = new Queue<string>();
        var caminhos = new Dictionary<string, string> { [inicio] = inicio };
        fila.Enqueue(inicio);
        while (fila.TryDequeue(out var atual))
        {
            if (atual == fim) return caminhos[atual];
            foreach (var proximo in grafo[atual])
                if (caminhos.TryAdd(proximo, caminhos[atual] + " → " + proximo))
                    fila.Enqueue(proximo);
        }
        return null;
    }
}
