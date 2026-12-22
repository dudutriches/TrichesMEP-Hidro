using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class FluxoAlinharRamal
    {
        internal static void Aplicar(Pipe principal, XYZ cliquePrincipal, Pipe ramal, XYZ cliqueRamal, bool comDeclividade)
        {
            var local = (LocationCurve)ramal.Location;
            Curve eixo = ((LocationCurve)principal.Location).Curve;
            XYZ p0 = eixo.GetEndPoint(0), p1 = eixo.GetEndPoint(1);
            XYZ r0 = local.Curve.GetEndPoint(0), r1 = local.Curve.GetEndPoint(1);
            var plano = EncontroDeRamais.Calcular(p0.EmMm(), p1.EmMm(), r0.EmMm(), r1.EmMm(),
                cliquePrincipal.EmMm(), cliqueRamal.EmMm(), comDeclividade, somenteAlinhar: true);
            XYZ inicio = plano.Ramal0.EmPes(), fim = plano.Ramal1.EmPes();
            const double tolerancia = Medida.Epsilon / Medida.MmPorPe;
            if (inicio.DistanceTo(r0) <= tolerancia && fim.DistanceTo(r1) <= tolerancia) return;
            if (ramal.Pinned) throw new InvalidOperationException("O ramal está fixado. Desafixe-o antes de alinhar.");

            var ligacoesPrincipal = new LigacoesProtegidasDoTubo(principal);
            // Como no plugin de referência, a ponta já ligada anda com o ramal e o Revit leva o vizinho junto.
            var ligacoesRamal = new LigacoesProtegidasDoTubo(ramal, acompanhar: true);
            local.Curve = Line.CreateBound(inicio, fim);
            ramal.Document.Regenerate();
            Curve ramalFinal = local.Curve, principalFinal = ((LocationCurve)principal.Location).Curve;
            if (ramalFinal.GetEndPoint(0).DistanceTo(inicio) > tolerancia || ramalFinal.GetEndPoint(1).DistanceTo(fim) > tolerancia ||
                principalFinal.GetEndPoint(0).DistanceTo(p0) > tolerancia || principalFinal.GetEndPoint(1).DistanceTo(p1) > tolerancia)
                throw new InvalidOperationException("As restrições do modelo impediram o alinhamento do ramal mantendo o principal no lugar.");
            ligacoesPrincipal.Conferir(tolerancia);
            ligacoesRamal.Conferir(TracadoRamal.ToleranciaDeLigacaoMm / Medida.MmPorPe);
        }
    }
}
