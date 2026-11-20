using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Comandos
{
    [Transaction(TransactionMode.Manual)]
    public sealed class TracarRamal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                UIApplication aplicacao = commandData.Application;
                if (SessaoTracadoRamal.MostrarSeAtiva()) return Result.Succeeded;
                SessaoTracadoRamal.ExigirPlanta(aplicacao);
                UIDocument ui = aplicacao.ActiveUIDocument;
                // Ponta recusada não encerra o comando: o motivo aparece e a escolha se repete, até acertar ou Esc.
                while (true)
                {
                    Reference escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroDeTubos(),
                        "Clique perto da ponta livre do tubo sanitário que será a origem. Esc sai.");
                    try
                    {
                        var tubo = (Pipe)ui.Document.GetElement(escolha);
                        Connector origem = MontadorRamal.EscolherOrigem(tubo, escolha.GlobalPoint);
                        double? declividade = JanelaDeclividadeRamal.Informar(aplicacao.MainWindowHandle, MontadorRamal.DnMm(origem));
                        if (!declividade.HasValue) return Result.Cancelled;
                        SessaoTracadoRamal.Iniciar(aplicacao, tubo.Id, origem.Id, declividade.Value);
                        return Result.Succeeded;
                    }
                    catch (InvalidOperationException ex)
                    {
                        Log.Info("Traçar Ramal: o traçado não abriu: " + ex.Message);
                        Dialogos.Aviso(ex.Message);
                    }
                }
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                Log.Erro("Traçar Ramal: o comando falhou.", ex);
                message = "Traçar Ramal: " + ex.Message;
                return Result.Failed;
            }
        }
    }
}
