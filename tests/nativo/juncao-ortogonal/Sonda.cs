using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

public static class TaskCommand
{
    private const double Mm = 304.8;

    public sealed class Config
    {
        public int TuboReferencia { get; set; }
        public double AlturaElevadaMm { get; set; }
        public double FimCurtoMm { get; set; }
        public double FimCompridoMm { get; set; }
    }

    private delegate void Aplicar(Pipe principal, XYZ cliqueP, Pipe ramal, XYZ cliqueR, Func<double, string, bool> confirmar);

    public static string Run(UIApplication app, string root)
    {
        var json = new JavaScriptSerializer();
        var cfg = json.Deserialize<Config>(File.ReadAllText(Path.Combine(root, "config.json")));
        string arquivo = Path.Combine(root, "Topologia-QA.rvt");
        var caminho = ModelPathUtils.ConvertUserVisiblePathToModelPath(arquivo);
        using (var dados = TransmissionData.ReadTransmissionData(caminho))
        {
            if (dados != null)
            {
                foreach (var id in dados.GetAllExternalFileReferenceIds())
                {
                    var referencia = dados.GetLastSavedReferenceData(id);
                    if (referencia.ExternalFileReferenceType == ExternalFileReferenceType.RevitLink ||
                        referencia.ExternalFileReferenceType == ExternalFileReferenceType.CADLink)
                        dados.SetDesiredReferenceData(id, referencia.GetPath(), referencia.PathType, false);
                }
                dados.IsTransmitted = true;
                TransmissionData.WriteTransmissionData(caminho, dados);
            }
        }
        var opcoes = new OpenOptions();
        using (var info = BasicFileInfo.Extract(arquivo))
            if (info.IsWorkshared) opcoes.DetachFromCentralOption = DetachFromCentralOption.DetachAndPreserveWorksets;
        var ativo = app.ActiveUIDocument == null ? null : app.ActiveUIDocument.Document;
        var marcador = Path.Combine(root, "modelo-em-uso");
        File.WriteAllText(marcador, arquivo);
        Document doc = null;
        try
        {
            doc = app.Application.OpenDocumentFile(caminho, opcoes);
            if (doc.Equals(ativo)) throw new InvalidOperationException("A sonda exige uma cópia isolada.");
            var amostra = doc.GetElement(new ElementId(cfg.TuboReferencia)) as Pipe;
            if (amostra == null || amostra.ReferenceLevel == null) throw new InvalidOperationException("Informe um tubo de referência com nível.");
            var core = Assembly.Load(File.ReadAllBytes(Path.Combine(root, "TrichesMEP.Hidro.Core.dll")));
            ResolveEventHandler resolver = (s, e) => e.Name == core.FullName ? core : null;
            AppDomain.CurrentDomain.AssemblyResolve += resolver;
            try
            {
                var hidro = Assembly.Load(File.ReadAllBytes(Path.Combine(root, "TrichesMEP.Hidro.dll")));
                var metodo = hidro.GetType("TrichesMEP.Hidro.Revit.FerramentasMep.FluxoJuncaoOrtogonal", true)
                    .GetMethod("AplicarComElevacao", BindingFlags.NonPublic | BindingFlags.Static);
                var aplicar = (Aplicar)Delegate.CreateDelegate(typeof(Aplicar), metodo);
                var antes = Inventario(doc);
                var casos = new List<Dictionary<string, object>>();
                casos.Add(Ensaiar(amostra, aplicar, "preservar cota", cfg.FimCompridoMm, 0, 0));
                casos.Add(Ensaiar(amostra, aplicar, "menor subida viável", cfg.FimCompridoMm, -5, 5));
                casos.Add(Ensaiar(amostra, aplicar, "menor descida viável", cfg.FimCompridoMm, 5, -5));
                casos.Add(Ensaiar(amostra, aplicar, "segunda montagem após falha da menor subida", cfg.FimCurtoMm, -5, cfg.AlturaElevadaMm + 5));
                casos.Add(Ensaiar(amostra, aplicar, "segunda montagem após falha na cota atual", cfg.FimCurtoMm, 0, cfg.AlturaElevadaMm));
                casos.Add(Ensaiar(amostra, aplicar, "cancelar segunda montagem", cfg.FimCurtoMm, -5, cfg.AlturaElevadaMm + 5, cancelar: true));
                casos.Add(Ensaiar(amostra, aplicar, "nenhuma montagem cabe", -1100, -5, 0, recusa: "comprimento"));
                casos.Add(Ensaiar(amostra, aplicar, "coletor nivelado com clique ambíguo", cfg.FimCompridoMm, 0, 0, recusa: "saída", cliqueNulo: true));
                casos.Add(Ensaiar(amostra, aplicar, "prumada com desvio de 0,26 mm em 3,069 m", 1200, -5, 5, alturaPrumada: 3069, desvioPrumada: 0.26));
                casos.Add(Ensaiar(amostra, aplicar, "prumada acompanha a descida", 1200, 5, -5, alturaPrumada: 3069));
                casos.Add(Ensaiar(amostra, aplicar, "prumada com desvio de 0,45 mm em 3,069 m", 1200, -5, 5, alturaPrumada: 3069, desvioPrumada: 0.45));
                casos.Add(Ensaiar(amostra, aplicar, "prumada com desvio de 0,6 mm em 9 m", 1200, -5, 5, alturaPrumada: 9000, desvioPrumada: 0.6));
                casos.Add(Ensaiar(amostra, aplicar, "rede do ramal mais antiga e maior", 1200, -5, 5, alturaPrumada: 3069, ramalAntes: true));
                bool restaurada = antes.SequenceEqual(Inventario(doc));
                return json.Serialize(new { mvid = hidro.ManifestModule.ModuleVersionId, mvidCore = core.ManifestModule.ModuleVersionId,
                    aprovado = restaurada && casos.All(c => (bool)c["aprovado"]), copiaRestaurada = restaurada, casos = casos });
            }
            finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
        }
        finally
        {
            if (doc == null || !doc.Equals(ativo))
            {
                if (doc != null && !doc.Close(false)) throw new InvalidOperationException("A cópia de topologia permaneceu aberta.");
                File.Delete(marcador);
            }
        }
    }

