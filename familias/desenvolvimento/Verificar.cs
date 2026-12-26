// Modo verificar: confere uma cópia da RFA reaberta e a ensaia num projeto em memória, com imagens nativas. A RFA construída
// só é lida.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using App = Autodesk.Revit.ApplicationServices.Application;

public static partial class TaskCommand
{
    private static void Verificar(UIApplication ui, Dictionary<string, object> pedido, string saida, Dictionary<string, object> r)
    {
        string origem = Texto(pedido, "rfa"), sha = (Texto(pedido, "sha256") ?? "").ToLowerInvariant();
        Exigir(!String.IsNullOrEmpty(origem) && File.Exists(origem), "O pedido precisa de \"rfa\", com o caminho da RFA construída.");
        r["sha256"] = Sha256(origem);
        Exigir((string)r["sha256"] == sha, "O SHA-256 da RFA não é o do construcao.json: não é a mesma família.");
        // O mesmo nome de arquivo, porque ele vira o nome da família no projeto.
        string copia = Path.Combine(Directory.CreateDirectory(Path.Combine(saida, "copia")).FullName, Familia + ".rfa");
        File.Copy(origem, copia, false);
        Chk("cópia idêntica à RFA", Sha256(copia) == sha, null);
        Passo("conferir a RFA reaberta", () => Reaberta(ui.Application, copia, r));
        Chk("cópia inalterada depois de reaberta", Sha256(copia) == sha, null);
        Passo("ensaiar no projeto em memória", () => Projeto(ui, copia, saida));
        Chk("cópia inalterada depois do projeto", Sha256(copia) == sha, null);
        Chk("RFA inalterada", Sha256(origem) == sha, null);
        r["imagens"] = Directory.GetFiles(saida, "*.png").Select(f => (object)D("arquivo", Path.GetFileName(f), "bytes", new FileInfo(f).Length)).ToList();
        r["verificacaoVisual"] = "pendente: abrir e olhar cada imagem";
    }

    // ---------- RFA reaberta

