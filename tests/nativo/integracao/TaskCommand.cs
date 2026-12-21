using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

// Entrada da PonteRevit. O csc incorpora os dois binários no arquivo assinado pelo hash do pedido.
public static class TaskCommand
{
    private const string Mep = "TrichesMEP.Hidro.Revit.FerramentasMep.";
    private const BindingFlags Estatico = BindingFlags.NonPublic | BindingFlags.Static;

    public static string Run(UIApplication app, string root)
    {
        Exigir(app.Application.VersionNumber == "2023", "Use o Revit 2023.");
        Exigir(app.ActiveUIDocument == null, "Feche os documentos antes do ensaio.");
        var quantidade = app.Application.Documents.Size;
        var core = Carregar("Core.dll");
        var hidro = Carregar("Hidro.dll");
        ResolveEventHandler resolver = (s, e) =>
            e.RequestingAssembly == hidro && e.Name == core.FullName ? core : null;
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        var casos = new List<string>();
        try
        {
            // O loader de outra versão pode ter atendido ao pedido antes do nosso resolvedor.
            var ler = hidro.GetType(Mep + "ConectoresRevit", true).GetMethod("Ler", Estatico);
            var usado = ler.ReturnType.GetGenericArguments().Single().Assembly;
            Exigir(usado.ManifestModule.ModuleVersionId == core.ManifestModule.ModuleVersionId,
                "O Hidro resolveu outro Core. Reinicie o Revit e repita o ensaio.");

            var doc = app.Application.NewProjectDocument(UnitSystem.Metric);
            try { Ensaiar(doc, hidro, casos); }
            finally { Exigir(doc.Close(false), "O documento de ensaio não fechou."); }
            Exigir(app.ActiveUIDocument == null && app.Application.Documents.Size == quantidade,
                "A sessão ficou com documentos diferentes após o ensaio.");
        }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
        return new JavaScriptSerializer().Serialize(new {
            aprovado = true, casos = casos, revit = app.Application.VersionBuild,
            sonda = Assembly.GetExecutingAssembly().GetName().Name,
            mvid = hidro.ManifestModule.ModuleVersionId, mvidCore = core.ManifestModule.ModuleVersionId
        });
    }

    private static Assembly Carregar(string recurso)
    {
        using (var origem = Assembly.GetExecutingAssembly().GetManifestResourceStream(recurso))
        using (var copia = new MemoryStream())
        {
            origem.CopyTo(copia);
            return Assembly.Load(copia.ToArray());
        }
    }

    private static void Ensaiar(Document doc, Assembly hidro, List<string> casos)
    {
        var transacao = hidro.GetType(Mep + "OperacoesMep", true).GetMethod("EmTransacao", Estatico);
        var conectar = hidro.GetType(Mep + "FluxoConectar", true).GetMethod("ExecutarElementos", Estatico);
        var antes = Inventario(doc);
        using (var grupo = new TransactionGroup(doc, "QA Hidro"))
        {
            Exigir(grupo.Start() == TransactionStatus.Started, "O grupo não iniciou.");
            ElementId a = null, b = null, c = null;
            Action criar = () =>
            {
                var nivel = Level.Create(doc, 0);
                var sistema = PipingSystemType.Create(doc, MEPSystemClassification.Sanitary, "QA Hidro");
                var tipo = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).FirstElementId();
                Exigir(tipo != ElementId.InvalidElementId, "Projeto métrico sem tipo de tubo.");
                a = Pipe.Create(doc, sistema.Id, tipo, nivel.Id, XYZ.Zero, new XYZ(10, 0, 0)).Id;
                b = Pipe.Create(doc, sistema.Id, tipo, nivel.Id, new XYZ(12, 2, 0), new XYZ(22, 2, 0)).Id;
                c = Pipe.Create(doc, sistema.Id, tipo, nivel.Id, new XYZ(24, 2, 0), new XYZ(24, 12, 0)).Id;
            };
            transacao.Invoke(null, new object[] { doc, "Criar tubos", criar, null });
            Exigir(!doc.IsModifiable && new[] { a, b, c }.All(id => doc.GetElement(id) is Pipe),
                "A transação de criação não confirmou os três tubos.");
            casos.Add("criar tubos");

            Ligar(doc, conectar, a, b, "Conectar");
            ConferirRede(doc, a, b);
            casos.Add("conectar sem mover o fixo");

            Ligar(doc, conectar, b, c, "ConectarAlinhar");
            ConferirRede(doc, a, b, c);
            casos.Add("girar e conectar preservando a ligação anterior");

            var conectados = Inventario(doc);
            var sentinela = new InvalidOperationException("Interrupção intencional");
            Action excluir = () =>
            {
                doc.Delete(b);
                Exigir(doc.GetElement(b) == null, "O tubo central não foi excluído.");
                throw sentinela;
            };
            try
            {
                transacao.Invoke(null, new object[] { doc, "Interromper exclusão", excluir, null });
                throw new InvalidOperationException("A operação ocultou a interrupção.");
            }
            catch (TargetInvocationException ex) { if (ex.InnerException != sentinela) throw; }
            Exigir(!doc.IsModifiable && conectados.SequenceEqual(Inventario(doc)),
                "A transação interrompida não restaurou o inventário.");
            ConferirRede(doc, a, b, c);
            casos.Add("restaurar tubos e ligações após exceção");
            Exigir(grupo.RollBack() == TransactionStatus.RolledBack, "O grupo não reverteu.");
        }
        Exigir(antes.SequenceEqual(Inventario(doc)), "O ensaio deixou elementos no projeto.");
        casos.Add("restaurar inventário inicial");
    }

    private static void Ligar(Document doc, MethodInfo metodo, ElementId fixo, ElementId movel, string nome)
    {
        var operacao = Enum.Parse(metodo.GetParameters().Last().ParameterType, nome);
        var final = (ElementId)metodo.Invoke(null, new object[] {
            doc, doc.GetElement(fixo), doc.GetElement(movel), new[] { fixo, movel }, operacao
        });
        Exigir(final == movel, nome + " substituiu o tubo móvel.");
    }

    // Releitura direta pela API após cada commit e rollback. Cada tubo deve ocupar 10 pés no eixo X.
    private static void ConferirRede(Document doc, params ElementId[] ids)
    {
        Connector anterior = null;
        for (int i = 0; i < ids.Length; i++)
        {
            var tubo = (Pipe)doc.GetElement(ids[i]);
            var pontas = tubo.ConnectorManager.Connectors.Cast<Connector>()
                .Where(p => p.ConnectorType == ConnectorType.End).OrderBy(p => p.Origin.X).ToArray();
            Exigir(pontas.Length == 2 && pontas[0].Origin.DistanceTo(new XYZ(10 * i, 0, 0)) < 1e-6 &&
                pontas[1].Origin.DistanceTo(new XYZ(10 * (i + 1), 0, 0)) < 1e-6,
                "Geometria inesperada no tubo " + tubo.Id.IntegerValue);
            Exigir(anterior == null ? !pontas[0].IsConnected : anterior.IsConnectedTo(pontas[0]),
                "Ligação inesperada no início do tubo " + tubo.Id.IntegerValue);
            anterior = pontas[1];
        }
        Exigir(!anterior.IsConnected, "A extremidade final deveria estar livre.");
    }

    private static int[] Inventario(Document doc)
    {
        return new FilteredElementCollector(doc).WhereElementIsNotElementType().ToElementIds()
            .Select(id => id.IntegerValue).OrderBy(id => id).ToArray();
    }

    private static void Exigir(bool condicao, string mensagem)
    {
        if (!condicao) throw new InvalidOperationException(mensagem);
    }
}
