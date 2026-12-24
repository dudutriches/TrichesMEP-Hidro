using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;
using static TrichesMEP.Hidro.Core.Shafts.ContornosEmPlanta;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O vão da porta ou janela numa parede: ao longo dela, a extensão das partes com o meio na espessura; atravessado,
    /// a própria espessura. A folha aberta e a guarnição ficam fora.</summary>
    internal static class VaoNaParede
    {
        private const double EspessuraMaximaMm = 600;
        // A parede cortada acaba onde a porta começa.
        private const double EncostoMm = 50;

        /// <summary>O vão e quanto do elemento a parede pega, na soma das extensões das partes. Região nula quando ela não é a
        /// parede do elemento.</summary>
        internal static (RegiaoEmPlanta Regiao, double SomaDasPartesMm) Medir(IReadOnlyList<IReadOnlyList<Ponto>> partes,
            RegiaoEmPlanta parede)
        {
            Ponto direcao = DirecaoDoMaiorLado(parede.Contorno), perpendicular = Perpendicular(direcao);
            var daParede = Extensao(parede.Contorno, direcao);
            var espessura = Extensao(parede.Contorno, perpendicular);
            // Em L, em U ou em curva, a largura do contorno não é a espessura.
            if (Medida.SemRuido(TamanhoMm(espessura)) > EspessuraMaximaMm) return default;

            bool NaEspessura(IReadOnlyList<Ponto> parte)
            {
                var (deMm, ateMm) = Extensao(parte, perpendicular);
                double meioMm = (deMm + ateMm) / 2;
                return meioMm >= espessura.DeMm - Medida.Epsilon && meioMm <= espessura.AteMm + Medida.Epsilon;
            }
            var naParede = partes.Where(NaEspessura).Select(parte => Extensao(parte, direcao)).ToList();
            if (naParede.Count == 0) return default;
            var doVao = (DeMm: naParede.Min(parte => parte.DeMm), AteMm: naParede.Max(parte => parte.AteMm));
            double folgaMm = Math.Max(doVao.DeMm - daParede.AteMm, daParede.DeMm - doVao.AteMm);
            if (Medida.SemRuido(folgaMm) > EncostoMm) return default;
            return (Retangulo(direcao, doVao, espessura), naParede.Sum(TamanhoMm));
        }

        private static Ponto DirecaoDoMaiorLado(IReadOnlyList<Ponto> contorno)
        {
            // Um vértice no meio do lado maior não pode fazer o menor passar por maior.
            List<Ponto> cantos = FaceDeApoio.Cantos(contorno);
            return Unitario(cantos.Select((canto, i) => Vetor(canto, cantos[(i + 1) % cantos.Count]))
                .OrderByDescending(lado => Dot(lado, lado)).First()).Value;
        }
    }
}
