using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>A faixa livre em frente a uma porta, a uma janela ou a um vidro de box.</summary>
    internal static class FrenteDeVao
    {
        /// <summary>O retângulo do vão, alinhado ao lado maior e estendido para os dois lados só na perpendicular a ele.</summary>
        /// <param name="recuoMm">O que sai de cada ponta da largura. No vão estreito, sai só um terço dela.</param>
        internal static RegiaoEmPlanta De(IReadOnlyList<Ponto> contorno, double recuoMm)
        {
            List<Ponto> cantos = FaceDeApoio.Cantos(contorno);
            var (origem, aoLongo) = GeradorDeCandidatos.LadoMaior(cantos);
            Ponto atravessado = LocalDeShaft.Frente(aoLongo);
            var noLado = cantos.Select(p => Dot(Vetor(origem, p), aoLongo)).ToList();
            var naFrente = cantos.Select(p => Dot(Vetor(origem, p), atravessado)).ToList();
            double daPontaMm = Math.Min(recuoMm, (noLado.Max() - noLado.Min()) / 3);
            double deMm = noLado.Min() + daPontaMm, ateMm = noLado.Max() - daPontaMm;
            double atrasMm = naFrente.Min() - GeradorDeCandidatos.FrenteDoVaoMm;
            double adianteMm = naFrente.Max() + GeradorDeCandidatos.FrenteDoVaoMm;
            Ponto Em(double ladoMm, double frenteMm) => Somar(Somar(origem, aoLongo, ladoMm), atravessado, frenteMm);
            return new RegiaoEmPlanta(new[] { Em(deMm, atrasMm), Em(ateMm, atrasMm), Em(ateMm, adianteMm), Em(deMm, adianteMm) });
        }
    }
}
