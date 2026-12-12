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
        private const string Titulo = "Criar Inspeção Horizontal";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, Titulo, Executar);

        private static void Executar(UIDocument ui)
        {
            var coletor = FluxoRamal.PedirPonto(ui, "Selecione o coletor, no lado da saída que deseja manter.", null);
            var ramal = FluxoRamal.PedirPonto(ui, "Selecione o ramal perpendicular, no lado que deseja manter.", coletor.Tubo.Id);
            int idColetor = coletor.Tubo.Id.IntegerValue;
            int idRamal = ramal.Tubo.Id.IntegerValue;
            FluxoInspecao.AplicarSelecaoHorizontalComElevacao(coletor.Tubo, coletor.Ponto, ramal.Tubo, ramal.Ponto,
                EscolherComprimento, (subidaMm, alcance) =>
                    DialogoElevacaoRamal.Confirmar(Titulo, idColetor, idRamal, subidaMm, alcance, CriarDialogo));

            double EscolherComprimento(double minimo, bool substituir)
            {
                if (!JanelaInspecao.EscolherHorizontal(ui.Application.MainWindowHandle, minimo, substituir, out double comprimento))
                    throw new OperationCanceledException();
                return comprimento;
            }
        }

        private static TaskDialog CriarDialogo(double subidaMm, string alcance) =>
            DialogoElevacaoRamal.Criar(subidaMm, alcance, inspecaoHorizontal: true);
    }
}
