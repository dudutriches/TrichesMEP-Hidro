// Comando da família Shaft_Sugerido_TrichesMEP para o Revit 2023 (C# 5). rodar.ps1 compila os quatro .cs numa DLL só, e a
// Ponte chama TaskCommand.Run, que lê <root>\pedido.json e grava tudo em <root>\saida\<carimbo>\:
//   preparar:  lê a família irmã e ensaia o desenho da planta em famílias descartáveis; preparacao.json
//   construir: cria, flexiona e salva a RFA; construcao.json
//   verificar: reabre uma cópia da RFA e a ensaia num projeto em memória, com imagens; verificacao.json
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using App = Autodesk.Revit.ApplicationServices.Application;

public static partial class TaskCommand
{
    private const double MM = 304.8;

    // conferir-offline.ps1 compara estes valores e as duas tabelas abaixo com especificacao.json.
    private const string Familia = "Shaft_Sugerido_TrichesMEP";
    private const string TipoUnico = "Padrão";
    private const string NomeDoMaterial = "TrichesMEP - Shaft sugerido";
    private const string ParametroDoMaterial = "Material do shaft";
    private const string DicaDoMaterial = "Cor e transparência do volume.";
    private const string NomeDaSubcategoria = "Shaft sugerido";
    private const byte Vermelho = 0, Verde = 150, Azul = 70;
    private const int Transparencia = 60;
    private const int Espessura = 3;

    private static readonly Dictionary<string, ForgeTypeId> Dados = new Dictionary<string, ForgeTypeId> {
        { "Comprimento", SpecTypeId.Length }, { "Texto", SpecTypeId.String.Text }, { "Texto de várias linhas", SpecTypeId.String.MultilineText } };
    private static readonly Dictionary<string, ForgeTypeId> Grupos = new Dictionary<string, ForgeTypeId> {
        { "Cotas", GroupTypeId.Geometry }, { "Dados de identidade", GroupTypeId.IdentityData }, { "Resultados da análise", GroupTypeId.AnalysisResults } };

    // Os parâmetros compartilhados: GUID e nome só existem aqui. Uma linha por parâmetro: campo do plugin, nome, GUID, dado,
    // grupo, escopo, padrão (comprimento em mm) e descrição.
    private static readonly Campo[] Campos = {
        new Campo("Largura", "Largura (Shaft)", "3ce945be-0bb1-48b5-b116-044abee57433", "Comprimento", "Cotas", "instância", "530", "Largura do shaft, no sentido da face de apoio."),
        new Campo("Profundidade", "Profundidade (Shaft)", "53abb28d-8080-434c-bc3e-430bec3a81fa", "Comprimento", "Cotas", "instância", "210", "Profundidade do shaft, a partir da face de apoio."),
        new Campo("Altura", "Altura (Shaft)", "990c58aa-af85-4be9-adb2-a9d2fd707a5c", "Comprimento", "Cotas", "instância", "3000", "Altura do shaft, do piso acabado ao fundo da laje."),
        new Campo("Codigo", "Código (Shaft)", "092cea21-4162-41ed-abd0-a407143cae0a", "Texto", "Dados de identidade", "instância", "", "Código do shaft no projeto, como SH-01."),
        new Campo("Prumadas", "Prumadas atendidas (Shaft)", "427ae1f4-a351-4b23-8c72-a7aadd43d710", "Texto", "Resultados da análise", "instância", "", "Prumadas que descem pelo shaft: rede, diâmetro e id."),
        new Campo("ComprimentoDaRota", "Comprimento da rota (Shaft)", "ba31d362-b8e3-4432-aac4-2733b933b53d", "Comprimento", "Resultados da análise", "instância", "0", "Comprimento total dos desvios até o shaft e dele ao destino."),
        new Campo("VigasNoCaminho", "Vigas no caminho (Shaft)", "ac99d5d0-fab1-42aa-a378-a4ea9fbbd091", "Texto", "Resultados da análise", "instância", "", "Quantidade e ids das vigas cruzadas pela rota."),
        new Campo("SobraDeQueda", "Sobra de queda (Shaft)", "4e941d20-b580-4984-899c-fcd3a0555328", "Comprimento", "Resultados da análise", "instância", "0", "Menor folga de altura da tubulação ao longo da rota. Negativa: falta altura."),
        new Campo("Situacao", "Situação (Shaft)", "36b7bf96-729a-4060-a814-00c04f555fdc", "Texto", "Dados de identidade", "instância", "Sugerido", "Decisão sobre o local. Valores aceitos: Sugerido, Aprovado ou Descartado."),
        new Campo("Observacoes", "Observações (Shaft)", "5d4dc8b6-6a61-4647-84ff-20e1d8991424", "Texto de várias linhas", "Resultados da análise", "instância", "", "Avisos e pendências da análise."),
        new Campo(null, "Autor", "e30ddd15-96a0-4a24-8a3e-baafb45fa314", "Texto", "Dados de identidade", "tipo", "Triches Engenharia®", ""),
        new Campo(null, "Versão", "d0d225af-cb0f-4265-8ca8-306a1665caa6", "Texto", "Dados de identidade", "tipo", "1", "") };