    private static void Reaberta(App app, string copia, Dictionary<string, object> r)
    {
        const string t = "reaberta: ";
        Document doc = Abrir(app, copia, Avisos);
        try
        {
            Family dona = doc.OwnerFamily;
            FamilyManager fm = doc.FamilyManager;
            List<Element> todos = new FilteredElementCollector(doc).WhereElementIsNotElementType().ToList();
            Chk(t + "categoria Modelo genérico", dona.FamilyCategory.Id.IntegerValue == (int)BuiltInCategory.OST_GenericModel, dona.FamilyCategory.Name);
            Chk(t + "sem hospedeiro, colocada no nível", dona.FamilyPlacementType == FamilyPlacementType.OneLevelBased, dona.FamilyPlacementType.ToString());
            foreach (KeyValuePair<BuiltInParameter, int> o in Opcoes)
            {
                Parameter q = dona.get_Parameter(o.Key);
                Chk(t + "opção " + o.Key + " = " + o.Value, (q == null ? 0 : q.AsInteger()) == o.Value, q == null ? "a família não tem esta opção" : (object)q.AsInteger());
            }
            Parameter omni = dona.get_Parameter(BuiltInParameter.OMNICLASS_CODE);
            Chk(t + "OmniClass vazia", omni == null || String.IsNullOrEmpty(omni.AsString()), omni == null ? null : omni.AsString());
            List<string> tipos = fm.Types.Cast<FamilyType>().Select(x => x.Name).ToList();
            Chk(t + "um tipo só, " + TipoUnico, tipos.Count == 1 && tipos[0] == TipoUnico, tipos);
            FamilyParameter comentarios = fm.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS);
            Chk(t + "Comentários de tipo vazios", comentarios == null || String.IsNullOrEmpty(fm.CurrentType.AsString(comentarios)), null);
            ConferirParametros(t, fm);
            FamilyParameter mat = fm.get_Parameter(ParametroDoMaterial);
            Element tinta = mat == null ? null : doc.GetElement(fm.CurrentType.AsElementId(mat) ?? ElementId.InvalidElementId);
            Chk(t + ParametroDoMaterial + ": de tipo, no grupo Materiais, com o material", mat != null && !mat.IsShared && !mat.IsInstance && mat.Definition.GetGroupTypeId() == GroupTypeId.Materials
                && mat.Definition.GetDataType() == SpecTypeId.Reference.Material && tinta != null && tinta.Name == NomeDoMaterial, tinta == null ? null : tinta.Name);

            List<ReferencePlane> planos = todos.OfType<ReferencePlane>().ToList();
            Func<ReferencePlane, Parameter> referencia = x => x.get_Parameter(BuiltInParameter.ELEM_REFERENCE_NAME);
            Func<string, FamilyInstanceReferenceType, bool> tem = (nome, tipo) => planos.Any(x => (nome == null || x.Name == nome) && referencia(x).AsInteger() == (int)tipo);
            string[] lados = { "Esquerda", "Direita", "Frente", "Fundo" };
            // No Revit 2023, "Não é uma referência" vale 12 em ELEM_REFERENCE_NAME.
            ReferencePlane piso = planos.FirstOrDefault(x => x.Name == "Piso acabado");
            Chk(t + "Piso acabado fixado em Z = 0, sem referência", piso != null && piso.Pinned
                && Math.Abs(piso.Normal.Z) > 0.999 && Math.Abs(piso.GetPlane().Origin.Z) * MM < 0.05
                && referencia(piso).AsInteger() == 12, piso == null ? null : (object)referencia(piso).AsInteger());
            Chk(t + "quantidade de planos", planos.Count == (TecnicaDasDiagonais == "B" ? 11 : 7), planos.Count);
            // Rótulo vazio é código de referência que o Revit não reconhece. Só os quatro lados se movem: os outros planos são fixados.
            Chk(t + "planos com nome, referência e fixação", planos.All(x => x.Name != "" && !String.IsNullOrEmpty(referencia(x).AsValueString()) && x.Pinned == !lados.Contains(x.Name))
                && tem(null, FamilyInstanceReferenceType.CenterLeftRight) && tem(null, FamilyInstanceReferenceType.CenterFrontBack)
                && tem("Esquerda", FamilyInstanceReferenceType.Left) && tem("Direita", FamilyInstanceReferenceType.Right)
                && tem("Frente", FamilyInstanceReferenceType.Front) && tem("Fundo", FamilyInstanceReferenceType.Back),
                planos.Select(x => x.Name + " = " + referencia(x).AsValueString() + (x.Pinned ? ", fixado" : "")).ToList());

            Passo(t + "ler as formas", () =>
            {
                var p = new Pecas { Doc = doc, Fm = fm, Tecnica = TecnicaDasDiagonais, Volume = todos.OfType<Extrusion>().Single(), Mescla = todos.OfType<Blend>().SingleOrDefault(),
                    Hachura = todos.OfType<FilledRegion>().Single(), Linhas = todos.OfType<SymbolicCurve>().Cast<CurveElement>().ToList() };
                var tipo = (FilledRegionType)doc.GetElement(p.Hachura.GetTypeId());
                Color cor = tipo.ForegroundPatternColor;
                Chk(t + "hachura em segundo plano", p.Hachura.get_Parameter(BuiltInParameter.HEAD_ON_PLACEMENT_METHOD).AsInteger() == 0, null);
                Chk(t + "hachura sólida verde clara sem máscara", !tipo.IsMasking && cor.Red == FundoR && cor.Green == FundoG && cor.Blue == FundoB
                    && ((FillPatternElement)doc.GetElement(tipo.ForegroundPatternId)).GetFillPattern().IsSolidFill, Cor(cor));
                ConferirLinhas(t, Casos.Last(), p.Tecnica, p.Hachura.GetBoundaries().Single(), Transform.Identity, true);
                Chk(t + "só as formas da especificação", todos.OfType<GenericForm>().Count() == (p.Mescla == null ? 1 : 2)
                    && !todos.OfType<ImportInstance>().Any() && !todos.OfType<FamilyInstance>().Any(), null);
                string[] ligacoes = { Associado(fm, p.Volume, BuiltInParameter.EXTRUSION_END_PARAM), Associado(fm, p.Volume, BuiltInParameter.MATERIAL_ID_PARAM), p.Volume.Subcategory.Name };
                Chk(t + "topo, material e subcategoria do volume", ligacoes.SequenceEqual(new[] { Campos.Single(c => c.Chave == "Altura").Nome, ParametroDoMaterial, NomeDaSubcategoria }), ligacoes);
                FamilyElementVisibility v = p.Volume.GetVisibility();
                Chk(t + "volume fora da planta, em todos os níveis de detalhe", !v.IsShownInTopBottom && !v.IsShownInPlanRCPCut && v.IsShownInFrontBack && v.IsShownInLeftRight
                    && v.IsShownInCoarse && v.IsShownInMedium && v.IsShownInFine, Visibilidade(v));
                Chk(t + "linhas da planta na subcategoria, em todos os níveis de detalhe", p.Linhas.Cast<SymbolicCurve>().All(x => x.Subcategory.GraphicsStyleCategory.Name == NomeDaSubcategoria
                    && x.GetVisibility().IsShownInCoarse && x.GetVisibility().IsShownInMedium && x.GetVisibility().IsShownInFine && !x.GetVisibility().IsShownOnlyWhenCut), p.Linhas.Count);
                if (p.Mescla != null)
                {
                    FamilyElementVisibility m = p.Mescla.GetVisibility();
                    Chk(t + "mescla: material, subcategoria e só em planta", Associado(fm, p.Mescla, BuiltInParameter.MATERIAL_ID_PARAM) == ParametroDoMaterial
                        && p.Mescla.Subcategory != null && p.Mescla.Subcategory.Name == NomeDaSubcategoria && m.IsShownInTopBottom && m.IsShownInPlanRCPCut && !m.IsShownInFrontBack
                        && !m.IsShownInLeftRight && m.IsShownInCoarse && m.IsShownInMedium && m.IsShownInFine, Visibilidade(m));
                }
                ConferirVolume(t, Casos.Last(), Solidos(p.Volume), Transform.Identity);
                ConferirLinhas(t, Casos.Last(), p.Tecnica, CurvasDaPlanta(p), Transform.Identity);
                r["contagens"] = Contagens(p);
            });
            Passo(t + "ler a aparência", () => ConferirAparencia(t, doc));
            View3D previa = doc.GetElement(doc.GetDocumentPreviewSettings().PreviewViewId) as View3D;
            Chk(t + "prévia 3D em detalhe Alto, sombreada com arestas", previa != null && previa.DetailLevel == ViewDetailLevel.Fine && previa.DisplayStyle == DisplayStyle.ShadingWithEdges, null);
        }
        finally { Fechar(doc, "a cópia da RFA"); }
    }

    private static string Associado(FamilyManager fm, Element e, BuiltInParameter parametro)
    {
        FamilyParameter fp = fm.GetAssociatedFamilyParameter(e.get_Parameter(parametro));
        return fp == null ? null : fp.Definition.Name;
    }

    // ---------- projeto em memória

    private static void Projeto(UIApplication ui, string rfa, string saida)
    {
        string ativo = ui.ActiveUIDocument == null ? null : ui.ActiveUIDocument.Document.PathName;
        Document proj = ui.Application.NewProjectDocument(UnitSystem.Metric);
        try
        {
            // Pela diferença: o projeto novo pode nascer com avisos.
            int avisosAntes = proj.GetWarnings().Count;
            // Grupo desfeito: se o projeto sobrar aberto, fecha sem pergunta de salvar.
            using (var g = new TransactionGroup(proj, "Shaft: ensaio"))
            {
                Exigir(g.Start() == TransactionStatus.Started, "o grupo de transações não iniciou");
                try
                {
                    Instancias(proj, rfa, saida);
                    List<string> persistentes = proj.GetWarnings().Select(w => w.GetDescriptionText()).ToList();
                    Chk("projeto sem aviso novo", persistentes.Count == avisosAntes, persistentes);
                }
                finally { g.RollBack(); }
            }
        }
        finally { Passo("fechar o projeto em memória", () => FecharProjeto(ui, proj, ativo)); }
    }

    // ExportImage pode deixar o projeto em memória ativo, e o Revit não fecha o documento ativo: devolve o foco ao documento que
    // o usuário tinha ativo e tenta outra vez.
    private static void FecharProjeto(UIApplication ui, Document proj, string ativo)
    {
        try { if (proj.Close(false)) return; }
        catch (Exception ex) { Notas.Add("primeira tentativa de fechar o projeto em memória: " + Motivo(ex)); }
        Exigir(!String.IsNullOrEmpty(ativo), "o projeto em memória ficou aberto, sem alterações: feche-o sem salvar");
        ui.OpenAndActivateDocument(ativo);
        Exigir(proj.Close(false), "Close devolveu false");
    }

    private static void Instancias(Document proj, string rfa, string saida)
    {
        Level nivel = Todos<Level>(proj).FirstOrDefault(x => Math.Abs(x.Elevation) < 1e-9);
        ViewPlan planta = null;
        FamilySymbol tipo = null;
        var inst = new FamilyInstance[Casos.Length];
        int padrao = Casos.Length - 1, girado = 1;
        Transacao(proj, "carga e três casos", () =>
        {
            nivel = nivel ?? Level.Create(proj, 0);
            Passo("projeto: criar a planta do nível", () => planta = ViewPlan.Create(proj, Todos<ViewFamilyType>(proj).First(x => x.ViewFamily == ViewFamily.FloorPlan).Id, nivel.Id));
            Family fam;
            Exigir(proj.LoadFamily(rfa, out fam) && fam != null, "LoadFamily devolveu false");
            Chk("projeto: família com o nome do arquivo e um tipo", fam.Name == Familia && fam.GetFamilySymbolIds().Count == 1, fam.Name);
            tipo = (FamilySymbol)proj.GetElement(fam.GetFamilySymbolIds().Single());
            tipo.Activate();
            List<string> doTipo = Campos.Where(c => !c.Instancia).Select(c => Ler(tipo, c)).ToList();
            Chk("projeto: tipo " + TipoUnico + ", com Autor e Versão pelo GUID", tipo.Name == TipoUnico && doTipo.SequenceEqual(Campos.Where(c => !c.Instancia).Select(c => c.Padrao)),
                D("tipo", tipo.Name, "valores", doTipo));
            for (int i = 0; i < padrao; i++) { inst[i] = Inserir(proj, tipo, nivel, i); Gravar(inst[i], i); }
            Passo("projeto: girar o caso " + Casos[girado].Nome + " 30°", () =>
                ElementTransformUtils.RotateElement(proj, inst[girado].Id, Line.CreateBound(Ponto(girado), Ponto(girado) + XYZ.BasisZ), Math.PI / 6));
        });
        // O padrão entra depois de as outras estarem gravadas, e é lido antes de receber valor: prova que o tipo ficou intacto.
        Transacao(proj, "caso padrão", () => inst[padrao] = Inserir(proj, tipo, nivel, padrao));
        ConferirValores("projeto, instância nova: ", inst[padrao], Campos.Where(c => c.Instancia).ToDictionary(c => c.Chave, c => c.Padrao));
        Transacao(proj, "valores do caso padrão", () => Gravar(inst[padrao], padrao));

        for (int i = 0; i < Casos.Length; i++)
        {
            FamilyInstance fi = inst[i];
            Caso c = Casos[i];
            string t = "projeto, " + c.Nome + (i == girado ? ", girado 30°" : "") + ": ";
            Transform posicao = fi.GetTransform();
            Chk(t + "origem, giro e nível", posicao.Origin.DistanceTo(Ponto(i)) * MM < 0.05 && Math.Abs(XYZ.BasisX.AngleTo(posicao.BasisX) - (i == girado ? Math.PI / 6 : 0)) < 1e-6
                && fi.LevelId == nivel.Id, new[] { EmMm(posicao.Origin.X), EmMm(posicao.Origin.Y), EmMm(posicao.Origin.Z) });
            ConferirValores(t, fi, Valores(i));
            Passo(t + "medir o volume", () => ConferirVolume(t, c, Solidos(fi).Where(s => !EhMescla(s)).ToList(), posicao.Inverse));
            Passo(t + "medir a planta", () =>
            {
                var solidos = new List<Solid>();
                var linhas = new List<Curve>();
                Separar(fi.get_Geometry(new Options { View = planta }), solidos, linhas);
                Chk(t + "a planta não mostra o volume", solidos.All(EhMescla), solidos.Count);
                string tecnica = TecnicaDasDiagonais;
                ConferirLinhas(t + "planta, ", c, tecnica, tecnica == "B" ? Arestas(solidos) : linhas, posicao.Inverse);
                List<GraphicsStyle> estilos = linhas.Select(k => proj.GetElement(k.GraphicsStyleId) as GraphicsStyle).ToList();
                Chk(t + "linhas da planta na subcategoria", estilos.All(e => e != null && e.GraphicsStyleCategory.Name == NomeDaSubcategoria), estilos.Count);
            });
        }
        Transacao(proj, "Situação aprovada", () => Escrever(inst[0], Campos.Single(c => c.Chave == "Situacao"), "Aprovado"));
        List<string> situacoes = inst.Select(fi => Ler(fi, Campos.Single(c => c.Chave == "Situacao"))).ToList();
        Chk("projeto: Situação aprovada só na instância trocada", situacoes[0] == "Aprovado" && situacoes.Skip(1).All(x => x == "Sugerido"), situacoes);
        Passo("projeto: ler a aparência", () => ConferirAparencia("projeto: ", proj));
        Passo("imagens", () => Fotografar(proj, planta, inst, saida));
    }

    // Na técnica B a mescla da planta também é sólido: tem até 0,4 litro, e o menor shaft tem 105 litros.
    private static bool EhMescla(Solid s) { return s.Volume * MM * MM * MM / 1e6 < 1; }

    private static XYZ Ponto(int i) { return P(2500 * i, 0, 0); }

    private static FamilyInstance Inserir(Document proj, FamilySymbol tipo, Level nivel, int i)
    {
        return proj.Create.NewFamilyInstance(Ponto(i), tipo, nivel, StructuralType.NonStructural);
    }

    // Os dez valores do caso, pelo campo do plugin. Comprimentos em mm.
    private static Dictionary<string, string> Valores(int i)
    {
        Caso c = Casos[i];
        return new Dictionary<string, string> { { "Largura", Txt(c.Largura) }, { "Profundidade", Txt(c.Profundidade) }, { "Altura", Txt(c.Altura) }, { "Codigo", "SH-0" + (i + 1) },
            { "Prumadas", "Esgoto DN 100 (id 101); Ventilação DN 75 (id 102)" }, { "ComprimentoDaRota", "12400" }, { "VigasNoCaminho", "1 viga (id 201)" },
            { "SobraDeQueda", i == 0 ? "-136" : "150" }, { "Situacao", "Sugerido" }, { "Observacoes", "Primeira linha.\r\nSegunda linha." } };
    }

    private static void Gravar(FamilyInstance fi, int i)
    {
        Dictionary<string, string> valores = Valores(i);
        foreach (Campo c in Campos.Where(x => x.Instancia)) Passo("projeto, " + Casos[i].Nome + ": gravar " + c.Nome, () => Escrever(fi, c, valores[c.Chave]));
    }

    private static void Escrever(FamilyInstance fi, Campo c, string valor)
    {
        Parameter q = fi.get_Parameter(c.Guid);
        Exigir(q != null && !q.IsReadOnly, c.Nome + " não aceita escrita na instância");
        Exigir(c.Dado == SpecTypeId.Length ? q.Set(EmPes(valor)) : q.Set(valor), "Set devolveu false em " + c.Nome);
    }

    private static string Ler(Element e, Campo c)
    {
        Parameter q = e.get_Parameter(c.Guid);
        return q == null ? null : c.Dado == SpecTypeId.Length ? Txt(EmMm(q.AsDouble())) : q.AsString() ?? "";
    }

    private static void ConferirValores(string t, FamilyInstance fi, Dictionary<string, string> esperados)
    {
        Dictionary<string, string> lidos = Campos.Where(c => c.Instancia).ToDictionary(c => c.Chave, c => Ler(fi, c));
        // O Revit pode trocar o par CR LF por um caractere só: vale a quebra, e o texto lido vai inteiro ao recibo.
        Chk(t + "os dez parâmetros, pelo GUID", lidos.Count == 10 && lidos.All(x => Quebras(x.Value) == Quebras(esperados[x.Key])), lidos);
    }

    private static string Quebras(string texto) { return texto == null ? null : texto.Replace("\r\n", "\n").Replace('\r', '\n'); }

    // ---------- imagens

    private static void Fotografar(Document proj, ViewPlan planta, FamilyInstance[] inst, string saida)
    {
        View3D v3 = null;
        Transacao(proj, "vistas das imagens", () =>
        {
            v3 = View3D.CreateIsometric(proj, Todos<ViewFamilyType>(proj).First(x => x.ViewFamily == ViewFamily.ThreeDimensional).Id);
            v3.DisplayStyle = DisplayStyle.ShadingWithEdges;
            foreach (View v in new View[] { planta, v3 }) { v.Scale = 25; v.DetailLevel = ViewDetailLevel.Fine; }
            // A categoria Níveis não se esconde em vista 3D: escondem-se os elementos.
            List<ElementId> niveis = Todos<Level>(proj).Where(x => x.CanBeHidden(v3)).Select(x => x.Id).ToList();
            if (niveis.Count > 0) v3.HideElements(niveis);
            Category caixa = Category.GetCategory(proj, BuiltInCategory.OST_SectionBox);
            if (caixa != null && v3.CanCategoryBeHidden(caixa.Id)) v3.SetCategoryHidden(caixa.Id, true);
        });
        Enquadrar(proj, planta, v3, inst, saida, "casos");
        Enquadrar(proj, planta, v3, new[] { inst.Last() }, saida, "padrao");

        // Preserve as quatro imagens sem interferências. Na quinta, as bordas do tubo devem cruzar o shaft inteiro.
        Transacao(proj, "tubo atravessando o shaft", () =>
        {
            FamilyInstance shaft = inst.Last();
            XYZ centro = shaft.GetTransform().Origin + P(0, 0, 500);
            var sistema = PipingSystemType.Create(proj, MEPSystemClassification.Sanitary, "Ensaio do shaft");
            // É um trecho solto para inspeção gráfica, sem aparelhos nem vazão.
            sistema.CalculationLevel = Autodesk.Revit.DB.Mechanical.SystemCalculationLevel.None;
            Pipe.Create(proj, sistema.Id, Todos<PipeType>(proj).First().Id, shaft.LevelId, centro - P(400, 0, 0), centro + P(400, 0, 0));
        });
        Png(proj, planta, Path.Combine(saida, "planta-tubo"));
    }

    private static void Enquadrar(Document proj, ViewPlan planta, View3D v3, FamilyInstance[] inst, string saida, string nome)
    {
        Transacao(proj, "enquadrar " + nome, () =>
        {
            List<BoundingBoxXYZ> caixas = inst.Select(x => x.get_BoundingBox(null)).ToList();
            XYZ folga = P(200, 200, 200), min = new XYZ(caixas.Min(b => b.Min.X), caixas.Min(b => b.Min.Y), caixas.Min(b => b.Min.Z)) - folga,
                max = new XYZ(caixas.Max(b => b.Max.X), caixas.Max(b => b.Max.Y), caixas.Max(b => b.Max.Z)) + folga;
            v3.SetSectionBox(new BoundingBoxXYZ { Min = min, Max = max });
            v3.IsSectionBoxActive = true;
            proj.Regenerate();
            List<XYZ> cantos = new[] { min.X, max.X }.SelectMany(x => new[] { min.Y, max.Y }.SelectMany(y => new[] { min.Z, max.Z }.Select(z => new XYZ(x, y, z)))).ToList();
            // Sem recorte, o FitToPage apara a silhueta na vista 3D: os cantos da caixa, vistos por cada vista, dão a moldura.
            foreach (View v in new View[] { planta, v3 })
            {
                BoundingBoxXYZ corte = v.CropBox;
                List<XYZ> q = cantos.Select(corte.Transform.Inverse.OfPoint).ToList();
                corte.Min = new XYZ(q.Min(k => k.X), q.Min(k => k.Y), corte.Min.Z);
                corte.Max = new XYZ(q.Max(k => k.X), q.Max(k => k.Y), corte.Max.Z);
                v.CropBox = corte;
                v.CropBoxActive = true;
                v.CropBoxVisible = false;
            }
        });
        Png(proj, planta, Path.Combine(saida, "planta-" + nome));
        Png(proj, v3, Path.Combine(saida, "3d-" + nome));
    }

    // Fora de transação, dentro do grupo. O Revit acrescenta o nome da vista ao prefixo.
    private static void Png(Document proj, View vista, string prefixo)
    {
        string png = prefixo + ImageExportOptions.GetFileName(proj, vista.Id) + ".png";
        Exigir(png.Length < 240, "caminho longo demais para o Revit gravar a imagem: " + png.Length + " caracteres");
        var opt = new ImageExportOptions
        {
            ExportRange = ExportRange.SetOfViews, FilePath = prefixo, PixelSize = 1600,
            FitDirection = vista is View3D ? FitDirectionType.Vertical : FitDirectionType.Horizontal,   // o lado maior de cada desenho
            ImageResolution = ImageResolution.DPI_150, HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG,
            ZoomType = ZoomFitType.FitToPage
        };
        opt.SetViewsAndSheets(new List<ElementId> { vista.Id });
        proj.ExportImage(opt);
        Chk("imagem " + Path.GetFileName(prefixo), File.Exists(png) && new FileInfo(png).Length > 0, Path.GetFileName(png));
    }
}
