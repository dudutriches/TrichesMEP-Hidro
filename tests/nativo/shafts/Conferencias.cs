using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Shafts;

// O lido contra o esperado, que sai sempre da medida do cenário. Cada conferência é uma linha do recibo.
internal static partial class Ensaio
{
    private const double ToleranciaMm = 1;

    private static void Perto(double lidoMm, double esperadoMm, string medida)
    {
        Conferir(Math.Abs(lidoMm - esperadoMm) <= ToleranciaMm, Numero(lidoMm), Numero(esperadoMm), medida);
    }

    private static void Entre(double lido, double minimo, double maximo, string medida)
    {
        Conferir(lido >= minimo && lido <= maximo, Numero(lido), "de " + Numero(minimo) + " a " + Numero(maximo), medida);
    }

    private static void Igual(object lido, object esperado, string medida)
    {
        Conferir(Equals(lido, esperado), lido.ToString(), esperado.ToString(), medida);
    }

    /// <summary>O que a peça é, em quantos prismas saiu e de onde até onde eles vão, juntos.</summary>
    private static void Peca(IReadOnlyList<Prisma> lidos, CategoriaDoPrisma categoria, int quantos, Caixa esperada,
        string medida)
    {
        Caixa lida = lidos.Count == 0 ? null : Caixa.De(lidos);
        Conferir(lidos.Count == quantos && lidos.All(p => p.Categoria == categoria) && lida.Coincide(esperada),
            lida == null ? "nada"
                : lidos.Count + " " + string.Join(" e ", lidos.Select(p => p.Categoria).Distinct()) + ", " + lida,
            quantos + " " + categoria + ", " + esperada, medida);
    }

    /// <summary>Com que categorias a peça entrou, na ordem das referências, que é a de PavimentoLido (Laje vem antes de Piso),
    /// com cada prisma no lugar em que o cenário a pôs.</summary>
    private static void Entrou(Leitura lida, ElementId id, Caixa onde, string medida, params CategoriaDoPrisma[] categorias)
    {
        IReadOnlyList<Prisma> prismas = lida.Do(id);
        Conferir(prismas.Select(p => p.Categoria).SequenceEqual(categorias) &&
            prismas.All(p => Caixa.De(new[] { p }).Coincide(onde)),
            prismas.Count == 0 ? "nada" : string.Join(" e ", prismas.Select(p => p.Categoria + " em " + Caixa.De(new[] { p }))),
            string.Join(" e ", categorias) + " em " + onde, medida);
    }

    private static void MesmaCaixa(Caixa lida, Caixa esperada, string medida)
    {
        Conferir(lida.Coincide(esperada), lida.ToString(), esperada.ToString(), medida);
    }

    private static void SemNotas(Leitura lida)
    {
        SemTextos(lida.Pendencias, "pendências");
        SemTextos(lida.Avisos, "avisos");
    }

    private static void SemTextos(IReadOnlyList<string> textos, string medida)
    {
        Conferir(textos.Count == 0, string.Join(" | ", textos), "nada", medida);
    }

    private static void UmTexto(IReadOnlyList<string> textos, string trecho, string medida)
    {
        Conferir(textos.Count == 1 && textos[0].Contains(trecho), string.Join(" | ", textos), "um texto com " + trecho,
            medida);
    }

    /// <summary>Um texto só, deste assunto, com a quantidade e o id de cada elemento. A ordem dos ids é a da busca do Revit, que
    /// não está documentada.</summary>
    private static void UmaNota(IReadOnlyList<string> textos, string assunto, IReadOnlyList<ElementId> ids, string medida)
    {
        string quantos = ": " + ids.Count + " (id ";
        Conferir(textos.Count == 1 && textos[0].Contains(assunto) && textos[0].Contains(quantos) &&
            ids.All(id => Regex.IsMatch(textos[0], @"\b" + id + @"\b")), string.Join(" | ", textos),
            "um texto com " + assunto + quantos + string.Join(", ", ids) + ")", medida);
    }

    /// <summary>Uma linha do recibo. A medida errada reprova o caso, que continua: as outras também contam o que houve.</summary>
    private static void Conferir(bool certa, string lido, string esperado, string medida)
    {
        _conferencias.Add(new { medida, esperado, lido, certa });
        if (!certa) Falhas.Add(_caso + ": " + medida + ": lido " + lido + "; esperado " + esperado + ".");
    }

    private static string Numero(double valor) { return valor.ToString("0.##", CultureInfo.InvariantCulture); }

    private static void Exigir(bool condicao, string mensagem) { if (!condicao) throw new InvalidOperationException(mensagem); }
}