    // Na ordem da flexão, que termina no padrão: nome, largura, profundidade e altura em mm, volume em cm³.
    private static readonly Caso[] Casos = {
        new Caso("menor", 210, 210, 2400, 105840),
        new Caso("maior", 1500, 400, 6000, 3600000),
        new Caso("em pé", 210, 530, 3000, 333900),
        new Caso("padrão", 530, 210, 3000, 333900) };

    // Opções de Categoria e parâmetros da família: só "Sempre vertical" fica ligada.
    private static readonly Dictionary<BuiltInParameter, int> Opcoes = new Dictionary<BuiltInParameter, int> {
        { BuiltInParameter.FAMILY_WORK_PLANE_BASED, 0 }, { BuiltInParameter.FAMILY_ALWAYS_VERTICAL, 1 }, { BuiltInParameter.FAMILY_SHARED, 0 },
        { BuiltInParameter.FAMILY_ALLOW_CUT_WITH_VOIDS, 0 }, { BuiltInParameter.ROOM_CALCULATION_POINT, 0 } };

    private sealed class Campo
    {
        internal readonly string Chave, Nome, Padrao, Descricao;
        internal readonly Guid Guid;
        internal readonly ForgeTypeId Dado, Grupo;
        internal readonly bool Instancia;

        internal Campo(string chave, string nome, string guid, string dado, string grupo, string escopo, string padrao, string descricao)
        {
            Chave = chave; Nome = nome; Guid = new Guid(guid); Dado = Dados[dado]; Grupo = Grupos[grupo];
            Instancia = escopo == "instância"; Padrao = padrao; Descricao = descricao;
        }
    }

    private sealed class Caso
    {
        internal readonly string Nome;
        internal readonly double Largura, Profundidade, Altura, VolumeCm3;

        internal Caso(string nome, double largura, double profundidade, double altura, double volumeCm3)
        { Nome = nome; Largura = largura; Profundidade = profundidade; Altura = altura; VolumeCm3 = volumeCm3; }
    }

    private static List<object> Checks, Avisos, Notas;
    private static int Reprovadas;

