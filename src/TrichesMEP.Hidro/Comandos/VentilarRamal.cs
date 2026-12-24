using System;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.Shafts;

namespace TrichesMEP.Hidro.Comandos
{
    /// <summary>Clique num tubo de esgoto insere a ventilação (tê girado, joelho de 45° e 15 cm a 1%). Enter vira o lado da
    /// última, outro clique monta a próxima, Esc encerra. Em planta ou em 3D ortográfica.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class VentilarRamal : IExternalCommand
    {
        private const string Instrucao = "Clique no tubo de esgoto para inserir a ventilação. Enter vira o lado da última. " +
            "Tab alterna elementos. Esc encerra.";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                UIApplication aplicacao = commandData.Application;
                UIDocument ui = aplicacao.ActiveUIDocument;
                View vista = ui?.ActiveGraphicalView;
                if (!(vista is ViewPlan) && !(vista is View3D v3 && !v3.IsPerspective))
                {
                    Dialogos.Aviso("Use o Ventilar Ramal em planta ou em vista 3D ortográfica.");
                    return Result.Cancelled;
                }
                // O hook de uma sessão aberta tomaria o Esc em que o EnterNaSelecao transforma o Enter.
                SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false);
                SessaoTracadoRamal.EncerrarSeAtiva();
                SessaoShafts.EncerrarSeAtiva();
                // Com mais de um sistema de ventilação no projeto, o usuário escolhe um, que vale até o Esc.
                var sistemas = MontadorVentilacaoRamal.SistemasDeVentilacao(ui.Document);
                if (sistemas.Length == 0)
                {
                    Dialogos.Aviso("O projeto não tem sistema de ventilação (classificação Vent).");
                    return Result.Cancelled;
                }
                int escolhido = sistemas.Length == 1 ? 0 : JanelaUsoPeca.EscolherOpcao(aplicacao.MainWindowHandle,
                    "A escolha vale até sair do comando.", "Qual sistema de ventilação usar?",
                    sistemas.Select(s => s.Name).ToArray(), "Ventilar Ramal");
                if (escolhido < 0) return Result.Cancelled;
                var sistemaVent = sistemas[escolhido].Id;
                VentilacaoMontada atual = null;
                using (var teclas = new EnterNaSelecao(aplicacao.MainWindowHandle, JanelaDaVista.Area(ui, vista.Id)))
                    while (true)
                    {
                        Reference escolha;
                        teclas.Rearmar();
                        try { escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroDeEsgoto(), Instrucao); }
                        catch (Autodesk.Revit.Exceptions.OperationCanceledException) when (teclas.PediuTroca)
                        {
                            // Enter antes da primeira ventilação não tem o que virar: a seleção só recomeça.
                            if (atual != null) atual = Tentar(() => MontadorVentilacaoRamal.TrocarLado(ui.Document, atual)) ?? atual;
                            continue;
                        }
                        // O gancho do Enter e a projeção do clique valem só para a vista em que o comando abriu.
                        if (ui.ActiveGraphicalView?.Id != vista.Id)
                        {
                            Dialogos.Aviso("A vista mudou. Abra o Ventilar Ramal de novo na vista em que vai trabalhar.");
                            return Result.Succeeded;
                        }
                        var tubo = (Pipe)ui.Document.GetElement(escolha);
                        atual = Tentar(() => MontadorVentilacaoRamal.Montar(ui.Document, tubo, escolha.GlobalPoint, vista, sistemaVent)) ?? atual;
                    }
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Succeeded; }
            catch (Exception ex)
            {
                Log.Erro("Ventilar Ramal: o comando falhou.", ex);
                message = "Ventilar Ramal: " + ex.Message;
                return Result.Failed;
            }
        }

        private static VentilacaoMontada Tentar(Func<VentilacaoMontada> acao)
        {
            try { return acao(); }
            catch (RecusaVentilacao ex)
            {
                Log.Info("Ventilar Ramal: recusado: " + ex.Message);
                Dialogos.Aviso(ex.Message);
                return null;
            }
        }

        private sealed class FiltroDeEsgoto : ISelectionFilter
        {
            public bool AllowElement(Element elemento) => elemento is Pipe tubo &&
                LeituraDeTubo.Sistema(tubo)?.SystemClassification == MEPSystemClassification.Sanitary;
            public bool AllowReference(Reference referencia, XYZ ponto) => false;
        }
    }
}
