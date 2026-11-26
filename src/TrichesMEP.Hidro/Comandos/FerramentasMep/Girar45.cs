using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Gira a conexão 45° no sentido anti-horário da vista ativa, em torno da ponta ligada.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class Girar45 : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Girar 45°", ui => FluxoGirar.Executar(ui, 45));
    }
}
