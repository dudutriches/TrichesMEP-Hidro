using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;

namespace TrichesMEP.Hidro.Revit
{
    internal static class LeituraDeTubo
    {
        internal static PipingSystemType Sistema(Pipe tubo)
        {
            ElementId id = tubo.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId();
            return id == null || id == ElementId.InvalidElementId ? null : tubo.Document.GetElement(id) as PipingSystemType;
        }

        internal static Connector[] Pontas(Pipe tubo) => tubo.ConnectorManager.Connectors.Cast<Connector>()
            .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End).ToArray();
    }
}
