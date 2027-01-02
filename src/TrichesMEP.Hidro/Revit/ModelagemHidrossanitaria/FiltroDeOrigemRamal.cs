using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI.Selection;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class FiltroDeOrigemRamal : ISelectionFilter
    {
        public bool AllowElement(Element elemento) => elemento is Pipe ||
            elemento is FamilyInstance peca && MontadorRamal.PecaElegivel(peca);

        public bool AllowReference(Reference referencia, XYZ ponto) => false;
    }
}
