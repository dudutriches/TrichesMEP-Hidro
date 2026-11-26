using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    [Transaction(TransactionMode.Manual)]
    public sealed class CotoveloDireita : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Cotovelo para a direita", ui => FluxoCotovelo.Executar(ui, SentidoCotovelo.Direita));
    }
}
