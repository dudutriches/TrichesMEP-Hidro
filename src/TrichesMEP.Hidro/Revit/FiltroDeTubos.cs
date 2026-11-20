using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI.Selection;

namespace TrichesMEP.Hidro.Revit
{
    /// <summary>Restringe a tubos a escolha de um elemento na vista.</summary>
    internal sealed class FiltroDeTubos : ISelectionFilter
    {
        public bool AllowElement(Element elemento) => elemento is Pipe;
        public bool AllowReference(Reference referencia, XYZ ponto) => false;
    }
}
