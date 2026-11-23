using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Comandos;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

// O projeto de QA é a cópia ativa; as saídas das peças originais já estão conectadas.
public static class TaskCommand
{
    public static string Run(UIApplication app, string root)
    {
        var assemblies = new[] { "TrichesMEP.Hidro.Core", "TrichesMEP.Hidro" }.Select(n =>
            Assembly.Load(File.ReadAllBytes(Path.Combine(root, n + ".dll")))).ToArray();
        ResolveEventHandler resolver = (s, e) => assemblies.FirstOrDefault(a => a.FullName == e.Name);
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try { return Ensaio.Executar(app, root, assemblies); }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
    }
}

internal static class Ensaio
{
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static void Exigir(bool valor, string mensagem)
    {
        if (!valor) throw new InvalidOperationException(mensagem);
    }

    internal static string Executar(UIApplication app, string root, Assembly[] binarios)
    {
        UIDocument ui = app.ActiveUIDocument;
        Document doc = ui.Document;
        Exigir(app.Application.VersionNumber == "2023" && doc.Title == "Urbita-Botao-R54-QA" &&
            doc.PathName.IndexOf("qa-hidro-", StringComparison.OrdinalIgnoreCase) >= 0,
            "Ative a cópia de QA do Urbitá no Revit 2023.");
        Exigir(typeof(PlanejadorSanitario).Assembly.ManifestModule.ModuleVersionId == binarios[0].ManifestModule.ModuleVersionId &&
            typeof(ColetorPecasSanitarias).Assembly.ManifestModule.ModuleVersionId == binarios[1].ManifestModule.ModuleVersionId,
            "O processo carregou outro build do produto.");
        var selecao = ui.Selection.GetElementIds().ToList();
        var assinatura = AssinaturaRede(doc);
        bool modificado = doc.IsModified;
        int contagem = Contar(doc);
        var casos = new List<object>();
        var originais = PecasDaBancada(doc);
        string rejeicao;
        try
        {
            ColetorPecasSanitarias.Ler(doc, originais.Take(2).Select(f => f.Id));
            throw new InvalidOperationException("A seleção ocupada foi aceita.");
        }
        catch (ArgumentException ex)
        {
            rejeicao = ex.Message;
            Exigir(rejeicao.Contains("conectada") && originais.Take(2).All(f => rejeicao.Contains(f.Id.IntegerValue.ToString(Inv))),
                "O diagnóstico para as duas peças ocupadas não identificou as saídas.");
        }

        using (var grupo = new TransactionGroup(doc, "QA One Click Modelling"))
        {
            Exigir(grupo.Start() == TransactionStatus.Started, "Não iniciou o grupo QA.");
            try
            {
                var clones = new List<ElementId>();
                using (var tx = new Transaction(doc, "Preparar três peças temporárias"))
                {
                    tx.Start();
                    var baseQa = Saida(originais[1]).Origin + new XYZ(0, 1000, 0);
                    var frenteLavatorio = Saida(originais[2]).CoordinateSystem.BasisZ;
                    var locais = new[] { baseQa + new XYZ(5, 5, 0.5), baseQa,
                        baseQa - 2 * frenteLavatorio + new XYZ(-frenteLavatorio.Y, frenteLavatorio.X, 0) * -1.8 + new XYZ(0, 0, 2.5) };
                    for (int i = 0; i < originais.Length; i++)
                    {
                        var fonte = originais[i];
                        var ids = ElementTransformUtils.CopyElement(doc, fonte.Id, locais[i] - Saida(fonte).Origin);
                        clones.Add(ids.Single(id => doc.GetElement(id).GetTypeId() == fonte.GetTypeId()));
                    }
                    Exigir(tx.Commit() == TransactionStatus.Committed, "Falha na preparação das cópias QA.");
                }
                foreach (int n in new[] { 2, 3 })
                {
                    var ids = clones.Take(n).ToList();
                    ui.Selection.SetElementIds(ids);
                    var pecas = ColetorPecasSanitarias.Ler(doc, ui.Selection.GetElementIds());
                    Exigir(pecas.Count == n && pecas.Any(p => p.Tipo == TipoPecaSanitaria.Bacia && Math.Abs(p.DnMm - 100) < 0.05),
                        "A saída sanitária DN 100 da bacia foi confundida com água fria.");
                    var caixa = pecas.Single(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada);
                    Exigir(Math.Abs(caixa.DnMm - 50) < 0.05 && caixa.Entradas.Count == 7 && caixa.Entradas.All(e => Math.Abs(e.DnMm - 40) < 0.05),
                        "A leitura das entradas DN 40 da caixa incluiu portas da grelha ou perdeu portas.");
                    var alternativas = PlanejadorSanitario.Gerar(pecas);
                    Exigir(alternativas.Count >= 2 && alternativas.Select(a => a.Nome).Distinct().Count() == alternativas.Count,
                        "Alternativas de traçado insuficientes.");
                    foreach (var alt in alternativas)
                    {
                        var t = alt.Trechos;
                        Exigir(t.Where(s => s.Tipo != TipoTrechoSanitario.Ventilacao).All(s => s.FimMm.Z < s.InicioMm.Z &&
                            (!s.DeclividadePercentual.HasValue || s.DeclividadePercentual + 1e-7 >= (s.DnMm >= 100 ? 1 : 2))),
                            "Queda ou declividade do esgoto incorreta.");
                        Exigir(t.Where(s => s.Tipo == TipoTrechoSanitario.Ventilacao).All(s => s.FimMm.Z > s.InicioMm.Z),
                            "Ventilação com queda.");
                        Exigir(t.Any(s => s.Tipo == TipoTrechoSanitario.Ventilacao && s.PecaId == caixa.Id &&
                            t.Any(e => e.Tipo == TipoTrechoSanitario.Esgoto && e.FimMm.Equals(s.InicioMm))),
                            "Tomada de ventilação da caixa desconectada do ramal.");
                        Exigir(t.Any(s => !s.PecaId.HasValue && s.DnMm == 100 && s.Uhc == (n == 2 ? 8 : 10)),
                            "Contribuição ou DN final divergente.");
                        var esgoto = t.Where(s => s.Tipo == TipoTrechoSanitario.Esgoto).ToList();
                        var terminais = esgoto.Where(s => !esgoto.Any(seg => seg.InicioMm.Equals(s.FimMm)) &&
                            !caixa.Entradas.Any(e => e.PontoMm.Equals(s.FimMm))).ToList();
                        Exigir(terminais.Count == 1 && !terminais[0].PecaId.HasValue, "O ramal tem uma ponta solta antes de jusante.");
                        if (n == 3)
                        {
                            var lavatorio = pecas.Single(p => p.Tipo == TipoPecaSanitaria.Lavatorio);
                            Exigir(esgoto.Any(s => s.PecaId == lavatorio.Id && caixa.Entradas.Any(e => e.PontoMm.Equals(s.FimMm))),
                                "O lavatório não chega a uma entrada física da caixa sifonada.");
                        }
                        foreach (var p in pecas)
                            Exigir(t.Any(s => s.Tipo == TipoTrechoSanitario.Esgoto && s.PecaId == p.Id && s.InicioMm.Equals(p.SaidaMm)),
                                "A rota não parte da porta de esgoto da peça " + p.Id);
                    }
                    Pipe coluna = n == 3 ? CriarColunaTemporaria(doc, originais[1].LevelId, alternativas[0], caixa.Id) : null;
                    object janela = ExercitarComando(app, root, coluna);
                    casos.Add(new { pecas = pecas.Select(p => new { tipo = p.Tipo.ToString(), aberturaMm = p.DnMm,
                            p.UhcInformada, unidadeDeclarada = !String.IsNullOrWhiteSpace(p.UnidadeAutonoma) }).ToArray(),
                        entradasLivresCaixa = caixa.Entradas.Count, caixa.DiametroCorpoMm, caixa.FechoHidricoMm,
                        alternativas = alternativas.Select(a => new { a.Nome, trechos = a.Trechos.Count, pendencias = a.Pendencias.Count,
                            dnFinal = a.Trechos.Last(t => t.Tipo == TipoTrechoSanitario.Esgoto && !t.PecaId.HasValue).DnMm,
                            uhcFinal = a.Trechos.Last(t => t.Tipo == TipoTrechoSanitario.Esgoto && !t.PecaId.HasValue).Uhc }).ToArray(), janela });
                }
                casos.Add(Cozinha(ui, doc, root));
            }
            finally
            {
                try { Exigir(grupo.RollBack() == TransactionStatus.RolledBack, "O rollback não ocorreu."); }
                finally { ui.Selection.SetElementIds(selecao); }
            }
        }
        var assinaturaDepois = AssinaturaRede(doc);
        var totalDepois = Contar(doc);
        Exigir(contagem == totalDepois && assinatura == assinaturaDepois && modificado == doc.IsModified &&
            new HashSet<ElementId>(selecao).SetEquals(ui.Selection.GetElementIds()), "A cópia de QA mudou.");
        return Json.Serialize(new { ok = true, utc = DateTime.UtcNow.ToString("o"), revit = app.Application.VersionName,
            buildRevit = app.Application.VersionBuild, modelo = doc.Title, vista = ui.ActiveGraphicalView.Name,
            build = binarios.Select(a => new { assembly = a.FullName, mvid = a.ManifestModule.ModuleVersionId.ToString() }).ToArray(),
            originais = originais.Select(f => f.Id.IntegerValue).ToArray(), rejeicao, casos, preservacao = new { elementosAntes = contagem, elementosDepois = totalDepois,
                redeAntes = assinatura, redeDepois = assinaturaDepois, selecaoRestaurada = true, documentoSalvo = false,
                modificadoAntes = modificado, modificadoDepois = doc.IsModified } });
    }

