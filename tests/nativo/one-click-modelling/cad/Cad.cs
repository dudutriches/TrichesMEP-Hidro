using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

internal static partial class Bancada
{
    static string FamiliaComDxf(UIApplication app, string pasta)
    {
        var arquivo = Path.Combine(pasta, "Peca QA com importacao CAD.rfa");
        if (File.Exists(arquivo)) return arquivo;
        // Uma poligonal assimétrica torna detectáveis uma segunda translação, rotação ou reflexão.
        var xy = new[,] { {-300,-60}, {320,-60}, {320,190}, {-140,190} };
        var dxf = new StringBuilder("0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n" +
            "0\nSECTION\n2\nTABLES\n0\nTABLE\n2\nLAYER\n70\n1\n0\nLAYER\n2\nQA\n70\n0\n62\n7\n6\nCONTINUOUS\n0\nENDTAB\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n");
        for (int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4;
            dxf.AppendFormat(CultureInfo.InvariantCulture, "0\nLINE\n8\nQA\n10\n{0}\n20\n{1}\n30\n0\n11\n{2}\n21\n{3}\n31\n0\n",
                xy[i,0], xy[i,1], xy[j,0], xy[j,1]);
        }
        var caminho = Path.Combine(pasta, "marca-assimetrica.dxf");
        File.WriteAllText(caminho, dxf.Append("0\nENDSEC\n0\nEOF\n").ToString(), Encoding.ASCII);
        var familia = app.Application.NewFamilyDocument(File.ReadAllText(Path.Combine(pasta, "template-cad.txt")).Trim());
        try
        {
            using (var tx = new Transaction(familia, "Importar a geometria CAD de referência"))
            using (var op = new DWGImportOptions { Unit = ImportUnit.Millimeter, Placement = ImportPlacement.Origin, ThisViewOnly = false })
            {
                tx.Start();
                var planta = new FilteredElementCollector(familia).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                    .First(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan);
                ElementId id;
                Exigir(familia.Import(caminho, op, planta, out id) && familia.GetElement(id) is ImportInstance,
                    "O Revit deve criar uma ImportInstance dentro da família de ensaio.");
                if (familia.FamilyManager.CurrentType == null) familia.FamilyManager.NewType("CAD QA");
                Exigir(tx.Commit() == TransactionStatus.Committed, "Falha ao criar a família com DXF.");
            }
            familia.SaveAs(arquivo);
        }
        finally { familia.Close(false); }
        return arquivo;
    }

    // Fonte independente da prévia. Usa as curvas colocadas pelo próprio Revit no documento.
    static IEnumerable<XYZ[]> ArestasCadNativas(GeometryElement geometria, Transform t)
    {
        foreach (var obj in geometria)
        {
            var instancia = obj as GeometryInstance;
            if (instancia != null)
            {
                foreach (var linha in ArestasCadNativas(instancia.GetSymbolGeometry(), t.Multiply(instancia.Transform))) yield return linha;
                continue;
            }
            var curva = obj as Curve;
            if (curva != null) yield return new[] { t.OfPoint(curva.GetEndPoint(0)), t.OfPoint(curva.GetEndPoint(1)) };
            var poligonal = obj as PolyLine;
            if (poligonal == null) continue;
            var pts = poligonal.GetCoordinates();
            for (int i = 1; i < pts.Count; i++) yield return new[] { t.OfPoint(pts[i-1]), t.OfPoint(pts[i]) };
        }
    }

    static double DistanciaXyMm(XYZ a, XYZ b) { return 304.8 * Math.Sqrt(Math.Pow(a.X-b.X,2) + Math.Pow(a.Y-b.Y,2)); }

    static IEnumerable<Arc> CirculosNaVista(GeometryElement geometria, Transform matriz)
    {
        foreach (var obj in geometria)
        {
            var arco = obj as Arc;
            if (arco != null && (!arco.IsBound || Math.Abs(arco.GetEndParameter(1)-arco.GetEndParameter(0)-2*Math.PI) < 1e-8))
                yield return (Arc)arco.CreateTransformed(matriz);
            var gi = obj as GeometryInstance;
            if (gi != null)
                foreach (var a in CirculosNaVista(gi.GetSymbolGeometry(), matriz.Multiply(gi.Transform))) yield return a;
        }
    }

