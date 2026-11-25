// Sonda só de leitura (Ponte Claude, Revit 2023, C# 5): parâmetros dos joelhos 45° no documento ativo. Não abre transação.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

public class TaskCommand
{
    public static string Run(UIApplication app, string root)
    {
        var doc = app.ActiveUIDocument.Document;
        var r = new Dictionary<string, object>();
        r["documento"] = doc.Title;
        var tipos = new List<object>();
        foreach (var s in new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_PipeFitting)
            .Cast<FamilySymbol>().Where(s => s.FamilyName.IndexOf("Joelho 45", StringComparison.OrdinalIgnoreCase) >= 0))
        {
            var t = new Dictionary<string, object>();
            t["familia"] = s.FamilyName; t["tipo"] = s.Name; t["id"] = s.Id.IntegerValue;
            t["parametrosDeTipo"] = Lista(s);
            var inst = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().FirstOrDefault(f => f.Symbol.Id == s.Id);
            t["instancias"] = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Count(f => f.Symbol.Id == s.Id);
            if (inst != null) t["parametrosDeInstancia"] = Lista(inst);
            tipos.Add(t);
        }
        r["tipos"] = tipos;
        var curvas = new List<string>();
        foreach (var pt in new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().Where(p => p.Name.Contains("Esgoto")))
        {
            var m = pt.RoutingPreferenceManager;
            for (int i = 0; i < m.GetNumberOfRules(RoutingPreferenceRuleGroupType.Elbows); i++)
                using (var regra = m.GetRule(RoutingPreferenceRuleGroupType.Elbows, i))
                {
                    var s = doc.GetElement(regra.MEPPartId) as FamilySymbol;
                    curvas.Add(pt.Name + " #" + i + ": " + (s == null ? "?" : s.FamilyName + " : " + s.Name));
                }
        }
        r["curvasDasPreferencias"] = curvas;
        return new JavaScriptSerializer { MaxJsonLength = 8000000 }.Serialize(r);
    }

    // Só os parâmetros que podem ser os da ligação: nome com "liga", "luva", "conex" ou "invert".
    static object Lista(Element e)
    {
        return e.Parameters.Cast<Parameter>().Where(p => { var n = p.Definition.Name.ToLowerInvariant();
                return n.Contains("liga") || n.Contains("luva") || n.Contains("conex") || n.Contains("invert"); })
            .Select(p => new Dictionary<string, object> {
                { "nome", p.Definition.Name }, { "codigos", string.Join(" ", p.Definition.Name.Select(ch => ((int)ch).ToString("X")).ToArray()) },
                { "armazenamento", p.StorageType.ToString() }, { "somenteLeitura", p.IsReadOnly },
                { "valor", p.StorageType == StorageType.Integer ? (object)p.AsInteger() : p.AsValueString() } })
            .ToArray();
    }
}