    public static string Run(UIApplication ui, string root)
    {
        // A DLL pode continuar carregada na sessão: as listas nascem de novo a cada pedido.
        Checks = new List<object>(); Avisos = new List<object>(); Notas = new List<object>(); Reprovadas = 0;
        App app = ui.Application;
        var r = D("ok", false, "revit", app.VersionName + ", " + app.VersionBuild);
        List<string> antes = null;
        string compartilhados = null, recibo = null;
        try
        {
            Exigir(app.VersionNumber == "2023", "Esta família é do Revit 2023.");
            antes = Abertos(app);
            compartilhados = app.SharedParametersFilename ?? "";
            var pedido = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(root, "pedido.json"), Encoding.UTF8));
            string modo = Texto(pedido, "modo");
            r["modo"] = modo;
            string nome = modo == "preparar" ? "preparacao.json" : modo == "construir" ? "construcao.json" : modo == "verificar" ? "verificacao.json" : null;
            Exigir(nome != null, "Modo desconhecido: " + modo);
            string pasta = modo == "construir" ? Texto(pedido, "saida") : null;
            string saida = Path.Combine(pasta ?? Path.Combine(root, "saida"), DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            Exigir(!Directory.Exists(saida), "Já existe uma saída com este carimbo: repita o pedido.");
            Directory.CreateDirectory(saida);
            recibo = Path.Combine(saida, nome);
            if (modo == "preparar") Preparar(app, pedido, saida, r);
            else if (modo == "construir") Construir(app, saida, r);
            else Verificar(ui, pedido, saida, r);
        }
        catch (Exception ex) { r["erro"] = Motivo(ex); r["pilha"] = ex.StackTrace; }
        if (antes != null) Passo("comparar a sessão do usuário", () =>
        {
            List<string> depois = Abertos(app);
            // Só a contagem vai ao recibo: o título é do projeto do usuário.
            Chk("documentos do usuário como estavam (título e IsModified)", antes.SequenceEqual(depois), D("antes", antes.Count, "depois", depois.Count));
            // O caminho também é do usuário: o recibo só diz se estava vazio.
            string agora = app.SharedParametersFilename ?? "";
            Chk("arquivo de parâmetros compartilhados do usuário como estava", agora == compartilhados, D("antesVazio", compartilhados == "", "depoisVazio", agora == ""));
        });
        r["ok"] = !r.ContainsKey("erro") && Reprovadas == 0 && Avisos.Count == 0;
        r["reprovadas"] = Reprovadas; r["avisos"] = Avisos; r["notas"] = Notas; r["conferencias"] = Checks;
        string json = SemCaminhos(r, root);
        if (recibo != null)
        {
            // UTF-8 sem BOM, também em erro: o recibo é a prova, não o retorno da Ponte. CreateNew: nunca por cima de outro.
            try
            {
                using (var s = new FileStream(recibo, FileMode.CreateNew, FileAccess.Write))
                using (var w = new StreamWriter(s, new UTF8Encoding(false))) w.Write(json);
            }
            catch (Exception ex)
            {
                r["ok"] = false; r["reciboNaoGravado"] = Motivo(ex);
                json = SemCaminhos(r, root);
            }
        }
        return json;
    }

    // ---------- recibo

    // O recibo pode ir para o repositório: sai sem o caminho da execução e sem o do perfil do usuário. O caminho chega na caixa
    // em que foi digitado, e o serializador escapa apóstrofo e &: o alvo passa pelo mesmo serializador, e a caixa não conta.
    private static string SemCaminhos(Dictionary<string, object> r, string root)
    {
        var s = new JavaScriptSerializer();
        string json = s.Serialize(r);
        foreach (string[] par in new[] { new[] { root, "<execucao>" }, new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%" } })
            if (!String.IsNullOrEmpty(par[0])) json = Regex.Replace(json, Regex.Escape(s.Serialize(par[0]).Trim('"')), par[1], RegexOptions.IgnoreCase);
        return json;
    }

    private static void Chk(string nome, bool ok, object medido)
    {
        var c = D("conferencia", nome, "resultado", ok ? "OK" : "FALHA");
        if (medido != null) c["medido"] = medido;
        Checks.Add(c);
        if (!ok) Reprovadas++;
    }

    // OK ou a exceção vai ao recibo. A exceção reprova, e os passos seguintes continuam.
    private static bool Passo(string nome, Action acao)
    {
        try { acao(); }
        catch (Exception ex) { Chk(nome, false, Motivo(ex)); return false; }
        Chk(nome, true, null);
        return true;
    }

    private static void Exigir(bool condicao, string motivo) { if (!condicao) throw new InvalidOperationException(motivo); }

    private static Dictionary<string, object> D(params object[] a)
    {
        var d = new Dictionary<string, object>();
        for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = a[i + 1];
        return d;
    }

    private static string Motivo(Exception ex) { return ex.GetBaseException().GetType().Name + ": " + ex.Message; }
    private static string Texto(Dictionary<string, object> pedido, string chave) { object v; return pedido.TryGetValue(chave, out v) ? v as string : null; }
    private static string Txt(double v) { return v.ToString(CultureInfo.InvariantCulture); }
    private static double EmPes(string mm) { return double.Parse(mm, CultureInfo.InvariantCulture) / MM; }
    private static double EmMm(double pes) { return Math.Round(pes * MM, 3); }
    private static XYZ P(double x, double y, double z) { return new XYZ(x / MM, y / MM, z / MM); }

    // Medidas em mm iguais, uma a uma, a menos de 0,05 mm.
    private static bool Perto(double[] a, double[] b) { return a.Length == b.Length && a.Zip(b, (x, y) => Math.Abs(x - y) <= 0.05).All(x => x); }

    // ---------- sessão, documentos e arquivos

    private static List<string> Abertos(App app)
    {
        return app.Documents.Cast<Document>().Select(d => d.Title + "|" + d.IsModified).OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    private static IEnumerable<T> Todos<T>(Document doc) where T : Element { return new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<T>(); }

    private static void Fechar(Document doc, string nome) { Passo("fechar " + nome, () => Exigir(doc.Close(false), "Close devolveu false")); }

    // Família com avisos abre um diálogo que para a Ponte: o tratador apaga os avisos, só durante a abertura, e os leva ao recibo.
    private static Document Abrir(App app, string caminho, List<object> avisos)
    {
        EventHandler<FailuresProcessingEventArgs> tratar = (s, e) =>
        {
            FailuresAccessor f = e.GetFailuresAccessor();
            foreach (FailureMessageAccessor m in f.GetFailureMessages())
                if (m.GetSeverity() == FailureSeverity.Warning) { avisos.Add("ao abrir " + Path.GetFileName(caminho) + ": " + m.GetDescriptionText()); f.DeleteWarning(m); }
        };
        app.FailuresProcessing += tratar;
        try
        {
            Document doc = app.OpenDocumentFile(caminho);
            // Quem chama fecha sem salvar: não pode ser um documento homônimo que o usuário já tinha aberto.
            Exigir(String.Equals(doc.PathName, caminho, StringComparison.OrdinalIgnoreCase), "o Revit abriu outro documento no lugar de " + Path.GetFileName(caminho));
            return doc;
        }
        finally { app.FailuresProcessing -= tratar; }
    }

    private static string Sha256(string caminho)
    {
        using (FileStream s = File.OpenRead(caminho))
        using (SHA256 h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
    }

    // Toda transação passa por aqui: falhas tratadas e status conferido. Exceção na ação desfaz (Dispose).
    private static void Transacao(Document doc, string nome, Action acao)
    {
        var falhas = new Preprocessador(nome);
        using (var t = new Transaction(doc, "Shaft: " + nome))
        {
            Exigir(t.Start() == TransactionStatus.Started, nome + ": a transação não iniciou");
            // Depois do Start: a cada Start as opções de falha voltam ao padrão (RevitAPI.xml, Transaction.Start).
            FailureHandlingOptions f = t.GetFailureHandlingOptions();
            f.SetFailuresPreprocessor(falhas);
            f.SetClearAfterRollback(true);
            t.SetFailureHandlingOptions(f);
            acao();
            TransactionStatus s = t.Commit();
            Exigir(s == TransactionStatus.Committed, nome + ": " + s + " (" + string.Join(" | ", falhas.Erros) + ")");
        }
    }

    // Aviso sai do documento, entra no recibo e reprova; erro desfaz a transação.
    private sealed class Preprocessador : IFailuresPreprocessor
    {
        private readonly string _nome;
        internal readonly List<string> Erros = new List<string>();

        internal Preprocessador(string nome) { _nome = nome; }

        public FailureProcessingResult PreprocessFailures(FailuresAccessor f)
        {
            foreach (FailureMessageAccessor m in f.GetFailureMessages())
            {
                if (m.GetSeverity() == FailureSeverity.Warning)
                {
                    Avisos.Add(D("transacao", _nome, "texto", m.GetDescriptionText(), "ids", m.GetFailingElementIds().Select(i => i.IntegerValue).ToArray()));
                    f.DeleteWarning(m);
                }
                else Erros.Add(m.GetSeverity() + ": " + m.GetDescriptionText());
            }
            return Erros.Count > 0 ? FailureProcessingResult.ProceedWithRollBack : FailureProcessingResult.Continue;
        }
    }

    // ---------- medidas: servem à família, à cópia reaberta e às instâncias do projeto

    // Sólidos com volume e linhas soltas. As linhas simbólicas só vêm na geometria tirada de uma vista (Options.View).
    private static void Separar(GeometryElement g, List<Solid> solidos, List<Curve> linhas)
    {
        if (g == null) return;
        foreach (GeometryObject o in g)
        {
            Solid s = o as Solid;
            Curve c = o as Curve;
            GeometryInstance i = o as GeometryInstance;
            if (s != null && s.Volume > 1e-9) solidos.Add(s);
            else if (c != null) linhas.Add(c);
            else if (i != null) Separar(i.GetInstanceGeometry(), solidos, linhas);
        }
    }

    private static List<Solid> Solidos(Element e)
    {
        var solidos = new List<Solid>();
        Separar(e.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine }), solidos, new List<Curve>());
        return solidos;
    }

    // Em mm: os mínimos em X, Y e Z e depois os máximos.
    private static double[] Limites(List<Solid> solidos, Transform paraLocal)
    {
        List<XYZ> v = solidos.SelectMany(s => s.Edges.Cast<Edge>()).SelectMany(e => e.Tessellate()).Select(paraLocal.OfPoint).ToList();
        return new[] { EmMm(v.Min(q => q.X)), EmMm(v.Min(q => q.Y)), EmMm(v.Min(q => q.Z)), EmMm(v.Max(q => q.X)), EmMm(v.Max(q => q.Y)), EmMm(v.Max(q => q.Z)) };
    }

    // Um sólido, com o volume e os limites do caso: metade para cada lado da origem e base em Z = 0.
    private static void ConferirVolume(string t, Caso c, List<Solid> solidos, Transform paraLocal)
    {
        Chk(t + "um sólido", solidos.Count == 1, solidos.Count);
        double cm3 = solidos.Sum(s => s.Volume) * MM * MM * MM / 1000;
        Chk(t + "volume em cm³", Math.Abs(cm3 - c.VolumeCm3) <= 0.00001 * c.VolumeCm3, new[] { Math.Round(cm3, 3), c.VolumeCm3 });
        double[] limites = Limites(solidos, paraLocal);
        Chk(t + "limites em X, Y e Z, em mm", Perto(limites, new[] { -c.Largura / 2, -c.Profundidade / 2, 0, c.Largura / 2, c.Profundidade / 2, c.Altura }), limites);
    }

    // Cada linha esperada aparece uma vez, pelas duas pontas, e nenhuma outra aparece.
    private static void ConferirLinhas(string t, Caso c, string tecnica, IEnumerable<Curve> curvas, Transform paraLocal, bool hachura = false)
    {
        double[][] esperadas = LinhasDaPlanta(c.Largura, c.Profundidade, tecnica);
        if (hachura) esperadas = esperadas.Take(4).ToArray();
        List<double[]> medidas = curvas.Select(k => new[] { paraLocal.OfPoint(k.GetEndPoint(0)), paraLocal.OfPoint(k.GetEndPoint(1)) })
            .Select(q => new[] { EmMm(q[0].X), EmMm(q[0].Y), EmMm(q[1].X), EmMm(q[1].Y) }).ToList();
        Chk(t + (hachura ? "limites da hachura" : "contorno e diagonais com as pontas nos cantos") + " (x, y, x, y em mm)", medidas.Count == esperadas.Length && esperadas.All(e =>
            medidas.Count(m => Perto(m, e) || Perto(new[] { m[2], m[3], m[0], m[1] }, e)) == 1), medidas);
    }

    // Só os parâmetros da especificação, cada um com GUID, dado, grupo, escopo e valor do tipo.
    private static void ConferirParametros(string t, FamilyManager fm)
    {
        // Os parâmetros que vêm do template têm id negativo.
        List<FamilyParameter> criados = fm.Parameters.Cast<FamilyParameter>().Where(x => x.Id.IntegerValue > 0).ToList();
        List<string> nomes = criados.Select(x => x.Definition.Name).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Chk(t + "só os parâmetros da especificação", nomes.SequenceEqual(Campos.Select(c => c.Nome).Concat(new[] { ParametroDoMaterial }).OrderBy(x => x, StringComparer.Ordinal)), nomes);
        foreach (Campo c in Campos)
        {
            FamilyParameter fp = criados.FirstOrDefault(x => x.IsShared && x.GUID == c.Guid);
            string valor = fp == null ? null : c.Dado == SpecTypeId.Length ? Txt(EmMm(fm.CurrentType.AsDouble(fp).GetValueOrDefault())) : fm.CurrentType.AsString(fp) ?? "";
            Chk(t + c.Nome + ": GUID, nome, dado, grupo, escopo e valor", fp != null && fp.Definition.Name == c.Nome && fp.Definition.GetDataType() == c.Dado
                && fp.Definition.GetGroupTypeId() == c.Grupo && fp.IsInstance == c.Instancia && valor == c.Padrao, fp == null ? null : D("valor", valor,
                "dado", fp.Definition.GetDataType().TypeId, "grupo", fp.Definition.GetGroupTypeId().TypeId, "instancia", fp.IsInstance, "formula", fp.Formula));
        }
    }

    private static void ConferirAparencia(string t, Document doc)
    {
        Material m = Todos<Material>(doc).Single(x => x.Name == NomeDoMaterial);
        Chk(t + "material com cor, transparência e sem a aparência de renderização", CorCerta(m.Color) && m.Transparency == Transparencia && !m.UseRenderAppearanceForShading,
            D("cor", Cor(m.Color), "transparencia", m.Transparency, "usaRenderizacao", m.UseRenderAppearanceForShading));
        Category c = Category.GetCategory(doc, BuiltInCategory.OST_GenericModel).SubCategories.Cast<Category>().Single(x => x.Name == NomeDaSubcategoria);
        Chk(t + "subcategoria com cor e espessuras", CorCerta(c.LineColor) && c.GetLineWeight(GraphicsStyleType.Projection) == Espessura
            && c.GetLineWeight(GraphicsStyleType.Cut) == Espessura, Aparencia(c));
    }

    private static bool CorCerta(Color c) { return c.IsValid && c.Red == Vermelho && c.Green == Verde && c.Blue == Azul; }
    private static object Cor(Color c) { return c != null && c.IsValid ? new int[] { c.Red, c.Green, c.Blue } : null; }

    private static object Aparencia(Category c)
    {
        ElementId padrao = c.GetLinePatternId(GraphicsStyleType.Projection);
        return D("nome", c.Name, "cor", Cor(c.LineColor), "projecao", c.GetLineWeight(GraphicsStyleType.Projection), "corte", c.GetLineWeight(GraphicsStyleType.Cut),
            "cortavel", c.IsCuttable, "linhaContinua", padrao == LinePatternElement.GetSolidPatternId(), "material", c.Material == null ? null : c.Material.Name);
    }

    private static object Visibilidade(FamilyElementVisibility v)
    {
        return D("planta", v.IsShownInTopBottom, "cortadaEmPlanta", v.IsShownInPlanRCPCut, "frente", v.IsShownInFrontBack, "lados", v.IsShownInLeftRight,
            "baixo", v.IsShownInCoarse, "medio", v.IsShownInMedium, "alto", v.IsShownInFine);
    }
}
