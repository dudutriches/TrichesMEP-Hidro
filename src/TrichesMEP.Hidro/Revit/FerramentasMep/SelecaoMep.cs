using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Pedidos de seleção das Ferramentas MEP. Cada pedido grava "pedido: &lt;texto&gt;" no log, que a bancada de
    /// testes usa para saber quando clicar; não mude o formato.</summary>
    internal static class SelecaoMep
    {
        /// <summary>Um elemento clicado, pelo <see cref="FiltroMep"/>. Esc lança Autodesk.Revit.Exceptions.OperationCanceledException.</summary>
        internal static Element Pedir(UIDocument ui, string pedido) => Pedir(ui, new FiltroMep(ui.Document), pedido);

        /// <summary>Um elemento clicado, pelo filtro dado. Esc lança Autodesk.Revit.Exceptions.OperationCanceledException.</summary>
        internal static Element Pedir(UIDocument ui, ISelectionFilter filtro, string pedido)
        {
            Log.Info("pedido: " + pedido);
            return ui.Document.GetElement(ui.Selection.PickObject(ObjectType.Element, filtro, pedido));
        }

        /// <summary>Vários elementos, até Concluir. Esc lança Autodesk.Revit.Exceptions.OperationCanceledException.</summary>
        internal static IReadOnlyList<Element> PedirVarios(UIDocument ui, string pedido)
            => PedirVarios(ui, new FiltroMep(ui.Document), pedido);

        internal static IReadOnlyList<Element> PedirVarios(UIDocument ui, ISelectionFilter filtro, string pedido)
        {
            Log.Info("pedido: " + pedido);
            return ui.Selection.PickObjects(ObjectType.Element, filtro, pedido).Select(ui.Document.GetElement).ToList();
        }

        /// <summary>A seleção atual, sem os elementos que o filtro recusa.</summary>
        internal static IReadOnlyList<Element> PreSelecao(UIDocument ui, ISelectionFilter filtro = null)
        {
            filtro = filtro ?? new FiltroMep(ui.Document);
            return ui.Selection.GetElementIds().Select(ui.Document.GetElement).Where(filtro.AllowElement).ToList();
        }
    }
}
