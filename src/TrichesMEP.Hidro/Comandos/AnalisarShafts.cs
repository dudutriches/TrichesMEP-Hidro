using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Comandos.FerramentasMep;
using TrichesMEP.Hidro.Revit.Shafts;

namespace TrichesMEP.Hidro.Comandos
{
    /// <summary>Abre a janela do Analisar Shafts ao lado da planta. Com ela aberta, só a traz para a frente.</summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class AnalisarShafts : IExternalCommand
    {
        public Result Execute(ExternalCommandData dados, ref string message, ElementSet elements)
        {
            if (SessaoShafts.MostrarSeAtiva()) return Result.Succeeded; // a moldura fecharia a sessão, com as escolhas dentro
            return ExecucaoDeFerramenta.Executar(dados, "Analisar Shafts", ui => SessaoShafts.Iniciar(dados.Application));
        }
    }
}
