using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

// Bancada isolada: compilar este TaskCommand separadamente, com QaCommon.cs e Local.cs.
// Run recebe a pasta da bancada (Local.BancadaPasta). pedido.json: montar, salvar, exportar ou apresentar.
public static class TaskCommand
{
    private static readonly string Pasta = Path.Combine(QaCommon.Root, Local.BancadaPasta);
    private static readonly string Arquivo = Path.Combine(Pasta, Local.BancadaArquivo);
    private static readonly string Manifesto = Path.Combine(Pasta, "bancada-manifest.json");
    private const string NomeNivel = "QA " + Local.BancadaFabricante + " - Bancada";
    private const string NomePlanta = "QA " + Local.BancadaFabricante + " - Bancada R01 - Planta";
    private const string Nome3d = "QA " + Local.BancadaFabricante + " - Bancada R01 - 3D";
    private const int TipoSN = 13795041, TipoSR = 14111724, Esgoto = 13990606, Ventilacao = 13990615;
    private static readonly int[] Amostras = { 14201001, 14122226, 14122949, 14128544, 14076782, 14136166, 14132941 };
    private static readonly XYZ Min = Xyz(129000, 0, -1000), Max = Xyz(169000, 46000, 3000);

    public static string Run(UIApplication app, string root)
    {
        var r = new Dictionary<string, object> { { "ok", false }, { "utc", DateTime.UtcNow.ToString("o") }, { "project_saved", false } };
        try
        {
            QaCommon.Guard(app, QaCommon.Root);
            QaCommon.Require(String.Equals(Path.GetFullPath(root).TrimEnd('\\'), Pasta, StringComparison.OrdinalIgnoreCase),
                "Este harness aceita somente sua pasta QA da bancada.");
            QaCommon.Require(Directory.Exists(Pasta) && (new DirectoryInfo(Pasta).Attributes & FileAttributes.ReparsePoint) == 0,
                "Pasta QA ausente ou redirecionada.");
            QaCommon.Require(File.Exists(Arquivo) && (File.GetAttributes(Arquivo) & FileAttributes.ReparsePoint) == 0,
                "A copia RVT QA deve existir e nao pode ser um redirecionamento.");
            Document doc = app.ActiveUIDocument == null ? null : app.ActiveUIDocument.Document;
            QaCommon.Require(doc != null && String.Equals(doc.PathName, Arquivo, StringComparison.OrdinalIgnoreCase)
                && !doc.IsLinked && !doc.IsFamilyDocument && !doc.IsReadOnly && !doc.IsModifiable,
                "Ative a copia QA exata, editavel e sem transacao aberta.");
            SemSessao();
            var pedido = QaCommon.Object(QaCommon.Json.DeserializeObject(File.ReadAllText(Path.Combine(Pasta, "pedido.json"))));
            string modo = pedido.ContainsKey("modo") ? QaCommon.Text(pedido["modo"]) : "";
            r["modo"] = modo;
            r["documento"] = doc.PathName;
            r["isWorkshared"] = doc.IsWorkshared;
            r["isDetached"] = doc.IsDetached;
            if (modo == "montar") Montar(app, doc, r);
            else if (modo == "salvar") Salvar(doc, r);
            else if (modo == "exportar") Exportar(app, doc, r);
            else if (modo == "apresentar") Apresentar(app, doc, r);
            else throw new InvalidOperationException("Modos permitidos: montar, salvar, exportar, apresentar.");
            r["modificadoAoFinal"] = doc.IsModified;
            r["ok"] = true;
        }
        catch (Exception ex) { r["erro"] = ex.GetType().Name + ": " + ex.Message; }
        return QaCommon.Json.Serialize(r);
    }

