using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Passagem dos conectores de tubulação do Revit para o Core das Ferramentas MEP.</summary>
    internal static class ConectoresRevit
    {
        /// <summary>Pontas (End) de tubulação de um MEPCurve ou de uma família MEP; vazio quando o elemento não tem.</summary>
        internal static IReadOnlyList<ConectorMep> Ler(Element e) => Pontas(e).Select(c => Representar(c, c.Id)).ToList();

        internal static ConectorMep Representar(Connector c, int id) => new ConectorMep(id, c.Origin.EmMm(),
            c.CoordinateSystem.BasisZ.SemUnidade(), c.Shape == ConnectorProfileType.Round ? MontadorRamal.DnMm(c) : 0,
            c.IsConnected, c.Domain.ToString(), c.Shape.ToString());

        internal static Connector DoRevit(Element e, int id) => Gerente(e)?.Lookup(id);

        internal static IEnumerable<Connector> Pontas(Element e) => Gerente(e)?.Connectors.Cast<Connector>()
            .Where(c => c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping) ?? Enumerable.Empty<Connector>();

        private static ConnectorManager Gerente(Element e) =>
            e is MEPCurve curva ? curva.ConnectorManager : (e as FamilyInstance)?.MEPModel?.ConnectorManager;
    }
}
