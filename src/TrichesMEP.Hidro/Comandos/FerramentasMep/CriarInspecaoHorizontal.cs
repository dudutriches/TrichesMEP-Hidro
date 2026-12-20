using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    [Transaction(TransactionMode.Manual)]
    public sealed class CriarInspecaoHorizontal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Criar Inspeção Horizontal", Executar);

        private static void Executar(UIDocument ui)
        {
            var coletor = SelecaoMep.PedirPontoNoTrecho(ui, "Selecione o coletor, no lado da saída que deseja manter.", null);
            var ramal = SelecaoMep.PedirPontoNoTrecho(ui, "Selecione o ramal perpendicular, no lado que deseja manter.", coletor.Tubo.Id);
            FluxoInspecao.AplicarSelecaoHorizontal(coletor.Tubo, coletor.Ponto, ramal.Tubo, ramal.Ponto, (minimo, substituir) =>
            {
                if (!JanelaInspecao.EscolherHorizontal(ui.Application.MainWindowHandle, minimo, substituir, out double comprimento))
                    throw new OperationCanceledException();
                return comprimento;
            });
        }
    }
}