    private static Dictionary<string, object> Ensaiar(Pipe amostra, Aplicar aplicar, string nome, double fimColetor,
        double z, double subidaEsperada, bool cancelar = false, string recusa = null, bool cliqueNulo = false,
        double alturaPrumada = 0, double desvioPrumada = 0, bool ramalAntes = false)
    {
        var r = new Dictionary<string, object> { { "nome", nome }, { "aprovado", false } };
        var doc = amostra.Document;
        using (var grupo = new TransactionGroup(doc, "Topologia de QA"))
        {
            grupo.Start();
            try
            {
                Pipe principal = null, ramal, prumada = null, superior = null;
                FamilyInstance joelhoBase = null, joelhoTopo = null;
                bool comPrumada = alturaPrumada > 0;
                var basePrumada = P(1200, 0, z);
                var topoPrumada = P(1200 + desvioPrumada, 0, z + alturaPrumada);
                var extremoSuperior = topoPrumada + XYZ.BasisY * 3;
                var vigiar = new List<Element>();
                using (var tx = new Transaction(doc, "Preparar tubos e conexões de QA"))
                {
                    tx.Start();
                    if (!ramalAntes) principal = Tubo(amostra, P(0, -1200, 0), P(0, fimColetor, 0));
                    ramal = Tubo(amostra, P(20, 0, z), basePrumada);
                    vigiar.Add(ramal);
                    if (comPrumada)
                    {
                        prumada = Tubo(amostra, basePrumada, topoPrumada);
                        superior = Tubo(amostra, topoPrumada, extremoSuperior);
                        doc.Regenerate();
                        joelhoBase = doc.Create.NewElbowFitting(Ponta(ramal, basePrumada), Ponta(prumada, basePrumada));
                        doc.Regenerate();
                        joelhoTopo = doc.Create.NewElbowFitting(Ponta(prumada, topoPrumada), Ponta(superior, topoPrumada));
                        vigiar.AddRange(new Element[] { prumada, superior, joelhoBase, joelhoTopo });
                    }
                    if (tx.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("A cena de QA não foi criada.");
                }
                // Coletor num commit depois do ramal: a rede do ramal fica a mais antiga.
                if (ramalAntes)
                    using (var tx = new Transaction(doc, "Preparar coletor de QA"))
                    {
                        tx.Start();
                        principal = Tubo(amostra, P(0, -1200, 0), P(0, fimColetor, 0));
                        if (tx.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("O coletor de QA não foi criado.");
                    }
                vigiar.Insert(0, principal);
                int redeColetorAntes = Rede(principal), redeRamalAntes = Rede(ramal);
                r["redesAntes"] = "coletor " + redeColetorAntes + ", ramal " + redeRamalAntes;
                var ids = vigiar.Select(e => e.Id).ToArray();
                var inventario = Inventario(doc);
                string estado = Estado(doc, ids);
                Func<bool> restaurado = () => inventario.SequenceEqual(Inventario(doc)) && estado == Estado(doc, ids);
                double oferta = 0;
                int ofertas = 0;
                bool integroAoPerguntar = true;
                string alcance = null;
                Func<double, string, bool> confirmar = (mm, texto) =>
                {
                    ofertas++;
                    oferta = mm;
                    alcance = texto;
                    integroAoPerguntar &= restaurado();
                    return !cancelar;
                };
                XYZ fixo = Ponta(ramal, basePrumada).Origin;
                XYZ baseAntes = comPrumada ? Ponta(prumada, basePrumada).Origin : null;
                XYZ topoAntes = comPrumada ? Ponta(prumada, topoPrumada).Origin : null;
                XYZ andarAntes = comPrumada ? Ponta(superior, extremoSuperior).Origin : null;
                Exception falha = null;
                int alteracoesDoDocumento = 0;
                EventHandler<DocumentChangedEventArgs> observar = (s, e) => { if (doc.Equals(e.GetDocument())) alteracoesDoDocumento++; };
                if (cliqueNulo) doc.Application.DocumentChanged += observar;
                try { aplicar(principal, cliqueNulo ? null : P(0, -1200, 0), ramal, P(100, 0, z), confirmar); }
                catch (Exception ex) { falha = ex; }
                finally { if (cliqueNulo) doc.Application.DocumentChanged -= observar; }
                r["ofertas"] = ofertas;
                r["ofertaMm"] = oferta;
                r["integroAoPerguntar"] = integroAoPerguntar;
                r["alcance"] = alcance;
                bool correto = integroAoPerguntar && ofertas == (subidaEsperada != 0 ? 1 : 0) && Math.Abs(oferta - subidaEsperada) < 0.05;
                if (cliqueNulo)
                {
                    r["eventosDeAlteracao"] = alteracoesDoDocumento;
                    correto &= alteracoesDoDocumento == 0;
                }
                if (falha != null)
                {
                    r["erro"] = falha.Message;
                    bool rollback = restaurado();
                    r["rollback"] = rollback;
                    r["aprovado"] = correto && rollback && (cancelar ? falha is OperationCanceledException :
                        recusa != null && falha is InvalidOperationException && falha.Message.IndexOf(recusa, StringComparison.OrdinalIgnoreCase) >= 0);
                    return r;
                }
                var boca = Ponta(ramal, P(20, 0, z + oferta));
                var par = boca.AllRefs.Cast<Connector>().Single(c => c.Owner is FamilyInstance && c.ConnectorType == ConnectorType.End);
                double folga = boca.Origin.DistanceTo(par.Origin) * Mm;
                double erroFixo = Ponta(ramal, fixo).Origin.DistanceTo(fixo + XYZ.BasisZ * (oferta / Mm)) * Mm;
                r["folgaMm"] = folga;
                r["erroExtremoMantidoMm"] = erroFixo;
                correto &= folga < 0.05 && erroFixo < 0.05 && !cancelar && recusa == null;
                // Mesmo tipo de sistema: metades, ramal e tubos novos acabam numa só rede (sonda do Conectar Prumada de 16/12).
                var redes = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>()
                    .Where(t => ids.Contains(t.Id) || Array.BinarySearch(inventario, t.Id.IntegerValue) < 0)
                    .Select(t => Rede(t)).Distinct().ToArray();
                r["redes"] = string.Join(",", redes);
                if (redes.Length == 1)
                    r["redeQueFicou"] = redes[0] == redeColetorAntes ? "a do coletor" : redes[0] == redeRamalAntes ? "a do ramal" : "uma nova";
                if (redeColetorAntes != -1) correto &= redes.Length == 1 && redes[0] != -1;
                if (comPrumada)
                {
                    var baseAtual = Ponta(prumada, basePrumada);
                    var topoAtual = Ponta(prumada, topoPrumada);
                    r["subidaTopoMm"] = (topoAtual.Origin.Z - topoAntes.Z) * Mm;
                    r["subidaBaseMm"] = (baseAtual.Origin.Z - baseAntes.Z) * Mm;
                    r["desvioHorizontalPrumadaMm"] = new XYZ(topoAntes.X - baseAntes.X, topoAntes.Y - baseAntes.Y, 0).GetLength() * Mm;
                    correto &= baseAtual.Origin.DistanceTo(baseAntes + XYZ.BasisZ * (oferta / Mm)) * Mm < 0.05 &&
                        topoAtual.Origin.DistanceTo(topoAntes) * Mm < 0.05 && Ponta(superior, extremoSuperior).Origin.DistanceTo(andarAntes) * Mm < 0.05 &&
                        Ligados(ramal, joelhoBase) && Ligados(prumada, joelhoBase) && Ligados(prumada, joelhoTopo) && Ligados(superior, joelhoTopo);
                }
                r["aprovado"] = correto;
            }
            catch (Exception ex) { r["falhaDoEnsaio"] = ex.ToString(); }
            finally { if (grupo.RollBack() != TransactionStatus.RolledBack) throw new InvalidOperationException("Falha ao restaurar a cena de QA."); }
        }
        return r;
    }

    private static XYZ P(double x, double y, double z) { return new XYZ(100 + x / Mm, 80 + y / Mm, 10 + z / Mm); }

    private static Pipe Tubo(Pipe amostra, XYZ inicio, XYZ fim)
    {
        var sistema = amostra.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId();
        var tubo = Pipe.Create(amostra.Document, sistema, amostra.GetTypeId(), amostra.ReferenceLevel.Id, inicio, fim);
        tubo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(100 / Mm);
        return tubo;
    }

    private static Connector Ponta(Pipe tubo, XYZ perto)
    {
        return tubo.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End)
            .OrderBy(c => c.Origin.DistanceTo(perto)).First();
    }

    private static bool Ligados(Pipe tubo, Element conexao)
    {
        return tubo.ConnectorManager.Connectors.Cast<Connector>().Any(c =>
            c.AllRefs.Cast<Connector>().Any(v => v.ConnectorType == ConnectorType.End && v.Owner.Id == conexao.Id && c.IsConnectedTo(v)));
    }

    private static int[] Inventario(Document doc)
    {
        return new FilteredElementCollector(doc).WhereElementIsNotElementType().ToElementIds().Select(id => id.IntegerValue).OrderBy(id => id).ToArray();
    }

    private static int Rede(Pipe tubo)
    {
        return tubo.MEPSystem == null ? -1 : tubo.MEPSystem.Id.IntegerValue;
    }

    private static string Estado(Document doc, ElementId[] ids)
    {
        var dados = new List<string>();
        foreach (var id in ids)
        {
            var elemento = doc.GetElement(id);
            var tubo = elemento as Pipe;
            var gerente = tubo != null ? tubo.ConnectorManager : ((FamilyInstance)elemento).MEPModel.ConnectorManager;
            foreach (var c in gerente.Connectors.Cast<Connector>().Where(p => p.ConnectorType == ConnectorType.End).OrderBy(p => p.Id))
            {
                string refs = string.Join(",", c.AllRefs.Cast<Connector>().Where(v => v.ConnectorType == ConnectorType.End)
                    .Select(v => v.Owner.Id.IntegerValue + "/" + v.Id).OrderBy(v => v));
                dados.Add(string.Format(CultureInfo.InvariantCulture, "{0}/{1}:{2:F9},{3:F9},{4:F9}:{5}",
                    id.IntegerValue, c.Id, c.Origin.X, c.Origin.Y, c.Origin.Z, refs));
            }
        }
        return string.Join("|", dados);
    }
}
