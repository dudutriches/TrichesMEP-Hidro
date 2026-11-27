using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.FerramentasMep;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    [Transaction(TransactionMode.Manual)]
    public sealed class RecalcularDeclividade : IExternalCommand
    {
        public Result Execute(ExternalCommandData dados, ref string mensagem, ElementSet elementos) =>
            ExecucaoDeFerramenta.Executar(dados, "Recalcular Declividade", Executar);

        private static void Executar(UIDocument ui)
        {
            var doc = ui.Document;
            var ids = ui.Selection.GetElementIds();
            if (ids.Count == 0)
                ids = SelecaoMep.PedirVarios(ui, new FiltroSelecao(), "Selecione os tubos e conexões até as pontas livres e conclua")
                    .Select(e => e.Id).ToArray();
            if (!ids.Any(id => doc.GetElement(id) is Pipe))
                throw new InvalidOperationException("Inclua na seleção o tubo principal com a ponta de saída livre.");
            var filtro = new FiltroSaida(ids);
            const string pedido = "Clique no tubo principal perto da ponta de saída que vai ficar fixa";
            Log.Info("pedido: " + pedido);
            var referencia = ui.Selection.PickObject(ObjectType.PointOnElement, filtro, pedido);
            var tubo = (Pipe)doc.GetElement(referencia);
            var pontas = ConectoresRevit.Ler(tubo);
            if (pontas.Count != 2 || referencia.GlobalPoint == null)
                throw new InvalidOperationException("O Revit não encontrou as duas pontas do tubo selecionado.");
            XYZ clique = referencia.GlobalPoint;
            var vista = ui.ActiveView;
            XYZ raio = vista is View3D v && v.IsPerspective ? clique - v.GetOrientation().EyePosition : vista.ViewDirection;
            int porta = CotoveloMep.EscolherPonta(pontas[0], pontas[1], clique.EmMm(), raio.SemUnidade());
            var plano = new FluxoRecalcularDeclividade(doc, ids, tubo.Id, porta);
            if (!JanelaRecalcularDeclividade.Escolher(ui.Application.MainWindowHandle, tubo.Diameter * Medida.MmPorPe,
                plano.CotasDasPontas, out double percentual)) throw new OperationCanceledException();
            plano.Aplicar(percentual);
        }

        private sealed class FiltroSelecao : ISelectionFilter
        {
            public bool AllowElement(Element elemento) => FluxoRecalcularDeclividade.Permite(elemento);
            public bool AllowReference(Reference referencia, XYZ ponto) => false;
        }

        private sealed class FiltroSaida : ISelectionFilter
        {
            private readonly HashSet<ElementId> _ids;

            internal FiltroSaida(ICollection<ElementId> ids) => _ids = new HashSet<ElementId>(ids);

            public bool AllowElement(Element elemento) => elemento is Pipe && _ids.Contains(elemento.Id);
            public bool AllowReference(Reference referencia, XYZ ponto) => _ids.Contains(referencia.ElementId);
        }
    }
}
