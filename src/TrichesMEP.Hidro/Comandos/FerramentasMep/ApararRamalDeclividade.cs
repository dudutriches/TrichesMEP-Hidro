using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    [Transaction(TransactionMode.Manual)]
    public sealed class ApararRamalDeclividade : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Ramal(commandData, OperacaoDeRamal.Aparar, comDeclividade: true);
    }
}
