using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;

// Os casos do que é estrutura: a laje certa e a suposta, a parede que não diz, a escada e o que só sai em aviso.
internal static partial class Ensaio
{
    private const string ParedesCaladas = "paredes que não dizem se são estruturais, lidas como leves";

    private static void PisoCalado(Document doc)
    {
        Andar andar = CriarAndar(doc);
        var fino = new Caixa(0, 2000, 0, 2000, AcimaMm - 69, AcimaMm);
        var grosso = new Caixa(3000, 5000, 0, 2000, AcimaMm - 70, AcimaMm);
        ElementId doFino = null, doGrosso = null;
        Montar(doc, delegate
        {
            doFino = Forma(doc, "piso de 69 mm", BuiltInCategory.OST_Floors, fino.Corpo()).Id;
            doGrosso = Forma(doc, "piso de 70 mm", BuiltInCategory.OST_Floors, grosso.Corpo()).Id;
        });
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        Entrou(lida, doFino, fino, "piso de 69 mm", CategoriaDoPrisma.Piso);
        Entrou(lida, doGrosso, grosso, "piso de 70 mm", CategoriaDoPrisma.LajeSuposta, CategoriaDoPrisma.Piso);
        SemNotas(lida);
    }

    private static void ParedeCalada(Document doc)
    {
        Andar andar = CriarAndar(doc);
        var caixas = new[] { new Caixa(0, 5000, 0, 150, NivelMm, AcimaMm), new Caixa(0, 5000, 3000, 3150, NivelMm, AcimaMm) };
        List<ElementId> ids = null;
        Montar(doc, delegate
        {
            ids = caixas.Select(caixa => Forma(doc, "parede", BuiltInCategory.OST_Walls, caixa.Corpo()).Id).ToList();
        });
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        for (int i = 0; i < ids.Count; i++) Entrou(lida, ids[i], caixas[i], "parede " + ids[i], CategoriaDoPrisma.ParedeLeve);
        UmaNota(lida.Pendencias, ParedesCaladas, ids, "pendências");
        SemTextos(lida.Avisos, "avisos");
    }

    private static void LajeDeFundacao(Document doc)
    {
        Andar andar = CriarAndar(doc);
        var tipo = Tipo<FloorType>(doc, t => t.IsFoundationSlab);
        if (tipo == null) throw new SemCenario("o projeto vazio não tem tipo de laje de fundação.");
        Floor laje = null;
        Montar(doc, delegate
        {
            // Sem pedir que ela seja estrutural. O cenário diz o que o Revit pôs no parâmetro; quem prova que a categoria basta é
            // ifc-classes.
            laje = Floor.Create(doc, new[] { Retangulo(0, 0, 8000, 6000, NivelMm) }, tipo.Id, andar.Nivel.Id);
            Gravar(laje, BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM, 0);
            Anotar("laje de fundação", laje);
        });
        Parameter estrutural = laje.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
        _cenario.Add("Estrutural do Revit na laje de fundação: " + (estrutural == null ? "sem parâmetro"
            : estrutural.HasValue ? estrutural.AsInteger().ToString() : "vazio"));
        double espessuraMm = laje.get_Parameter(BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM).AsDouble() * Medida.MmPorPe;
        // Mais fina, nem a que é estrutural é laje certa.
        if (espessuraMm < 70) throw new SemCenario("a laje de fundação do projeto vazio tem menos de 70 mm.");
        Leitura lida = Ler(andar, PapelDaFonte.ArqEEst);
        Entrou(lida, laje.Id, new Caixa(0, 8000, 0, 6000, NivelMm - espessuraMm, NivelMm), "laje de fundação",
            CategoriaDoPrisma.Laje, CategoriaDoPrisma.Piso);
        SemNotas(lida);
    }

