// Sonda do Ventilar Ramal (Ponte Claude, Revit 2023). C# 5: compila com o csc do .NET Framework.
// Abre a cópia de QA em segundo plano, monta os casos dentro de um TransactionGroup, desfaz tudo e fecha sem salvar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

public class TaskCommand
{
    public static string Run(UIApplication app, string root)
    {
        var builds = File.ReadAllLines(Path.Combine(root, "binarios.txt")).Select(l => {
            var dados = l.Split('|'); var file = Path.Combine(root, dados[0]); var nome = AssemblyName.GetAssemblyName(file);
            var all = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a.FullName == nome.FullName).ToArray();
            if (all.Any(a => a.ManifestModule.ModuleVersionId != Guid.Parse(dados[1]))) throw new Exception("Revisão em memória divergente.");
            return all.FirstOrDefault() ?? Assembly.Load(File.ReadAllBytes(file));
        }).ToArray();
        ResolveEventHandler resolver = (s, e) => builds.FirstOrDefault(a => a.FullName == e.Name);
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try { return new JavaScriptSerializer { MaxJsonLength = 8000000 }.Serialize(Bancada.Executar(app, root, builds)); }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
    }
}

internal static class Bancada
{
    const double Mm = 304.8;
    const RoutingPreferenceRuleGroupType Juncoes = RoutingPreferenceRuleGroupType.Junctions;
    static MethodInfo _montar, _trocar;
    static ElementId _vent;