    // Casos adversos com a curva da RFA verdadeira. O teste controla apenas o testemunho HLR;
    // a bancada de vista mede, independentemente, a exportação completa e os pixels nativos.
    static object ConferirSimbolosCirculares(Document doc, View vista, FamilyInstance fi, Assembly addin)
    {
        var tipo = addin.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.CurvasVisiveisFamilia", true);
        var exp = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        Func<object> novo = () => Activator.CreateInstance(tipo, exp, null, new object[] { vista.RightDirection, vista.UpDirection }, null);
        var vistos = tipo.GetMethod("RegistrarSimbolos", exp);
        var excluir = tipo.GetMethod("ExcluirCirculosDeModelo", exp);
        var registrar = tipo.GetMethod("Registrar", exp);
        var refinar = tipo.GetMethod("Refinar", exp);
        using (var op = new Options { View = vista })
        using (var semVista = new Options { DetailLevel = vista.DetailLevel == ViewDetailLevel.Undefined ? ViewDetailLevel.Medium : vista.DetailLevel })
        {
            var daVista = fi.get_Geometry(op);
            var doModelo = fi.get_Geometry(semVista);
            var circulos = CirculosNaVista(daVista, Transform.Identity).ToList();
            try
            {
                var aro = circulos.Where(c => Math.Abs(c.Normal.DotProduct(vista.ViewDirection)) > 0.999999)
                    .OrderBy(c => c.Radius).FirstOrDefault();
                Exigir(aro != null, "A família de regressão requer um círculo simbólico no plano de representação.");
                var a = aro.Evaluate(0,false); var b = aro.Evaluate(Math.PI,false);
                var completo = novo();
                vistos.Invoke(completo,new object[] { daVista,Transform.Identity,doc });
                excluir.Invoke(completo,new object[] { doModelo,Transform.Identity });
                var casos = new Dictionary<string,int>();
                Action<string,object,XYZ,bool,int> verificar = (nome,motor,fim,primitivaInteira,esperado) =>
                {
                    var pontos = new List<XYZ> { a, fim };
                    var args = new object[] { pontos, primitivaInteira ? new HashSet<int> { 0 } : new HashSet<int>(), 0 };
                    refinar.Invoke(motor,args);
                    int completos = (int)args[2];
                    Exigir(completos == esperado,nome + ": número incorreto de símbolos completos (" + completos + ").");
                    if (esperado == 1)
                    {
                        Exigir(pontos.Count > 8 && pontos[0].DistanceTo(pontos[pontos.Count-1]) < 1e-8 &&
                            pontos.All(p => Math.Abs(p.DistanceTo(aro.Center)-aro.Radius)*304.8 < 0.22),
                            "O círculo recuperado deve permanecer na curva verdadeira da família.");
                    }
                    else if (fim.DistanceTo(b) < 1e-8)
                        Exigir(pontos.Count == 2 && pontos[0].DistanceTo(a) < 1e-8 && pontos[1].DistanceTo(b) < 1e-8,
                            nome + ": a corda ambígua deve manter suas duas extremidades nativas.");
                    casos.Add(nome,completos);
                };
                verificar("simboloVistaDiametroInteiro",completo,b,true,1);
                verificar("intervaloRecortado",completo,b,false,0);
                verificar("cordaSemAntipoda",completo,aro.Evaluate(Math.PI/2,false),true,0);
                var somenteAresta = novo();
                registrar.Invoke(somenteAresta,new object[] { aro,Transform.Identity });
                verificar("arestaSemSimbolo",somenteAresta,b,true,0);
                using (var reta = Line.CreateBound(a,b)) registrar.Invoke(completo,new object[] { reta,Transform.Identity });
                verificar("retaConcorrente",completo,b,true,0);
                var tambemModelada = novo();
                vistos.Invoke(tambemModelada,new object[] { daVista,Transform.Identity,doc });
                excluir.Invoke(tambemModelada,new object[] { daVista,Transform.Identity });
                verificar("circuloIndependenteDaVista",tambemModelada,b,true,0);
                return new { familia=fi.Symbol.FamilyName, raioMm=aro.Radius*304.8, casos };
            }
            finally { foreach (var aro in circulos) aro.Dispose(); }
        }
    }

