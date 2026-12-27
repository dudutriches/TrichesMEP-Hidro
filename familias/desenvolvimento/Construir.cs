// Modo construir: família nova do template, planos, volume e planta, flexão, limpeza e RFA num caminho novo.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;
using App = Autodesk.Revit.ApplicationServices.Application;

public static partial class TaskCommand
{
    // Desenho da planta. preparacao.json diz qual serve ("tecnicaIndicada"); trocar aqui e compilar de novo.
    //   A:  seis linhas simbólicas, cada ponta alinhada aos planos.
    //   A2: as mesmas linhas, cada ponta alinhada às linhas do contorno.
    //   B:  mescla rasa no piso; as arestas da base e as laterais desenham o contorno e as diagonais.
    private const string TecnicaDasDiagonais = "A";

    // Só da técnica B, em mm: o topo da mescla tem 2 × 2, fica 2 acima do piso e não muda com o shaft.
    private const double MeioTopo = 1, AlturaDaMescla = 2;

    private const string GrupoDeCompartilhados = "TrichesMEP Hidro";
    private const string CabecalhoDeCompartilhados = "# This is a Revit shared parameter file.\r\n# Do not edit manually.\r\n*META\tVERSION\tMINVERSION\r\nMETA\t2\t1\r\n"
        + "*GROUP\tID\tNAME\r\nGROUP\t1\t" + GrupoDeCompartilhados + "\r\n*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\tHIDEWHENNOVALUE\r\n";

    private sealed class Pecas
    {
        internal Document Doc;
        internal FamilyManager Fm;
        internal string Tecnica;
        internal readonly Dictionary<string, FamilyParameter> Medidas = new Dictionary<string, FamilyParameter>();   // Largura, Profundidade e Altura
        internal FamilyParameter Material;
        internal Category Subcategoria;
        internal View Planta;
        internal SketchPlane Piso;
        internal ReferencePlane[] Lados;   // Esquerda, Direita, Frente e Fundo
        internal Extrusion Volume;
        internal FilledRegion Hachura;
        internal List<CurveElement> Linhas = new List<CurveElement>();   // técnicas A e A2
        internal Blend Mescla;                                           // técnica B
    }

    private static void Construir(App app, string saida, Dictionary<string, object> r)
    {
        string alvo = Path.Combine(saida, Familia + ".rfa"), template = Template(app);
        r["tecnica"] = TecnicaDasDiagonais;
        r["template"] = template;
        Document doc = app.NewFamilyDocument(template);
        try
        {
            Pecas p = Montar(app, doc, saida, TecnicaDasDiagonais);
            Flexionar(p, Casos);
            ConferirParametros("depois da flexão: ", p.Fm);
            // A partir daqui a falha reprova, mas a RFA é salva para exame.
            Passo("purga de materiais", () =>
            {
                object purga = null;
                Transacao(doc, "purga de materiais", () => purga = PurgarMateriais(doc, p.Fm));
                r["purgaDeMateriais"] = purga;
            });
            // A família nasce em segundo plano, sem vista ativa: sem PreviewViewId a RFA sai sem miniatura.
            ElementId previa = ElementId.InvalidElementId;
            Passo("vista 3D e prévia", () =>
            {
                ElementId vista = null;
                Transacao(doc, "vista 3D e prévia", () => vista = Previa(doc));
                previa = vista;   // só depois do commit: uma vista desfeita derrubaria o SaveAs
            });
            // Os commits da flexão podem recriar cotas ocultas. A RFA sem elas flexiona de novo em Verificar.cs, nos quatro casos.
            Passo("última limpeza das cotas ocultas", () => Transacao(doc, "última limpeza das cotas ocultas", () => TirarCotasOcultas(p)));
            Passo("contagens", () => r["contagens"] = Contagens(p));
            doc.SaveAs(alvo, new SaveAsOptions { Compact = true, OverwriteExistingFile = false, MaximumBackups = 1, PreviewViewId = previa });
        }
        finally { Fechar(doc, "a família"); }
        r["rfa"] = Path.GetFileName(alvo);
        r["bytes"] = new FileInfo(alvo).Length;
        r["sha256"] = Sha256(alvo);
        bool perfil = GuardaOPerfil(alvo);
        r["rfaGuardaCaminhoDoPerfil"] = perfil;
        Chk("RFA sem caminho do perfil do usuário (use -PastaSaida fora do perfil)", !perfil, perfil);
    }

