using System;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Diagnostico;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.Shafts;

namespace TrichesMEP.Hidro.Comandos
{
    /// <summary>Lê a rede física no documento ativo; não abre transações nem altera a seleção.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class DiagnosticoRede : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                UIDocument ui = commandData.Application.ActiveUIDocument;
                Document doc = ui?.Document;
                if (doc == null || doc.IsFamilyDocument)
                {
                    Dialogos.Aviso("Abra um projeto e selecione um ou mais tubos rígidos para iniciar o diagnóstico.");
                    return Result.Cancelled;
                }
                // O hook de uma sessão aberta tomaria o Esc da seleção abaixo.
                SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false);
                SessaoTracadoRamal.EncerrarSeAtiva();
                SessaoShafts.EncerrarSeAtiva();

                // GetReferences preserva também vínculos/subelementos da pré-seleção.
                var referencias = ui.Selection.GetReferences();
                if (referencias.Count == 0)
                    referencias = ui.Selection.PickObjects(ObjectType.Element, new FiltroDeTubos(),
                        "Escolha os tubos de partida. A rede conectada deste projeto será lida; confirme em Concluir.");
                if (referencias.Count == 0 || referencias.Any(r => r == null
                    || r.LinkedElementId != ElementId.InvalidElementId || !(doc.GetElement(r.ElementId) is Pipe)))
                {
                    Dialogos.Aviso("Selecione somente tubos rígidos do projeto atual. Vínculos e outros elementos não são pontos de partida.");
                    return Result.Cancelled;
                }

                var ids = referencias.Select(r => r.ElementId).Distinct().ToList();

                ResultadoDiagnostico resultado;
                using (var progresso = new ProgressoOperacao("TrichesMEP Hidro — Diagnóstico de rede"))
                {
                    int lidos = 0;
                    resultado = AnalisadorRede.Analisar(ids.Select(id => id.IntegerValue), id =>
                    {
                        progresso.Informar("Lendo elemento " + id + " · " + (++lidos) + " elementos");
                        return ColetorRede.Ler(doc, id);
                    }, cancelamento: progresso.Token);
                }

                var identidade = IdentidadeModelo.Criar(doc.IsModelInCloud ? "" : doc.PathName,
                    doc.ProjectInformation?.UniqueId, doc.IsDetached);
                var repositorio = new RepositorioPremissas(System.IO.Path.Combine(Caminhos.Padrao().PastaConfig, "Premissas"));
                var janela = new JanelaDiagnostico(doc.Title, resultado, identidade, repositorio);
                if (commandData.Application.MainWindowHandle != IntPtr.Zero)
                    new WindowInteropHelper(janela).Owner = commandData.Application.MainWindowHandle;
                janela.ShowDialog();
                Log.Info("Diagnóstico de rede: " + resultado.Componentes.Count + " elementos · "
                    + (resultado.Parcial ? "parcial" : "concluído no escopo") + ". Nenhum elemento alterado.");
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (System.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                Log.Erro("Erro no diagnóstico de rede.", ex);
                Dialogos.Erro(Dialogos.TituloPadrao,
                    "Não foi possível concluir o diagnóstico: " + ex.Message.TrimEnd('.') + ". Nenhum elemento foi alterado.");
                return Result.Failed;
            }
        }
    }
}
