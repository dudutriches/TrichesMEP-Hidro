using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Item da lista Ferramentas MEP que ainda não chegou: só avisa.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class EmBreve : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Dialogos.Aviso("Esta ferramenta chega numa próxima versão do Hidro.");
            return Result.Cancelled;
        }
    }
}
