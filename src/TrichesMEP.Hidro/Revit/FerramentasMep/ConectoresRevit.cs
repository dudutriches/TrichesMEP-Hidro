using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.FerramentasMep;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Passagem dos conectores de tubulação do Revit para o Core das Ferramentas MEP.</summary>
    internal static class ConectoresRevit
    {
        /// <summary>Pontas (End) de tubulação de um MEPCurve ou de uma família MEP; vazio quando o elemento não tem.</summary>
        internal static IReadOnlyList<ConectorMep> Ler(Element e) => Pontas(e).Select(c => Representar(c, c.Id)).ToList();

        internal static ConectorMep Representar(Connector c, int id) => new ConectorMep(id, c.Origin.EmMm(),
            c.CoordinateSystem.BasisZ.SemUnidade(), c.Shape == ConnectorProfileType.Round ? Unidades.DnMm(c) : 0,
            c.IsConnected, c.Domain.ToString(), c.Shape.ToString());

        internal static ParDeConectores EscolherPar(IReadOnlyList<ConectorMep> fixos, IReadOnlyList<ConectorMep> moveis, bool exigirOpostos)
        {
            var escolha = EscolhaDePar.Escolher(fixos, moveis, EscolhaDePar.ToleranciaDoConectarGraus, exigirOpostos);
            return escolha.Par ?? throw new InvalidOperationException(Texto(escolha.Motivo, fixos, moveis));
        }

        private static string Texto(MotivoSemPar motivo, IReadOnlyList<ConectorMep> fixos, IReadOnlyList<ConectorMep> moveis) =>
            motivo == MotivoSemPar.MauAlinhamento ? "Os conectores não estão alinhados. Use Conectar e alinhar." :
            motivo == MotivoSemPar.DominioOuFormaDiferente ? "Os elementos têm conectores de tipos diferentes." :
            fixos.Any(c => !c.Ligado) ? "O elemento móvel não tem conector livre para ligar." :
            moveis.Any(c => !c.Ligado) ? "O elemento fixo não tem conector livre para ligar." :
            "Nenhum dos dois elementos tem conector livre para ligar.";

        internal static bool AlinhadosParaLigacao(Connector a, Connector b) =>
            a.Origin.DistanceTo(b.Origin) <= ToleranciaMep.PosicaoPes &&
            a.CoordinateSystem.BasisZ.AngleTo(b.CoordinateSystem.BasisZ.Negate()) <= ToleranciaMep.OrientacaoRad;

        internal static Connector DoRevit(Element e, int id) => Gerente(e)?.Lookup(id);

        internal static IEnumerable<Connector> Pontas(Element e) => Gerente(e)?.Connectors.Cast<Connector>()
            .Where(c => c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping) ?? Enumerable.Empty<Connector>();

        private static ConnectorManager Gerente(Element e) =>
            e is MEPCurve curva ? curva.ConnectorManager : (e as FamilyInstance)?.MEPModel?.ConnectorManager;
    }
}
