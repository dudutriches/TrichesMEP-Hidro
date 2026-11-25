using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace TrichesMEP.Hidro.Loader
{
    [Transaction(TransactionMode.Manual)]
    public sealed class Cmd_EstudosPreliminares : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            return Encaminhador.Executar(App.Comando("EstudosPreliminares"), commandData, ref message, elements);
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
}
