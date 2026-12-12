using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    [Transaction(TransactionMode.Manual)]
    public sealed class ComandoJuncaoOrtogonal45 : IExternalCommand
    {
        private const string Titulo = "Junção ortogonal a 45°";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, Titulo, Executar);

        internal static void Executar(UIDocument ui)
        {
            var principal = FluxoRamal.PedirPonto(ui, "Selecione o coletor. Se estiver nivelado, clique no lado da saída.", null);
            var ramal = FluxoRamal.PedirPonto(ui, "Selecione o ramal, no lado que deseja manter.", principal.Tubo.Id);
            int idColetor = principal.Tubo.Id.IntegerValue;
            int idRamal = ramal.Tubo.Id.IntegerValue;
            FluxoJuncaoOrtogonal.AplicarComElevacao(principal.Tubo, principal.Ponto, ramal.Tubo, ramal.Ponto,
                (subidaMm, alcance) =>
                    DialogoElevacaoRamal.Confirmar(Titulo, idColetor, idRamal, subidaMm, alcance, CriarDialogo));
        }

        private static TaskDialog CriarDialogo(double subidaMm, string alcance) =>
            DialogoElevacaoRamal.Criar(subidaMm, alcance, inspecaoHorizontal: false);
    }
}
