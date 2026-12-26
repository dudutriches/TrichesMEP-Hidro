using System;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public enum RedeDaPrumada { Esgoto, Gordura, Servico, Ventilacao, Pluvial }

    /// <summary>Prumada que chega pela laje de cima e desvia até o shaft.</summary>
    public sealed class PrumadaDeEntrada
    {
        private const double DnMinimoDoDesvioMm = 100;
        // Sem o diâmetro externo lido, DN + 10 é estimativa a favor da segurança, não o externo do tubo: abaixo de DN 100 ele é menor.
        internal const double DoDnAoExternoMm = 10;

        public PrumadaDeEntrada(string nome, RedeDaPrumada rede, Ponto ponto, double dnMm, double? diametroExternoMm,
            double? declividadePercentual)
        {
            if (!Medida.Finito(ponto) || !Medida.Positivo(dnMm) ||
                (diametroExternoMm.HasValue && !Medida.Positivo(diametroExternoMm.Value)) ||
                (declividadePercentual.HasValue && !Medida.Positivo(declividadePercentual.Value)))
                throw new ArgumentException("A prumada precisa de ponto finito e de DN, diâmetro externo e declividade positivos.");
            Nome = nome; Rede = rede; Ponto = ponto; DnMm = dnMm;
            DnDoDesvioMm = TemRota ? Math.Max(dnMm, DnMinimoDoDesvioMm) : dnMm;
            DiametroExternoDoDesvioMm = diametroExternoMm.HasValue && DnDoDesvioMm <= dnMm
                ? diametroExternoMm.Value : DnDoDesvioMm + DoDnAoExternoMm;
            DeclividadePercentual = Math.Max(declividadePercentual ?? 0, DeclividadeRamal.MinimoUsual(DnDoDesvioMm));
        }

        public string Nome { get; }
        public RedeDaPrumada Rede { get; }
        public Ponto Ponto { get; }
        public double DnMm { get; }
        /// <summary>A ventilação e o pluvial só ocupam espaço no shaft.</summary>
        public bool TemRota => Rede != RedeDaPrumada.Ventilacao && Rede != RedeDaPrumada.Pluvial;
        /// <summary>O desvio nunca é menor que DN 100; a descida no shaft segue o DN dele.</summary>
        public double DnDoDesvioMm { get; }
        /// <summary>Do tubo do desvio, que é também o que desce no shaft.</summary>
        public double DiametroExternoDoDesvioMm { get; }
        public double DeclividadePercentual { get; }
    }
}