    private static Connector Saida(FamilyInstance f)
    {
        return f.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Single(c => c.Domain == Domain.DomainPiping &&
            c.ConnectorType == ConnectorType.End && c.PipeSystemType == PipeSystemType.Sanitary && c.AssignedFlowDirection == FlowDirectionType.Out);
    }

    private static object Cozinha(UIDocument ui, Document doc, string root)
    {
        var pia = (FamilyInstance)doc.GetElement(new ElementId(14144922));
        var lavatorio = (FamilyInstance)doc.GetElement(new ElementId(14129732));
        var tanquinho = (FamilyInstance)doc.GetElement(new ElementId(14236049));
        var clones = new List<ElementId>();
        using (var tx = new Transaction(doc, "Preparar peças de cozinha e serviço QA"))
        {
            tx.Start();
            var partida = Saida(pia).Origin + new XYZ(0, 1100, 0);
            var fontes = new[] { pia, lavatorio, tanquinho };
            for (int i = 0; i < fontes.Length; i++)
            {
                var f = fontes[i];
                var destinos = ElementTransformUtils.CopyElement(doc, f.Id, partida + new XYZ(9 * i, 8 * i, i * 0.5) - Saida(f).Origin);
                var id = destinos.Single(e => doc.GetElement(e).GetTypeId() == f.GetTypeId());
                clones.Add(id);
            }
            Exigir(tx.Commit() == TransactionStatus.Committed, "Falha na bancada de cozinha.");
        }
        string diagnostico;
        try
        {
            ColetorPecasSanitarias.Ler(doc, new[] { clones[0], clones[2] });
            throw new InvalidOperationException("O tipo Tanquinho sem uso explícito foi aceito.");
        }
        catch (ArgumentException ex)
        {
            diagnostico = ex.Message;
            Exigir(diagnostico.Contains("Tanquinho") && diagnostico.Contains("Uso sanitário"), "Rejeição de uso incompatível.");
        }
        ui.Selection.SetElementIds(clones.Take(2).ToList());
        var pecas = ColetorPecasSanitarias.Ler(doc, ui.Selection.GetElementIds());
        var alternativas = PlanejadorSanitario.Gerar(pecas);
        Exigir(pecas.Single(p => p.Id == clones[0].IntegerValue).Tipo == TipoPecaSanitaria.PiaCozinha &&
            pecas.Single(p => p.Id == clones[1].IntegerValue).Tipo == TipoPecaSanitaria.Lavatorio,
            "A classificação das peças diverge do tipo da família.");
        foreach (var a in alternativas)
        {
            Exigir(a.Trechos.Any(t => t.Tipo == TipoTrechoSanitario.Gordura && t.PecaId == clones[0].IntegerValue && t.Uhc >= 3 && t.DnMm >= 50) &&
                a.Trechos.Any(t => t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId == clones[1].IntegerValue) &&
                !a.Trechos.Any(t => t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId == clones[0].IntegerValue) &&
                !a.Trechos.Any(t => t.Tipo == TipoTrechoSanitario.Gordura && t.PecaId == clones[1].IntegerValue) &&
                a.Pendencias.Any(s => s.Contains("caixa de gordura")), "Mistura entre a rede de esgoto e a rede de gordura.");
        }
        object janela = ExercitarComando(ui.Application, root, null);
        return new { selecao = pecas.Select(p => new { tipo = p.Tipo.ToString(), dn = p.DnMm }).ToArray(),
            origens = new[] { pia.Symbol.Name, lavatorio.Symbol.Name }, diagnostico, alternativas = alternativas.Select(a => new
            { a.Nome, gordura = a.Trechos.Count(t => t.Tipo == TipoTrechoSanitario.Gordura),
                uhcPia = a.Trechos.First(t => t.PecaId == clones[0].IntegerValue && t.Tipo == TipoTrechoSanitario.Gordura).Uhc,
                dnRamalGordura = a.Trechos.First(t => t.Tipo == TipoTrechoSanitario.Gordura).DnMm,
                esgoto = a.Trechos.Count(t => t.Tipo == TipoTrechoSanitario.Esgoto) }).ToArray(), janela };
    }

