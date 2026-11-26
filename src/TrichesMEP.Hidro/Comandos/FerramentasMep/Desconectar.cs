using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Desliga dois elementos escolhidos um a um, sem mexer na geometria.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class Desconectar : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Desconectar", ui => FluxoConectar.Desconectar(ui));
    }
}
