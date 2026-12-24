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
        // Com menos do que isto na espessura da parede, a parte é a guarnição, o vidro ou a folha fina. A guarnição passa do
        // batente dos dois lados: inteira na soma, levaria o vão para o acabamento ou para a parede vizinha em que ela cai.
        private const double ParteFinaMm = 40;

        /// <summary>O vão e quanto do elemento a parede pega, com ela lida nas duas direções: a soma das extensões das partes ao
        /// longo dela. A parte com menos de 40 mm na espessura conta só na proporção; no pedaço lido de lado, a que não enche a
        /// espessura dele. Região nula quando ela não é a parede do elemento.</summary>
        internal static IEnumerable<(RegiaoEmPlanta Regiao, double SomaDasPartesMm)> Medir(
            IReadOnlyList<IReadOnlyList<Ponto>> partes, RegiaoEmPlanta parede)
        {
            // O pedaço entre a porta e o canto pode ser mais curto que a espessura, e aí o maior lado não é o comprimento.
            Ponto maiorLado = DirecaoDoMaiorLado(parede.Contorno);
            return new[] { maiorLado, Perpendicular(maiorLado) }.Select(direcao => MedirNaDirecao(partes, parede, direcao));
        }

        private static (RegiaoEmPlanta Regiao, double SomaDasPartesMm) MedirNaDirecao(
            IReadOnlyList<IReadOnlyList<Ponto>> partes, RegiaoEmPlanta parede, Ponto direcao)
        {
            Ponto perpendicular = Perpendicular(direcao);
            var daParede = Extensao(parede.Contorno, direcao);
            var espessura = Extensao(parede.Contorno, perpendicular);
            double espessuraMm = TamanhoMm(espessura);
            // Em L, em U ou em curva, a largura do contorno não é a espessura.
            if (Medida.SemRuido(espessuraMm) > EspessuraMaximaMm) return default;

            bool NaEspessura(IReadOnlyList<Ponto> parte)
            {
                var (deMm, ateMm) = Extensao(parte, perpendicular);
                double meioMm = (deMm + ateMm) / 2;
                return meioMm >= espessura.DeMm - Medida.Epsilon && meioMm <= espessura.AteMm + Medida.Epsilon;
            }
            List<IReadOnlyList<Ponto>> naParede = partes.Where(NaEspessura).ToList();
            if (naParede.Count == 0) return default;
            var doVao = Extensao(naParede.SelectMany(parte => parte).ToList(), direcao);
            double folgaMm = Math.Max(doVao.DeMm - daParede.AteMm, daParede.DeMm - doVao.AteMm);
            if (Medida.SemRuido(folgaMm) > EncostoMm) return default;

            // A parte fina conta só na proporção. O pedaço quadrado, ou mais grosso do que comprido, pode ser da parede do canto,
            // que lida de lado pega o batente e a guarnição da porta da outra: nele, só conta inteira a que enche a espessura.
            bool deLado = Medida.SemRuido(espessuraMm) >= Medida.SemRuido(TamanhoMm(daParede));
            double inteiraMm = deLado ? espessuraMm : ParteFinaMm;
            double ContaMm(IReadOnlyList<Ponto> parte) => TamanhoMm(Extensao(parte, direcao)) *
                Math.Min(1, TamanhoMm(Extensao(parte, perpendicular)) / inteiraMm);
            return (Retangulo(direcao, doVao, espessura), naParede.Sum(ContaMm));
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