    private static FamilyInstance[] PecasDaBancada(Document doc)
    {
        var modeloCaixa = (FamilyInstance)doc.GetElement(new ElementId(14129775));
        var modeloLavatorio = (FamilyInstance)doc.GetElement(new ElementId(14129732));
        var modeloBacia = (FamilyInstance)doc.GetElement(new ElementId(14201001));
        Exigir(modeloCaixa != null && modeloLavatorio != null && modeloBacia != null, "As famílias de referência do Urbitá foram removidas.");
        var instancias = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().ToLookup(f => f.GetTypeId());
        var grupos = from caixa in instancias[modeloCaixa.GetTypeId()] where Saida(caixa).IsConnected
                     from lavatorio in instancias[modeloLavatorio.GetTypeId()] where lavatorio.LevelId == caixa.LevelId
                     from bacia in instancias[modeloBacia.GetTypeId()] where bacia.LevelId == caixa.LevelId && Saida(bacia).IsConnected
                     orderby caixa.Id == modeloCaixa.Id descending, lavatorio.Id == modeloLavatorio.Id descending,
                        Saida(bacia).Origin.DistanceTo(Saida(caixa).Origin)
                     select new[] { bacia, caixa, lavatorio };
        return grupos.First();
    }

    private static int Contar(Document doc) { return new FilteredElementCollector(doc).WhereElementIsNotElementType().GetElementCount(); }

