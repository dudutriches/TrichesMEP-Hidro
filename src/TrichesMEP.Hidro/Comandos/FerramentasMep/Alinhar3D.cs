using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Gira o elemento móvel até o conector dele ficar de frente para o do fixo e leva até o fixo, sem ligar.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class Alinhar3D : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Conexao(commandData, OperacaoDeConexao.Alinhar3D);
    }
}
