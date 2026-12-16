// Preparo do ensaio interativo do Conectar Prumada (Ponte Claude, Revit 2023). C# 5: compila com o csc do .NET Framework.
// Abre a cópia de QA em segundo plano, monta os cenários (com commit), cria a planta e a 3D do ensaio, salva, fecha
// e abre a cópia na tela. A ponta de ventilação vem de MontadorVentilacaoRamal.Montar, por reflexão, como na sonda.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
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
        try { return new JavaScriptSerializer { MaxJsonLength = 16000000 }.Serialize(Preparo.Executar(app, root, builds)); }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
    }
}

internal static class Preparo
{
    const double Mm = 304.8;
    const string Ns = "TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.";
    // Longe do prédio, na faixa que a sonda já usou sem esbarrar em nada.
    static readonly double X0 = 150000 / Mm;

    static MethodInfo _ventilar;
    static Document _doc;
    static Level _nivel;
    static PipeType _tipo;
    static PipingSystemType _sanit;
    static ElementId _vent;
    static ViewPlan _planta;
    static readonly List<XYZ> Pontos = new List<XYZ>();

    internal static object Executar(UIApplication app, string root, Assembly[] builds)
    {
        var cfg = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(root, "config.json")));
        string modelo = (string)cfg["modelo"];
        if (!modelo.Contains("QA")) throw new Exception("O preparo só abre cópias de QA.");
        if (app.Application.Documents.Cast<Document>().Any(d => string.Equals(d.PathName, modelo, StringComparison.OrdinalIgnoreCase)))
            throw new Exception("A cópia de QA já está aberta.");
        if (BasicFileInfo.Extract(modelo).IsWorkshared) throw new Exception("A cópia tem worksets: o preparo não salva modelo central.");
        _ventilar = builds.Select(a => a.GetType(Ns + "MontadorVentilacaoRamal")).First(t => t != null)
            .GetMethod("Montar", BindingFlags.Static | BindingFlags.NonPublic);
        Pontos.Clear();

        var r = new Dictionary<string, object>();
        r["modelo"] = modelo;
        var cenarios = new List<object>(); r["cenarios"] = cenarios;
        _doc = app.Application.OpenDocumentFile(modelo);
        bool salvo = false;
        try
        {
            _vent = Sistemas(MEPSystemClassification.Vent).First().Id;
            _sanit = Sistemas(MEPSystemClassification.Sanitary).First();
            _tipo = TipoDeEsgoto();
            // O mesmo nível da sonda: o pavimento mais baixo (o montador mede dele).
            var niveis = new FilteredElementCollector(_doc).OfClass(typeof(Level)).Cast<Level>().ToArray();
            var pavimentos = niveis.Where(l => l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY) != null &&
                l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY).AsInteger() == 1).OrderBy(l => l.ProjectElevation).ToArray();
            _nivel = pavimentos.Length > 0 ? pavimentos.First() : niveis.OrderBy(l => l.ProjectElevation).First();
            r["nivel"] = _nivel.Name; r["tipo"] = _tipo.Name;
            r["sistemaVentilacao"] = _doc.GetElement(_vent).Name; r["sistemaEsgoto"] = _sanit.Name;

            Tx("QA: planta do ensaio", delegate {
                var tipoPlanta = new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                    .First(t => t.ViewFamily == ViewFamily.FloorPlan);
                _planta = ViewPlan.Create(_doc, tipoPlanta.Id, _nivel.Id);
                _planta.Name = "QA Conectar Prumada - planta";
                Limpar(_planta);
                _planta.Scale = 50;
                // Os ramais ficam 0,6 m abaixo do piso e as prumadas sobem até 3 m: a faixa da vista cobre os dois.
                var vr = _planta.GetViewRange();
                foreach (var plano in new[] { PlanViewPlane.TopClipPlane, PlanViewPlane.CutPlane, PlanViewPlane.BottomClipPlane, PlanViewPlane.ViewDepthPlane })
                    vr.SetLevelId(plano, _nivel.Id);
                vr.SetOffset(PlanViewPlane.TopClipPlane, 3500 / Mm);
                vr.SetOffset(PlanViewPlane.CutPlane, 1500 / Mm);
                vr.SetOffset(PlanViewPlane.BottomClipPlane, -1000 / Mm);
                vr.SetOffset(PlanViewPlane.ViewDepthPlane, -1000 / Mm);
                _planta.SetViewRange(vr);
            });

            // Linha 1: três ligações seguidas numa sessão (L duplo, L único, L duplo). Linha 2: troca de vista,
            // Ventilar Ramal pela lista e Criar Inspeção Vertical.
            cenarios.Add(Conexao("S1-dois-L", 0, 14000, 1000, 500));
            cenarios.Add(Conexao("S2-um-L", 3500, 14000, -600, 400));
            cenarios.Add(Conexao("S3-dois-L", 7000, 14000, 1000, 500));
            cenarios.Add(Conexao("S4-troca-de-vista", 0, 18500, 1000, 500));
            cenarios.Add(RamalLivre("V1-ventilar-ramal", 3500, 18500));
            cenarios.Add(Inspecao("I1-criar-inspecao", 7000, 18500));

            Tx("QA: recorte e 3D do ensaio", delegate {
                var min = new XYZ(Pontos.Min(p => p.X) - 1500 / Mm, Pontos.Min(p => p.Y) - 1500 / Mm, _nivel.ProjectElevation - 1500 / Mm);
                var max = new XYZ(Pontos.Max(p => p.X) + 1500 / Mm, Pontos.Max(p => p.Y) + 1500 / Mm, _nivel.ProjectElevation + 3500 / Mm);
                var recorte = _planta.CropBox;
                var paraVista = recorte.Transform.Inverse;
                XYZ a = paraVista.OfPoint(min), b = paraVista.OfPoint(max);
                recorte.Min = new XYZ(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), recorte.Min.Z);
                recorte.Max = new XYZ(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), recorte.Max.Z);
                _planta.CropBox = recorte;
                _planta.CropBoxActive = true;
                _planta.CropBoxVisible = false;

                var vista3d = View3D.CreateIsometric(_doc, new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType))
                    .Cast<ViewFamilyType>().First(t => t.ViewFamily == ViewFamily.ThreeDimensional).Id);
                vista3d.Name = "QA Conectar Prumada - 3D";
                Limpar(vista3d);
                vista3d.SetSectionBox(new BoundingBoxXYZ { Min = min, Max = max });
                vista3d.IsSectionBoxActive = true;
                StartingViewSettings.GetStartingViewSettings(_doc).ViewId = _planta.Id;
                r["planta"] = _planta.Name + " (id " + _planta.Id.IntegerValue + ")";
                r["vista3d"] = vista3d.Name + " (id " + vista3d.Id.IntegerValue + ")";
            });
            r["total"] = new FilteredElementCollector(_doc).WhereElementIsNotElementType().GetElementCount();
            _doc.Save();
            salvo = true;
        }
        finally { r["fechado"] = _doc.Close(false); }
        r["salvo"] = salvo;
        try { app.OpenAndActivateDocument(modelo); r["abertoNaTela"] = true; }
        catch (Exception e) { r["abertoNaTela"] = false; r["erroAoAbrir"] = e.GetType().Name + ": " + e.Message; }
        return r;
    }

    // Sem modelo de vista, sem filtros e com tubos, conexões e acessórios à mostra, no nível de detalhe fino.
    static void Limpar(View v)
    {
        v.ViewTemplateId = ElementId.InvalidElementId;
        foreach (var f in v.GetFilters().ToList()) v.RemoveFilter(f);
        foreach (var c in new[] { BuiltInCategory.OST_PipeCurves, BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_PipeAccessory })
            if (v.CanCategoryBeHidden(new ElementId(c))) v.SetCategoryHidden(new ElementId(c), false);
        v.DetailLevel = ViewDetailLevel.Fine;
        v.Discipline = ViewDiscipline.Coordination;
    }

    // Ramal de esgoto DN 100 a 1% com a ventilação do Ventilar Ramal no meio; a prumada fica a a·u + b·v da ponta livre.
    static Dictionary<string, object> Conexao(string nome, double oxMm, double oyMm, double aMm, double bMm)
    {
        var ramal = Tubo(_sanit.Id, 100, P(oxMm, oyMm, -600), P(oxMm + 2000, oyMm, -620));
        // O montador abre as próprias transações: a chamada fica fora de Tx.
        var v = Invocar(_ventilar, _doc, ramal, ((LocationCurve)ramal.Location).Curve.Evaluate(0.5, true), _planta, _vent);
        var final = (Pipe)_doc.GetElement((ElementId)v.GetType().GetField("Final", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(v));
        var portas = Portas(final);
        var livre = portas.First(p => !p.IsConnected); var presa = portas.First(p => p.Id != livre.Id);
        var d = livre.Origin - presa.Origin; double h = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        var u = new XYZ(d.X / h, d.Y / h, 0); var w = new XYZ(-u.Y, u.X, 0);
        var eixo = livre.Origin + (aMm * u + bMm * w) / Mm;
        var prumada = Tubo(_vent, 100, new XYZ(eixo.X, eixo.Y, _nivel.ProjectElevation - 500 / Mm), new XYZ(eixo.X, eixo.Y, _nivel.ProjectElevation + 3000 / Mm));
        Pontos.Add(eixo);
        var c = Cenario(nome, ramal);
        c["ponta"] = Local(livre.Origin); c["sentidoDaPonta"] = Math.Round(u.X, 3) + "," + Math.Round(u.Y, 3);
        c["tuboDaPonta"] = final.Id.IntegerValue; c["prumada"] = prumada.Id.IntegerValue; c["eixoDaPrumada"] = Local(eixo);
        c["a"] = aMm; c["b"] = bMm;
        return c;
    }

    static Dictionary<string, object> RamalLivre(string nome, double oxMm, double oyMm)
    {
        return Cenario(nome, Tubo(_sanit.Id, 100, P(oxMm, oyMm, -600), P(oxMm + 2000, oyMm, -620)));
    }

    // Coluna de esgoto DN 100 descendo até o início de um coletor DN 100 a 1%, sem ligação: o caso simples da Criar Inspeção.
    static Dictionary<string, object> Inspecao(string nome, double oxMm, double oyMm)
    {
        var coluna = Tubo(_sanit.Id, 100, P(oxMm, oyMm, 2000), P(oxMm, oyMm, -600));
        var coletor = Tubo(_sanit.Id, 100, P(oxMm, oyMm, -600), P(oxMm + 2500, oyMm, -625));
        var c = Cenario(nome, coletor);
        c["coluna"] = coluna.Id.IntegerValue;
        return c;
    }

    static Dictionary<string, object> Cenario(string nome, Pipe ramal)
    {
        var l = ((LocationCurve)ramal.Location).Curve;
        Pontos.Add(l.GetEndPoint(0)); Pontos.Add(l.GetEndPoint(1));
        var c = new Dictionary<string, object>();
        c["nome"] = nome; c["ramal"] = ramal.Id.IntegerValue; c["de"] = Local(l.GetEndPoint(0)); c["ate"] = Local(l.GetEndPoint(1));
        return c;
    }

    // Coordenadas em mm a partir do canto dos cenários (X0, 0) e do nível de ensaio.
    static string Local(XYZ p)
    {
        return Math.Round((p.X - X0) * Mm, 1) + "," + Math.Round(p.Y * Mm, 1) + "," + Math.Round((p.Z - _nivel.ProjectElevation) * Mm, 1);
    }

    static XYZ P(double xMm, double yMm, double zMm) { return new XYZ(X0 + xMm / Mm, yMm / Mm, _nivel.ProjectElevation + zMm / Mm); }

    static Pipe Tubo(ElementId sistema, double dnMm, XYZ a, XYZ b)
    {
        Pipe p = null;
        Tx("QA: tubo", delegate {
            p = Pipe.Create(_doc, sistema, _tipo.Id, _nivel.Id, a, b);
            p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(dnMm / Mm);
        });
        return p;
    }

    static object Invocar(MethodInfo m, params object[] a)
    {
        try { return m.Invoke(null, a); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }

    static PipeType TipoDeEsgoto()
    {
        var tipo = new FilteredElementCollector(_doc).OfClass(typeof(Pipe)).Cast<Pipe>()
            .Where(p => { var s = _doc.GetElement(p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId()) as PipingSystemType;
                return s != null && s.SystemClassification == MEPSystemClassification.Sanitary; })
            .GroupBy(p => p.GetTypeId().IntegerValue).OrderByDescending(gp => gp.Count()).Select(gp => gp.Key).FirstOrDefault();
        if (tipo == 0) throw new Exception("A cópia não tem tubos de esgoto para indicar o tipo.");
        return (PipeType)_doc.GetElement(new ElementId(tipo));
    }

    static PipingSystemType[] Sistemas(MEPSystemClassification classe)
    {
        return new FilteredElementCollector(_doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().Where(s => s.SystemClassification == classe).ToArray();
    }

    static void Tx(string nome, Action a)
    {
        using (var t = new Transaction(_doc, nome))
        {
            t.Start(); a();
            if (t.Commit() != TransactionStatus.Committed) throw new Exception("O Revit não confirmou: " + nome);
        }
    }

    static Connector[] Portas(Pipe p)
    {
        return p.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End).ToArray();
    }
}