    private static void EscadaDaEstrutura(Document doc)
    {
        const double percursoMm = 3000;
        Andar andar = CriarAndar(doc);
        StairsRun lance = null;
        Preparar(delegate
        {
            var semDialogo = new SemDialogo();
            using (var edicao = new StairsEditScope(doc, "QA Shafts"))
            {
                ElementId escada = edicao.Start(andar.Nivel.Id, andar.Acima.Id);
                try
                {
                    Montar(doc, delegate
                    {
                        lance = StairsRun.CreateStraightRun(doc, escada,
                            Line.CreateBound(Pes(0, 0, NivelMm), Pes(percursoMm, 0, NivelMm)), StairsRunJustification.Center);
                    });
                    edicao.Commit(semDialogo);
                }
                finally { if (edicao.IsActive) edicao.Cancel(); }
            }
            Exigir(lance.IsValidObject, semDialogo.Erro ?? "O Revit desfez a escada.");
        });
        Anotar("lance da escada", lance);
        Leitura lida = Ler(andar, PapelDaFonte.Est);
        IReadOnlyList<Prisma> prismas = lida.Do(lance.Id);
        Igual(prismas.Count, 1, "prismas do lance");
        Igual(lida.Pavimento.Elementos.Count(p => p.Categoria != CategoriaDoPrisma.Escada), 0, "prismas que não são escada");
        double aoLadoMm = lance.ActualRunWidth * Medida.MmPorPe / 2 + 100;
        foreach (Prisma prisma in prismas)
        {
            Igual(prisma.Regiao.Contem(new Ponto(percursoMm / 2, 0, 0)), true, "o lance cobre o meio do percurso");
            Igual(prisma.Regiao.Contem(new Ponto(percursoMm / 2, aoLadoMm, 0)), false, "o lance cobre 100 mm ao lado dele");
        }
        SemNotas(lida);
    }

    private static void TelhadoBordaMassa(Document doc)
    {
        Andar andar = CriarAndar(doc);
        Montar(doc, delegate { Laje(doc, andar.Acima, 0, Retangulo(0, 0, 4000, 6000, AcimaMm)); });
        var pecas = new Dictionary<string, Func<Element>>
        {
            { "o telhado", () => Telhado(doc, andar.Acima) }, { "a borda de laje", () => BordaDeLaje(doc) },
            { "a massa", () => Forma(doc, "massa", BuiltInCategory.OST_Mass,
                new Caixa(10000, 12000, 0, 2000, NivelMm, AcimaMm).Corpo()) }
        };
        var montadas = new List<ElementId>();
        foreach (var peca in pecas)
        {
            Element montada = null;
            try { Montar(doc, delegate { montada = peca.Value(); }); }
            catch (SemCenario motivo) { SemPasso(peca.Key, motivo); continue; }
            montadas.Add(montada.Id);
        }
        if (montadas.Count == 0) throw new SemCenario("o Revit recusou o telhado, a borda de laje e a massa.");
        Leitura lida = Ler(andar, PapelDaFonte.Est);
        UmaNota(lida.Avisos, "a análise não lê telhado, borda de laje nem massa", montadas, "avisos");
        foreach (ElementId montada in montadas) Igual(lida.Do(montada).Count, 0, "prismas do elemento " + montada);
        SemTextos(lida.Pendencias, "pendências");
    }

    private static Element Telhado(Document doc, Level nivel)
    {
        CurveLoop contorno = Retangulo(6000, 0, 9000, 6000, AcimaMm);
        var tipo = Tipo<RoofType>(doc, t => t.GetCompoundStructure() != null);
        if (tipo == null) return Placa(doc, "telhado", BuiltInCategory.OST_Roofs, 0, contorno);
        var lados = new CurveArray();
        foreach (Curve lado in contorno) lados.Append(lado);
        // O Revit 2023 recebe o mapeamento por referência e exige a coleção inicializada.
        var linhas = new ModelCurveArray();
        Element telhado = doc.Create.NewFootPrintRoof(lados, nivel, tipo, out linhas);
        Anotar("telhado", telhado);
        return telhado;
    }

    /// <summary>Numa borda de cima da laje do caso.</summary>
    private static Element BordaDeLaje(Document doc)
    {
        var tipo = Tipo<SlabEdgeType>(doc, t => true);
        Floor laje;
        using (var busca = new FilteredElementCollector(doc))
            laje = busca.OfClass(typeof(Floor)).Cast<Floor>().FirstOrDefault();
        if (tipo == null || laje == null)
            return Forma(doc, "borda de laje", BuiltInCategory.OST_EdgeSlab,
                new Caixa(0, 4000, -200, 0, AcimaMm - 300, AcimaMm).Corpo());
        using (var opcoes = new Options { ComputeReferences = true })
        {
            Edge noTopo = laje.get_Geometry(opcoes).OfType<Solid>().SelectMany(solido => solido.Edges.Cast<Edge>())
                .First(aresta => aresta.Tessellate().All(p => Math.Abs(p.Z * Medida.MmPorPe - AcimaMm) <= ToleranciaMm));
            SlabEdge borda = doc.Create.NewSlabEdge(tipo, noTopo.Reference);
            Exigir(borda != null, "O Revit não criou a borda de laje.");
            Anotar("borda de laje", borda);
            return borda;
        }
    }
}
