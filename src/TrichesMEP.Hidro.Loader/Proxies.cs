using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace TrichesMEP.Hidro.Loader
{
    public sealed class DisponivelSempre : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories) => true;
    }

    [Transaction(TransactionMode.ReadOnly)]
    public sealed class Cmd_Tutorial : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("Tutorial"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_EstudosPreliminares : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("EstudosPreliminares"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_AnalisarShafts : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("AnalisarShafts"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_DiagnosticoRede : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("DiagnosticoRede"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_TracarRamal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("TracarRamal"), commandData, ref message, elements);
        }
    }

    // Manual: o ensaio da primeira alternativa abre transação temporária ainda dentro do Execute.
    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_OneClickModelling : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("OneClickModelling"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_VentilarRamal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("VentilarRamal"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_ConectarPrumada : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("ConectarPrumada"), commandData, ref message, elements);
        }
    }

    // Itens da lista Ferramentas MEP: todos têm proxy, para instalar o loader uma vez só.
    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_ConectarElementos : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("ConectarElementos"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_ConectarCadeia : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("ConectarCadeia"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_ConectarAlinhar : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("ConectarAlinhar"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_ConectarAlinharCadeia : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("ConectarAlinharCadeia"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_Desconectar : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("Desconectar"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_DesconectarTudo : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("DesconectarTudo"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_Te : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("Te"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_TeDeclividade : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("TeDeclividade"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_ComandoJuncaoOrtogonal45 : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("ComandoJuncaoOrtogonal45"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_CriarInspecao : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("CriarInspecao"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_CriarInspecaoHorizontal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("CriarInspecaoHorizontal"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_AlinharRamal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("AlinharRamal"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_AlinharRamalDeclividade : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("AlinharRamalDeclividade"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_ApararRamal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("ApararRamal"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_ApararRamalDeclividade : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("ApararRamalDeclividade"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_RecalcularDeclividade : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("RecalcularDeclividade"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_Alinhar3D : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("Alinhar3D"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_GirarLivre : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("GirarLivre"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_Girar45 : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("Girar45"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_Girar90 : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("Girar90"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_Girar180 : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("Girar180"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_CotoveloCima : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("CotoveloCima"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_CotoveloBaixo : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("CotoveloBaixo"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_CotoveloEsquerda : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("CotoveloEsquerda"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_CotoveloDireita : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("CotoveloDireita"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_Extensao : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("Extensao"), commandData, ref message, elements);
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_ApagarSistema : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("ApagarSistema"), commandData, ref message, elements);
        }
    }
}
