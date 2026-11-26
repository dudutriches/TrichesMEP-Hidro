using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    /// <summary>Pede o ângulo e o sentido numa janela e gira a conexão em torno da ponta ligada.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class GirarLivre : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Girar livre", ui =>
            {
                if (!JanelaGiroDeConexao.Escolher(ui.Application.MainWindowHandle, out double graus)) throw new OperationCanceledException();
                FluxoGirar.Executar(ui, graus);
            });
    }
}
