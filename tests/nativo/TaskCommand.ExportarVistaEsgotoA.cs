using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

// Exportacao A/B da regiao visivel, sem transacao, Save, troca de vista ou zoom.
// Compilar isoladamente com QaCommon.cs e a fonte de Get-FonteLocalBancada (Local.ps1), em C# 5. Run recebe a pasta da copia de interacao.
public static class TaskCommand
{
    private static readonly string Pasta = Path.Combine(QaCommon.Root, Local.BancadaPastaUi);
    private static readonly string Arquivo = Path.Combine(Pasta, Local.BancadaArquivoUi);
    public static string Run(UIApplication app, string root)
    {
        var r = new Dictionary<string, object> { { "ok", false }, { "project_saved", false }, { "revisao", "R02" }, { "utc", DateTime.UtcNow.ToString("o") } };
        try
        {
            QaCommon.Guard(app, QaCommon.Root);
            QaCommon.Require(String.Equals(Path.GetFullPath(root).TrimEnd('\\'), Pasta, StringComparison.OrdinalIgnoreCase), "Raiz QA UI inesperada.");
            QaCommon.Require(Directory.Exists(Pasta) && (File.GetAttributes(Pasta) & FileAttributes.ReparsePoint) == 0, "Pasta QA ausente ou redirecionada.");
            UIDocument ui = app.ActiveUIDocument;
            Document doc = ui == null ? null : ui.Document;
            QaCommon.Require(doc != null && String.Equals(doc.PathName, Arquivo, StringComparison.OrdinalIgnoreCase)
                && !doc.IsLinked && !doc.IsFamilyDocument && !doc.IsModifiable, "Ative a copia QA UI exata, sem transacao aberta.");
            QaCommon.Require(ui.ActiveGraphicalView is ViewPlan && ui.ActiveGraphicalView.Id.IntegerValue == 14350430, "Ative a planta QA 14350430.");
            int[] origens = { 14350472, 14350479, 14350486 };
            QaCommon.Require(origens.All(id => doc.GetElement(new ElementId(id)) is Pipe), "Os tres tubos de origem da bancada devem existir.");
            int[] tubosNovos = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).ToElementIds()
                .Select(id => id.IntegerValue).Where(id => id > 14350750).OrderBy(id => id).ToArray();
            UIView janela = ui.GetOpenUIViews().FirstOrDefault(v => v.ViewId == ui.ActiveGraphicalView.Id);
            QaCommon.Require(janela != null, "Janela da planta QA indisponivel.");
            r["documento"] = doc.PathName; r["tubosOrigemIds"] = origens; r["tubosNovosIds"] = tubosNovos;
            r["criterioTubosNovos"] = "Id > 14350750 na copia QA exata.";
            r["vistaId"] = ui.ActiveGraphicalView.Id.IntegerValue;
            object antes = Estado(doc, ui, janela); r["antes"] = antes;
            string imagens = Path.Combine(Pasta, "imagens");
            if (!Directory.Exists(imagens)) Directory.CreateDirectory(imagens);
            QaCommon.Require((File.GetAttributes(imagens) & FileAttributes.ReparsePoint) == 0, "Pasta de imagens redirecionada.");
            string prefixo = "ab-native-r02-" + Guid.NewGuid().ToString("N");
            QaCommon.Require(!Directory.EnumerateFileSystemEntries(imagens, prefixo + "*").Any(), "Destino de exportacao ja existe.");
            using (var op = new ImageExportOptions { ExportRange = ExportRange.VisibleRegionOfCurrentView,
                FilePath = Path.Combine(imagens, prefixo), HLRandWFViewsFileType = ImageFileType.PNG,
                ShadowViewsFileType = ImageFileType.PNG, ZoomType = ZoomFitType.FitToPage,
                FitDirection = FitDirectionType.Horizontal, PixelSize = 1600, ImageResolution = ImageResolution.DPI_150 })
                doc.ExportImage(op);
            string[] arquivos = Directory.GetFiles(imagens, prefixo + "*.png");
            r["imagens"] = arquivos;
            object depois = Estado(doc, ui, janela); r["depois"] = depois;
            r["contagemVistaZoomPreservados"] = QaCommon.Json.Serialize(antes) == QaCommon.Json.Serialize(depois);
            QaCommon.Require(arquivos.Length == 1 && new FileInfo(arquivos[0]).Length > 0, "A exportacao deve produzir um PNG nativo nao vazio.");
            QaCommon.Require((bool)r["contagemVistaZoomPreservados"], "Contagem, vista, zoom, retangulo, Thin Lines ou IsModified mudou durante a exportacao.");
            r["bytes"] = new FileInfo(arquivos[0]).Length;
            r["ok"] = true;
        }
        catch (Exception ex) { r["erro"] = ex.GetType().Name + ": " + ex.Message; }
        return QaCommon.Json.Serialize(r);
    }
    private static object Estado(Document doc, UIDocument ui, UIView janela)
    {
        var retangulo = janela.GetWindowRectangle();
        return new { elementos = new FilteredElementCollector(doc).WhereElementIsNotElementType().GetElementCount(),
            tubos = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).GetElementCount(), modificado = doc.IsModified,
            vistaId = ui.ActiveGraphicalView.Id.IntegerValue, thinLinesAtivo = ThinLinesOptions.AreThinLinesEnabled,
            janelaPixels = new { left = retangulo.Left, top = retangulo.Top, right = retangulo.Right, bottom = retangulo.Bottom },
            zoomMm = janela.GetZoomCorners().Select(p => new[] { p.X * 304.8, p.Y * 304.8, p.Z * 304.8 }).ToArray() };
    }
}