    internal static object Executar(UIApplication app, string root, Assembly[] builds)
    {
        var cfg = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(root, "config.json")));
        string modelo = (string)cfg["modelo"];
        if (!modelo.Contains("QA")) throw new Exception("A sonda só abre cópias de QA.");
        if (app.Application.Documents.Cast<Document>().Any(d => string.Equals(d.PathName, modelo, StringComparison.OrdinalIgnoreCase)))
            throw new Exception("A cópia de QA já está aberta.");
        var montador = builds.Select(a => a.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.MontadorVentilacaoRamal")).First(t => t != null);
        _montar = montador.GetMethod("Montar", BindingFlags.Static | BindingFlags.NonPublic);
        _trocar = montador.GetMethod("TrocarLado", BindingFlags.Static | BindingFlags.NonPublic);

        var doc = app.Application.OpenDocumentFile(modelo);
        var casos = new List<object>();
        var r = new Dictionary<string, object>();
        r["modelo"] = modelo; r["casos"] = casos;
        bool restaurado = false;
        try
        {
            int total0 = Total(doc);
            r["sistemasVent"] = Sistemas(doc, MEPSystemClassification.Vent).Select(s => s.Name).ToArray();
            _vent = Sistemas(doc, MEPSystemClassification.Vent).First().Id;
            var sanit = Sistemas(doc, MEPSystemClassification.Sanitary).First();
            var tipo = TipoDeEsgoto(doc);
            r["sistemaSanitario"] = sanit.Name; r["tipo"] = tipo.Name; r["juncoes"] = Regras(doc, tipo, Juncoes);
            r["curvas"] = Regras(doc, tipo, RoutingPreferenceRuleGroupType.Elbows);
            var nivel = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).First();
            var planta = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().First(v => !v.IsTemplate);
            using (var g = new TransactionGroup(doc, "Sonda Ventilar Ramal"))
            {
                g.Start();
                View3D vista3d = null;
                Tx(doc, () => { vista3d = View3D.CreateIsometric(doc, new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType))
                    .Cast<ViewFamilyType>().First(t => t.ViewFamily == ViewFamily.ThreeDimensional).Id); });
                double z = nivel.Elevation - 600 / Mm, x0 = 150000 / Mm;
                Func<double, XYZ, XYZ, PipeType, Pipe> tubo = (dn, a, b, tp) => { Pipe p = null; Tx(doc, () => {
                    p = Pipe.Create(doc, sanit.Id, tp.Id, nivel.Id, a, b);
                    p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(dn / Mm); }); return p; };
                Func<double, double, XYZ> P = (xmm, ymm) => new XYZ(x0 + xmm / Mm, ymm / Mm, z);
                var queda = new XYZ(0, 0, 20 / Mm);

                // 1. DN 100 a 1%, em planta (o Z do clique em planta não vale).
                var t1 = tubo(100, P(0, 0), P(2000, 0) - queda, tipo);
                var v1 = Caso(casos, doc, "dn100-1pct-planta", () => Montar(doc, t1, Meio(t1) + new XYZ(0, 0, 3), planta), tipo);
                // 2. Troca de lado, ida e volta.
                if (v1 != null)
                {
                    var v2 = Caso(casos, doc, "dn100-trocar-lado-ida", () => Trocar(doc, v1), tipo);
                    if (v2 != null) Caso(casos, doc, "dn100-trocar-lado-volta", () => Trocar(doc, v2), tipo);
                }
                // 3. DN 100 em 3D ortográfica, clique sobre o tubo.
                var t3 = tubo(100, P(0, 3000), P(2000, 3000) - queda, tipo);
                Caso(casos, doc, "dn100-1pct-3d", () => Montar(doc, t3, Meio(t3), vista3d), tipo);
                // 4. DN 50 a 2%, desenhado no sentido inverso (subindo).
                var t4 = tubo(50, P(2000, 6000) - new XYZ(0, 0, 40 / Mm), P(0, 6000), tipo);
                Caso(casos, doc, "dn50-2pct-invertido-planta", () => Montar(doc, t4, Meio(t4), planta), tipo);
                // 5. Clique a 60 mm da ponta: recusa, ramal intacto.
                var t5 = tubo(100, P(0, 9000), P(2000, 9000) - queda, tipo);
                Caso(casos, doc, "perto-da-ponta", () => Montar(doc, t5, P(60, 9000), planta), tipo);
                // 6. Ao lado de um joelho existente.
                var t6a = tubo(100, P(0, 12000), P(1500, 12000), tipo);
                var t6b = tubo(100, P(1500, 12000), P(1500, 13500), tipo);
                Tx(doc, () => { doc.Create.NewElbowFitting(Ponta(t6a, P(1500, 12000)), Ponta(t6b, P(1500, 12000))); });
                Caso(casos, doc, "ao-lado-de-joelho", () => Montar(doc, t6a, P(1420, 12000), planta), tipo);
                // 7. Junção Y antes do tê, num tipo duplicado.
                PipeType tipoY = null;
                Tx(doc, () => { tipoY = (PipeType)tipo.Duplicate(tipo.Name + " QA-Y"); PromoverY(doc, tipoY); });
                r["juncoesY"] = Regras(doc, tipoY, Juncoes);
                var t7 = tubo(100, P(0, 15000), P(2000, 15000) - queda, tipoY);
                Caso(casos, doc, "y-antes-do-te", () => Montar(doc, t7, Meio(t7), planta), tipoY);
                // 8. Tipo sem tê: todas as junções removidas.
                PipeType tipoSem = null;
                Tx(doc, () => { tipoSem = (PipeType)tipo.Duplicate(tipo.Name + " QA-sem-te"); var m = tipoSem.RoutingPreferenceManager;
                    while (m.GetNumberOfRules(Juncoes) > 0) m.RemoveRule(Juncoes, 0); });
                var t8 = tubo(100, P(0, 18000), P(2000, 18000) - queda, tipoSem);
                Caso(casos, doc, "tipo-sem-te", () => Montar(doc, t8, Meio(t8), planta), tipoSem);
                // 9. Dois sistemas Vent: a ventilação sai no sistema escolhido (o segundo).
                var ventilacao = Sistemas(doc, MEPSystemClassification.Vent).First();
                ElementId segundo = null;
                Tx(doc, () => { segundo = ventilacao.Duplicate(ventilacao.Name + " QA-2").Id; });
                _vent = segundo;
                var t9 = tubo(100, P(0, 21000), P(2000, 21000) - queda, tipo);
                Caso(casos, doc, "dois-sistemas-vent-escolhido-QA-2", () => Montar(doc, t9, Meio(t9), planta), tipo);
                g.RollBack();
            }
            r["totalAntes"] = total0; r["totalDepois"] = Total(doc);
            restaurado = Total(doc) == total0;
        }
        finally { r["fechado"] = doc.Close(false); }
        r["restaurado"] = restaurado;
        return r;
    }

    static object Montar(Document doc, Pipe t, XYZ ponto, View vista) { return Invocar(_montar, new object[] { doc, t, ponto, vista, _vent }); }
    static object Trocar(Document doc, object v) { return Invocar(_trocar, new object[] { doc, v }); }
    static object Invocar(MethodInfo m, object[] a)
    {
        try { return m.Invoke(null, a); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }

    // Registra o caso: o resultado medido, ou a recusa com a contagem antes/depois e a ordem das junções do tipo.
    static object Caso(List<object> casos, Document doc, string nome, Func<object> acao, PipeType tipo)
    {
        var c = new Dictionary<string, object>(); c["nome"] = nome; casos.Add(c);
        int antes = Total(doc); var regras = Regras(doc, tipo, Juncoes);
        try
        {
            var v = acao();
            Medir(doc, v, c);
            c["regrasIguais"] = regras.SequenceEqual(Regras(doc, tipo, Juncoes));
            return v;
        }
        catch (Exception e)
        {
            c["recusa"] = e.GetType().Name + ": " + e.Message;
            c["intacto"] = Total(doc) == antes; c["regrasIguais"] = regras.SequenceEqual(Regras(doc, tipo, Juncoes));
            return null;
        }
    }

    static void Medir(Document doc, object v, Dictionary<string, object> c)
    {
        Func<string, Element> el = n => doc.GetElement((ElementId)v.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(v));
        var te = (FamilyInstance)el("Te"); var joelho = (FamilyInstance)el("Joelho");
        var inclinado = el("Inclinado") as Pipe; var final = (Pipe)el("Final");
        c["joelhoNoTe"] = Portas(joelho).Any(x => x.IsConnected && x.AllRefs.Cast<Connector>().Any(o => o.Owner.Id == te.Id));
        c["tipoJoelho"] = joelho.Symbol.Name;
        c["lado"] = v.GetType().GetField("Lado", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(v);
        c["te"] = te.Symbol.FamilyName + " : " + te.Symbol.Name + " (" + ((MechanicalFitting)te.MEPModel).PartType + ")";
        c["joelho"] = joelho.Symbol.FamilyName + " : " + joelho.Symbol.Name;
        var bj = Portas(joelho);
        c["anguloJoelho"] = Math.Round(180 - bj[0].CoordinateSystem.BasisZ.AngleTo(bj[1].CoordinateSystem.BasisZ) * 180 / Math.PI, 3);
        var lf = ((LocationCurve)final.Location).Curve; var a = lf.GetEndPoint(0); var b = lf.GetEndPoint(1);
        double h = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
        c["aclivePct"] = Math.Round((b.Z - a.Z) / h * 100, 3);
        c["tuboFinalMm"] = Math.Round(lf.Length * Mm, 1);
        if (inclinado != null)
        {
            var li = ((LocationCurve)inclinado.Location).Curve; var di = (li.GetEndPoint(1) - li.GetEndPoint(0)).Normalize();
            c["tuboInclinadoMm"] = Math.Round(li.Length * Mm, 1);
            c["bocaGrausAcimaHorizontal"] = Math.Round(Math.Asin(di.Z) * 180 / Math.PI, 3);
        }
        c["dnVentilacao"] = Math.Round(final.Diameter * Mm, 1);
        c["sistemaVentilacao"] = doc.GetElement(final.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId()).Name;
        c["ligacoes"] = new[] { inclinado, final }.Where(p => p != null).Sum(p => Portas(p).Count(x => x.IsConnected));
        c["outrosJoelhosDoTipoOriginal"] = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
            .Count(f => f.Symbol.Family.Id == joelho.Symbol.Family.Id && f.Symbol.Id != joelho.Symbol.Id);
    }

    static void PromoverY(Document doc, PipeType tipo)
    {
        var m = tipo.RoutingPreferenceManager;
        for (int i = 0; i < m.GetNumberOfRules(Juncoes); i++)
        {
            string nome;
            using (var regra = m.GetRule(Juncoes, i)) { var s = doc.GetElement(regra.MEPPartId) as FamilySymbol; nome = s == null ? "" : (s.FamilyName + " " + s.Name).ToLowerInvariant(); }
            // Junção Y simples: fora "Te_Juncao" (um tê), dupla e invertida.
            if ((nome.Contains("jun") || nome.Contains("wye")) && !nome.Contains("_te") && !nome.Contains("dupl") && !nome.Contains("invert"))
            {
                if (i == 0) return;
                var promovida = m.GetRule(Juncoes, i); m.RemoveRule(Juncoes, i); m.AddRule(Juncoes, promovida, 0); return;
            }
        }
    }

    static string[] Regras(Document doc, PipeType tipo, RoutingPreferenceRuleGroupType grupo)
    {
        var m = tipo.RoutingPreferenceManager; var lista = new List<string>();
        for (int i = 0; i < m.GetNumberOfRules(grupo); i++)
            using (var regra = m.GetRule(grupo, i)) { var s = doc.GetElement(regra.MEPPartId) as FamilySymbol; lista.Add(s == null ? "?" : s.FamilyName + " : " + s.Name); }
        return lista.ToArray();
    }

    static PipeType TipoDeEsgoto(Document doc)
    {
        var tipo = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>()
            .Where(p => { var s = doc.GetElement(p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId()) as PipingSystemType;
                return s != null && s.SystemClassification == MEPSystemClassification.Sanitary; })
            .GroupBy(p => p.GetTypeId().IntegerValue).OrderByDescending(gp => gp.Count()).Select(gp => gp.Key).FirstOrDefault();
        if (tipo == 0) throw new Exception("A cópia não tem tubos de esgoto para indicar o tipo.");
        return (PipeType)doc.GetElement(new ElementId(tipo));
    }

    static PipingSystemType[] Sistemas(Document doc, MEPSystemClassification classe)
    {
        return new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().Where(s => s.SystemClassification == classe).ToArray();
    }

    static void Tx(Document doc, Action a)
    {
        using (var t = new Transaction(doc, "Sonda")) { t.Start(); a(); t.Commit(); }
    }

    static XYZ Meio(Pipe p) { return ((LocationCurve)p.Location).Curve.Evaluate(0.5, true); }
    static Connector[] Portas(Element e)
    {
        var p = e as Pipe; var f = e as FamilyInstance;
        var m = p != null ? p.ConnectorManager : f.MEPModel.ConnectorManager;
        return m.Connectors.Cast<Connector>().Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End).ToArray();
    }
    static Connector Ponta(Pipe p, XYZ ponto) { return Portas(p).OrderBy(c => c.Origin.DistanceTo(ponto)).First(); }
    static int Total(Document d) { return new FilteredElementCollector(d).WhereElementIsNotElementType().GetElementCount(); }
}
