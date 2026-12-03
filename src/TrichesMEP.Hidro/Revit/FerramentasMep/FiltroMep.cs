using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Aceita só elementos do documento ativo com conector de tubulação: parede, piso e afins ficam de fora.</summary>
    internal sealed class FiltroMep : ISelectionFilter
    {
        private readonly Document _documento;
        private readonly bool _incluirAdaptativas;

        internal FiltroMep(Document documento, bool incluirAdaptativas = false)
        { _documento = documento; _incluirAdaptativas = incluirAdaptativas; }

        public bool AllowElement(Element elemento) => elemento != null && elemento.Document.Equals(_documento)
            && (ConectoresRevit.Pontas(elemento).Any() || (_incluirAdaptativas && MangueiraAdaptativa.Identificar(elemento) != null));

        public bool AllowReference(Reference referencia, XYZ ponto) => false;
    }
}
