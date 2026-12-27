// Modo preparar: só leitura e descarte. Lê uma cópia da família irmã e monta a família três vezes, uma por técnica de desenho
// da planta, com as funções do construtor, em documentos que fecham sem salvar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using App = Autodesk.Revit.ApplicationServices.Application;

public static partial class TaskCommand
{
    private static void Preparar(App app, Dictionary<string, object> pedido, string saida, Dictionary<string, object> r)
    {
        string irma = Texto(pedido, "familiaIrma");
        if (String.IsNullOrEmpty(irma)) r["familiaIrma"] = "pulada: o pedido não trouxe \"familiaIrma\"";
        else Passo("ler a família irmã", () => r["familiaIrma"] = LerIrma(app, irma, saida));

        string template = Template(app), indicada = null;
        var tecnicas = new Dictionary<string, object>();
        foreach (string tecnica in new[] { "A", "A2", "B" })
        {
            Dictionary<string, object> ensaio = Ensaiar(app, template, saida, tecnica);
            tecnicas[tecnica] = ensaio;
            if (indicada == null && (bool)ensaio["ok"]) indicada = tecnica;
        }
        r["template"] = template;
        r["tecnicas"] = tecnicas;
        r["tecnicaIndicada"] = indicada;
        r["tecnicaDoConstrutor"] = TecnicaDasDiagonais;
        Chk("ao menos uma técnica desenha a planta e acompanha a flexão", indicada != null, indicada);
    }

    // 210 × 210, 1500 × 400 e volta. O que reprova aqui é a técnica, não o comando: as conferências e os avisos dela saem das
    // listas gerais e vão para o registro dela.
    private static Dictionary<string, object> Ensaiar(App app, string template, string saida, string tecnica)
    {
        int checks = Checks.Count, avisos = Avisos.Count, reprovadas = Reprovadas;
        Passo("montar e flexionar", () =>
        {
            Document doc = app.NewFamilyDocument(template);
            try { Flexionar(Montar(app, doc, saida, tecnica), new[] { Casos[0], Casos[1], Casos[0] }); }
            finally { Fechar(doc, "o ensaio"); }
        });
        var ensaio = D("ok", Reprovadas == reprovadas && Avisos.Count == avisos, "avisos", Avisos.Skip(avisos).ToList(), "passos", Checks.Skip(checks).ToList());
        Avisos.RemoveRange(avisos, Avisos.Count - avisos);
        Checks.RemoveRange(checks, Checks.Count - checks);
        Reprovadas = reprovadas;
        return ensaio;
    }

    // ---------- família irmã

    // Um passo por assunto: a leitura que falhar vai ao recibo e não perde as outras.
    private static object LerIrma(App app, string origem, string saida)
    {
        string sha = Sha256(origem), copia = Path.Combine(saida, "irma.rfa");
        File.Copy(origem, copia, false);
        var lida = D("arquivo", Path.GetFileName(origem), "sha256", sha);
        Document doc = Abrir(app, copia, Notas);
        try
        {
            FamilyManager fm = doc.FamilyManager;
            Family dona = doc.OwnerFamily;
            List<Element> todos = new FilteredElementCollector(doc).WhereElementIsNotElementType().ToList();
            Action<string, Func<object>> ler = (assunto, valor) => Passo("família irmã: " + assunto, () => lida[assunto] = valor());
            ler("categoria", () => dona.FamilyCategory.Name);
            ler("colocacao", () => dona.FamilyPlacementType.ToString());
            ler("opcoes", () => Opcoes.Keys.ToDictionary(k => k.ToString(), k => { Parameter q = dona.get_Parameter(k); return q == null ? null : (object)q.AsInteger(); }));
            ler("tipos", () => fm.Types.Cast<FamilyType>().Select(t => t.Name).ToList());
            ler("parametros", () => fm.Parameters.Cast<FamilyParameter>().Where(x => x.Id.IntegerValue > 0).Select(x => Parametro(fm, x)).ToList());
            ler("planos", () => todos.OfType<ReferencePlane>().Select(x => D("nome", x.Name, "referencia", x.get_Parameter(BuiltInParameter.ELEM_REFERENCE_NAME).AsValueString(),
                "normal", new[] { Math.Round(x.Normal.X, 3), Math.Round(x.Normal.Y, 3), Math.Round(x.Normal.Z, 3) })).ToList());
            ler("formas", () => todos.OfType<GenericForm>().Select(x => D("classe", x.GetType().Name, "solida", x.IsSolid,
                "subcategoria", x.Subcategory == null ? null : x.Subcategory.Name, "vistas", Visibilidade(x.GetVisibility()))).ToList());
            ler("linhasSimbolicas", () => todos.OfType<SymbolicCurve>().Select(x => D("comprimentoMm", EmMm(x.GeometryCurve.Length),
                "subcategoria", x.Subcategory == null ? null : x.Subcategory.Name, "soQuandoCortada", x.GetVisibility().IsShownOnlyWhenCut)).ToList());
            ler("subcategorias", () => dona.FamilyCategory.SubCategories.Cast<Category>().Select(Aparencia).ToList());
            // Região de máscara, texto, símbolo aninhado: o que mais existir aparece na contagem por classe.
            ler("elementosPorClasse", () => todos.GroupBy(x => x.GetType().Name).ToDictionary(g => g.Key, g => (object)g.Count()));
        }
        finally
        {
            Fechar(doc, "a cópia da família irmã");
            Chk("família irmã inalterada", Sha256(origem) == sha, null);
        }
        return lida;
    }

    private static object Parametro(FamilyManager fm, FamilyParameter x)
    {
        FamilyType t = fm.CurrentType;
        return D("nome", x.Definition.Name, "guid", x.IsShared ? x.GUID.ToString() : null, "dado", x.Definition.GetDataType().TypeId, "grupo", x.Definition.GetGroupTypeId().TypeId,
            "instancia", x.IsInstance, "formula", x.Formula, "valor", t == null ? null : x.StorageType == StorageType.String ? t.AsString(x) : t.AsValueString(x));
    }
}
