using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Liga os elementos selecionados um a um ao fixo, só por translação.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ConectarCadeia : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Conectar em cadeia", ui => FluxoConectar.Cadeia(ui, alinhar: false));
    }
}
