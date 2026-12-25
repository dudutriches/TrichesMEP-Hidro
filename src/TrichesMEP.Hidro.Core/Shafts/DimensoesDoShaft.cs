using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Tamanho do shaft em planta. A largura acompanha a face do apoio.</summary>
    public sealed class DimensoesDoShaft
    {
        private const double FolgaDoTuboMm = 50; // entre os tubos e até as bordas

        public DimensoesDoShaft(double larguraMm, double profundidadeMm)
        {
            if (!Medida.Positivo(larguraMm) || !Medida.Positivo(profundidadeMm))
                throw new ArgumentException("A largura e a profundidade do shaft precisam ser positivas.");
            LarguraMm = larguraMm; ProfundidadeMm = profundidadeMm;
        }

        public double LarguraMm { get; }
        public double ProfundidadeMm { get; }

        /// <summary>Os tubos em fila, com a folga entre eles e até as bordas.</summary>
        public static DimensoesDoShaft Sugerir(IReadOnlyList<PrumadaDeEntrada> prumadas) => ComFolga(prumadas, FolgaDoTuboMm);

        /// <summary>O menor que encosta na estrutura: os tubos guardam da borda os 30 mm que guardam dela.</summary>
        internal static DimensoesDoShaft MenorQueEncosta(IReadOnlyList<PrumadaDeEntrada> prumadas) =>
            ComFolga(prumadas, GradeDeRotas.FolgaDeObstaculoMm);

        /// <summary>O menor que a análise aceita: os tubos encostados entre si e nas bordas.</summary>
        internal static DimensoesDoShaft DosTubosEncostados(IReadOnlyList<PrumadaDeEntrada> prumadas) => ComFolga(prumadas, 0);

        private static DimensoesDoShaft ComFolga(IReadOnlyList<PrumadaDeEntrada> prumadas, double folgaMm) => new DimensoesDoShaft(
            SomaDosDiametrosMm(prumadas) + folgaMm * (prumadas.Count + 1), MaiorDiametroMm(prumadas) + 2 * folgaMm);

        /// <summary>A menor distância de um tubo à borda, com os tubos em fila e centrados; negativa quando não cabem.</summary>
        public double DoTuboABordaMm(IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            var (naLarguraMm, naProfundidadeMm) = DoTuboABordaPorDirecaoMm(prumadas);
            return Math.Min(naLarguraMm, naProfundidadeMm);
        }

        /// <summary>A distância de um tubo à borda em cada direção, com os tubos em fila e centrados.</summary>
        internal (double NaLarguraMm, double NaProfundidadeMm) DoTuboABordaPorDirecaoMm(IReadOnlyList<PrumadaDeEntrada> prumadas) =>
            ((LarguraMm - SomaDosDiametrosMm(prumadas)) / (prumadas.Count + 1), (ProfundidadeMm - MaiorDiametroMm(prumadas)) / 2);

        /// <summary>Quanto a estrutura pode avançar sob o shaft, em cada direção: a distância do tubo à borda menos os 30 mm que
        /// ele guarda do obstáculo. São 20 mm no tamanho sugerido, em que o tubo fica a 50 mm da borda, e mais num shaft maior.
        /// Negativo no mais justo: é quanto a estrutura fica longe da borda.</summary>
        internal (double NaLarguraMm, double NaProfundidadeMm) AvancoAceitoMm(IReadOnlyList<PrumadaDeEntrada> prumadas)
        {
            var (naLarguraMm, naProfundidadeMm) = DoTuboABordaPorDirecaoMm(prumadas);
            return (naLarguraMm - GradeDeRotas.FolgaDeObstaculoMm, naProfundidadeMm - GradeDeRotas.FolgaDeObstaculoMm);
        }

        private static double SomaDosDiametrosMm(IReadOnlyList<PrumadaDeEntrada> prumadas) => prumadas.Sum(p => p.DiametroExternoDoDesvioMm);

        private static double MaiorDiametroMm(IReadOnlyList<PrumadaDeEntrada> prumadas) => prumadas.Count > 0
            ? prumadas.Max(p => p.DiametroExternoDoDesvioMm)
            : throw new ArgumentException("O shaft precisa de ao menos uma prumada.", nameof(prumadas));
    }
}
