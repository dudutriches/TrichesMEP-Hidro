using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

// Somente leitura. Compilar isoladamente com QaCommon.cs e Local.cs, C# 5.
// Run recebe a pasta da copia de interacao (Local.BancadaPastaUi); nao exige pedido.json nem escreve arquivos.
public static class TaskCommand
{
    private static readonly string Pasta = Path.Combine(QaCommon.Root, Local.BancadaPastaUi);
    private static readonly string Arquivo = Path.Combine(Pasta, Local.BancadaArquivoUi);
    private static readonly int[] TubosOrigem = { 14350472, 14350479, 14350486 };

    public static string Run(UIApplication app, string root)
    {
        var r = new Dictionary<string, object> { { "ok", false }, { "somenteLeitura", true }, { "project_saved", false },
            { "modo", "diagnosticoVisual" }, { "revisao", "R03" }, { "utc", DateTime.UtcNow.ToString("o") } };
        var erros = new List<object>();
        r["errosPorItem"] = erros;
        try
        {
            QaCommon.Guard(app, QaCommon.Root);
            QaCommon.Require(String.Equals(Path.GetFullPath(root).TrimEnd('\\'), Pasta, StringComparison.OrdinalIgnoreCase), "Raiz QA UI inesperada.");
            QaCommon.Require(Directory.Exists(Pasta) && (File.GetAttributes(Pasta) & FileAttributes.ReparsePoint) == 0,
                "Pasta QA UI ausente ou redirecionada.");
            UIDocument ui = app.ActiveUIDocument;
            Document doc = ui == null ? null : ui.Document;
            QaCommon.Require(doc != null && String.Equals(doc.PathName, Arquivo, StringComparison.OrdinalIgnoreCase)
                && !doc.IsLinked && !doc.IsFamilyDocument && !doc.IsModifiable, "Ative a copia QA UI exata, sem transacao aberta.");
            ViewPlan vista = ui.ActiveGraphicalView as ViewPlan;
            QaCommon.Require(vista != null && vista.Id.IntegerValue == 14350430 && !vista.IsTemplate, "Ative a planta QA esperada 14350430.");
            bool modificado = doc.IsModified;
            int[] tubosNovos = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).ToElementIds()
                .Select(id => id.IntegerValue).Where(id => id > 14350750).OrderBy(id => id).ToArray();
            int[] tubos = TubosOrigem.Concat(tubosNovos).Distinct().ToArray();
            r["tubosOrigemIds"] = TubosOrigem; r["tubosNovosIds"] = tubosNovos;
            r["criterioTubosNovos"] = "Id > 14350750 na copia QA exata.";
            r["thinLinesAtivo"] = ThinLinesOptions.AreThinLinesEnabled;
            r["unidades"] = "Pontos, caixas, comprimentos e diametros em mm; volume em mm3. Parametros Double brutos usam unidades internas Revit, acompanhados do valor formatado.";
            r["limite"] = "Geometria extraida e pertencimento ao coletor da vista nao comprovam pixels visiveis na tela.";
            r["documento"] = new { titulo = doc.Title, caminho = doc.PathName, modificado = modificado, versao = app.Application.VersionNumber };
            UIView janela = ui.GetOpenUIViews().FirstOrDefault(v => v.ViewId == vista.Id);
            r["vista"] = new { id = vista.Id.IntegerValue, nome = vista.Name, nivel = Info(doc, vista.GenLevel == null ? ElementId.InvalidElementId : vista.GenLevel.Id),
                tipo = vista.ViewType.ToString(), disciplina = vista.Discipline.ToString(), detalhe = vista.DetailLevel.ToString(), estilo = vista.DisplayStyle.ToString(),
                escala = vista.Scale, template = Info(doc, vista.ViewTemplateId), origemMm = Mm(vista.Origin), direcao = V(vista.ViewDirection),
                direita = V(vista.RightDirection), acima = V(vista.UpDirection), cropAtivo = vista.CropBoxActive, cropVisivel = vista.CropBoxVisible,
                crop = Caixa(vista.CropBox), faixa = Faixa(doc, vista), ocultacaoTemporaria = vista.IsTemporaryHideIsolateActive(),
                propriedadesTemporarias = vista.IsTemporaryViewPropertiesModeEnabled(), parametros = Parametros(vista, erros),
                cantosZoomMm = janela == null ? null : janela.GetZoomCorners().Select(Mm).ToArray(),
                janelaPixels = janela == null ? null : Retangulo(janela.GetWindowRectangle()) };
            r["formaCrop"] = Tentar(erros, "forma-crop", vista.Id.IntegerValue, delegate {
                using (var crop = vista.GetCropRegionShapeManager())
                    return crop.GetCropShape().Select(loop => loop.Select(c => new { inicioMm = Mm(c.GetEndPoint(0)), fimMm = Mm(c.GetEndPoint(1)) }).ToArray()).ToArray();
            });
            var coletados = new HashSet<int>(new FilteredElementCollector(doc, vista.Id).WhereElementIsNotElementType().ToElementIds().Select(id => id.IntegerValue));
            r["regioesPlanta"] = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_PlanRegion).WhereElementIsNotElementType()
                .Where(e => e.OwnerViewId == vista.Id).Select(e => new { id = e.Id.IntegerValue, caixa = Caixa(e.get_BoundingBox(vista)), parametros = Parametros(e, erros) }).ToArray();
            var familias = new HashSet<int>();
            r["tubos"] = tubos.Select(id => Tentar(erros, "tubo", id, delegate {
                Pipe p = doc.GetElement(new ElementId(id)) as Pipe;
                QaCommon.Require(p != null, "Tubo esperado ausente.");
                foreach (Connector c in Portas(p))
                    foreach (Connector q in Referencias(c))
                    {
                        FamilyInstance f = q.Owner as FamilyInstance;
                        if (f == null) continue;
                        familias.Add(f.Id.IntegerValue);
                        while (f.SuperComponent is FamilyInstance) { f = (FamilyInstance)f.SuperComponent; familias.Add(f.Id.IntegerValue); }
                    }
                Curve curva = ((LocationCurve)p.Location).Curve;
                XYZ a = curva.GetEndPoint(0), b = curva.GetEndPoint(1), d = b - a;
                double horizontal = Math.Sqrt(d.X * d.X + d.Y * d.Y);
                return new { id = id, origemEnsaio = TubosOrigem.Contains(id), tipo = Info(doc, p.GetTypeId()), dnMm = p.Diameter * 304.8,
                    nivel = Info(doc, p.ReferenceLevel == null ? ElementId.InvalidElementId : p.ReferenceLevel.Id), inicioMm = Mm(a), fimMm = Mm(b),
                    comprimentoMm = curva.Length * 304.8, horizontalMm = horizontal * 304.8, dzMm = d.Z * 304.8,
                    declividadeFimMenosInicioPercentual = horizontal == 0 ? (double?)null : d.Z / horizontal * 100,
                    dados = Elemento(doc, vista, p, coletados, erros), tipoParametros = Parametros(p.PipeType, erros),
                    conectores = Portas(p).Select(c => Conector(c)).ToArray() };
            })).ToArray();
            r["familiasConectadasERaizes"] = familias.OrderBy(id => id).Select(id => Tentar(erros, "familia-conectada", id, delegate {
                FamilyInstance f = (FamilyInstance)doc.GetElement(new ElementId(id));
                return new { id = id, familia = f.Symbol.FamilyName, tipo = f.Symbol.Name, tipoId = f.GetTypeId().IntegerValue,
                    pai = f.SuperComponent == null ? -1 : f.SuperComponent.Id.IntegerValue, raiz = f.SuperComponent == null,
                    hospedeiro = f.Host == null ? -1 : f.Host.Id.IntegerValue, subcomponentes = f.GetSubComponentIds().Select(e => e.IntegerValue).ToArray(),
                    transformacao = Transformacao(f.GetTransform()), dados = Elemento(doc, vista, f, coletados, erros),
                    tipoParametros = Parametros(f.Symbol, erros), conectores = Portas(f).Select(Conector).ToArray() };
            })).ToArray();
            int[] alvos = tubos.Concat(familias).Distinct().ToArray();
            r["filtros"] = vista.GetOrderedFilters().Select(id => Tentar(erros, "filtro", id.IntegerValue, delegate {
                Element f = doc.GetElement(id);
                var pf = f as ParameterFilterElement;
                var sf = f as SelectionFilterElement;
                var categorias = pf == null ? new ElementId[0] : pf.GetCategories().ToArray();
                var filtro = pf == null ? null : pf.GetElementFilter();
                return new { id = id.IntegerValue, nome = f.Name, classe = f.GetType().Name, visivel = vista.GetFilterVisibility(id),
                    habilitado = vista.GetIsFilterEnabled(id), overrides = Overrides(vista.GetFilterOverrides(id)),
                    categorias = categorias.Select(c => c.IntegerValue).ToArray(),
                    elementosCorrespondentes = alvos.Where(i => {
                        Element e = doc.GetElement(new ElementId(i));
                        return e != null && (sf != null ? sf.GetElementIds().Contains(e.Id) : pf != null && e.Category != null
                            && categorias.Contains(e.Category.Id) && (filtro == null || filtro.PassesFilter(doc, e.Id)));
                    }).ToArray() };
            })).ToArray();
            r["categorias"] = alvos.Select(i => doc.GetElement(new ElementId(i))).Where(e => e != null && e.Category != null)
                .Select(e => e.Category).GroupBy(c => c.Id.IntegerValue).Select(g => Tentar(erros, "categoria", g.Key, delegate {
                    Category c = g.First();
                    return new { id = c.Id.IntegerValue, nome = c.Name, oculta = vista.GetCategoryHidden(c.Id), overrides = Overrides(vista.GetCategoryOverrides(c.Id)) };
                })).ToArray();
            r["configuracaoTubulacao"] = Tentar(erros, "pipe-settings", -1, delegate {
                PipeSettings p = PipeSettings.GetPipeSettings(doc);
                return new { usaEscalaAnotacaoConexoes = p.UseAnnotationScaleForSingleLineFittings, tamanhoAnotacaoMm = p.FittingAnnotationSize * 304.8,
                    parametros = Parametros(p, erros) };
            });
            r["modificadoAoFinal"] = doc.IsModified;
            r["estadoModificadoPreservado"] = modificado == doc.IsModified;
            r["ok"] = true;
        }
        catch (Exception ex) { r["erro"] = ex.GetType().Name + ": " + ex.Message; }
        return QaCommon.Json.Serialize(r);
    }

    private static object Elemento(Document doc, View vista, Element e, HashSet<int> coletados, List<object> erros)
    {
        return new { classe = e.GetType().Name, categoria = e.Category == null ? null : e.Category.Name,
            noColetorDaVista = coletados.Contains(e.Id.IntegerValue), ocultoPermanentemente = e.IsHidden(vista),
            visivelIsolamentoTemporario = !vista.IsTemporaryHideIsolateActive() || vista.IsElementVisibleInTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate, e.Id),
            grupoId = e.GroupId.IntegerValue, worksetId = e.WorksetId.IntegerValue, opcaoProjeto = e.DesignOption == null ? -1 : e.DesignOption.Id.IntegerValue,
            faseCriacao = Info(doc, e.CreatedPhaseId), faseDemolicao = Info(doc, e.DemolishedPhaseId),
            caixaModelo = Caixa(e.get_BoundingBox(null)), caixaPlanta = Caixa(e.get_BoundingBox(vista)),
            overrides = Overrides(vista.GetElementOverrides(e.Id)), parametros = Parametros(e, erros),
            geometriaModeloFina = Tentar(erros, "geometria-modelo", e.Id.IntegerValue, delegate { return Geometria(e, null); }),
            geometriaPlanta = Tentar(erros, "geometria-planta", e.Id.IntegerValue, delegate { return Geometria(e, vista); }) };
    }
    private static object Faixa(Document doc, ViewPlan vista)
    {
        using (PlanViewRange faixa = vista.GetViewRange())
            return new[] { PlanViewPlane.TopClipPlane, PlanViewPlane.CutPlane, PlanViewPlane.BottomClipPlane, PlanViewPlane.ViewDepthPlane }
                .Select(p => { ElementId id = faixa.GetLevelId(p); var n = doc.GetElement(id) as Level;
                    return new { plano = p.ToString(), nivelId = id.IntegerValue, nivel = n == null ? null : n.Name, offsetMm = faixa.GetOffset(p) * 304.8,
                        cotaProjetoNivelMm = n == null ? (double?)null : n.ProjectElevation * 304.8,
                        cotaAbsolutaMm = n == null ? (double?)null : (n.ProjectElevation + faixa.GetOffset(p)) * 304.8 }; }).ToArray();
    }
    private static object Geometria(Element e, View vista)
    {
        using (var op = new Options { IncludeNonVisibleObjects = false, ComputeReferences = false })
        {
            if (vista == null) op.DetailLevel = ViewDetailLevel.Fine; else op.View = vista;
            GeometryElement g = e.get_Geometry(op);
            if (g == null) return null;
            var itens = new List<object>();
            LerGeometria(g, itens, 0);
            return new { caixa = Caixa(g.GetBoundingBox()), objetos = itens.ToArray() };
        }
    }
    private static void LerGeometria(GeometryElement g, List<object> itens, int profundidade)
    {
        if (profundidade > 8 || itens.Count >= 64) return;
        foreach (GeometryObject o in g)
        {
            if (itens.Count >= 64) break;
            var instancia = o as GeometryInstance;
            var solido = o as Solid;
            var curva = o as Curve;
            if (instancia != null) LerGeometria(instancia.GetInstanceGeometry(), itens, profundidade + 1);
            else if (solido != null) itens.Add(new { classe = "Solid", faces = solido.Faces.Size, arestas = solido.Edges.Size,
                volumeMm3 = solido.Volume * 304.8 * 304.8 * 304.8, caixa = Caixa(solido.GetBoundingBox()) });
            else if (curva != null) itens.Add(new { classe = curva.GetType().Name, comprimentoMm = curva.Length * 304.8,
                inicioMm = curva.IsBound ? Mm(curva.GetEndPoint(0)) : null, fimMm = curva.IsBound ? Mm(curva.GetEndPoint(1)) : null });
            else itens.Add(new { classe = o.GetType().Name });
        }
    }
    private static object[] Parametros(Element e, List<object> erros)
    {
        return e.Parameters.Cast<Parameter>().Where(p => p.StorageType == StorageType.Integer || Relevante(p.Definition.Name))
            .OrderBy(p => p.Definition.Name).Select(p => Tentar(erros, "parametro", e.Id.IntegerValue, delegate {
                object valor = null;
                if (p.HasValue) { if (p.StorageType == StorageType.Integer) valor = p.AsInteger();
                    else if (p.StorageType == StorageType.Double) valor = p.AsDouble();
                    else if (p.StorageType == StorageType.ElementId) valor = Info(e.Document, p.AsElementId());
                    else if (p.StorageType == StorageType.String) valor = p.AsString(); }
                return new { id = p.Id.IntegerValue, nome = p.Definition.Name, armazenamento = p.StorageType.ToString(), somenteLeitura = p.IsReadOnly,
                    valor = valor, formatado = p.StorageType == StorageType.String ? p.AsString() : p.AsValueString() };
            })).ToArray();
    }
    private static bool Relevante(string nome)
    { return new[] { "visib", "geometr", "3d", "fase", "phase", "nivel", "level", "offset", "desloc", "elev", "inclina", "decliv", "slope", "diam", "sistema", "system", "ocult", "hidden", "anota", "detail", "detalhe", "corte", "faixa", "range", "represent", "rise", "drop", "plano", "graf" }
        .Any(t => CultureInfo.GetCultureInfo("pt-BR").CompareInfo.IndexOf(nome, t, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0); }
    private static Connector[] Portas(Element e)
    {
        var p = e as Pipe; var f = e as FamilyInstance;
        ConnectorManager m = p != null ? p.ConnectorManager : f != null && f.MEPModel != null ? f.MEPModel.ConnectorManager : null;
        return m == null ? new Connector[0] : m.Connectors.Cast<Connector>().Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType != ConnectorType.Logical).OrderBy(c => c.Id).ToArray();
    }
    private static Connector[] Referencias(Connector c)
    { return c.AllRefs.Cast<Connector>().Where(q => q.Owner != null && q.Owner.Id != c.Owner.Id && q.Domain == Domain.DomainPiping && q.ConnectorType == ConnectorType.End && c.IsConnectedTo(q)).ToArray(); }
    private static object Conector(Connector c)
    { return new { id = c.Id, origemMm = Mm(c.Origin), direcao = V(c.CoordinateSystem.BasisZ), conectado = c.IsConnected,
        dnMm = c.Shape == ConnectorProfileType.Round ? (double?)c.Radius * 609.6 : null, sistema = c.PipeSystemType.ToString(),
        referencias = Referencias(c).Select(q => new { donoId = q.Owner.Id.IntegerValue, conectorId = q.Id }).ToArray() }; }
    private static object Overrides(OverrideGraphicSettings o)
    { return new { projecaoCor = Cor(o.ProjectionLineColor), projecaoEspessura = o.ProjectionLineWeight, projecaoPadraoId = o.ProjectionLinePatternId.IntegerValue,
        corteCor = Cor(o.CutLineColor), corteEspessura = o.CutLineWeight, transparencia = o.Transparency, meioTom = o.Halftone, detalhe = o.DetailLevel.ToString() }; }
    private static object Cor(Color c) { return c == null || !c.IsValid ? null : new[] { (int)c.Red, (int)c.Green, (int)c.Blue }; }
    private static object Info(Document doc, ElementId id)
    { Element e = id == null ? null : doc.GetElement(id); return new { id = id == null ? -1 : id.IntegerValue, nome = e == null ? null : e.Name, classe = e == null ? null : e.GetType().Name }; }
    private static object Caixa(BoundingBoxXYZ b)
    { return b == null ? null : new { minimoLocalMm = Mm(b.Min), maximoLocalMm = Mm(b.Max), transformacao = Transformacao(b.Transform),
        cantosMundoMm = (from x in new[] { b.Min.X, b.Max.X } from y in new[] { b.Min.Y, b.Max.Y } from z in new[] { b.Min.Z, b.Max.Z }
            select Mm(b.Transform.OfPoint(new XYZ(x, y, z)))).ToArray() }; }
    private static object Transformacao(Transform t) { return new { origemMm = Mm(t.Origin), x = V(t.BasisX), y = V(t.BasisY), z = V(t.BasisZ) }; }
    private static object Retangulo(Autodesk.Revit.DB.Rectangle r) { return new { left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom }; }
    private static double[] Mm(XYZ p) { return new[] { p.X * 304.8, p.Y * 304.8, p.Z * 304.8 }; }
    private static double[] V(XYZ p) { return new[] { p.X, p.Y, p.Z }; }
    private static object Tentar(List<object> erros, string etapa, int id, Func<object> ler)
    { try { return ler(); } catch (Exception ex) { var erro = new { etapa = etapa, id = id, erro = ex.GetType().Name + ": " + ex.Message }; erros.Add(erro); return erro; } }
}