    private static void SemSessao()
    {
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "TrichesMEP.Hidro"))
        {
            Type t = a.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.SessaoTracadoRamal", false);
            if (t == null) continue;
            FieldInfo f = t.GetField("_atual", BindingFlags.Static | BindingFlags.NonPublic);
            QaCommon.Require(f != null && f.GetValue(null) == null, "Encerre a sessao Tracar Ramal antes de operar a bancada QA.");
        }
    }

    private static void Montar(UIApplication app, Document doc, Dictionary<string, object> r)
    {
        QaCommon.Require(!File.Exists(Manifesto), "O manifesto ja existe; a bancada nao sera sobrescrita.");
        QaCommon.Require(!new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().Any(e => e.Name == NomeNivel)
            && !new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Any(e => e.Name == NomePlanta || e.Name == Nome3d),
            "Ja existe nivel ou vista desta bancada. Nao sera sobrescrita.");
        foreach (int id in new[] { TipoSN, TipoSR })
        {
            PipeType t = doc.GetElement(new ElementId(id)) as PipeType;
            QaCommon.Require(t != null && t.Name.StartsWith(Local.BancadaTipoDeTubo, StringComparison.Ordinal), "PipeType esperado ausente: " + id);
        }
        foreach (int id in new[] { Esgoto, Ventilacao })
            QaCommon.Require(doc.GetElement(new ElementId(id)) is PipingSystemType, "Tipo de sistema esperado ausente: " + id);
        foreach (int id in Amostras)
        {
            FamilyInstance f = doc.GetElement(new ElementId(id)) as FamilyInstance;
            QaCommon.Require(f != null && f.Host == null && f.SuperComponent == null
                && f.Symbol.Family.FamilyPlacementType == FamilyPlacementType.OneLevelBased
                && f.Symbol.FamilyName.StartsWith(Local.BancadaFabricante, StringComparison.OrdinalIgnoreCase),
                "Amostra deve ser raiz do fabricante, independente e sem hospedeiro: " + id);
        }
        ElementId planoTipo = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
            .Where(v => v.ViewFamily == ViewFamily.FloorPlan).Select(v => v.Id).FirstOrDefault();
        ElementId tipo3d = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
            .Where(v => v.ViewFamily == ViewFamily.ThreeDimensional).Select(v => v.Id).FirstOrDefault();
        ElementId textoTipo = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Select(v => v.Id).FirstOrDefault();
        QaCommon.Require(planoTipo != null && tipo3d != null && textoTipo != null, "Tipos de vista ou texto ausentes.");
        HashSet<int> antigos = Ids(doc);
        int[] redeAntiga = new FilteredElementCollector(doc).WhereElementIsNotElementType()
            .Where(e => e is Pipe || e is FamilyInstance).Select(e => e.Id.IntegerValue).OrderBy(i => i).ToArray();
        string antes = Assinatura(doc, redeAntiga);
        var avisosAntes = new HashSet<string>(doc.GetWarnings().Select(ChaveAviso));
        var falhas = new Falhas();
        var postos = new List<object>();
        var copias = new List<object>();
        ViewPlan planta = null;
        View3D vista3d = null;
        Level nivel = null;
        string depois = null;
        int[] novos = null;
        object[] avisosNovos = null;
        object visualWc = null;
        using (var grupo = new TransactionGroup(doc, "QA " + Local.BancadaFabricante + " - construir bancada isolada"))
        {
            grupo.Start();
            try
            {
                using (var tx = new Transaction(doc, "QA " + Local.BancadaFabricante + " - postos e vistas"))
                {
                    tx.Start();
                    tx.SetFailureHandlingOptions(tx.GetFailureHandlingOptions().SetFailuresPreprocessor(falhas).SetClearAfterRollback(true));
                    var textoBase = (TextNoteType)doc.GetElement(textoTipo);
                    var textoBancada = (TextNoteType)textoBase.Duplicate("QA " + Local.BancadaFabricante + " - Bancada R01 - Texto 4 mm");
                    textoBancada.get_Parameter(BuiltInParameter.TEXT_SIZE).Set(Ft(4));
                    textoTipo = textoBancada.Id;
                    var tituloBancada = (TextNoteType)textoBase.Duplicate("QA " + Local.BancadaFabricante + " - Bancada R01 - Titulo 5 mm");
                    tituloBancada.get_Parameter(BuiltInParameter.TEXT_SIZE).Set(Ft(5));
                    nivel = Level.Create(doc, 0);
                    nivel.Name = NomeNivel;
                    // Elevation pode usar a base compartilhada; o ensaio usa a cota interna do projeto.
                    if (Math.Abs(nivel.ProjectElevation) > 1e-8) nivel.Elevation -= nivel.ProjectElevation;
                    QaCommon.Require(Math.Abs(nivel.ProjectElevation) < 1e-8, "O novo nivel deve estar na cota interna zero.");
                    planta = ViewPlan.Create(doc, planoTipo, nivel.Id);
                    planta.Name = NomePlanta;
                    ConfigurarVista(planta);
                    using (PlanViewRange faixa = planta.GetViewRange())
                    {
                        foreach (PlanViewPlane p in new[] { PlanViewPlane.TopClipPlane, PlanViewPlane.CutPlane, PlanViewPlane.BottomClipPlane, PlanViewPlane.ViewDepthPlane })
                            faixa.SetLevelId(p, nivel.Id);
                        faixa.SetOffset(PlanViewPlane.TopClipPlane, Ft(3000));
                        faixa.SetOffset(PlanViewPlane.CutPlane, Ft(2000));
                        faixa.SetOffset(PlanViewPlane.BottomClipPlane, Ft(-1000));
                        faixa.SetOffset(PlanViewPlane.ViewDepthPlane, Ft(-1000));
                        planta.SetViewRange(faixa);
                    }
                    planta.CropBox = new BoundingBoxXYZ { Min = Min, Max = Max };
                    planta.CropBoxActive = true;
                    planta.CropBoxVisible = false;
                    vista3d = View3D.CreateIsometric(doc, tipo3d);
                    vista3d.Name = Nome3d;
                    ConfigurarVista(vista3d);
                    vista3d.SetSectionBox(new BoundingBoxXYZ { Min = Min, Max = Max });
                    vista3d.IsSectionBoxActive = true;
                    XYZ direcao = new XYZ(-1, 1, -1).Normalize();
                    vista3d.SetOrientation(new ViewOrientation3D((Min + Max) / 2 - direcao * Ft(100000),
                        new XYZ(-1, 1, 2).Normalize(), direcao));
                    int[] dns = { 40, 50, 75, 100, 150, 100, 100, 50, 100, 100 };
                    double[] declividades = { 2, 2, 2, 1, 1, 1, 1, 2, 1, 1 };
                    string[] titulos = { "SN40 - reta", "SN50 - desvio 45 graus", "SN75 - desvio 45 graus", "SN100 - desvio 45 graus",
                        "SN150 - desvio 45 graus", "SR100 - desvio 45 graus", "SN100 - capturar alvo DN100", "SN50 - alvo DN100",
                        "SN100 - alvo Ventilacao", "SN100 - avanco de 50 mm" };
                    for (int n = 1; n <= 10; n++)
                    {
                        double x = 132000 + ((n - 1) % 2) * 18000, y = 3000 + ((n - 1) / 2) * 7000;
                        double inc = declividades[n - 1];
                        int tipo = n == 6 ? TipoSR : TipoSN;
                        Pipe origem = CriarTubo(doc, nivel.Id, tipo, Esgoto, dns[n - 1], Xyz(x, y, 1000), Xyz(x + 1000, y, 1000 - inc * 10));
                        bool desvio = n >= 2 && n <= 6;
                        double dx = n == 10 ? 1050 : (n >= 7 && n <= 9 ? 4500 : 4000);
                        double dy = desvio ? 1000 : 0;
                        // Desvios de 45 graus: comprimento horizontal = avanço reto + diagonal de 45 graus.
                        double percurso = dx - dy + Math.Sqrt(2) * dy;
                        XYZ destino = Xyz(x + dx, y + dy, 1000 - inc / 100 * percurso);
                        Pipe alvo = null;
                        if (n >= 7 && n <= 9)
                            alvo = CriarTubo(doc, nivel.Id, TipoSN, n == 9 ? Ventilacao : Esgoto, 100,
                                destino, Xyz(x + 5500, y, 1000 - inc * 55));
                        doc.Regenerate();
                        Connector ponta = PortaMaisProxima(origem, Xyz(x + 1000, y, 1000 - inc * 10));
                        Connector chegada = alvo == null ? null : PortaMaisProxima(alvo, destino);
                        string esperado = n == 8 ? "recusar_dn" : n == 9 ? "recusar_sistema" : n == 10 ? "recusar_curto" : "montar";
                        postos.Add(new { posto = n, titulo = titulos[n - 1], origem = Porta(origem, ponta), destinoMm = Mm(destino),
                            dnMm = dns[n - 1], declividadePercentual = inc, tipoTuboId = tipo, sistemaTipoId = Esgoto,
                            alvo = alvo == null ? null : Porta(alvo, chegada), esperado = esperado });
                        Texto(doc, planta, tituloBancada.Id, x, y + 3600, n.ToString("00") + "  " + titulos[n - 1] + "\nDN "
                            + dns[n - 1] + " | " + inc.ToString(CultureInfo.InvariantCulture) + "% | " + Expectativa(esperado));
                        Cruz(doc, planta, textoTipo, destino);
                    }
                    Texto(doc, planta, tituloBancada.Id, 132000, 41600, "11  Aparelhos e caixas " + Local.BancadaFabricante + "\nBase futura: sem ensaio de ligacao direta do plugin");
                    Texto(doc, planta, tituloBancada.Id, 150000, 41600, "12  Juncao e reducoes " + Local.BancadaFabricante + "\nBase futura: familias reais preservadas");
                    string[] nomes = { "WC caixa acoplada", "Caixa sifonada", "Lavatorio coletivo", "Caixa de inspecao 60 x 60",
                        "Te / juncao", "Reducao excentrica", "Bucha de reducao longa" };
                    for (int i = 0; i < Amostras.Length; i++)
                    {
                        int posto = i < 4 ? 11 : 12;
                        int ordem = i < 4 ? i : i - 4;
                        double x = (posto == 11 ? 132000 : 150000) + ordem * 3300;
                        var source = (FamilyInstance)doc.GetElement(new ElementId(Amostras[i]));
                        BoundingBoxXYZ caixa = source.get_BoundingBox(null);
                        QaCommon.Require(caixa != null, "Amostra sem caixa de modelo: " + Amostras[i]);
                        XYZ posicao = new XYZ((caixa.Min.X + caixa.Max.X) / 2, (caixa.Min.Y + caixa.Max.Y) / 2, caixa.Min.Z);
                        ICollection<ElementId> ids = ElementTransformUtils.CopyElement(doc, source.Id, Xyz(x, 39000, 0) - posicao);
                        doc.Regenerate();
                        FamilyInstance copia = ids.Select(id => doc.GetElement(id)).OfType<FamilyInstance>()
                            .SingleOrDefault(f => f.GetTypeId() == source.GetTypeId() && f.SuperComponent == null);
                        QaCommon.Require(copia != null, "A copia deve preservar a instancia raiz e seu tipo: " + Amostras[i]);
                        if (Amostras[i] == 14201001) visualWc = MostrarWc(doc, source, copia);
                        copias.Add(new { posto = posto, titulo = nomes[i], originalId = Amostras[i], copiaId = copia.Id.IntegerValue,
                            tipoId = copia.GetTypeId().IntegerValue, familia = copia.Symbol.FamilyName, idsCopiados = ids.Select(id => id.IntegerValue).ToArray() });
                        Texto(doc, planta, textoTipo, x - 500, 40200, nomes[i]);
                    }
                    foreach (int n in new[] { 11, 12 }) postos.Add(new { posto = n, titulo = n == 11 ? "Aparelhos e caixas" : "Juncao e reducoes",
                        origem = (object)null, destinoMm = (double[])null, dnMm = (int?)null, declividadePercentual = (double?)null,
                        tipoTuboId = (int?)null, sistemaTipoId = (int?)null, alvo = (object)null, esperado = "futuro" });
                    doc.Regenerate();
                    QaCommon.Require(tx.Commit() == TransactionStatus.Committed, "A transacao de montagem foi recusada pelo Revit.");
                }
                depois = Assinatura(doc, redeAntiga);
                QaCommon.Require(antes == depois, "A assinatura dos tubos/familias/conectores originais mudou. Revertendo a bancada.");
                novos = Ids(doc).Except(antigos).OrderBy(id => id).ToArray();
                foreach (int id in novos)
                {
                    Element e = doc.GetElement(new ElementId(id));
                    foreach (Connector c in Conectores(e))
                        QaCommon.Require(!Referencias(c).Any(q => antigos.Contains(q.Owner.Id.IntegerValue)),
                            "Um novo conector referencia a rede original. Revertendo a bancada: " + id);
                }
                avisosNovos = doc.GetWarnings().Where(w => !avisosAntes.Contains(ChaveAviso(w))).Select(Aviso).ToArray();
                QaCommon.Require(grupo.Assimilate() == TransactionStatus.Committed, "O grupo de montagem nao foi confirmado.");
                r["committed"] = true;
            }
            catch
            {
                if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack();
                r["rollback"] = true;
                r["falhasTransacao"] = falhas.Itens;
                r["originaisPreservadosAposRollback"] = antes == Assinatura(doc, redeAntiga);
                throw;
            }
        }
        var manifesto = new Dictionary<string, object> { { "schema", 1 }, { "documento", doc.PathName }, { "titulo", doc.Title },
            { "utc", DateTime.UtcNow.ToString("o") }, { "vistaId", planta.Id.IntegerValue }, { "vista3dId", vista3d.Id.IntegerValue },
            { "nivelId", nivel.Id.IntegerValue }, { "postos", postos }, { "copias", copias }, { "novosIds", novos },
            { "originaisRedeIds", redeAntiga }, { "originaisSha256", antes }, { "originaisDepoisSha256", depois },
            { "originaisPreservados", antes == depois }, { "avisosNovos", avisosNovos }, { "falhasTransacao", falhas.Itens },
            { "visualWc", visualWc },
            { "project_saved", false }, { "condicoesDeTeste", "DN e declividades sao condicoes de QA, nao dimensionamento do empreendimento." },
            { "limites", "Postos 11-12 sao prateleiras futuras. Nenhuma ligacao direta a aparelhos/reducoes foi implementada." } };
        r["manifesto"] = manifesto;
        r["manifestoArquivo"] = Manifesto;
        // CreateNew impede sobrescrita inclusive se outro processo criar o arquivo entre a guarda e o commit.
        using (var stream = new FileStream(Manifesto, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(QaCommon.Json.Serialize(manifesto));
        Enquadrar(app, planta);
    }

    private static Dictionary<string, object> LerManifesto(Document doc)
    {
        QaCommon.Require(File.Exists(Manifesto) && (File.GetAttributes(Manifesto) & FileAttributes.ReparsePoint) == 0, "Manifesto da bancada ausente ou redirecionado.");
        var m = QaCommon.Object(QaCommon.Json.DeserializeObject(File.ReadAllText(Manifesto)));
        QaCommon.Require(String.Equals(QaCommon.Text(m["documento"]), doc.PathName, StringComparison.OrdinalIgnoreCase), "Manifesto de outro documento.");
        var planta = doc.GetElement(new ElementId(Convert.ToInt32(m["vistaId"]))) as ViewPlan;
        var tres = doc.GetElement(new ElementId(Convert.ToInt32(m["vista3dId"]))) as View3D;
        var nivel = doc.GetElement(new ElementId(Convert.ToInt32(m["nivelId"]))) as Level;
        QaCommon.Require(planta != null && planta.Name == NomePlanta && tres != null && tres.Name == Nome3d && nivel != null && nivel.Name == NomeNivel,
            "As vistas/nivel da bancada nao correspondem ao manifesto.");
        int[] originais = QaCommon.Array(m["originaisRedeIds"]).Select(Convert.ToInt32).ToArray();
        QaCommon.Require(Assinatura(doc, originais) == QaCommon.Text(m["originaisSha256"]), "A rede original difere da assinatura da bancada.");
        return m;
    }

    private static void Salvar(Document doc, Dictionary<string, object> r)
    {
        LerManifesto(doc);
        QaCommon.Require(!doc.IsWorkshared && !doc.IsDetached,
            "QA workshared/detached: salvar requer decisao explicita sobre novo caminho e SaveAs. Nenhuma sincronizacao ou remapeamento sera realizado.");
        doc.Save();
        r["project_saved"] = true;
        r["arquivoSalvo"] = doc.PathName;
        r["bytes"] = new FileInfo(Arquivo).Length;
    }

    private static void Exportar(UIApplication app, Document doc, Dictionary<string, object> r)
    {
        var m = LerManifesto(doc);
        string imagens = Path.Combine(Pasta, "imagens");
        if (!Directory.Exists(imagens)) Directory.CreateDirectory(imagens);
        QaCommon.Require((new DirectoryInfo(imagens).Attributes & FileAttributes.ReparsePoint) == 0, "Pasta de imagens redirecionada.");
        QaCommon.Require(!Directory.EnumerateFileSystemEntries(imagens, "bancada-r01*").Any(), "Ja existem imagens bancada-r01. Nao serao sobrescritas.");
        var vistas = new[] { new ElementId(Convert.ToInt32(m["vistaId"])), new ElementId(Convert.ToInt32(m["vista3dId"])) };
        for (int i = 0; i < vistas.Length; i++)
        {
            using (var op = new ImageExportOptions { ExportRange = ExportRange.SetOfViews, FilePath = Path.Combine(imagens, i == 0 ? "bancada-r01-planta" : "bancada-r01-3d"),
                HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG,
                ZoomType = ZoomFitType.FitToPage, FitDirection = i == 0 ? FitDirectionType.Vertical : FitDirectionType.Horizontal,
                PixelSize = 2500, ImageResolution = ImageResolution.DPI_150 })
            {
                op.SetViewsAndSheets(new[] { vistas[i] });
                doc.ExportImage(op);
            }
        }
        string[] arquivos = Directory.GetFiles(imagens, "bancada-r01*.png");
        r["imagens"] = arquivos;
        QaCommon.Require(arquivos.Length == 2 && arquivos.All(f => new FileInfo(f).Length > 0), "A exportacao deve produzir duas imagens PNG nativas.");
        Enquadrar(app, (ViewPlan)doc.GetElement(vistas[0]));
    }

    private static object MostrarWc(Document doc, FamilyInstance original, FamilyInstance copia)
    {
        QaCommon.Require(original.Id.IntegerValue == 14201001 && original.Symbol.FamilyName == Local.BancadaFamiliaDoVaso
            && copia.Id != original.Id && copia.SuperComponent == null && copia.GetTypeId() == original.GetTypeId(), "Par de instancias WC inesperado.");
        Parameter fonte = ParametroGeometriaWc(original), visual = ParametroGeometriaWc(copia);
        QaCommon.Require(fonte.AsInteger() == 0 && !visual.IsReadOnly, "O original deve permanecer com geometria 3D desligada; a copia deve ser editavel.");
        int antes = visual.AsInteger();
        string portasAntes = Assinatura(doc, new[] { copia.Id.IntegerValue });
        if (antes != 1) QaCommon.Require(visual.Set(1), "Nao foi possivel ligar a geometria 3D da copia WC.");
        doc.Regenerate();
        string portasDepois = Assinatura(doc, new[] { copia.Id.IntegerValue });
        QaCommon.Require(portasAntes == portasDepois && fonte.AsInteger() == 0 && visual.AsInteger() == 1,
            "A apresentacao WC deve preservar transformacao, conectores e parametro da instancia original.");
        return new { originalId = original.Id.IntegerValue, copiaId = copia.Id.IntegerValue, parametroId = visual.Id.IntegerValue,
            parametro = visual.Definition.Name, escopo = "instancia", antes = antes, depois = visual.AsInteger(), originalAntes = 0,
            originalDepois = fonte.AsInteger(), instanciaConectoresAntesSha256 = portasAntes, instanciaConectoresDepoisSha256 = portasDepois,
            conectoresPreservados = portasAntes == portasDepois };
    }
    private static Parameter ParametroGeometriaWc(FamilyInstance f)
    {
        Parameter p = f.Parameters.Cast<Parameter>().SingleOrDefault(q => q.Id.IntegerValue == 13849422 && q.Definition.Name == Local.BancadaParametroGeometria3d);
        QaCommon.Require(p != null && p.StorageType == StorageType.Integer && p.HasValue, "Parametro de geometria 3D da instancia WC ausente.");
        return p;
    }

    private static void Apresentar(UIApplication app, Document doc, Dictionary<string, object> r)
    {
        var m = LerManifesto(doc);
        var registros = QaCommon.Array(m["copias"]).Select(QaCommon.Object).ToArray();
        QaCommon.Require(registros.Length == 7 && registros.Select(c => Convert.ToInt32(c["originalId"])).OrderBy(i => i).SequenceEqual(Amostras.OrderBy(i => i)),
            "O manifesto deve conter as sete amostras originais esperadas.");
        var novos = new HashSet<int>(QaCommon.Array(m["novosIds"]).Select(Convert.ToInt32));
        foreach (var c in registros)
        {
            var copia = doc.GetElement(new ElementId(Convert.ToInt32(c["copiaId"]))) as FamilyInstance;
            QaCommon.Require(copia != null && novos.Contains(copia.Id.IntegerValue) && copia.GetTypeId().IntegerValue == Convert.ToInt32(c["tipoId"]),
                "Amostra fora dos elementos novos registrados no manifesto.");
        }
        string[] nomes = { "QA " + Local.BancadaFabricante + " - Aparelhos R01 - 3D", "QA " + Local.BancadaFabricante + " - Conexoes R01 - 3D" };
        QaCommon.Require(!new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Any(v => nomes.Contains(v.Name)),
            "As vistas de apresentacao ja existem; nao serao sobrescritas.");
        string imagens = Path.Combine(Pasta, "imagens");
        if (!Directory.Exists(imagens)) Directory.CreateDirectory(imagens);
        QaCommon.Require((new DirectoryInfo(imagens).Attributes & FileAttributes.ReparsePoint) == 0
            && !Directory.EnumerateFileSystemEntries(imagens, "amostras-r01*").Any(), "Pasta redirecionada ou imagens amostras-r01 existentes.");
        int[] originais = QaCommon.Array(m["originaisRedeIds"]).Select(Convert.ToInt32).ToArray();
        string antes = Assinatura(doc, originais);
        var wc = registros.Single(c => Convert.ToInt32(c["originalId"]) == 14201001);
        var falhas = new Falhas();
        var vistas = new List<View3D>();
        object visual = null;
        using (var grupo = new TransactionGroup(doc, "QA " + Local.BancadaFabricante + " - apresentar amostras"))
        {
            grupo.Start();
            try
            {
                using (var tx = new Transaction(doc, "QA " + Local.BancadaFabricante + " - louca copiada e vistas proximas"))
                {
                    tx.Start();
                    tx.SetFailureHandlingOptions(tx.GetFailureHandlingOptions().SetFailuresPreprocessor(falhas).SetClearAfterRollback(true));
                    visual = MostrarWc(doc, (FamilyInstance)doc.GetElement(new ElementId(14201001)),
                        (FamilyInstance)doc.GetElement(new ElementId(Convert.ToInt32(wc["copiaId"]))));
                    ElementId tipo = doc.GetElement(new ElementId(Convert.ToInt32(m["vista3dId"]))).GetTypeId();
                    for (int i = 0; i < nomes.Length; i++)
                    {
                        Element[] amostras = registros.Where(c => Convert.ToInt32(c["posto"]) == 11 + i)
                            .Select(c => doc.GetElement(new ElementId(Convert.ToInt32(c["copiaId"])))).ToArray();
                        QaCommon.Require(amostras.Length == (i == 0 ? 4 : 3), "Quantidade inesperada de amostras na prateleira.");
                        var caixa = CaixaAmostras(amostras);
                        var v = View3D.CreateIsometric(doc, tipo);
                        v.Name = nomes[i];
                        ConfigurarVista(v);
                        v.DisplayStyle = DisplayStyle.ShadingWithEdges;
                        v.SetSectionBox(caixa);
                        v.IsSectionBoxActive = true;
                        XYZ direcao = new XYZ(-1, -2, -1).Normalize();
                        v.SetOrientation(new ViewOrientation3D((caixa.Min + caixa.Max) / 2 - direcao * Ft(30000),
                            new XYZ(-1, -2, 5).Normalize(), direcao));
                        doc.Regenerate();
                        BoundingBoxXYZ crop = v.CropBox;
                        XYZ[] pontos = Cantos(caixa).Select(p => crop.Transform.Inverse.OfPoint(p)).ToArray();
                        crop.Min = new XYZ(pontos.Min(p => p.X), pontos.Min(p => p.Y), pontos.Min(p => p.Z));
                        crop.Max = new XYZ(pontos.Max(p => p.X), pontos.Max(p => p.Y), pontos.Max(p => p.Z));
                        v.CropBox = crop;
                        v.CropBoxActive = true;
                        v.CropBoxVisible = false;
                        vistas.Add(v);
                    }
                    QaCommon.Require(tx.Commit() == TransactionStatus.Committed, "Apresentacao recusada pelo Revit.");
                }
                QaCommon.Require(antes == Assinatura(doc, originais), "A apresentacao alterou uma instancia/tubo original.");
                QaCommon.Require(grupo.Assimilate() == TransactionStatus.Committed, "Grupo de apresentacao nao confirmado.");
                r["committed"] = true;
            }
            catch
            {
                if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack();
                r["rollback"] = true;
                r["falhasTransacao"] = falhas.Itens;
                throw;
            }
        }
        r["visualWc"] = visual;
        r["originaisPreservados"] = antes == Assinatura(doc, originais);
        r["originaisSha256"] = antes;
        r["vistas"] = vistas.Select(v => new { id = v.Id.IntegerValue, nome = v.Name }).ToArray();
        r["falhasTransacao"] = falhas.Itens;
        for (int i = 0; i < vistas.Count; i++)
        {
            BoundingBoxXYZ crop = vistas[i].CropBox;
            using (var op = new ImageExportOptions { ExportRange = ExportRange.SetOfViews,
                FilePath = Path.Combine(imagens, i == 0 ? "amostras-r01-aparelhos" : "amostras-r01-conexoes"),
                HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG,
                ZoomType = ZoomFitType.FitToPage, PixelSize = 2000, ImageResolution = ImageResolution.DPI_150,
                FitDirection = crop.Max.X - crop.Min.X >= crop.Max.Y - crop.Min.Y ? FitDirectionType.Horizontal : FitDirectionType.Vertical })
            {
                op.SetViewsAndSheets(new[] { vistas[i].Id });
                doc.ExportImage(op);
            }
        }
        string[] arquivos = Directory.GetFiles(imagens, "amostras-r01*.png");
        r["imagens"] = arquivos;
        QaCommon.Require(arquivos.Length == 2 && arquivos.All(f => new FileInfo(f).Length > 0), "A apresentacao deve gerar duas imagens PNG nativas.");
        app.ActiveUIDocument.ActiveView = vistas[0];
        app.ActiveUIDocument.RefreshActiveView();
        UIView ui = app.ActiveUIDocument.GetOpenUIViews().FirstOrDefault(v => v.ViewId == vistas[0].Id);
        if (ui != null) ui.ZoomToFit();
    }
    private static BoundingBoxXYZ CaixaAmostras(IEnumerable<Element> amostras)
    {
        var pontos = new List<XYZ>();
        foreach (Element e in amostras)
        {
            BoundingBoxXYZ b = e.get_BoundingBox(null);
            QaCommon.Require(b != null, "Amostra sem caixa de geometria: " + e.Id.IntegerValue);
            pontos.AddRange(Cantos(b));
        }
        return new BoundingBoxXYZ { Min = new XYZ(pontos.Min(p => p.X), pontos.Min(p => p.Y), pontos.Min(p => p.Z)) - Xyz(400, 400, 200),
            Max = new XYZ(pontos.Max(p => p.X), pontos.Max(p => p.Y), pontos.Max(p => p.Z)) + Xyz(400, 400, 200) };
    }
    private static XYZ[] Cantos(BoundingBoxXYZ b)
    {
        return (from x in new[] { b.Min.X, b.Max.X } from y in new[] { b.Min.Y, b.Max.Y } from z in new[] { b.Min.Z, b.Max.Z }
            select b.Transform.OfPoint(new XYZ(x, y, z))).ToArray();
    }

    private static void ConfigurarVista(View v)
    {
        v.ViewTemplateId = ElementId.InvalidElementId;
        v.Scale = 50;
        v.DetailLevel = ViewDetailLevel.Fine;
        v.Discipline = ViewDiscipline.Plumbing;
    }
    private static void Enquadrar(UIApplication app, ViewPlan planta)
    {
        app.ActiveUIDocument.ActiveView = planta;
        app.ActiveUIDocument.RefreshActiveView();
        UIView ui = app.ActiveUIDocument.GetOpenUIViews().FirstOrDefault(v => v.ViewId == planta.Id);
        if (ui != null) ui.ZoomAndCenterRectangle(new XYZ(Min.X, Min.Y, 0), new XYZ(Max.X, Max.Y, 0));
    }
    private static Pipe CriarTubo(Document doc, ElementId nivel, int tipo, int sistema, double dn, XYZ inicio, XYZ fim)
    {
        Pipe tubo = Pipe.Create(doc, new ElementId(sistema), new ElementId(tipo), nivel, inicio, fim);
        QaCommon.Require(tubo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(Ft(dn)), "Nao foi possivel definir DN do tubo QA.");
        return tubo;
    }
    private static void Texto(Document doc, ViewPlan v, ElementId tipo, double x, double y, string texto)
    { TextNote.Create(doc, v.Id, Xyz(x, y, 0), texto, new TextNoteOptions(tipo)); }
    private static void Cruz(Document doc, ViewPlan v, ElementId tipo, XYZ destino)
    {
        XYZ p = new XYZ(destino.X, destino.Y, 0);
        doc.Create.NewDetailCurve(v, Line.CreateBound(p - XYZ.BasisX * Ft(180), p + XYZ.BasisX * Ft(180)));
        doc.Create.NewDetailCurve(v, Line.CreateBound(p - XYZ.BasisY * Ft(180), p + XYZ.BasisY * Ft(180)));
        Texto(doc, v, tipo, destino.X * 304.8 + 250, destino.Y * 304.8 + 350, "DESTINO");
    }
    private static string Expectativa(string esperado)
    {
        if (esperado == "recusar_dn") return "recusar DN diferente";
        if (esperado == "recusar_sistema") return "recusar sistema diferente";
        if (esperado == "recusar_curto") return "recusar trecho curto sem sobras";
        return "montar, conectar e preservar a rede original";
    }
    private static object Porta(Pipe p, Connector c) { return new { tuboId = p.Id.IntegerValue, conectorId = c.Id }; }
    private static Connector PortaMaisProxima(Pipe p, XYZ xyz)
    { return Conectores(p).Where(c => c.ConnectorType == ConnectorType.End).OrderBy(c => c.Origin.DistanceTo(xyz)).First(); }
    private static Connector[] Conectores(Element e)
    {
        var p = e as Pipe;
        var f = e as FamilyInstance;
        ConnectorManager cm = p != null ? p.ConnectorManager : f != null && f.MEPModel != null ? f.MEPModel.ConnectorManager : null;
        return cm == null ? new Connector[0] : cm.Connectors.Cast<Connector>()
            .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType != ConnectorType.Logical).OrderBy(c => c.Id).ToArray();
    }
    private static Connector[] Referencias(Connector c)
    { return c.AllRefs.Cast<Connector>().Where(q => q.Owner != null && q.Owner.Id != c.Owner.Id && q.Domain == Domain.DomainPiping
        && q.ConnectorType == ConnectorType.End && c.IsConnectedTo(q))
        .OrderBy(q => q.Owner.Id.IntegerValue).ThenBy(q => q.Id).ToArray(); }
    private static HashSet<int> Ids(Document doc)
    { return new HashSet<int>(new FilteredElementCollector(doc).WherePasses(new LogicalOrFilter(new ElementIsElementTypeFilter(false),
        new ElementIsElementTypeFilter(true))).ToElementIds().Select(id => id.IntegerValue)); }
    private static string Assinatura(Document doc, IEnumerable<int> ids)
    {
        var linhas = new List<object>();
        foreach (int id in ids)
        {
            Element e = doc.GetElement(new ElementId(id));
            QaCommon.Require(e != null, "Elemento original desapareceu: " + id);
            var p = e as Pipe;
            var f = e as FamilyInstance;
            Transform t = f == null ? null : f.GetTransform();
            Curve curva = p == null ? null : ((LocationCurve)p.Location).Curve;
            linhas.Add(new { id = id, tipo = e.GetTypeId().IntegerValue, nivel = e.LevelId.IntegerValue,
                origem = t == null ? null : Vetor(t.Origin), eixoX = t == null ? null : Vetor(t.BasisX), eixoY = t == null ? null : Vetor(t.BasisY),
                eixoZ = t == null ? null : Vetor(t.BasisZ), inicio = curva == null ? null : Vetor(curva.GetEndPoint(0)),
                fim = curva == null ? null : Vetor(curva.GetEndPoint(1)), dn = p == null ? (double?)null : Arred(p.Diameter),
                sistema = p == null ? -1 : p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId().IntegerValue,
                portas = Conectores(e).Select(c => new { id = c.Id, origem = Vetor(c.Origin), direcao = Vetor(c.CoordinateSystem.BasisZ),
                    dn = c.Shape == ConnectorProfileType.Round ? (double?)Arred(c.Radius * 2) : null, conectado = c.IsConnected,
                    referencias = Referencias(c).Select(q => new { dono = q.Owner.Id.IntegerValue, porta = q.Id }).ToArray() }).ToArray() });
        }
        using (var sha = SHA256.Create()) return QaCommon.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(QaCommon.Json.Serialize(linhas))));
    }
    private static string ChaveAviso(FailureMessage w)
    { return w.GetFailureDefinitionId().Guid + ":" + String.Join(",", w.GetFailingElements().Select(i => i.IntegerValue).OrderBy(i => i)); }
    private static object Aviso(FailureMessage w)
    { return new { definicao = w.GetFailureDefinitionId().Guid.ToString(), mensagem = w.GetDescriptionText(), ids = w.GetFailingElements().Select(i => i.IntegerValue).ToArray() }; }
    private class Falhas : IFailuresPreprocessor
    {
        internal readonly List<object> Itens = new List<object>();
        public FailureProcessingResult PreprocessFailures(FailuresAccessor a)
        {
            bool erro = false;
            foreach (FailureMessageAccessor f in a.GetFailureMessages())
            {
                Itens.Add(new { severidade = f.GetSeverity().ToString(), mensagem = f.GetDescriptionText(), ids = f.GetFailingElementIds().Select(i => i.IntegerValue).ToArray() });
                if (f.GetSeverity() == FailureSeverity.Error || f.GetSeverity() == FailureSeverity.DocumentCorruption) erro = true;
            }
            return erro ? FailureProcessingResult.ProceedWithRollBack : FailureProcessingResult.Continue;
        }
    }
    private static double Ft(double mm) { return mm / 304.8; }
    private static XYZ Xyz(double x, double y, double z) { return new XYZ(Ft(x), Ft(y), Ft(z)); }
    private static double[] Mm(XYZ p) { return new[] { p.X * 304.8, p.Y * 304.8, p.Z * 304.8 }; }
    private static double Arred(double d) { return Math.Round(d, 9); }
    private static double[] Vetor(XYZ p) { return new[] { Arred(p.X), Arred(p.Y), Arred(p.Z) }; }
}
