using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Gira a conexão 180° em torno da ponta ligada.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class Girar180 : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Girar 180°", ui => FluxoGirar.Executar(ui, 180));
    }
}