    private static Pipe CriarColunaTemporaria(Document doc, ElementId nivel, AlternativaSanitaria proposta, int caixa)
    {
        var tomada = proposta.Trechos.Last(t => t.PecaId == caixa && t.Tipo == TipoTrechoSanitario.Ventilacao).FimMm;
        using (var tx = new Transaction(doc, "Preparar coluna de ventilação QA"))
        {
            tx.Start();
            var sistema = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>()
                .FirstOrDefault(s => s.SystemClassification == MEPSystemClassification.Vent)
                ?? PipingSystemType.Create(doc, MEPSystemClassification.Vent, "Ventilação QA One Click Modelling");
            var tipo = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().First();
            var pe = new XYZ((tomada.X + 1100) / 304.8, (tomada.Y - 900) / 304.8, tomada.Z / 304.8 - 3);
            var tubo = Pipe.Create(doc, sistema.Id, tipo.Id, nivel, pe, pe + new XYZ(0, 0, 36));
            tubo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(100 / 304.8);
            Exigir(tx.Commit() == TransactionStatus.Committed, "Falha na preparação da coluna QA.");
            return tubo;
        }
    }
    private static string AssinaturaRede(Document doc)
    {
        var linhas = new List<string>();
        var elems = new FilteredElementCollector(doc).WhereElementIsNotElementType().Where(e => e is Pipe ||
            e.Category != null && new[] { BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_PipeAccessory,
                BuiltInCategory.OST_PlumbingFixtures }.Contains((BuiltInCategory)e.Category.Id.IntegerValue));
        foreach (var e in elems)
        {
            var f = e as FamilyInstance;
            var cm = e is Pipe ? ((Pipe)e).ConnectorManager : f == null || f.MEPModel == null ? null : f.MEPModel.ConnectorManager;
            if (cm == null) continue;
            foreach (var c in cm.Connectors.Cast<Connector>().Where(v => v.Domain == Domain.DomainPiping && v.ConnectorType == ConnectorType.End))
            {
                var links = c.AllRefs.Cast<Connector>().Where(v => v.Owner.Id != e.Id && !(v.Owner is MEPSystem) &&
                    v.ConnectorType == ConnectorType.End && c.IsConnectedTo(v)).Select(v => v.Owner.Id + "/" + v.Id).OrderBy(x => x);
                linhas.Add(String.Join("|", e.Id, c.Id, c.Origin.X.ToString("R", Inv), c.Origin.Y.ToString("R", Inv),
                    c.Origin.Z.ToString("R", Inv), String.Join(",", links)));
            }
        }
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", linhas.OrderBy(x => x, StringComparer.Ordinal))))).Replace("-", "");
    }

