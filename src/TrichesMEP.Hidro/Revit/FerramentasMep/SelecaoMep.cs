using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Pedidos de seleção das Ferramentas MEP, sempre pelo <see cref="FiltroMep"/>.</summary>
    internal static class SelecaoMep
    {
        /// <summary>Um elemento clicado. Esc lança Autodesk.Revit.Exceptions.OperationCanceledException.</summary>
        internal static Element Pedir(UIDocument ui, string pedido) =>
            ui.Document.GetElement(ui.Selection.PickObject(ObjectType.Element, new FiltroMep(ui.Document), pedido));

        /// <summary>Vários elementos, até Concluir. Esc lança Autodesk.Revit.Exceptions.OperationCanceledException.</summary>
        internal static IReadOnlyList<Element> PedirVarios(UIDocument ui, string pedido) => ui.Selection
            .PickObjects(ObjectType.Element, new FiltroMep(ui.Document), pedido).Select(ui.Document.GetElement).ToList();

        /// <summary>A seleção atual, sem os elementos que o filtro recusa.</summary>
        internal static IReadOnlyList<Element> PreSelecao(UIDocument ui)
        {
            var filtro = new FiltroMep(ui.Document);
            return ui.Selection.GetElementIds().Select(ui.Document.GetElement).Where(filtro.AllowElement).ToList();
        }
    }
}
