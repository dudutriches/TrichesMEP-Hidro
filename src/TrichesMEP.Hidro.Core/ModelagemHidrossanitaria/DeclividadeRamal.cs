using System.Globalization;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Declividade que o usuário informa para o ramal, em %.</summary>
    public static class DeclividadeRamal
    {
        /// <summary>Mínimo usual do ramal de esgoto (NBR 8160): 2 % até DN 75 e 1 % a partir de DN 100.</summary>
        public static double MinimoUsual(double diametroMm) => diametroMm <= 75 + TracadoRamal.ToleranciaDeDnMm ? 2 : 1;

        public static string Sugestao(double diametroMm) =>
            $"Declividade do ramal em %. Sugestão para DN {diametroMm:0.##}: 2% até DN 75, 1% a partir de DN 100.";

        /// <summary>Lê um percentual positivo. Vírgula ou ponto: "1,5" e "1.5" valem em qualquer formato regional.</summary>
        public static bool TentarLer(string texto, out double percentual) =>
            double.TryParse((texto ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out percentual)
            && percentual > 0 && !double.IsInfinity(percentual);

        /// <summary>Aviso para um valor abaixo do mínimo usual, que o usuário pode confirmar assim mesmo.</summary>
        public static string AbaixoDoUsual(double percentual, double diametroMm) =>
            $"Abaixo de {MinimoUsual(diametroMm)}%, o mínimo usual para DN {diametroMm:0.##}. Confirme de novo para usar {percentual:0.##}% assim mesmo.";
    }
}
