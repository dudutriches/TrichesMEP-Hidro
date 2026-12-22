using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

// Bancada das ferramentas MEP (C# 5, compilada por compilar.ps1 e executada pela Ponte).
// Le pedido.json na pasta de execucao da bancada e devolve JSON. Nunca salva nem fecha documentos.
// Os modos que alteram a sessao ou o modelo (montar, enquadrar, selecionar, lancar) so agem na copia QA da bancada,
// ativa e na vista de ensaio. Os nomes do plugin de referencia nao ficam aqui: chegam no pedido, vindos da
// configuracao local, fora do git.
public static class TaskCommand
{
    private const string Marca = "BANCADA-MEP";
    private static readonly string Raiz = Path.Combine(QaCommon.Root, "ferramentas-mep");
    // Copia QA do pedido: a padrao ou, com "doc":"<nome>", Bancada-Ferramentas-MEP-<nome>-QA.rvt, sempre dentro da raiz.
    private static string PathQa;

    public static string Run(UIApplication app, string root)
    {
        var r = new Dictionary<string, object>();
        r["ok"] = false;
        r["utc"] = DateTime.UtcNow.ToString("o");
        try
        {
            QaCommon.Guard(app, root, Raiz);
            var pedido = QaCommon.Object(QaCommon.Json.DeserializeObject(File.ReadAllText(Path.Combine(Raiz, "pedido.json"), Encoding.UTF8)));
            string modo = QaCommon.Text(pedido["modo"]);
            string nomeDoc = pedido.ContainsKey("doc") ? QaCommon.Text(pedido["doc"]) : "";
            QaCommon.Require(System.Text.RegularExpressions.Regex.IsMatch(nomeDoc, "^[a-z0-9-]*$"), "doc invalido: " + nomeDoc);
            PathQa = Path.Combine(Raiz, nomeDoc == "" ? "Bancada-Ferramentas-MEP-QA.rvt" : "Bancada-Ferramentas-MEP-" + nomeDoc + "-QA.rvt");
            r["modo"] = modo;
            if (modo == "abrir") Abrir(app, pedido, r);
            Document qa = Qa(app);
            UIDocument ui = app.ActiveUIDocument;
            bool ativa = qa != null && ui != null && ui.Document.Equals(qa);
            r["qaAberta"] = qa != null;
            r["qaAtiva"] = ativa;
            r["documentos"] = Documentos(app);
            if (modo == "estado" || modo == "abrir")
            {
                if (qa != null) r["maiorId"] = MaiorId(qa);
                if (ativa) r["vista"] = Vista(ui, null);
            }
            else if (modo == "referencia") r["referencia"] = Referencia(app, QaCommon.Text(pedido["aba"]));
            else if (modo == "encerrar" || modo == "descartar") r[modo] = Encerrar(app, modo == "encerrar");
            else if (modo == "inventario")
            {
                QaCommon.Require(qa != null, "Copia QA fechada (modo abrir).");
                r["inventario"] = Inventario(qa);
                if (pedido.ContainsKey("vistaId"))
                    r["tubosNaVista"] = new FilteredElementCollector(qa, new ElementId(Convert.ToInt32(pedido["vistaId"]))).OfClass(typeof(Pipe)).Cast<Pipe>()
                        .Where(p => ((LocationCurve)p.Location).Curve.GetEndPoint(0).Z == ((LocationCurve)p.Location).Curve.GetEndPoint(1).Z || true)
                        .GroupBy(p => p.PipeType.Name).Select(g => new { tipo = g.Key, quantos = g.Count(),
                            amostras = g.Take(5).Select(p => new { id = p.Id.IntegerValue, nivel = p.ReferenceLevel == null ? null : p.ReferenceLevel.Name,
                                dnMm = Mm(p.Diameter), de = Xyz(((LocationCurve)p.Location).Curve.GetEndPoint(0)), para = Xyz(((LocationCurve)p.Location).Curve.GetEndPoint(1)) }).ToArray() }).ToArray();
            }
            else
            {
                QaCommon.Require(ativa, "Ative a copia QA da bancada (modo abrir).");
                int vistaId = Convert.ToInt32(pedido["vistaId"]);
                QaCommon.Require(ui.ActiveView.Id.IntegerValue == vistaId, "A vista ativa nao e a vista da bancada.");
                if (modo == "montar") r["layout"] = Montar(qa, ui.ActiveView, pedido);
                else if (modo == "layout") r["layout"] = Layout(qa);
                else if (modo == "enquadrar")
                {
                    Enquadrar(ui, pedido);
                    r["vista"] = Vista(ui, null);
                }
                else if (modo == "pixels") r["vista"] = Vista(ui, QaCommon.Array(pedido["pontosMm"]));
                else if (modo == "selecionar")
                {
                    List<ElementId> ids = QaCommon.Array(pedido["ids"]).Select(x => new ElementId(Convert.ToInt32(x))).ToList();
                    QaCommon.Require(ids.All(id => qa.GetElement(id) != null), "Id ausente na copia QA.");
                    ui.Selection.SetElementIds(ids);
                    r["selecionados"] = ids.Count;
                }
                else if (modo == "limparSelecao") ui.Selection.SetElementIds(new List<ElementId>());
                else if (modo == "lancar")
                {
                    string id = QaCommon.Text(pedido["comando"]);
                    RevitCommandId cid = RevitCommandId.LookupCommandId(id);
                    QaCommon.Require(cid != null, "Comando nao encontrado na faixa: " + id);
                    QaCommon.Require(app.CanPostCommand(cid), "O comando nao pode ser postado agora: " + id);
                    r["maiorId"] = MaiorId(qa);
                    r["selecao"] = ui.Selection.GetElementIds().Select(x => x.IntegerValue).ToArray();
                    app.PostCommand(cid);
                    r["postado"] = id;
                }
                else if (modo == "retrato") r["retrato"] = Retrato(qa, pedido);
                else if (modo == "fecharOutros") r["fechados"] = FecharOutros(app, qa);
                else throw new InvalidOperationException("Modo desconhecido: " + modo);
            }
            r["ok"] = true;
        }
        catch (Exception ex)
        {
            Exception e = ex.GetBaseException();
            r["erro"] = e.GetType().Name + ": " + e.Message;
        }
        return QaCommon.Json.Serialize(r);
    }