    // Os Metric_Generic_Model ficam na raiz de Family Templates, e FamilyTemplatePath costuma apontar para a subpasta do idioma.
    private static string Template(App app)
    {
        string daSessao = (app.FamilyTemplatePath ?? "").TrimEnd('\\');
        string daInstalacao = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Autodesk\RVT 2023\Family Templates");
        string[] pastas = new[] { daSessao, daSessao == "" ? null : Path.GetDirectoryName(daSessao), daInstalacao }.Where(x => !String.IsNullOrEmpty(x)).ToArray();
        string[] nomes = { "Metric_Generic_Model-PTB.rft", "Metric_Generic_Model-ENU.rft" };
        string achado = nomes.SelectMany(n => pastas.Select(x => Path.Combine(x, n))).FirstOrDefault(File.Exists);
        Exigir(achado != null, "Não achei " + string.Join(" nem ", nomes) + " em " + string.Join("; ", pastas)
            + ". Confira a pasta de templates de família em Opções > Locais de arquivo e o conteúdo instalado do Revit 2023.");
        return achado;
    }

    // Uma transação por etapa. Serve também ao ensaio de Preparar.cs, com cada técnica.
    private static Pecas Montar(App app, Document doc, string saida, string tecnica)
    {
        var p = new Pecas { Doc = doc, Fm = doc.FamilyManager, Tecnica = tecnica };
        p.Planta = Todos<View>(doc).First(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan);
        ComCompartilhados(app, saida, grupo => Transacao(doc, "tipo, parâmetros e aparência", () => Parametros(p, grupo)));
        Transacao(doc, "planos e cotas", () => Planos(p));
        Transacao(doc, "volume", () => Volume(p));
        Transacao(doc, "hachura da planta", () => Hachurar(p));
        Transacao(doc, "planta", () => Planta(p));
        Transacao(doc, "limpeza das cotas ocultas", () => TirarCotasOcultas(p));
        return p;
    }

    // ---------- tipo, parâmetros e aparência

    // O arquivo de parâmetros compartilhados é da sessão do usuário: é trocado só durante a criação e volta no finally. Quem
    // reprova se ele não voltar é Run, em qualquer modo; aqui fica o motivo.
    private static void ComCompartilhados(App app, string saida, Action<DefinitionGroup> acao)
    {
        string arquivo = Path.Combine(saida, "Parametros_Shaft.txt"), antigo = app.SharedParametersFilename;
        if (!File.Exists(arquivo)) File.WriteAllText(arquivo, CabecalhoDeCompartilhados, new UnicodeEncoding(false, true));
        try
        {
            app.SharedParametersFilename = arquivo;
            DefinitionFile f = app.OpenSharedParameterFile();
            Exigir(f != null, "O Revit não abriu o arquivo de parâmetros compartilhados da execução.");
            acao(f.Groups.get_Item(GrupoDeCompartilhados) ?? f.Groups.Create(GrupoDeCompartilhados));
        }
        finally
        {
            try { app.SharedParametersFilename = antigo ?? ""; }
            catch (Exception ex) { Notas.Add("arquivo de parâmetros compartilhados do usuário não devolvido: " + Motivo(ex)); }
        }
    }

