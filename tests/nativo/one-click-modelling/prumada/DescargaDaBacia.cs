using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

public static class TaskCommand
{
    const string Confirmacao = "TrichesMEP_OneClick_ConfirmarDescargaBacia";
    const string NamespaceRevit = "TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.";
    const BindingFlags Interno = BindingFlags.NonPublic | BindingFlags.Static;
    const double Mm = 304.8;

    public sealed class Caso
    {
        public string documento { get; set; }
        public string vista { get; set; }
        public int bacia { get; set; }
        public int caixa { get; set; }
        public int lavatorio { get; set; }
        public int descarga { get; set; }
        public int alimentacao { get; set; }
        public int bocaCaixa { get; set; }
    }

    static void Exigir(bool valor, string motivo)
    {
        if (!valor) throw new InvalidOperationException(motivo);
    }

    public static string Run(UIApplication app, string pasta)
    {
        var json = new JavaScriptSerializer();
        var caso = json.Deserialize<Caso>(File.ReadAllText(Path.Combine(pasta, "config.json")));
        var ui = app.ActiveUIDocument;
        Exigir(ui != null && ui.Document.Title == caso.documento && ui.ActiveGraphicalView.Name == caso.vista,
            "Ative o documento e a planta identificados na configuração.");
        var binarios = File.ReadAllLines(Path.Combine(pasta, "binarios.txt")).Select(linha =>
        {
            var partes = linha.Split('|');
            var id = Guid.Parse(partes[1]);
            var dll = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => !a.IsDynamic && a.ManifestModule.ModuleVersionId == id)
                ?? Assembly.Load(File.ReadAllBytes(Path.Combine(pasta, partes[0])));
            Exigir(dll.ManifestModule.ModuleVersionId == id, "O binário diverge do manifesto da bancada.");
            return dll;
        }).ToArray();
        ResolveEventHandler resolver = (s, e) => binarios.FirstOrDefault(a => a.FullName == e.Name);
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try { return Executar(app, ui, binarios[1], caso, json); }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
    }

    static string Executar(UIApplication app, UIDocument ui, Assembly addin, Caso caso, JavaScriptSerializer json)
    {
        var doc = ui.Document;
        var anterior = ui.Selection.GetElementIds().ToList();
        var modificado = doc.IsModified;
        var ids = new[] { caso.bacia, caso.caixa, caso.lavatorio, caso.descarga }.Select(i => new ElementId(i)).ToList();
        var tubo = (Pipe)doc.GetElement(ids[3]);
        var caixa = (FamilyInstance)doc.GetElement(ids[1]);
        var alimentacao = doc.GetElement(new ElementId(caso.alimentacao));
        Exigir(tubo != null && caixa != null && alimentacao != null && ids.All(i => doc.GetElement(i) != null), "O cenário configurado não existe neste modelo.");
        var classificar = addin.GetType(NamespaceRevit + "DestinosDeDescarga", true).GetMethod("BaciaLigadaPelaSaida", Interno);
        var bacia = (FamilyInstance)classificar.Invoke(null, new object[] { tubo });
        Exigir(bacia != null && bacia.Id == ids[0], "A descarga sanitária da bacia não foi identificada.");
        Exigir(classificar.Invoke(null, new object[] { alimentacao }) == null, "A alimentação da bacia foi classificada como descarga.");

        var boca = caixa.MEPModel.ConnectorManager.Lookup(caso.bocaCaixa).Origin;
        var pontas = tubo.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).OrderBy(c => c.Origin.Z).ToArray();
        Exigir(pontas.Length == 2 && !pontas[0].IsConnected && Math.Abs(tubo.Diameter * Mm - 100) < 0.1, "O ensaio requer a descarga DN 100 aberta por baixo.");
        var inferior = pontas[0].Origin;
        var distancia = new XYZ(boca.X - inferior.X, boca.Y - inferior.Y, 0).GetLength() * Mm;
        var centroMinimo = (inferior.Z + 2 * tubo.Diameter) * Mm;
        var chegadaMaxima = boca.Z * Mm - 0.01 * distancia;
        var falta = centroMinimo - chegadaMaxima;
        Exigir(falta > 0, "Este banheiro não apresenta a insuficiência de altura esperada.");
        var quantidade = falta.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")) + " mm";

        var comando = addin.GetType("TrichesMEP.Hidro.Comandos.OneClickModelling", true);
        var selecionar = comando.GetMethod("SelecionarEIniciar", Interno);
        var executar = comando.GetMethod("Executar", BindingFlags.Public | BindingFlags.Static);
        var resultados = new List<object>();
        using (var grupo = new TransactionGroup(doc, "QA da seleção da descarga da bacia"))
        {
            Exigir(grupo.Start() == TransactionStatus.Started, "O Revit não iniciou o grupo de QA.");
            try
            {
                foreach (var resposta in new[] { TaskDialogResult.CommandLink1, TaskDialogResult.Cancel, TaskDialogResult.CommandLink2 })
                {
                    int pedidos = 0;
                    string texto = null, passoDois = null, aviso = null;
                    EventHandler<DialogBoxShowingEventArgs> responder = (s, e) =>
                    {
                        var tarefa = e as TaskDialogShowingEventArgs;
                        if (tarefa == null || tarefa.DialogId != Confirmacao) return;
                        pedidos++;
                        texto = tarefa.Message;
                        tarefa.OverrideResult((int)resposta);
                    };
                    ui.Selection.SetElementIds(ids);
                    app.DialogBoxShowing += responder;
                    try
                    {
                        if (resposta == TaskDialogResult.CommandLink1)
                        {
                            Action<string> pararNoPassoDois = passo =>
                            {
                                Exigir(passo != null && passo.StartsWith("Passo 2 de 2"), "A seleção deveria pedir o destino.");
                                passoDois = passo;
                                throw new OperationCanceledException();
                            };
                            selecionar.Invoke(null, new object[] { app, ui, ui.Selection.GetElementIds().ToList(), pararNoPassoDois });
                        }
                        else executar.Invoke(null, new object[] { app });
                        throw new InvalidOperationException("O fluxo iniciou uma prévia inesperada.");
                    }
                    catch (TargetInvocationException ex)
                    {
                        var causa = ex.InnerException;
                        if (resposta == TaskDialogResult.CommandLink2)
                        {
                            Exigir(causa is ArgumentException && causa.Message.Contains(quantidade) && causa.Message.Contains(tubo.Id.ToString()),
                                "O aviso não informou o tubo e a diferença de " + quantidade + ". Mensagem recebida: " + causa.Message);
                            aviso = causa.Message;
                        }
                        else if (!(causa is OperationCanceledException)) throw;
                    }
                    finally { app.DialogBoxShowing -= responder; }
                    Exigir(pedidos == 1, "A confirmação da descarga deveria aparecer exatamente uma vez por execução.");
                    Exigir(resposta != TaskDialogResult.CommandLink1 || passoDois != null, "Ignorar a descarga não retomou o passo de indicação do destino.");
                    Exigir(ui.Selection.GetElementIds().OrderBy(i => i.IntegerValue).SequenceEqual(ids.OrderBy(i => i.IntegerValue)), "O comando alterou a seleção durante o teste.");
                    resultados.Add(new { resposta = resposta.ToString(), dialogo = Confirmacao, texto, pedidos, passoDois, aviso });
                }
            }
            finally
            {
                try { Exigir(grupo.RollBack() == TransactionStatus.RolledBack, "O Revit não confirmou o rollback."); }
                finally { ui.Selection.SetElementIds(anterior); }
            }
        }
        Exigir(doc.IsModified == modificado && new HashSet<ElementId>(anterior).SetEquals(ui.Selection.GetElementIds()), "O estado anterior do documento ou da seleção divergiu.");
        return json.Serialize(new { documento = doc.Title, vista = ui.ActiveGraphicalView.Name, versao = addin.GetName().Version.ToString(),
            mvid = addin.ManifestModule.ModuleVersionId, caso.bacia, caso.descarga, caso.caixa, caso.lavatorio, caso.alimentacao,
            distanciaHorizontalMm = distancia, cotaMinimaMm = centroMinimo, chegadaMaximaMm = chegadaMaxima, faltaMm = falta,
            restaurado = true, resultados });
    }
}