    static object TestarCad(UIApplication app, string pasta, Assembly[] dll)
    {
        var ui = app.ActiveUIDocument;
        var doc = ui.Document;
        var planta = ui.ActiveGraphicalView as ViewPlan;
        Exigir(planta != null, "Abra uma planta do Urbitá QA.");
        var arquivo = FamiliaComDxf(app, pasta);
        var vaso = (FamilyInstance)doc.GetElement(new ElementId(14207197));
        var nivel = (Level)doc.GetElement(vaso.LevelId);
        var origem = ((LocationPoint)vaso.Location).Point;
        var ids = new List<ElementId>();
        var vistas = new List<ViewPlan>();
        var graus = new[] { 0, 47 };
        int antes = Contar(doc);
        bool modificado = doc.IsModified;
        var resultados = new List<object>();
        object simbolosCirculares = null;
        ElementId idBacia = null;
        var visual = dll[1].GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.GeometriaVisualFamilia", true);
        var capturar = visual.GetMethod("Capturar", Stat);
        using (var grupo = new TransactionGroup(doc, "QA · transformações do CAD em famílias"))
        {
            Exigir(grupo.Start() == TransactionStatus.Started, "Falha ao iniciar QA.");
            try
            {
                using (var tx = new Transaction(doc, "Preparar duas poses e duas plantas temporárias"))
                {
                    tx.Start();
                    var simbolo = CarregarSimbolo(doc, arquivo, null);
                    for (int i = 0; i < graus.Length; i++)
                    {
                        var ponto = new XYZ(origem.X + 2 + 4*i, origem.Y + 2, nivel.ProjectElevation + 0.25);
                        var f = InstanciarNoPonto(doc, simbolo, nivel, ponto);
                        if (graus[i] != 0) ElementTransformUtils.RotateElement(doc, f.Id, Line.CreateBound(ponto, ponto + XYZ.BasisZ), graus[i]*Math.PI/180);
                        ids.Add(f.Id);
                    }
                    foreach (var estilo in new[] { DisplayStyle.HLR, DisplayStyle.Wireframe })
                    {
                        var vista = (ViewPlan)doc.GetElement(planta.Duplicate(ViewDuplicateOption.Duplicate));
                        vista.ViewTemplateId = ElementId.InvalidElementId;
                        vista.DisplayStyle = estilo;
                        vistas.Add(vista);
                    }
                    if (File.Exists(Path.Combine(pasta,"bacia.txt")))
                    {
                        var baseQa = CentroLivre(doc,origem);
                        var z = new XYZ(baseQa.X,baseQa.Y+8,nivel.ProjectElevation);
                        var w = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().First(k => k.Kind == WallKind.Basic);
                        var parede = Wall.Create(doc,Line.CreateBound(z+8*XYZ.BasisX,z-8*XYZ.BasisX),w.Id,nivel.Id,10,0,false,false);
                        idBacia = ColocarBacia(doc,new Dictionary<string,object> { { "pasta",pasta } },vaso,nivel,baseQa+0.5*XYZ.BasisZ,parede);
                    }
                    Exigir(tx.Commit() == TransactionStatus.Committed, "O Revit recusou a bancada CAD.");
                }
                if (idBacia != null)
                    simbolosCirculares = ConferirSimbolosCirculares(doc,planta,(FamilyInstance)doc.GetElement(idBacia),dll[1]);
                foreach (var vista in vistas)
                {
                    var corpos = (IDictionary)capturar.Invoke(null, new object[] { doc, vista, ids.Select(id => id.IntegerValue).ToArray() });
                    for (int i = 0; i < ids.Count; i++)
                    {
                        var f = (FamilyInstance)doc.GetElement(ids[i]);
                        var corpo = corpos[ids[i].IntegerValue];
                        Exigir(corpo != null, "O CAD deve ser visível em ambas as rotações e plantas.");
                        var pts = ((IEnumerable<XYZ>)Prop(corpo, "Arestas")).ToArray();
                        XYZ[][] nativas;
                        using (var op = new Options()) nativas = ArestasCadNativas(f.get_Geometry(op), Transform.Identity).ToArray();
                        Exigir(nativas.Length == 4 && pts.Length == 8, "A família importada deve produzir os quatro segmentos da marca CAD.");
                        var erros = nativas.Select(s => Enumerable.Range(0, 4).Min(j => Math.Min(
                            Math.Max(DistanciaXyMm(s[0],pts[2*j]), DistanciaXyMm(s[1],pts[2*j+1])),
                            Math.Max(DistanciaXyMm(s[0],pts[2*j+1]), DistanciaXyMm(s[1],pts[2*j]))))).ToArray();
                        Exigir(erros.Max() < 0.01, String.Format(CultureInfo.InvariantCulture,
                            "Deslocamento do CAD em {0} a {1}°. Erro máximo {2} mm.", vista.DisplayStyle, graus[i], erros.Max()));
                        resultados.Add(new { estilo = vista.DisplayStyle.ToString(), graus = graus[i], segmentos = nativas.Length, erroMaximoMm = erros.Max() });
                    }
                }
            }
            finally { Exigir(grupo.RollBack() == TransactionStatus.RolledBack, "A bancada CAD deve ser desfeita."); }
        }
        Exigir(resultados.Count == 4 && ids.All(id => doc.GetElement(id) == null) && Contar(doc) == antes && doc.IsModified == modificado,
            "As quatro combinações devem concluir com o modelo restaurado.");
        return new { casos = resultados, simbolosCirculares, rollback = true, mvid = dll.Select(a => a.ManifestModule.ModuleVersionId.ToString()).ToArray() };
    }
}