    private static void Parametros(Pecas p, DefinitionGroup grupo)
    {
        Document doc = p.Doc;
        FamilyManager fm = p.Fm;
        Family dona = doc.OwnerFamily;
        Exigir(dona.FamilyCategory.Id.IntegerValue == (int)BuiltInCategory.OST_GenericModel, "O template não é de Modelo genérico: " + dona.FamilyCategory.Name);
        foreach (KeyValuePair<BuiltInParameter, int> o in Opcoes)
        {
            Parameter q = dona.get_Parameter(o.Key);
            // Opção que a categoria não oferece fica desligada; a conferência é a da RFA reaberta.
            if (q != null && q.AsInteger() != o.Value) Passo("opção " + o.Key, () => Exigir(q.Set(o.Value), "Set devolveu false"));
        }
        Parameter omni = dona.get_Parameter(BuiltInParameter.OMNICLASS_CODE);
        if (omni != null && !String.IsNullOrEmpty(omni.AsString())) Passo("esvaziar a OmniClass do template", () => Exigir(omni.Set(""), "Set devolveu false"));
        // O template nasce sem tipo corrente, e FamilyManager.Set antes dele perde a transação.
        if (fm.CurrentType == null) fm.NewType(TipoUnico); else fm.RenameCurrentType(TipoUnico);

        foreach (Campo c in Campos)
        {
            var opcoes = new ExternalDefinitionCreationOptions(c.Nome, c.Dado) { GUID = c.Guid };
            if (c.Descricao != "") opcoes.Description = c.Descricao;
            var definicao = (ExternalDefinition)(grupo.Definitions.get_Item(c.Nome) ?? grupo.Definitions.Create(opcoes));
            Exigir(definicao.GUID == c.Guid && definicao.GetDataType() == c.Dado, "definição divergente: " + c.Nome);
            Chk("descrição de " + c.Nome, (definicao.Description ?? "") == c.Descricao, definicao.Description);
            FamilyParameter fp = fm.AddParameter(definicao, c.Grupo, c.Instancia);
            if (c.Grupo == GroupTypeId.Geometry) p.Medidas.Add(c.Chave, fp);
            // Autor e Versão são fórmula literal: constantes da família, sem edição no projeto.
            if (!c.Instancia) Passo("fórmula de " + c.Nome, () => fm.SetFormula(fp, "\"" + c.Padrao + "\""));
            else if (c.Dado == SpecTypeId.Length) fm.Set(fp, EmPes(c.Padrao));
            else if (c.Padrao != "") fm.Set(fp, c.Padrao);
        }

        var tinta = (Material)doc.GetElement(Material.Create(doc, NomeDoMaterial));
        tinta.Color = new Color(Vermelho, Verde, Azul);
        tinta.Transparency = Transparencia;
        tinta.UseRenderAppearanceForShading = false;
        p.Material = fm.AddParameter(ParametroDoMaterial, GroupTypeId.Materials, SpecTypeId.Reference.Material, false);
        fm.Set(p.Material, tinta.Id);
        Passo("descrição de " + ParametroDoMaterial, () => fm.SetDescription(p.Material, DicaDoMaterial));

        p.Subcategoria = doc.Settings.Categories.NewSubcategory(dona.FamilyCategory, NomeDaSubcategoria);
        Passo("cor da subcategoria", () => p.Subcategoria.LineColor = new Color(Vermelho, Verde, Azul));
        Passo("espessura de projeção da subcategoria", () => p.Subcategoria.SetLineWeight(Espessura, GraphicsStyleType.Projection));
        Passo("espessura de corte da subcategoria", () => p.Subcategoria.SetLineWeight(Espessura, GraphicsStyleType.Cut));
    }

    // ---------- planos e cotas

    private static void Planos(Pecas p)
    {
        List<ReferencePlane> doTemplate = Todos<ReferencePlane>(p.Doc).ToList();
        ReferencePlane centroX = doTemplate.First(x => Math.Abs(x.Normal.X) > 0.999), centroY = doTemplate.First(x => Math.Abs(x.Normal.Y) > 0.999);
        // O plano horizontal do template recusa a exclusão (skill, planos herdados): ganha o nome do que é.
        foreach (ReferencePlane rp in doTemplate.Where(x => Math.Abs(x.Normal.Z) > 0.999)) Passo("nome do plano horizontal do template", () => rp.Name = "Piso acabado");

        double x0 = Casos.Last().Largura / 2, y0 = Casos.Last().Profundidade / 2;
        p.Lados = new[] {
            Plano(p, "Esquerda", true, -x0, (int)FamilyInstanceReferenceType.Left), Plano(p, "Direita", true, x0, (int)FamilyInstanceReferenceType.Right),
            Plano(p, "Frente", false, -y0, (int)FamilyInstanceReferenceType.Front), Plano(p, "Fundo", false, y0, (int)FamilyInstanceReferenceType.Back) };
        // Sem Regenerate, o Revit 2023 recusa as referências dos planos novos nas cotas e nos alinhamentos.
        p.Doc.Regenerate();
        foreach (ReferencePlane rp in doTemplate) Passo("fixar " + rp.Name, () => rp.Pinned = true);
        Cotar(p, "Largura", P(-x0, -y0 - 300, 0), P(x0, -y0 - 300, 0), p.Lados[0], centroX, p.Lados[1]);
        Cotar(p, "Profundidade", P(-x0 - 300, -y0, 0), P(-x0 - 300, y0, 0), p.Lados[2], centroY, p.Lados[3]);
        p.Doc.Regenerate();
    }

    private static ReferencePlane Plano(Pecas p, string nome, bool emX, double mm, int referencia)
    {
        ReferencePlane rp = p.Doc.FamilyCreate.NewReferencePlane(emX ? P(mm, -1000, 0) : P(-1000, mm, 0), emX ? P(mm, 1000, 0) : P(1000, mm, 0), XYZ.BasisZ, p.Planta);
        rp.Name = nome;
        Passo("referência do plano " + nome, () => Exigir(rp.get_Parameter(BuiltInParameter.ELEM_REFERENCE_NAME).Set(referencia), "Set devolveu false"));
        return rp;
    }

    // EQ em torno do plano central e, 100 mm para fora, a cota total com o rótulo.
    private static void Cotar(Pecas p, string medida, XYZ a, XYZ b, ReferencePlane inicio, ReferencePlane centro, ReferencePlane fim)
    {
        XYZ fora = medida == "Largura" ? P(0, -100, 0) : P(-100, 0, 0);
        Passo("EQ de " + medida, () => Cota(p, a, b, inicio, centro, fim).AreSegmentsEqual = true);
        Passo("rótulo de " + medida, () => Cota(p, a + fora, b + fora, inicio, fim).FamilyLabel = p.Medidas[medida]);
    }

