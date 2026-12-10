using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Revit.FerramentasMep;

namespace TrichesMEP.Hidro.Comandos.FerramentasMep
{
    [Transaction(TransactionMode.Manual)]
    public sealed class ComandoJuncaoOrtogonal45 : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements) =>
            ExecucaoDeFerramenta.Executar(commandData, "Junção ortogonal a 45°", ui =>
            {
                var principal = FluxoRamal.Pedir(ui, "Selecione o coletor. Se estiver nivelado, clique no lado da saída.",
                    null, escolherLado: false);
                var ramal = FluxoRamal.Pedir(ui, "Selecione o ramal, no lado que deseja manter.",
                    principal.Tubo.Id, escolherLado: false);
                FluxoJuncaoOrtogonal.Aplicar(principal.Tubo, principal.Ponto, ramal.Tubo, ramal.Ponto);
            });
    }
}
