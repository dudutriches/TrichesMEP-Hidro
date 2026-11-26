using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    [Transaction(TransactionMode.Manual)]
    public sealed class ApagarSistema : IExternalCommand
    {
        public Result Execute(ExternalCommandData dados, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(dados, "Apagar sistema", FluxoApagarSistema.Executar);
    }
}
