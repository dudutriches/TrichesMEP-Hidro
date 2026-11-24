using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

public static class TaskCommand
{
    public static string Run(UIApplication app, string pasta)
    {
        var binarios = File.ReadAllLines(Path.Combine(pasta, "binarios.txt")).Select(linha =>
        {
            var campos = linha.Split('|');
            var id = Guid.Parse(campos[1]);
            return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => !a.IsDynamic && a.ManifestModule.ModuleVersionId == id)
                ?? Assembly.Load(File.ReadAllBytes(Path.Combine(pasta, campos[0])));
        }).ToArray();
        ResolveEventHandler resolver = (s, e) => binarios.FirstOrDefault(a => a.FullName == e.Name);
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try { return Bancada.Executar(app, pasta, binarios[1]); }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
    }
}

internal static class Bancada
{
    const double MmPorPe = 304.8;
    const BindingFlags EstaticoInterno = BindingFlags.NonPublic | BindingFlags.Static;

    public sealed class Configuracao
    {
        public string copia { get; set; }
        public int[] aparelhos { get; set; }
        public int[][] destinos { get; set; }
    }

    static Connector[] Pontas(Pipe tubo)
    {
        return tubo.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).ToArray();
    }

    static Connector Ponta(Pipe tubo, XYZ ponto)
    {
        return Pontas(tubo).OrderBy(c => c.Origin.DistanceTo(ponto)).First();
    }

    static string Estado(Pipe tubo)
    {
        return string.Join("|", Pontas(tubo).OrderBy(c => c.Id).Select(c =>
            c.Id + "@" + c.Origin + "=" + string.Join(",", c.AllRefs.Cast<Connector>()
                .Where(v => v.Owner.Id != tubo.Id && v.ConnectorType == ConnectorType.End && c.IsConnectedTo(v))
                .Select(v => v.Owner.Id + "/" + v.Id).OrderBy(s => s))));
    }

    static void Exigir(bool resultado, string falha)
    {
        if (!resultado) throw new InvalidOperationException(falha);
    }

    static void ExigirRecusa(Action acao, string caso)
    {
        try { acao(); }
        catch (TargetInvocationException e) { if (e.InnerException is ArgumentException) return; throw; }
        throw new InvalidOperationException(caso);
    }

    static int Contagem(Document doc)
    {
        return new FilteredElementCollector(doc).WhereElementIsNotElementType().GetElementCount();
    }

    public static string Executar(UIApplication app, string pasta, Assembly addin)
    {
        var json = new JavaScriptSerializer();
        var cfg = json.Deserialize<Configuracao>(File.ReadAllText(Path.Combine(pasta, "config.json")));
        if (string.IsNullOrWhiteSpace(cfg.copia) || !Path.GetFileNameWithoutExtension(cfg.copia).Contains("QA"))
            throw new ArgumentException("Informe a cópia de QA no campo copia.");
        var aberta = app.Application.Documents.Cast<Document>().FirstOrDefault(d =>
            string.Equals(d.PathName, cfg.copia, StringComparison.OrdinalIgnoreCase));
        var doc = aberta ?? app.Application.OpenDocumentFile(cfg.copia);
        var resultados = new List<string>();
        string erro = null;
        bool restaurado = false;
        try
        {
            var antes = Contagem(doc);
            var modificado = doc.IsModified;
            using (var grupo = new TransactionGroup(doc, "QA de indicação da prumada"))
            {
                grupo.Start();
                try { Verificar(doc, cfg, addin, resultados); }
                catch (Exception ex) { erro = ex.GetBaseException().Message; }
                finally { Exigir(grupo.RollBack() == TransactionStatus.RolledBack, "Falha ao restituir a bancada."); }
            }
            restaurado = antes == Contagem(doc) && doc.IsModified == modificado;
        }
        finally { if (aberta == null) doc.Close(false); }
        return json.Serialize(new { erro, restaurado, resultados });
    }

    static void Verificar(Document doc, Configuracao cfg, Assembly addin, List<string> resultados)
    {
        var referencia = (Pipe)doc.GetElement(new ElementId(cfg.destinos[0][0]));
        var bacia = (FamilyInstance)doc.GetElement(new ElementId(cfg.aparelhos[0]));
        var caixa = (FamilyInstance)doc.GetElement(new ElementId(cfg.aparelhos[1]));
        var nivel = doc.GetElement(bacia.LevelId) as Level ?? referencia.ReferenceLevel;
        var sistema = referencia.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId();
        var ponto = referencia.ConnectorManager.Lookup(cfg.destinos[0][1]).Origin;
        var baseNivel = new XYZ(ponto.X + 10, ponto.Y + 10, nivel.ProjectElevation);
        var j1 = baseNivel - .32 * XYZ.BasisZ;
        var j2 = baseNivel + 1.15 * XYZ.BasisZ;
        var outroAndar = j1 - 8 * XYZ.BasisZ;
        Func<XYZ, XYZ, Pipe> tubo = (inicio, fim) =>
        {
            var p = Pipe.Create(doc, sistema, referencia.GetTypeId(), nivel.Id, inicio, fim);
            p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(100 / MmPorPe);
            return p;
        };
        Pipe inferior, meio, superior, ram1, ram2, vizinha, vent;
        using (var tx = new Transaction(doc, "Montar três derivações e uma coluna vizinha lisa"))
        {
            tx.Start();
            inferior = tubo(outroAndar, j1);
            meio = tubo(j1, j2);
            superior = tubo(j2, j2 + 4 * XYZ.BasisZ);
            var abaixo = tubo(outroAndar - 4 * XYZ.BasisZ, outroAndar);
            var esperaAbaixo = tubo(outroAndar, outroAndar + 3 * XYZ.BasisY);
            ram1 = tubo(j1, j1 + 3 * XYZ.BasisX);
            ram2 = tubo(j2, j2 + 3 * XYZ.BasisY);
            var sistemaVent = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>()
                .First(s => s.SystemClassification == MEPSystemClassification.Vent);
            vent = Pipe.Create(doc, sistemaVent.Id, referencia.GetTypeId(), nivel.Id, j1 + 5 * XYZ.BasisX, j2 + 5 * XYZ.BasisX);
            vizinha = tubo(j1 + .3 * XYZ.BasisY - 4 * XYZ.BasisZ, j2 + .3 * XYZ.BasisY + 4 * XYZ.BasisZ);
            doc.Regenerate();
            var extremidades = Pontas(vizinha).OrderBy(c => c.Origin.Z).Select(c => c.Origin).ToArray();
            var continuacaoInferior = tubo(extremidades[0] - 4 * XYZ.BasisZ, extremidades[0]);
            var continuacaoSuperior = tubo(extremidades[1], extremidades[1] + 4 * XYZ.BasisZ);
            doc.Regenerate();
            doc.Create.NewUnionFitting(Ponta(continuacaoInferior, extremidades[0]), Ponta(vizinha, extremidades[0]));
            doc.Create.NewUnionFitting(Ponta(vizinha, extremidades[1]), Ponta(continuacaoSuperior, extremidades[1]));
            doc.Regenerate();
            doc.Create.NewTeeFitting(Ponta(inferior, j1), Ponta(meio, j1), Ponta(ram1, j1));
            doc.Regenerate();
            doc.Create.NewTeeFitting(Ponta(meio, j2), Ponta(superior, j2), Ponta(ram2, j2));
            doc.Regenerate();
            doc.Create.NewTeeFitting(Ponta(abaixo, outroAndar), Ponta(inferior, outroAndar), Ponta(esperaAbaixo, outroAndar));
            Exigir(tx.Commit() == TransactionStatus.Committed, "O catálogo não montou os tês e luvas reais da bancada.");
        }

        Func<double, double, IReadOnlyList<PecaSanitaria>> pecas = (z, dn) => new[] {
            new PecaSanitaria(bacia.Id.IntegerValue, TipoPecaSanitaria.Bacia,
                new Ponto((baseNivel.X + 4) * MmPorPe, (baseNivel.Y + 2) * MmPorPe, z * MmPorPe), dn),
            new PecaSanitaria(caixa.Id.IntegerValue, TipoPecaSanitaria.CaixaSifonada,
                new Ponto((baseNivel.X + 4) * MmPorPe, (baseNivel.Y + 3) * MmPorPe, z * MmPorPe), 50)
        };
        var tipo = addin.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.DestinosDeDescarga", true);
        var ler = tipo.GetMethod("LerIndicacao", EstaticoInterno);
        Func<Element, double, double, Func<string, string[], int>, DestinoSanitario> indicar = (elemento, z, dn, escolher) =>
            ((IReadOnlyList<DestinoSanitario>)ler.Invoke(null, new object[] { doc, elemento, baseNivel, pecas(z, dn), escolher })).Single();
        var unica = indicar(inferior, baseNivel.Z, 100, null);
        Exigir(unica.ElementoId == ram1.Id.IntegerValue && unica.ConectorId == Ponta(ram1, j1 + 3 * XYZ.BasisX).Id,
            "Não alcançou a boca livre da espera do pavimento.");
        resultados.Add("Indicação do corpo vertical chegou à boca livre correta.");
        resultados.Add("A espera 2,44 m abaixo, no mesmo eixo e com o mesmo nível cadastrado, ficou fora da escolha.");
        Exigir(indicar(superior, baseNivel.Z, 100, null).ElementoId == unica.ElementoId, "O rastreio parou entre os segmentos.");
        resultados.Add("O rastreio atravessou dois tês ligados da mesma coluna.");
        var selecionada = (IReadOnlyList<DestinoSanitario>)tipo.GetMethod("Ler", EstaticoInterno)
            .Invoke(null, new object[] { doc, new Element[] { meio }, pecas(baseNivel.Z, 100), null });
        Exigir(selecionada.Single().ElementoId == unica.ElementoId, "A pré-seleção aceitou outra espera.");
        resultados.Add("A pré-seleção do tubo ocupado chegou à mesma espera.");

        var nivelSuperior = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .Where(l => l.ProjectElevation > baseNivel.Z + 10).OrderBy(l => l.ProjectElevation).First();
        var pecasOutroPiso = pecas(nivelSuperior.ProjectElevation, 100)
            .Select((p, i) => new PecaSanitaria(-10 - i, p.Tipo, p.SaidaMm, p.DnMm)).ToArray();
        ExigirRecusa(() => ler.Invoke(null, new object[] { doc, inferior, baseNivel, pecasOutroPiso, null }),
            "A rotina aceitou uma espera de outro pavimento.");
        resultados.Add("Peças de outro pavimento foram recusadas mesmo com desnível favorável.");
        bool consultou = false;
        var escolhida = indicar(inferior, baseNivel.Z + 2, 100, (titulo, opcoes) =>
        {
            consultou = true;
            Exigir(opcoes.Length == 2, "Esperadas duas entradas compatíveis neste pavimento.");
            return Array.FindIndex(opcoes, s => s.Contains("ID " + ram2.Id + " "));
        });
        Exigir(consultou && escolhida.ElementoId == ram2.Id.IntegerValue, "A escolha da segunda boca não foi respeitada.");
        resultados.Add("O usuário pôde escolher a segunda de duas esperas compatíveis.");

        var estadoOriginal = Estado(vizinha);
        var derivacao = indicar(vizinha, baseNivel.Z, 100, null);
        Exigir(derivacao.ElementoId == vizinha.Id.IntegerValue && Estado(vizinha) == estadoOriginal, "A indicação desviou da coluna lisa ou alterou suas pontas.");
        resultados.Add("O ensaio de inserção na coluna lisa preservou as suas duas pontas.");
        var contagem = Contagem(doc);
        using (var tx = new Transaction(doc, "Verificar geometria e três portas da junção"))
        {
            tx.Start();
            var p = new XYZ(derivacao.PontoMm.X, derivacao.PontoMm.Y, derivacao.PontoMm.Z) / MmPorPe;
            var n = derivacao.DirecaoExterna;
            var ramal = tubo(p + 4 * new XYZ(n.X, n.Y, n.Z), p);
            doc.Regenerate();
            var tee = (FamilyInstance)tipo.GetMethod("Ligar", EstaticoInterno).Invoke(null, new object[] { doc, ramal, derivacao, 0.0 });
            var portas = tee.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).ToArray();
            Exigir(portas.Length == 3 && portas.All(c => c.IsConnected) && Ponta(ramal, p).AllRefs.Cast<Connector>().Any(c => c.Owner.Id == tee.Id),
                "A nova junção precisa ligar o ramal e ambas as metades da coluna.");
            resultados.Add("A família de junção foi recriada com três bocas fisicamente conectadas.");
            tx.RollBack();
        }
        Exigir(Estado(vizinha) == estadoOriginal && Contagem(doc) == contagem, "A restauração alterou uma ponta, um vizinho externo ou a contagem.");
        resultados.Add("O rollback restituiu o tubo original, as duas pontas, os vizinhos externos e a contagem.");
        ExigirRecusa(() => indicar(inferior, baseNivel.Z, 150, null), "Aceitou DN 100 para chegada DN 150.");
        resultados.Add("Espera DN 100 recusada para ramal DN 150.");
        ExigirRecusa(() => indicar(vent, baseNivel.Z, 100, null), "Aceitou coluna de ventilação para esgoto.");
        resultados.Add("Coluna do sistema de ventilação recusada para os aparelhos sanitários.");
        ExigirRecusa(() => indicar(inferior, j1.Z - 20, 100, null), "Aceitou espera acima da descarga.");
        resultados.Add("Esperas acima das saídas foram recusadas.");
    }
}