    private static T Filho<T>(DependencyObject raiz) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            var achado = filho as T ?? Filho<T>(filho);
            if (achado != null) return achado;
        }
        return null;
    }

    private static object ExercitarComando(UIApplication app, string root, Pipe coluna)
    {
        int? id = coluna == null ? (int?)null : coluna.Id.IntegerValue;
        var eixo = coluna == null ? null : ((LocationCurve)coluna.Location).Curve;
        Ponto? pe = eixo == null ? (Ponto?)null : new Ponto(eixo.GetEndPoint(0).X * 304.8, eixo.GetEndPoint(0).Y * 304.8, eixo.GetEndPoint(0).Z * 304.8);
        double topo = eixo == null ? 0 : eixo.GetEndPoint(1).Z * 304.8;
        var produto = typeof(OneClickModelling).Assembly;
        var tipo = produto.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.SessaoImplantacao", true);
        const BindingFlags estatico = BindingFlags.Static | BindingFlags.NonPublic;
        const BindingFlags instancia = BindingFlags.Instance | BindingFlags.NonPublic;
        Exigir(OneClickModelling.Executar(app) == Result.Succeeded, "O comando não iniciou a prévia.");
        var sessao = (IDisposable)tipo.GetProperty("Atual", estatico).GetValue(null, null);
        Exigir(sessao != null, "A sessão gráfica não está ativa.");
        try
        {
            var opcoes = (IReadOnlyList<ImplantacaoSanitaria>)tipo.GetProperty("Opcoes", instancia).GetValue(sessao, null);
            var originais = opcoes.Where(op => op.Existente).ToList();
            Exigir(originais.Count >= 2, "O comando não ofereceu os dois ramais da implantação original.");
            // Exercita o mesmo componente WPF usado em Detalhes, comparando os dois ramais na mesma bancada.
            var criar = produto.GetType("TrichesMEP.Hidro.Janelas.JanelaOneClickModelling", true).GetMethod("Criar", estatico);
            var janela = (Window)criar.Invoke(null, new object[] { originais[0].Pecas, originais.Select(o => o.Rede).ToArray() });
            new WindowInteropHelper(janela).Owner = app.MainWindowHandle;
            janela.Show();
            try { return ConferirJanela(janela, root, id, pe, topo); }
            finally { janela.Close(); }
        }
        finally { sessao.Dispose(); }
    }

    private static object ConferirJanela(Window janela, string root, int? coluna, Ponto? pe, double topo)
    {
        janela.UpdateLayout();
        var seletor = Filho<System.Windows.Controls.ComboBox>(janela);
        var abas = Filho<TabControl>(janela);
        var cabecalhos = abas.Items.Cast<TabItem>().Select(a => a.Header.ToString()).ToArray();
        Exigir(seletor.Name == "Alternativas" && seletor.Items.Count >= 2 && cabecalhos.Length == 4 &&
            cabecalhos[0] == "Planta" && cabecalhos[1] == "Isométrica" && cabecalhos[2] == "Trechos" && cabecalhos[3].StartsWith("Pendências"),
            "As vistas ou as opções da prévia não estão disponíveis.");
        var hashes = new List<string>();
        int alternativasLigadas = 0;
        for (int i = 0; i < seletor.Items.Count; i++)
        {
            seletor.SelectedIndex = i;
            var exibida = (AlternativaSanitaria)seletor.SelectedItem;
            if (coluna == null)
                Exigir(exibida.Pendencias.Any(p => p.Contains("sem coluna")), "Falta o diagnóstico da espera de ventilação sem destino.");
            else if (exibida.Pendencias.Any(p => p.Contains("ID " + coluna.Value)))
            {
                Exigir(exibida.Trechos.Any(t => t.Tipo == TipoTrechoSanitario.Ventilacao &&
                    Math.Abs(t.FimMm.X - pe.Value.X) < 0.01 && Math.Abs(t.FimMm.Y - pe.Value.Y) < 0.01 &&
                    t.FimMm.Z >= pe.Value.Z && t.FimMm.Z <= topo),
                    "A coluna foi indicada mas nenhum trecho termina no eixo.");
                alternativasLigadas++;
            }
            for (int v = 0; v < 4; v++)
            {
                abas.SelectedIndex = v; janela.UpdateLayout();
                if (v == 2) Exigir(Filho<ListView>(janela).Items.Count == exibida.Trechos.Count, "Tabela não acompanha a alternativa.");
                if (v > 1) continue;
                var visual = (FrameworkElement)((TabItem)abas.SelectedItem).Content;
                var bitmap = new RenderTargetBitmap((int)visual.ActualWidth, (int)visual.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
                using (var buffer = new MemoryStream())
                using (var sha = SHA256.Create())
                {
                    png.Save(buffer);
                    byte[] bytes = buffer.ToArray();
                    hashes.Add(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", ""));
                    bool cozinha = exibida.Trechos.Any(t => t.Tipo == TipoTrechoSanitario.Gordura);
                    if ((coluna != null && ((i == 0 && v == 0) || (i == 1 && v == 1))) || (cozinha && i == 0 && v == 0))
                    {
                        var conteudo = (FrameworkElement)janela.Content;
                        var painel = new RenderTargetBitmap((int)Math.Ceiling(conteudo.ActualWidth), (int)Math.Ceiling(conteudo.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                        var captura = new DrawingVisual();
                        using (var dc = captura.RenderOpen())
                        {
                            var limites = new Rect(0, 0, conteudo.ActualWidth, conteudo.ActualHeight);
                            dc.DrawRectangle(Brushes.White, null, limites);
                            dc.DrawRectangle(new VisualBrush(conteudo), null, limites);
                        }
                        painel.Render(captura);
                        var arquivo = new PngBitmapEncoder(); arquivo.Frames.Add(BitmapFrame.Create(painel));
                        string nome = cozinha ? "cozinha.png" : v == 0 ? "planta.png" : "isometrica.png";
                        using (var destino = File.Create(Path.Combine(root, nome))) arquivo.Save(destino);
                    }
                }
            }
        }
        Exigir(hashes.Distinct().Count() == hashes.Count, "As vistas gráficas têm desenhos idênticos.");
        Exigir(coluna == null || alternativasLigadas > 0, "Nenhuma prévia ligou a caixa/bacia à coluna Vent do modelo.");
        return new { titulo = janela.Title, abas = cabecalhos, colunaQa = coluna,
            alternativasLigadas, renderizacoesDistintas = hashes.Distinct().Count(), imagensSha256 = hashes.ToArray() };
    }
}