    private static Dimension Cota(Pecas p, XYZ a, XYZ b, params ReferencePlane[] planos)
    {
        var refs = new ReferenceArray();
        foreach (ReferencePlane rp in planos) refs.Append(rp.GetReference());
        return p.Doc.FamilyCreate.NewDimension(p.Planta, Line.CreateBound(a, b), refs);
    }

    // ---------- volume

    private static void Volume(Pecas p)
    {
        Caso c = Casos.Last();
        Level nivel = Todos<Level>(p.Doc).First(x => Math.Abs(x.Elevation) < 1e-9);
        Passo("plano de esboço no nível de referência", () => p.Piso = SketchPlane.Create(p.Doc, nivel.Id));
        var perfil = new CurveArrArray();
        perfil.Append(Retangulo(c.Largura / 2, c.Profundidade / 2, 0));
        p.Volume = p.Doc.FamilyCreate.NewExtrusion(true, perfil, p.Piso, c.Altura / MM);
        p.Doc.Regenerate();
        TravarLinhas(p, "o croqui do volume", CurvasDoCroqui(p.Doc, p.Volume.Sketch), p.Lados);
        Passo("topo do volume na altura", () => p.Fm.AssociateElementParameterToFamilyParameter(p.Volume.get_Parameter(BuiltInParameter.EXTRUSION_END_PARAM), p.Medidas["Altura"]));
        Vestir(p, p.Volume, "volume", false);
        p.Doc.Regenerate();
    }

