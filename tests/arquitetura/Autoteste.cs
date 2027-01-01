using Microsoft.CodeAnalysis.CSharp;

static class Autoteste
{
    internal static void Executar()
    {
        var ida = "namespace A { class X { B.Y y; } } namespace B { class Y { C.Z z; } } ";
        var livre = ida + "namespace C { using A; class Z {} }";
        var ciclo = ida + "namespace C { using Volta = A.X; class Z { Volta x; } }";
        Conferir(livre, ciclo, "Ciclo em");
        Conferir(livre, ida + "namespace C { class Z { global::A.X x; } }", "Ciclo em");
        Conferir(ciclo, ciclo);
        Conferir(ciclo, livre);
        Conferir(livre, livre.Replace("using A;", "using A; using B;"));

        var conta = "int x = 0;" + string.Concat(Enumerable.Repeat("x += 42;", 20));
        string Classe(int n) => "namespace A { class X {" +
            string.Concat(Enumerable.Range(1, n).Select(i => $"void F{i}() {{ /* {i} */ {conta} }}")) + "} }";
        Conferir(Classe(1), Classe(2), "Duplicação");
        Conferir(Classe(2), Classe(2));
        Conferir(Classe(2), Classe(3), "Duplicação");
        Conferir(Classe(2), Classe(1));
        Conferir("class X {}", "class X { int A() => 1; int B() => 1; }");
        Conferir(Classe(1), Classe(1) + Classe(1).Replace("class X", "class Y").Replace("42", "43"));

        string Metodo(int n) => "namespace A { class X { void Calcular() {" +
            string.Concat(Enumerable.Repeat("if (true) return;", n)) + "} } }";
        Conferir(Metodo(27), Metodo(28), "Excesso");
        Conferir(Metodo(26), Metodo(25));
        Conferir(Metodo(25), Metodo(26), "Excesso");
        Conferir(Metodo(25), Metodo(25) + new string('\n', 141));
        Conferir(Metodo(25), Metodo(25).Replace("return;", "return;\n\n\n\n\n\n"), "Excesso");
        Conferir(Metodo(26), Metodo(26), "limites.tsv", 29, 30);
        Conferir(Metodo(25), Metodo(25), "limites.tsv", 0, 26);
        Conferir(Metodo(26), Metodo(26), null, 29, 26);
        Console.WriteLine("Autoteste de arquitetura incremental aprovado.");
    }

    private static void Conferir(string antes, string depois, string? erro = null, int tetoAntes = 30, int tetoDepois = 30)
    {
        var problemas = new List<string>();
        Fonte(depois, tetoDepois).Comparar(Fonte(antes, tetoAntes), problemas);
        if (erro == null ? problemas.Count != 0 : problemas.Count != 1 || !problemas[0].StartsWith(erro, StringComparison.Ordinal))
            throw new InvalidOperationException($"Esperado {erro ?? "sem erro"}. Obtido [{string.Join(", ", problemas)}].");
    }

    private static Versao Fonte(string fonte, int teto)
    {
        var versao = new Versao();
        versao.Analisar(CSharpSyntaxTree.ParseText(fonte, path: "Exemplo.cs"));
        if (teto > 0) versao.Limites["Exemplo.cs#X.Calcular()"] = (teto, 180);
        return versao;
    }
}
