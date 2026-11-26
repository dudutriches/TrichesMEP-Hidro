using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Aceita só elementos do documento ativo com conector de tubulação: parede, piso e afins ficam de fora.</summary>
    internal sealed class FiltroMep : ISelectionFilter
    {
        private readonly Document _documento;

        internal FiltroMep(Document documento) { _documento = documento; }

        public bool AllowElement(Element elemento) => elemento != null && elemento.Document.Equals(_documento)
            && ConectoresRevit.Ler(elemento).Count > 0;

        public bool AllowReference(Reference referencia, XYZ ponto) => false;
    }
}
