using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Gira o elemento móvel até o conector dele ficar de frente para o do fixo, leva até o fixo e liga.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ConectarAlinhar : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Conectar e alinhar", ui => FluxoConectar.Executar(ui, alinhar: true, ligar: true));
    }
}