    // Material, subcategoria e as vistas em que a forma aparece: o volume em tudo menos planta; a mescla só em planta.
    private static void Vestir(Pecas p, GenericForm forma, string nome, bool emPlanta)
    {
        Passo("material do " + nome, () => p.Fm.AssociateElementParameterToFamilyParameter(forma.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM), p.Material));
        Passo("subcategoria do " + nome, () => forma.Subcategory = p.Subcategoria);
        Passo("visibilidade do " + nome, () =>
        {
            forma.SetVisibility(new FamilyElementVisibility(FamilyElementVisibilityType.Model) {
                IsShownInTopBottom = emPlanta, IsShownInPlanRCPCut = emPlanta, IsShownInFrontBack = !emPlanta, IsShownInLeftRight = !emPlanta });
            FamilyElementVisibility v = forma.GetVisibility();
            Chk("vistas do " + nome, v.IsShownInTopBottom == emPlanta && v.IsShownInPlanRCPCut == emPlanta && v.IsShownInFrontBack != emPlanta && v.IsShownInLeftRight != emPlanta, Visibilidade(v));
        });
    }

    private static CurveArray Retangulo(double x, double y, double z)
    {
        XYZ[] cantos = { P(-x, -y, z), P(x, -y, z), P(x, y, z), P(-x, y, z) };
        var laco = new CurveArray();
        for (int i = 0; i < 4; i++) laco.Append(Line.CreateBound(cantos[i], cantos[(i + 1) % 4]));
        return laco;
    }

    private static List<CurveElement> CurvasDoCroqui(Document doc, Sketch s) { return s.GetAllElements().Select(i => doc.GetElement(i)).OfType<CurveElement>().ToList(); }

    // Uma trava por linha. NewAlignment não move nada: a linha já nasce sobre o plano.
    private static void TravarLinhas(Pecas p, string nome, List<CurveElement> linhas, IEnumerable<ReferencePlane> planos)
    {
        foreach (ReferencePlane plano in planos)
            Passo("travar " + nome + " em " + plano.Name, () => Alinhar(p, plano.GetReference(), linhas.Single(l => NoPlano(l, plano)).GeometryCurve.Reference));
    }

    private static void Alinhar(Pecas p, Reference alvo, Reference preso) { p.Doc.FamilyCreate.NewAlignment(p.Planta, alvo, preso).IsLocked = true; }

    private static bool NoPlano(CurveElement linha, ReferencePlane plano)
    {
        Plane q = plano.GetPlane();
        return linha.GeometryCurve is Line && new[] { 0, 1 }.All(i => Math.Abs(q.Normal.DotProduct(linha.GeometryCurve.GetEndPoint(i) - q.Origin)) * MM < 0.01);
    }

    // ---------- planta

    // O que a planta desenha, em mm (x, y, x, y): os quatro lados e as diagonais, inteiras nas linhas simbólicas e partidas no
    // topo da mescla.
    private static double[][] LinhasDaPlanta(double largura, double profundidade, string tecnica)
    {
        double x = largura / 2, y = profundidade / 2, t = MeioTopo;
        var lados = new[] { new[] { -x, -y, -x, y }, new[] { x, -y, x, y }, new[] { -x, -y, x, -y }, new[] { -x, y, x, y } };
        return lados.Concat(tecnica == "B"
            ? new[] { new[] { -x, -y, -t, -t }, new[] { x, -y, t, -t }, new[] { x, y, t, t }, new[] { -x, y, -t, t } }
            : new[] { new[] { -x, -y, x, y }, new[] { -x, y, x, -y } }).ToArray();
    }

    private const byte FundoR = 174, FundoG = 226, FundoB = 197;

    private static Sketch CroquiDaHachura(Pecas p)
    {
        return Todos<Sketch>(p.Doc).Single(s => s.OwnerId == p.Hachura.Id);
    }

    private static void Hachurar(Pecas p)
    {
        Caso c = Casos.Last();
        // O template de modelo genérico PTB não traz um tipo de região preenchida.
        FilledRegionType tipo = p.Doc.GetElement(p.Doc.GetDefaultElementTypeId(ElementTypeGroup.FilledRegionType)) as FilledRegionType;
        if (tipo == null)
        {
            string pasta = Path.GetDirectoryName(Template(p.Doc.Application));
            string detalhe = new[] { @"Portuguese\Item de detalhe métrico.rft", @"English\Metric Detail Item.rft" }
                .Select(nome => Path.Combine(pasta, nome)).First(File.Exists);
            Document baseMetrica = p.Doc.Application.NewFamilyDocument(detalhe);
            try
            {
                ElementId id = Todos<FilledRegionType>(baseMetrica).First().Id;
                ElementTransformUtils.CopyElements(baseMetrica, new[] { id }, p.Doc, Transform.Identity, null);
                tipo = Todos<FilledRegionType>(p.Doc).Single();
                tipo.Name = NomeDoMaterial;
            }
            finally { Fechar(baseMetrica, "a família de origem da hachura"); }
        }
        else tipo = (FilledRegionType)tipo.Duplicate(NomeDoMaterial);
        tipo.ForegroundPatternId = Todos<FillPatternElement>(p.Doc).First(x => x.GetFillPattern().IsSolidFill).Id;
        tipo.ForegroundPatternColor = new Color(FundoR, FundoG, FundoB);
        tipo.BackgroundPatternId = ElementId.InvalidElementId;
        tipo.IsMasking = false;
        CurveLoop contorno = CurveLoop.Create(Retangulo(c.Largura / 2, c.Profundidade / 2, 0).Cast<Curve>().ToList());
        p.Hachura = FilledRegion.Create(p.Doc, tipo.Id, p.Piso, new[] { contorno });
        p.Doc.Regenerate();
        // "Desenhar em primeiro plano" ainda esconde tubos mesmo sem máscara. O contorno já é simbólico.
        p.Hachura.get_Parameter(BuiltInParameter.HEAD_ON_PLACEMENT_METHOD).Set(0);
        ElementId invisivel = FilledRegion.GetValidLineStyleIdsForFilledRegion(p.Doc).Single(id =>
            ((GraphicsStyle)p.Doc.GetElement(id)).GraphicsStyleCategory.Id.IntegerValue == (int)BuiltInCategory.OST_InvisibleLines);
        p.Hachura.SetLineStyleId(invisivel);
        TravarLinhas(p, "a hachura", CurvasDoCroqui(p.Doc, CroquiDaHachura(p)), p.Lados);
    }

    private static void Planta(Pecas p)
    {
        double largura = Casos.Last().Largura, profundidade = Casos.Last().Profundidade;
        if (p.Tecnica == "B")
        {
            var centro = new[] { Plano(p, "Centro da planta 1", true, -MeioTopo, 12), Plano(p, "Centro da planta 2", true, MeioTopo, 12),
                Plano(p, "Centro da planta 3", false, -MeioTopo, 12), Plano(p, "Centro da planta 4", false, MeioTopo, 12) };   // 12: "Não é uma referência"; o enum só vale de 0 a 8
            p.Mescla = p.Doc.FamilyCreate.NewBlend(true, Retangulo(MeioTopo, MeioTopo, AlturaDaMescla), Retangulo(largura / 2, profundidade / 2, 0), p.Piso);
            p.Doc.Regenerate();
            foreach (ReferencePlane rp in centro) Passo("fixar " + rp.Name, () => rp.Pinned = true);
            // Qual perfil fica na base depende da orientação deles (RevitAPI.xml, NewBlend): a linha se acha pelo plano, nos dois
            // croquis, e a flexão confere a altura.
            List<CurveElement> curvas = CurvasDoCroqui(p.Doc, p.Mescla.BottomSketch).Concat(CurvasDoCroqui(p.Doc, p.Mescla.TopSketch)).ToList();
            TravarLinhas(p, "a mescla", curvas, p.Lados.Concat(centro));
            Vestir(p, p.Mescla, "desenho da planta", true);
            return;
        }
        GraphicsStyle estilo = p.Subcategoria.GetGraphicsStyle(GraphicsStyleType.Projection);
        foreach (double[] l in LinhasDaPlanta(largura, profundidade, p.Tecnica))
        {
            SymbolicCurve linha = p.Doc.FamilyCreate.NewSymbolicCurve(Line.CreateBound(P(l[0], l[1], 0), P(l[2], l[3], 0)), p.Piso);
            Passo("subcategoria da linha " + (p.Linhas.Count + 1), () => linha.Subcategory = estilo);
            p.Linhas.Add(linha);
        }
        p.Doc.Regenerate();
        TravarLinhas(p, "o contorno", p.Linhas, p.Lados);
        TravarPontas(p);
    }

    // Cada ponta fica nos dois planos que passam por ela. A linha do contorno já está travada a um deles: repetir esse plano na
    // ponta restringiria duas vezes. São 8 travas nas pontas do contorno e 8 nas das diagonais.
    private static void TravarPontas(Pecas p)
    {
        for (int n = 0; n < p.Linhas.Count; n++)
            for (int i = 0; i < 2; i++)
            {
                CurveElement linha = p.Linhas[n];
                int ponta = i;
                XYZ q = linha.GeometryCurve.GetEndPoint(ponta);
                foreach (ReferencePlane plano in new[] { p.Lados[q.X < 0 ? 0 : 1], p.Lados[q.Y < 0 ? 2 : 3] }.Where(x => !NoPlano(linha, x)))
                    Passo("travar a ponta " + ponta + " da linha " + (n + 1) + " em " + plano.Name, () =>
                    {
                        Reference preso = linha.GeometryCurve.GetEndPointReference(ponta);
                        Exigir(preso != null, "GetEndPointReference devolveu nulo");
                        Alinhar(p, p.Tecnica == "A" ? plano.GetReference() : p.Linhas.Single(l => NoPlano(l, plano)).GeometryCurve.Reference, preso);
                    });
            }
    }

    // ---------- flexão

    // Cada caso com commit. O esperado sai da tabela, nunca da própria geometria.
    private static void Flexionar(Pecas p, IEnumerable<Caso> casos)
    {
        foreach (Caso c in casos)
        {
            string t = "flexão, " + c.Nome + ": ";
            int avisos = Avisos.Count;
            // Commit recusado reprova este caso e segue: as medidas dele leriam os valores antigos.
            if (!Passo(t + "commit", () => Transacao(p.Doc, "flexão, " + c.Nome, () =>
            {
                p.Fm.Set(p.Medidas["Largura"], c.Largura / MM); p.Fm.Set(p.Medidas["Profundidade"], c.Profundidade / MM); p.Fm.Set(p.Medidas["Altura"], c.Altura / MM);
            }))) continue;
            Chk(t + "nenhum aviso novo", Avisos.Count == avisos, Avisos.Count - avisos);
            Passo(t + "medir", () =>
            {
                double[] lidos = new[] { "Largura", "Profundidade", "Altura" }.Select(m => EmMm(p.Fm.CurrentType.AsDouble(p.Medidas[m]).Value)).ToArray();
                Chk(t + "valores dos parâmetros", Perto(lidos, new[] { c.Largura, c.Profundidade, c.Altura }), lidos);
                ConferirVolume(t, c, Solidos(p.Volume), Transform.Identity);
                ConferirLinhas(t, c, p.Tecnica, CurvasDaPlanta(p), Transform.Identity);
                ConferirLinhas(t, c, p.Tecnica, p.Hachura.GetBoundaries().Single(), Transform.Identity, true);
                if (p.Mescla == null) return;
                double[] limites = Limites(Solidos(p.Mescla), Transform.Identity);
                Chk(t + "mescla do piso até 2 mm de altura", Perto(new[] { limites[2], limites[5] }, new[] { 0, AlturaDaMescla }), limites);
            });
        }
        // O preprocessador só vê os avisos de cada transação: os que ficam no documento são lidos aqui, também os do template.
        List<string> persistentes = p.Doc.GetWarnings().Select(w => w.GetDescriptionText()).ToList();
        Chk("flexão: documento sem aviso persistente", persistentes.Count == 0, persistentes);
    }

    private static IEnumerable<Curve> CurvasDaPlanta(Pecas p) { return p.Mescla == null ? p.Linhas.Select(l => l.GeometryCurve) : Arestas(Solidos(p.Mescla)); }

    // As arestas da mescla que desenham a planta: as quatro do topo, de 2 mm, ficam fora.
    private static IEnumerable<Curve> Arestas(IEnumerable<Solid> mescla) { return mescla.SelectMany(s => s.Edges.Cast<Edge>()).Select(e => e.AsCurve()).Where(k => k.Length * MM > 3); }

    // ---------- limpeza, prévia e contagens

    // Os ids de cada desenho: cota que liga um deles a algo de fora é candidata a sair.
    private static List<HashSet<int>> Proprios(Pecas p)
    {
        var grupos = new List<HashSet<int>> { new HashSet<int>(p.Linhas.Select(l => l.Id.IntegerValue)), DoCroqui(p.Volume, p.Volume.Sketch) };
        grupos.Add(DoCroqui(p.Hachura, CroquiDaHachura(p)));
        if (p.Mescla != null) grupos.Add(new HashSet<int>(DoCroqui(p.Mescla, p.Mescla.BottomSketch).Concat(DoCroqui(p.Mescla, p.Mescla.TopSketch))));
        return grupos;
    }

    private static HashSet<int> DoCroqui(Element forma, Sketch s)
    {
        return new HashSet<int>(s.GetAllElements().Concat(new[] { s.Id, forma.Id }).Select(i => i.IntegerValue));
    }

    // Croqui feito pela API ganha cotas ocultas ligadas a planos e ao nível, que arrastam curvas na flexão. Candidata é a cota
    // sem trava, sem rótulo e sem EQ que liga o desenho a algo de fora; a que não deixa ler fica e vai ao recibo.
    // Não regenera: também roda fora de transação, nas contagens.
    private static List<ElementId> Candidatas(Pecas p, HashSet<int> naoLidas)
    {
        List<Dimension> cotas = Todos<Dimension>(p.Doc).ToList();
        var apagar = new List<ElementId>();
        foreach (HashSet<int> proprios in Proprios(p))
            foreach (Dimension d in cotas)
            {
                List<Reference> refs;
                try { refs = d.References.Cast<Reference>().ToList(); }
                catch (Exception) { naoLidas.Add(d.Id.IntegerValue); continue; }
                if (!refs.Any(x => proprios.Contains(x.ElementId.IntegerValue)) || refs.All(x => proprios.Contains(x.ElementId.IntegerValue))) continue;
                bool fica = false, naoLida = false;
                try { fica = d.IsLocked; } catch (Exception) { naoLida = true; }
                try { fica = fica || d.FamilyLabel != null; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                {
                    // Cota automática de croqui: "This dimension can not be labeled". Sem DIM_LABEL (ou -1) é cota sem rótulo.
                    try { Parameter rotulo = d.get_Parameter(BuiltInParameter.DIM_LABEL); if (rotulo != null && rotulo.AsElementId().IntegerValue > 0) naoLida = true; }
                    catch (Exception) { naoLida = true; }
                }
                catch (Exception) { naoLida = true; }
                // AreSegmentsEqual e Segments só valem em cota de mais de um segmento.
                try
                {
                    if (d.NumberOfSegments > 1)
                    {
                        fica = fica || d.AreSegmentsEqual;
                        foreach (DimensionSegment s in d.Segments) fica = fica || s.IsLocked;
                    }
                }
                catch (Exception) { naoLida = true; }
                if (fica) continue;
                if (naoLida) naoLidas.Add(d.Id.IntegerValue); else apagar.Add(d.Id);
            }
        return apagar.Distinct().ToList();
    }

    private static void TirarCotasOcultas(Pecas p)
    {
        p.Doc.Regenerate();
        var naoLidas = new HashSet<int>();
        List<ElementId> apagar = Candidatas(p, naoLidas);
        // Só registro: a cota que não deixa ler fica, e a flexão julga.
        Chk("procurar cotas ocultas", true, D("apagar", apagar.Count, "semLeitura", naoLidas.ToList()));
        if (apagar.Count > 0) Passo("apagar as cotas ocultas", () =>
        {
            // Sonda antes de apagar: a exclusão só vale se levar as próprias cotas e mais nada.
            ICollection<ElementId> levaria;
            using (var st = new SubTransaction(p.Doc)) { st.Start(); levaria = p.Doc.Delete(apagar); st.RollBack(); }
            List<string> extras = levaria.Where(i => !apagar.Contains(i)).Select(i => Rotulo(p.Doc, i)).ToList();
            Exigir(extras.Count == 0, "a exclusão levaria também " + string.Join(", ", extras));
            p.Doc.Delete(apagar);
        });
    }

    private static string Rotulo(Document doc, ElementId id)
    {
        Element e = doc.GetElement(id);
        return (e == null ? "?" : e.GetType().Name) + " " + id.IntegerValue;
    }

    // Materiais do template sem uso saem um a um, cada qual sondado numa SubTransaction desfeita: só sai o que leva consigo o
    // próprio material e os recursos de aparência dele.
    private static object PurgarMateriais(Document doc, FamilyManager fm)
    {
        var usados = new HashSet<int>();
        foreach (FamilyParameter fp in fm.Parameters)
        {
            if (fp.StorageType != StorageType.ElementId) continue;
            foreach (FamilyType t in fm.Types) { ElementId id = t.AsElementId(fp); if (id != null) usados.Add(id.IntegerValue); }
        }
        foreach (Element e in new FilteredElementCollector(doc).WhereElementIsNotElementType())
            foreach (ElementId id in e.GetMaterialIds(false)) usados.Add(id.IntegerValue);
        Category cat = doc.OwnerFamily.FamilyCategory;
        if (cat.Material != null) usados.Add(cat.Material.Id.IntegerValue);
        foreach (Category c in cat.SubCategories) if (c.Material != null) usados.Add(c.Material.Id.IntegerValue);

        var sairam = new List<string>();
        var ficaram = new List<object>();
        foreach (Material m in Todos<Material>(doc).ToList())
        {
            // Id e nome antes da sonda: o objeto apagado fica inválido dentro dela.
            ElementId mid = m.Id;
            string nome = m.Name;
            if (usados.Contains(mid.IntegerValue)) { ficaram.Add(D("material", nome, "motivo", "em uso")); continue; }
            try
            {
                ICollection<ElementId> levaria;
                using (var st = new SubTransaction(doc)) { st.Start(); levaria = doc.Delete(mid); st.RollBack(); }
                List<string> extras = levaria.Where(i => i != mid && !(doc.GetElement(i) is AppearanceAssetElement) && !(doc.GetElement(i) is PropertySetElement))
                    .Select(i => Rotulo(doc, i)).ToList();
                if (extras.Count > 0) { ficaram.Add(D("material", nome, "motivo", "a exclusão levaria também " + string.Join(", ", extras))); continue; }
                doc.Delete(mid);
                sairam.Add(nome);
            }
            catch (Exception ex) { ficaram.Add(D("material", nome, "motivo", Motivo(ex))); }
        }
        return D("sairam", sairam, "ficaram", ficaram);
    }

    // A primeira vista 3D do template, em detalhe Alto e sombreada com arestas, vira a prévia.
    private static ElementId Previa(Document doc)
    {
        View3D v3 = Todos<View3D>(doc).OrderBy(v => v.Id.IntegerValue).FirstOrDefault(v => !v.IsTemplate)
            ?? View3D.CreateIsometric(doc, Todos<ViewFamilyType>(doc).First(x => x.ViewFamily == ViewFamily.ThreeDimensional).Id);
        v3.DetailLevel = ViewDetailLevel.Fine;
        v3.DisplayStyle = DisplayStyle.ShadingWithEdges;
        DocumentPreviewSettings ps = doc.GetDocumentPreviewSettings();
        // O Revit só confere a vista no SaveAs: uma inválida derrubaria a construção depois da flexão.
        Exigir(ps.IsViewIdValidForPreview(v3.Id), "a vista 3D não serve de prévia");
        ps.PreviewViewId = v3.Id;
        return v3.Id;
    }

    // Só registro. As cotas candidatas são contadas, não apagadas.
    private static object Contagens(Pecas p)
    {
        List<Element> todos = new FilteredElementCollector(p.Doc).WhereElementIsNotElementType().ToList();
        var naoLidas = new HashSet<int>();
        return D("planos", todos.OfType<ReferencePlane>().Count(), "formas", todos.OfType<GenericForm>().Count(), "linhasSimbolicas", todos.OfType<SymbolicCurve>().Count(),
            "hachuras", todos.OfType<FilledRegion>().Count(),
            "cotasEAlinhamentos", todos.OfType<Dimension>().Count(), "cotasCandidatas", Candidatas(p, naoLidas).Count, "cotasSemLeitura", naoLidas.ToList(),
            "materiais", Todos<Material>(p.Doc).Select(m => m.Name).ToList());
    }

    // O Revit grava na RFA, em UTF-16, o caminho em que ela foi salva.
    private static bool GuardaOPerfil(string rfa)
    {
        Encoding umPorByte = Encoding.GetEncoding(28591);   // um caractere por byte: acha o texto em qualquer posição
        string perfil = umPorByte.GetString(Encoding.Unicode.GetBytes(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        return umPorByte.GetString(File.ReadAllBytes(rfa)).IndexOf(perfil, StringComparison.Ordinal) >= 0;
    }
}