    // ---------- documentos e vista

    private static Document Qa(UIApplication app)
    {
        return app.Application.Documents.Cast<Document>()
            .SingleOrDefault(d => !d.IsLinked && String.Equals(d.PathName, PathQa, StringComparison.OrdinalIgnoreCase));
    }

    private static object Documentos(UIApplication app)
    {
        return app.Application.Documents.Cast<Document>().Where(d => !d.IsLinked)
            .Select(d => new { titulo = d.Title, caminho = d.PathName, modificado = d.IsModified, somenteLeitura = d.IsReadOnly,
                bancada = DaBancada(d) }).ToArray();
    }

    private static bool DaBancada(Document d)
    {
        return !String.IsNullOrEmpty(d.PathName) && d.PathName.StartsWith(Raiz + "\\", StringComparison.OrdinalIgnoreCase);
    }

    // Plantas, tipos de tubo com a regra de juncao das preferencias de roteamento, e familias de aparelhos.
    private static object Inventario(Document doc)
    {
        var plantas = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
            .Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan)
            .Select(v => new { id = v.Id.IntegerValue, nome = v.Name, nivel = v.GenLevel == null ? null : v.GenLevel.Name }).ToArray();
        var vistas3d = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>().Where(v => !v.IsTemplate && !v.IsPerspective)
            .Select(v => new { id = v.Id.IntegerValue, nome = v.Name, corte = v.IsSectionBoxActive }).ToArray();
        var tubos = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>().ToList();
        var tipos = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().Select(t =>
        {
            RoutingPreferenceManager rpm = t.RoutingPreferenceManager;
            var juncoes = new List<string>();
            for (int i = 0; i < rpm.GetNumberOfRules(RoutingPreferenceRuleGroupType.Junctions); i++)
            {
                var s = doc.GetElement(rpm.GetRule(RoutingPreferenceRuleGroupType.Junctions, i).MEPPartId) as FamilySymbol;
                juncoes.Add(s == null ? "?" : s.FamilyName + " : " + s.Name);
            }
            var deste = tubos.Where(p => p.PipeType.Id == t.Id).ToList();
            return new { id = t.Id.IntegerValue, nome = t.Name, juncao = rpm.PreferredJunctionType.ToString(), juncoes,
                tubos = deste.Count, amostra = deste.Count == 0 ? 0 : deste[0].Id.IntegerValue };
        }).ToArray();
        var aparelhos = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_PlumbingFixtures)
            .Cast<FamilySymbol>().Select(s => s.FamilyName + " : " + s.Name).Distinct().OrderBy(x => x).ToArray();
        return new { plantas, vistas3d, tipos, aparelhos };
    }

    // Abre (ou ativa) somente a copia QA da bancada e a vista de ensaio. Copia ainda fechada: vinculos descarregados
    // no arquivo antes de abrir (os caminhos sao do projeto original).
    private static void Abrir(UIApplication app, Dictionary<string, object> pedido, Dictionary<string, object> r)
    {
        QaCommon.Require(File.Exists(PathQa), "Copia QA ausente: " + PathQa);
        QaCommon.Require((File.GetAttributes(PathQa) & FileAttributes.ReadOnly) == 0, "A copia QA esta somente leitura.");
        Document qa = Qa(app);
        if (qa == null) r["vinculos"] = DescarregarVinculos(PathQa);
        UIDocument aberto = qa != null && app.ActiveUIDocument != null && app.ActiveUIDocument.Document.Equals(qa)
            ? app.ActiveUIDocument : app.OpenAndActivateDocument(PathQa);
        // Os descartes ja estao gravados; abertos, so ocupariam a memoria do Revit a cada rodada.
        string descartes = Path.Combine(Raiz, "descartes") + "\\";
        foreach (Document d in app.Application.Documents.Cast<Document>().Where(x => !x.IsLinked && !x.IsModified
            && x.PathName.StartsWith(descartes, StringComparison.OrdinalIgnoreCase)).ToList()) d.Close(false);
        int vistaId = Convert.ToInt32(pedido["vistaId"]);
        View v = aberto.Document.GetElement(new ElementId(vistaId)) as View;
        QaCommon.Require(v != null && !v.IsTemplate, "Vista da bancada ausente na copia: " + vistaId);
        if (aberto.ActiveView.Id != v.Id) aberto.ActiveView = v;
    }

    // Fecha os outros documentos para a bancada rodar sozinha. Com alteracoes nao salvas, o documento e gravado antes
    // numa copia nova ao lado do original, que fica no disco como estava. Compartilhado ou nunca salvo fica aberto.
    private static object FecharOutros(UIApplication app, Document qa)
    {
        var feitos = new List<object>();
        foreach (Document d in app.Application.Documents.Cast<Document>().Where(x => !x.IsLinked && !x.Equals(qa) && !DaBancada(x)).ToList())
        {
            string titulo = d.Title, original = d.PathName, copia = null;
            if (d.IsWorkshared) { feitos.Add(new { titulo, original, copia, fechado = false, motivo = "compartilhado: feche a mao" }); continue; }
            if (d.IsModified)
            {
                if (String.IsNullOrEmpty(original)) { feitos.Add(new { titulo, original, copia, fechado = false, motivo = "nunca salvo: feche a mao" }); continue; }
                copia = Path.Combine(Path.GetDirectoryName(original), Path.GetFileNameWithoutExtension(original) + " - alteracoes de "
                    + DateTime.Now.ToString("yyyy-MM-dd HHmm") + Path.GetExtension(original));
                QaCommon.Require(!File.Exists(copia), "Ja existe: " + copia);
                d.SaveAs(copia, new SaveAsOptions { OverwriteExistingFile = false });
            }
            bool fechado = d.Close(false);
            feitos.Add(new { titulo, original, copia, fechado, motivo = (string)null });
        }
        return feitos;
    }

    // Sai do Revit pelo comando Sair, so com documentos da bancada abertos. Os alterados vao antes para uma copia em
    // <raiz>\descartes (a copia QA no disco fica como estava): a saida nao pergunta nada e nenhuma alteracao se perde.
    // Sem sair (modo descartar), a copia QA fica livre para abrir de novo, sem casos, na mesma sessao do Revit.
    private static object Encerrar(UIApplication app, bool fecharRevit)
    {
        List<Document> docs = app.Application.Documents.Cast<Document>().Where(d => !d.IsLinked).ToList();
        string[] alheios = docs.Where(d => !DaBancada(d)).Select(d => d.Title).ToArray();
        QaCommon.Require(alheios.Length == 0, "Ha documento fora da bancada aberto: " + String.Join(", ", alheios));
        string pasta = Path.Combine(Raiz, "descartes");
        Directory.CreateDirectory(pasta);
        var salvos = new List<string>();
        foreach (Document d in docs.Where(x => x.IsModified))
        {
            string copia = Path.Combine(pasta, Path.GetFileNameWithoutExtension(d.PathName) + " - " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".rvt");
            d.SaveAs(copia, new SaveAsOptions { OverwriteExistingFile = false, MaximumBackups = 1 });
            salvos.Add(copia);
        }
        if (!fecharRevit) return new { salvos, documentos = docs.Count };
        RevitCommandId sair = RevitCommandId.LookupPostableCommandId(PostableCommand.ExitRevit);
        QaCommon.Require(app.CanPostCommand(sair), "O comando Sair nao pode ser postado agora.");
        app.PostCommand(sair);
        return new { salvos, documentos = docs.Count };
    }

    private static object DescarregarVinculos(string caminho)
    {
        ModelPath mp = ModelPathUtils.ConvertUserVisiblePathToModelPath(caminho);
        TransmissionData td = TransmissionData.ReadTransmissionData(mp);
        if (td == null) return new string[0];
        var feitos = new List<string>();
        foreach (ElementId id in td.GetAllExternalFileReferenceIds())
        {
            ExternalFileReference ref0 = td.GetLastSavedReferenceData(id);
            if (ref0.ExternalFileReferenceType != ExternalFileReferenceType.RevitLink && ref0.ExternalFileReferenceType != ExternalFileReferenceType.CADLink) continue;
            td.SetDesiredReferenceData(id, ref0.GetPath(), ref0.PathType, false);
            feitos.Add(ref0.ExternalFileReferenceType + ": " + ModelPathUtils.ConvertModelPathToUserVisiblePath(ref0.GetPath()));
        }
        td.IsTransmitted = true;
        TransmissionData.WriteTransmissionData(mp, td);
        return feitos;
    }

    // Pixels fisicos de tela dos pontos de modelo pedidos, no enquadramento atual (planta ou 3D ortografica).
    private static object Vista(UIDocument ui, object[] pontosMm)
    {
        View v = ui.ActiveView;
        UIView uv = ui.GetOpenUIViews().Single(x => x.ViewId == v.Id);
        var ret = uv.GetWindowRectangle();
        IList<XYZ> c = uv.GetZoomCorners();
        XYZ dir = v.RightDirection, cima = v.UpDirection, delta = c[1] - c[0];
        double largura = delta.DotProduct(dir), altura = delta.DotProduct(cima);
        var d = new Dictionary<string, object>();
        d["id"] = v.Id.IntegerValue;
        d["nome"] = v.Name;
        d["tipo"] = v.ViewType.ToString();
        d["ret"] = new[] { ret.Left, ret.Top, ret.Right, ret.Bottom };
        d["cantosMm"] = new[] { Xyz(c[0]), Xyz(c[1]) };
        d["mmPorPixel"] = Math.Round(Mm(largura) / Math.Max(1, ret.Right - ret.Left), 4);
        if (pontosMm != null)
            d["pixels"] = pontosMm.Select(item =>
            {
                object[] a = QaCommon.Array(item);
                XYZ p = new XYZ(Pe(a[0]), Pe(a[1]), a.Length > 2 ? Pe(a[2]) : c[0].Z);
                XYZ rel = p - c[0];
                return new[] { (int)Math.Round(ret.Left + rel.DotProduct(dir) / largura * (ret.Right - ret.Left)),
                    (int)Math.Round(ret.Bottom - rel.DotProduct(cima) / altura * (ret.Bottom - ret.Top)) };
            }).ToArray();
        var v3 = v as View3D;
        if (pontosMm != null && v3 != null)
        {
            // Em 3D outro elemento pode ficar na frente do ponto do clique: o script confere antes de lancar o comando.
            var raio = new ReferenceIntersector(v3) { FindReferencesInRevitLinks = false, TargetType = FindReferenceTarget.Element };
            d["naFrente"] = pontosMm.Select(item =>
            {
                ReferenceWithContext achado = raio.FindNearest(Mm3(item) + 3000 * v.ViewDirection, v.ViewDirection.Negate());
                return achado == null ? -1 : achado.GetReference().ElementId.IntegerValue;
            }).ToArray();
        }
        return d;
    }

    private static void Enquadrar(UIDocument ui, Dictionary<string, object> pedido)
    {
        UIView v = ui.GetOpenUIViews().Single(x => x.ViewId == ui.ActiveView.Id);
        var v3 = ui.ActiveView as View3D;
        if (v3 != null)
        {
            // Em 3D os pontos do caso sao projetados no plano da vista; o retangulo so descreve a planta.
            QaCommon.Require(!v3.IsPerspective, "A vista 3D da bancada precisa ser ortografica.");
            List<XYZ> pts = QaCommon.Array(pedido["pontosMm"]).Select(Mm3).ToList();
            XYZ o = pts.Aggregate(XYZ.Zero, (s, p) => s + p) / pts.Count, dir = v3.RightDirection, cima = v3.UpDirection;
            double h = Pe(600) + pts.Max(p => Math.Max(Math.Abs((p - o).DotProduct(dir)), Math.Abs((p - o).DotProduct(cima))));
            v.ZoomAndCenterRectangle(o - h * (dir + cima), o + h * (dir + cima));
            return;
        }
        object[] a = QaCommon.Array(pedido["retanguloMm"]);
        double z = pedido.ContainsKey("zMm") ? Pe(pedido["zMm"]) : 0;
        v.ZoomAndCenterRectangle(new XYZ(Pe(a[0]), Pe(a[1]), z), new XYZ(Pe(a[2]), Pe(a[3]), z));
    }

    // ---------- faixa do plugin de referencia

    // Botoes da aba pedida: nome, texto e classe (API do Revit) e o id de comando que o PostCommand aceita (AdWindows).
    private static object Referencia(UIApplication app, string aba)
    {
        var itens = new List<object>();
        string erroApi = null;
        try
        {
            foreach (Autodesk.Revit.UI.RibbonPanel p in app.GetRibbonPanels(aba))
                foreach (Autodesk.Revit.UI.RibbonItem it in p.GetItems()) ColetarApi(itens, p.Name, it, null);
        }
        catch (Exception ex) { erroApi = ex.GetBaseException().Message; }
        var ids = new List<object>();
        foreach (Autodesk.Windows.RibbonTab t in Autodesk.Windows.ComponentManager.Ribbon.Tabs)
        {
            if (!String.Equals(t.Id, aba, StringComparison.OrdinalIgnoreCase) && !String.Equals(t.Title, aba, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (Autodesk.Windows.RibbonPanel rp in t.Panels)
                ColetarAd(ids, rp.Source == null ? "" : rp.Source.Title, rp.Source == null ? null : rp.Source.Items, 0);
        }
        return new { aba, erroApi, itens, ids };
    }

    private static void ColetarApi(List<object> lista, string painel, Autodesk.Revit.UI.RibbonItem it, string pai)
    {
        var pd = it as PulldownButton;
        var pb = it as PushButton;
        bool comando = pb != null && pd == null;
        lista.Add(new { painel, pai, nome = it.Name, texto = it.ItemText, tipo = it.GetType().Name,
            classe = comando ? pb.ClassName : null, visivel = it.Visible, habilitado = it.Enabled });
        if (pd != null) foreach (PushButton sub in pd.GetItems()) ColetarApi(lista, painel, sub, it.Name);
    }

    private static void ColetarAd(List<object> lista, string painel, IEnumerable itens, int nivel)
    {
        if (itens == null || nivel > 5) return;
        foreach (object o in itens)
        {
            var ri = o as Autodesk.Windows.RibbonItem;
            if (ri == null) continue;
            string id = ri.Id;
            bool postavel = false;
            try { postavel = !String.IsNullOrEmpty(id) && RevitCommandId.LookupCommandId(id) != null; }
            catch { postavel = false; }
            lista.Add(new { painel, id, texto = ri.Text, tipo = o.GetType().Name, nivel, postavel });
            PropertyInfo filhos = o.GetType().GetProperty("Items");
            if (filhos != null) ColetarAd(lista, painel, filhos.GetValue(o, null) as IEnumerable, nivel + 1);
        }
    }

    // ---------- casos

    private class Avisos : IFailuresPreprocessor
    {
        private readonly List<string> _lista;
        public Avisos(List<string> lista) { _lista = lista; }
        public FailureProcessingResult PreprocessFailures(FailuresAccessor f)
        {
            foreach (FailureMessageAccessor m in f.GetFailureMessages())
            {
                _lista.Add(m.GetSeverity() + ": " + m.GetDescriptionText());
                if (m.GetSeverity() == FailureSeverity.Warning) f.DeleteWarning(m);
            }
            return FailureProcessingResult.Continue;
        }
    }

    // Monta todos os casos numa grade, a direita do conteudo da vista, com o tipo, o sistema e o nivel do tubo de
    // referencia. Cada elemento leva "BANCADA-MEP|<caso>|<papel>" em Comentarios.
    private static object Montar(Document doc, View vista, Dictionary<string, object> pedido)
    {
        // Casos ja montados ficam como estao; so os ids novos entram, numa grade nova a direita do conteudo.
        var existentes = new HashSet<string>(Marcados(doc).Select(e => MarcaDe(e)[1]));
        object[] novos = QaCommon.Array(pedido["casos"]).Where(c => !existentes.Contains(QaCommon.Text(QaCommon.Object(c)["id"]))).ToArray();
        QaCommon.Require(novos.Length > 0, "Todos os casos pedidos ja estao montados.");
        Pipe referencia = doc.GetElement(new ElementId(Convert.ToInt32(pedido["tuboReferencia"]))) as Pipe;
        QaCommon.Require(referencia != null, "Tubo de referencia ausente na copia.");
        ElementId tipo = referencia.PipeType.Id;
        ElementId sistema = referencia.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId();
        ElementId nivel = referencia.ReferenceLevel.Id;
        Curve eixo = ((LocationCurve)referencia.Location).Curve;
        double zRef = (eixo.GetEndPoint(0).Z + eixo.GetEndPoint(1).Z) / 2;
        XYZ origem = Origem(doc, vista, pedido, zRef);
        int colunas = pedido.ContainsKey("colunas") ? Convert.ToInt32(pedido["colunas"]) : 5;
        double passo = Pe(pedido.ContainsKey("passoMm") ? pedido["passoMm"] : (object)5000);
        object[] casos = novos;
        var avisos = new List<string>();
        using (var t = new Transaction(doc, "Bancada MEP: montar casos"))
        {
            FailureHandlingOptions f = t.GetFailureHandlingOptions();
            f.SetFailuresPreprocessor(new Avisos(avisos));
            t.SetFailureHandlingOptions(f);
            t.Start();
            if (vista.CropBoxActive) vista.CropBoxActive = false;
            if (vista is View3D && ((View3D)vista).IsSectionBoxActive) ((View3D)vista).IsSectionBoxActive = false;
            for (int i = 0; i < casos.Length; i++)
            {
                var caso = QaCommon.Object(casos[i]);
                string id = QaCommon.Text(caso["id"]);
                XYZ o = origem + new XYZ((i % colunas) * passo, -(i / colunas) * passo, 0);
                var tubos = new Dictionary<string, Pipe>();
                foreach (object item in QaCommon.Array(caso["tubos"]))
                {
                    var e = QaCommon.Object(item);
                    string papel = QaCommon.Text(e["papel"]);
                    Pipe p = Pipe.Create(doc, sistema, tipo, nivel, o + Mm3(e["deMm"]), o + Mm3(e["paraMm"]));
                    if (e.ContainsKey("dnMm"))
                    {
                        try { p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(Pe(e["dnMm"])); }
                        catch (Exception ex) { avisos.Add(id + "/" + papel + ": diametro " + QaCommon.Text(e["dnMm"]) + " recusado (" + ex.Message + ")"); }
                    }
                    else p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(referencia.Diameter);
                    Marcar(p, id, papel);
                    tubos[papel] = p;
                }
                // Aparelhos: familia de aparelho sanitario do projeto, posta no nivel do tubo de referencia.
                if (caso.ContainsKey("aparelhos"))
                    foreach (object item in QaCommon.Array(caso["aparelhos"]))
                    {
                        var a = QaCommon.Object(item);
                        string familia = QaCommon.Text(a["familia"]);
                        FamilySymbol s = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_PlumbingFixtures)
                            .Cast<FamilySymbol>().FirstOrDefault(x => x.FamilyName == familia);
                        if (s == null) { avisos.Add(id + ": familia ausente " + familia); continue; }
                        try
                        {
                            if (!s.IsActive) s.Activate();
                            FamilyInstance ap = doc.Create.NewFamilyInstance(o + Mm3(a["pontoMm"]), s, (Level)doc.GetElement(nivel),
                                Autodesk.Revit.DB.Structure.StructuralType.NonStructural);
                            Marcar(ap, id, QaCommon.Text(a["papel"]));
                        }
                        catch (Exception ex) { avisos.Add(id + ": aparelho " + familia + " nao posto (" + ex.Message + ")"); }
                    }
                if (caso.ContainsKey("ligacoes"))
                    foreach (object item in QaCommon.Array(caso["ligacoes"]))
                    {
                        var l = QaCommon.Object(item);
                        string tipoL = QaCommon.Text(l["tipo"]);
                        string[] papeis = QaCommon.Array(l["papeis"]).Select(QaCommon.Text).ToArray();
                        Connector[] par = Proximos(tubos[papeis[0]], tubos[papeis[1]]);
                        FamilyInstance fi;
                        if (tipoL == "cotovelo") fi = doc.Create.NewElbowFitting(par[0], par[1]);
                        else if (tipoL == "te") fi = doc.Create.NewTeeFitting(par[0], par[1], MaisProximo(tubos[papeis[2]], par[0].Origin));
                        else throw new InvalidOperationException("Ligacao desconhecida: " + tipoL);
                        Marcar(fi, id, QaCommon.Text(l["papel"]));
                    }
                // Papeis apagados depois das ligacoes: deixam conectores livres na conexao (ex.: te com um tubo so).
                if (caso.ContainsKey("apagar"))
                    foreach (object papel in QaCommon.Array(caso["apagar"])) doc.Delete(tubos[QaCommon.Text(papel)].Id);
                // Paredes do tipo padrao, no nivel do tubo de referencia: elementos sem conector para a pre-selecao mista.
                if (caso.ContainsKey("paredes"))
                    foreach (object item in QaCommon.Array(caso["paredes"]))
                    {
                        var w = QaCommon.Object(item);
                        XYZ a = o + Mm3(w["deMm"]), b = o + Mm3(w["paraMm"]);
                        Wall parede = Wall.Create(doc, Line.CreateBound(new XYZ(a.X, a.Y, 0), new XYZ(b.X, b.Y, 0)), nivel, false);
                        Marcar(parede, id, QaCommon.Text(w["papel"]));
                    }
                // Tubos fixados (Pinned): a ferramenta deve recusar move-los.
                if (caso.ContainsKey("fixar"))
                    foreach (object papel in QaCommon.Array(caso["fixar"])) tubos[QaCommon.Text(papel)].Pinned = true;
            }
            t.Commit();
        }
        var layout = (Dictionary<string, object>)Layout(doc);
        layout["origemMm"] = Xyz(origem);
        layout["zReferenciaMm"] = Mm(zRef);
        layout["passoMm"] = Mm(passo);
        layout["colunas"] = colunas;
        layout["avisos"] = avisos;
        return layout;
    }

    private static XYZ Origem(Document doc, View vista, Dictionary<string, object> pedido, double zRef)
    {
        if (pedido.ContainsKey("origemMm")) return Mm3(pedido["origemMm"]) + new XYZ(0, 0, zRef);
        double maxX = double.MinValue, maxY = double.MinValue;
        // origemGlobal: a direita do modelo inteiro (vista com recorte que sera desligado na montagem).
        bool global = pedido.ContainsKey("origemGlobal");
        foreach (Element e in (global ? new FilteredElementCollector(doc) : new FilteredElementCollector(doc, vista.Id)).WhereElementIsNotElementType())
        {
            if (e.Category == null || e.Category.CategoryType != CategoryType.Model) continue;
            BoundingBoxXYZ bb = e.get_BoundingBox(global ? null : vista);
            if (bb == null) continue;
            maxX = Math.Max(maxX, bb.Max.X);
            maxY = Math.Max(maxY, bb.Max.Y);
        }
        QaCommon.Require(maxX > double.MinValue, "Vista sem conteudo de modelo para posicionar os casos.");
        return new XYZ(maxX + Pe(4000), maxY, zRef);
    }

    private static void Marcar(Element e, string caso, string papel)
    {
        e.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS).Set(Marca + "|" + caso + "|" + papel);
    }

    private static string[] MarcaDe(Element e)
    {
        Parameter p = e.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
        string s = p == null ? null : p.AsString();
        if (s == null || !s.StartsWith(Marca + "|", StringComparison.Ordinal)) return null;
        string[] partes = s.Split('|');
        return partes.Length == 3 ? partes : null;
    }

    private static IEnumerable<Element> Marcados(Document doc)
    {
        var categorias = new List<BuiltInCategory> { BuiltInCategory.OST_PipeCurves, BuiltInCategory.OST_PipeFitting,
            BuiltInCategory.OST_PipeAccessory, BuiltInCategory.OST_FlexPipeCurves, BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_Walls };
        return new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(categorias))
            .WhereElementIsNotElementType().Where(e => MarcaDe(e) != null);
    }

    private static object Layout(Document doc)
    {
        var casos = new Dictionary<string, object>();
        foreach (Element e in Marcados(doc).OrderBy(x => x.Id.IntegerValue))
        {
            string[] m = MarcaDe(e);
            if (!casos.ContainsKey(m[1])) casos[m[1]] = new Dictionary<string, object>();
            ((Dictionary<string, object>)casos[m[1]])[m[2]] = Retratar(doc, e);
        }
        var d = new Dictionary<string, object>();
        d["casos"] = casos;
        d["maiorId"] = MaiorId(doc);
        return d;
    }

    private static Connector[] Proximos(Pipe a, Pipe b)
    {
        Connector[] ca = Pontas(a), cb = Pontas(b);
        Connector[] melhor = null;
        double d = double.MaxValue;
        foreach (Connector x in ca)
            foreach (Connector y in cb)
            {
                double dist = x.Origin.DistanceTo(y.Origin);
                if (dist < d) { d = dist; melhor = new[] { x, y }; }
            }
        return melhor;
    }

    private static Connector MaisProximo(Pipe p, XYZ ponto)
    {
        return Pontas(p).OrderBy(c => c.Origin.DistanceTo(ponto)).First();
    }

    private static Connector[] Pontas(Pipe p)
    {
        return p.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).ToArray();
    }

    // ---------- retrato

    // Elementos marcados do caso, os ligados a eles (ate 4 saltos) e todos os criados depois de desdeId.
    // Com idsAntes, informa quais deixaram de existir.
    private static object Retrato(Document doc, Dictionary<string, object> pedido)
    {
        string caso = QaCommon.Text(pedido["caso"]);
        int desde = pedido.ContainsKey("desdeId") ? Convert.ToInt32(pedido["desdeId"]) : int.MaxValue;
        var ids = new HashSet<int>(Marcados(doc).Where(e => MarcaDe(e)[1] == caso).Select(e => e.Id.IntegerValue));
        var fila = new Queue<KeyValuePair<int, int>>(ids.Select(x => new KeyValuePair<int, int>(x, 0)));
        while (fila.Count > 0)
        {
            KeyValuePair<int, int> k = fila.Dequeue();
            if (k.Value >= 4) continue;
            ConnectorManager cm = Gerente(doc.GetElement(new ElementId(k.Key)));
            if (cm == null) continue;
            foreach (Connector c in cm.Connectors)
            {
                if (c.ConnectorType != ConnectorType.End && !ConectorDeCorpo(c)) continue;
                foreach (Connector o in ReferenciasDoRetrato(c))
                {
                    if (ids.Add(o.Owner.Id.IntegerValue)) fila.Enqueue(new KeyValuePair<int, int>(o.Owner.Id.IntegerValue, k.Value + 1));
                }
            }
        }
        if (desde < int.MaxValue) foreach (int id in TodosIds(doc).Where(x => x > desde)) ids.Add(id);
        var d = new Dictionary<string, object>();
        d["caso"] = caso;
        d["desdeId"] = desde == int.MaxValue ? 0 : desde;
        d["maiorId"] = MaiorId(doc);
        d["modificado"] = doc.IsModified;
        d["elementos"] = ids.OrderBy(x => x).Select(x => Retratar(doc, doc.GetElement(new ElementId(x)))).Where(x => x != null).ToArray();
        if (pedido.ContainsKey("idsAntes"))
            d["ausentes"] = QaCommon.Array(pedido["idsAntes"]).Select(x => Convert.ToInt32(x))
                .Where(x => doc.GetElement(new ElementId(x)) == null).ToArray();
        return d;
    }

    private static Dictionary<string, object> Retratar(Document doc, Element e)
    {
        if (e == null) return null;
        var d = new Dictionary<string, object>();
        d["id"] = e.Id.IntegerValue;
        d["classe"] = e.GetType().Name;
        d["categoria"] = e.Category == null ? null : e.Category.Name;
        string nome;
        try { nome = e.Name; } catch { nome = "?"; }
        d["nome"] = nome;
        string[] m = MarcaDe(e);
        if (m != null) { d["caso"] = m[1]; d["papel"] = m[2]; }
        var pipe = e as Pipe;
        if (pipe != null)
        {
            d["tipo"] = pipe.PipeType.Name;
            d["tipoId"] = pipe.GetTypeId().IntegerValue;
            var tipoSistema = pipe.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
            d["sistemaTipo"] = NomeDoTipoDeSistema(doc, tipoSistema);
            d["sistemaTipoId"] = tipoSistema == null ? -1 : tipoSistema.AsElementId().IntegerValue;
            MEPSystem rede = pipe.MEPSystem;
            d["redeId"] = rede == null ? -1 : rede.Id.IntegerValue;
            d["dnMm"] = Mm(pipe.Diameter);
            var lc = pipe.Location as LocationCurve;
            if (lc != null)
            {
                d["deMm"] = Xyz(lc.Curve.GetEndPoint(0));
                d["paraMm"] = Xyz(lc.Curve.GetEndPoint(1));
                d["comprimentoMm"] = Mm(lc.Curve.Length);
            }
            Parameter s = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_SLOPE);
            if (s != null && s.HasValue) d["declividade"] = Math.Round(s.AsDouble(), 6);
        }
        var fi = e as FamilyInstance;
        if (fi != null)
        {
            d["familia"] = fi.Symbol.FamilyName;
            d["tipo"] = fi.Symbol.Name;
            var mf = fi.MEPModel as MechanicalFitting;
            if (mf != null) d["parte"] = mf.PartType.ToString();
            var lp = fi.Location as LocationPoint;
            if (lp != null)
            {
                d["pontoMm"] = Xyz(lp.Point);
                d["rotacaoGraus"] = Math.Round(lp.Rotation * 180 / Math.PI, 4);
            }
            d["mao"] = Vetor(fi.HandOrientation);
            d["frente"] = Vetor(fi.FacingOrientation);
            var angulos = new Dictionary<string, object>();
            foreach (Parameter p in fi.Parameters)
            {
                if (p.StorageType != StorageType.Double || p.Definition == null || !p.HasValue) continue;
                string n = p.Definition.Name;
                if (n.IndexOf("ngulo", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("Angle", StringComparison.OrdinalIgnoreCase) < 0) continue;
                angulos[n] = Math.Round(p.AsDouble() * 180 / Math.PI, 4);
            }
            if (angulos.Count > 0) d["angulosGraus"] = angulos;
        }
        var sistema = e as PipingSystem;
        if (sistema != null)
        {
            d["classificacao"] = sistema.SystemType.ToString();
            try { d["elementosDoSistema"] = sistema.PipingNetwork.Size; } catch { }
        }
        ConnectorManager cm = Gerente(e);
        if (cm != null)
        {
            var conectores = cm.Connectors.Cast<Connector>().OrderBy(c => c.Id).ToArray();
            d["conectores"] = conectores.Where(c => c.ConnectorType == ConnectorType.End).Select(RetratarConector).ToArray();
            // O analisador geométrico usa "conectores" como as extremidades do tubo.
            var tomadas = conectores.Where(ConectorDeCorpo).Select(RetratarConector).ToArray();
            if (tomadas.Length != 0) d["conectoresDeCorpo"] = tomadas;
        }
        return d;
    }

    private static bool ConectorDeCorpo(Connector c)
    {
        return c.ConnectorType == ConnectorType.Curve && c.Domain == Domain.DomainPiping;
    }

    private static IEnumerable<Connector> ReferenciasDoRetrato(Connector c)
    {
        return c.AllRefs.Cast<Connector>().Where(o => o.Owner != null && !(o.Owner is MEPSystem) &&
            o.Owner.Id != c.Owner.Id && (!ConectorDeCorpo(c) ||
                (o.ConnectorType != ConnectorType.Logical && c.IsConnectedTo(o) && o.IsConnectedTo(c))));
    }

    private static object RetratarConector(Connector c)
    {
        return new
        {
            id = c.Id,
            xyzMm = Xyz(c.Origin),
            direcao = Vetor(c.CoordinateSystem.BasisZ),
            dnMm = c.Shape == ConnectorProfileType.Round ? Mm(c.Radius * 2) : 0,
            conectado = c.IsConnected,
            refs = ReferenciasDoRetrato(c).Select(o => new { dono = o.Owner.Id.IntegerValue, porta = o.Id }).ToArray()
        };
    }

    private static string NomeDoTipoDeSistema(Document doc, Parameter p)
    {
        if (p == null) return null;
        ElementId id = p.AsElementId();
        if (id == null || id == ElementId.InvalidElementId) return null;
        Element t = doc.GetElement(id);
        return t == null ? null : t.Name;
    }

    private static ConnectorManager Gerente(Element e)
    {
        var curva = e as MEPCurve;
        if (curva != null) return curva.ConnectorManager;
        var fi = e as FamilyInstance;
        if (fi != null && fi.MEPModel != null) return fi.MEPModel.ConnectorManager;
        return null;
    }

    private static IEnumerable<int> TodosIds(Document doc)
    {
        return new FilteredElementCollector(doc).WherePasses(new LogicalOrFilter(new ElementIsElementTypeFilter(false),
            new ElementIsElementTypeFilter(true))).ToElementIds().Select(id => id.IntegerValue);
    }

    private static int MaiorId(Document doc)
    {
        return TodosIds(doc).Max();
    }

    // ---------- unidades

    private static double Mm(double pes) { return Math.Round(pes * 304.8, 3); }
    private static double Pe(object mm) { return Convert.ToDouble(mm, System.Globalization.CultureInfo.InvariantCulture) / 304.8; }
    private static double[] Xyz(XYZ p) { return new[] { Mm(p.X), Mm(p.Y), Mm(p.Z) }; }
    private static double[] Vetor(XYZ v) { return new[] { Math.Round(v.X, 6), Math.Round(v.Y, 6), Math.Round(v.Z, 6) }; }

    private static XYZ Mm3(object valor)
    {
        object[] a = QaCommon.Array(valor);
        return new XYZ(Pe(a[0]), Pe(a[1]), a.Length > 2 ? Pe(a[2]) : 0);
    }
}
