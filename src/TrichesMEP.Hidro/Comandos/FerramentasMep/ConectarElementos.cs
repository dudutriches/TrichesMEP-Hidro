using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Leva o conector do elemento móvel até o do fixo e liga os dois.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ConectarElementos : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Conectar", ui => FluxoConectar.Executar(ui, alinhar: false, ligar: true));
    }
}
