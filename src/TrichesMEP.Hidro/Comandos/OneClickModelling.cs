using System;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Comandos
{
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class OneClickModelling : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                return Executar(commandData.Application);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (System.OperationCanceledException) { return Result.Cancelled; }
            catch (ArgumentException ex)
            {
                Dialogos.Aviso(ex.Message);
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                Log.Erro("One Click Modelling: falha ao gerar a prévia.", ex);
                message = "One Click Modelling: " + ex.Message;
                return Result.Failed;
            }
        }

        public static Result Executar(UIApplication app)
        {
            UIDocument ui = app.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument)
                throw new ArgumentException("Abra um projeto para selecionar as peças.");
            SessaoImplantacao.Atual?.Dispose();

            var ids = ui.Selection.GetElementIds();
            if (ids.Count < 2)
            {
                var iniciais = ids.Select(ui.Document.GetElement).Where(ColetorPecasSanitarias.AceitaCategoria)
                    .Select(e => new Reference(e)).ToList();
                ids = ui.Selection.PickObjects(ObjectType.Element, new Filtro(),
                    "Selecione duas ou mais peças hidrossanitárias e clique em Concluir.", iniciais)
                    .Select(r => r.ElementId).ToList();
            }
            var selecao = ColetorPecasSanitarias.LerSelecaoComBocas(ui.Document, ids,
                (nome, opcoes) => JanelaUsoPeca.Escolher(app.MainWindowHandle, nome, opcoes),
                (nome, bocas) => JanelaUsoPeca.EscolherBoca(app.MainWindowHandle, nome, bocas));
            SessaoImplantacao.Iniciar(app, DestinosVentilacao.NoModelo(ui.Document, selecao.Descargas, selecao.Contexto));
            return Result.Succeeded;
        }

        private sealed class Filtro : ISelectionFilter
        {
            public bool AllowElement(Element e) => ColetorPecasSanitarias.AceitaCategoria(e);
            public bool AllowReference(Reference reference, XYZ position) => false;
        }
    }
}
