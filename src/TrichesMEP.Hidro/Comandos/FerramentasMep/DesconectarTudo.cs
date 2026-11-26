using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Desliga todas as ligações entre os elementos selecionados, sem mexer na geometria.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class DesconectarTudo : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Desconectar tudo", ui => FluxoConectar.DesconectarTudo(ui));
    }
}
