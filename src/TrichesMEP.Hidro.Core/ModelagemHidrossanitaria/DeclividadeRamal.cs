using System;
using System.Globalization;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Declividade que o usuário informa para o ramal, em %.</summary>
    public static class DeclividadeRamal
    {
        private const double NiveladoPercentual = 0.1;

        /// <summary>Queda longitudinal no sentido da saída, em porcentagem. Positiva quando o tubo desce.</summary>
        internal static double QuedaPercentual(double eixoZ, double horizontal) => -eixoZ / horizontal * 100;

        /// <summary>Lê a queda do eixo unitário do conector, que aponta para fora do tubo.</summary>
        public static bool TentarManter(Ponto eixo, out double percentual, out string motivo)
        {
            percentual = 0;
            double horizontal = Math.Sqrt(eixo.X * eixo.X + eixo.Y * eixo.Y);
            if (!Medida.Finito(eixo) || !Medida.Finito(horizontal) || horizontal < TracadoRamal.HorizontalMinimo)
                motivo = "Não é possível manter a inclinação desta ponta: selecione uma saída com direção definida em planta.";
            else if (eixo.Z == 0)
                motivo = "O tubo é horizontal. Para traçar um ramal com queda, escolha uma inclinação ou selecione outro tubo.";
            else if (eixo.Z > 0)
                motivo = "O tubo sobe no sentido desta ponta. Selecione a ponta que desce ou escolha uma inclinação.";
            else
            {
                percentual = QuedaPercentual(eixo.Z, horizontal);
                motivo = null;
                return true;
            }
            return false;
        }

        public static bool PontaNivelada(Ponto eixo)
        {
            double horizontal = Math.Sqrt(eixo.X * eixo.X + eixo.Y * eixo.Y);
            return Medida.Finito(eixo) && Medida.Finito(horizontal) && horizontal >= TracadoRamal.HorizontalMinimo &&
                Math.Abs(QuedaPercentual(eixo.Z, horizontal)) < NiveladoPercentual;
        }

        /// <summary>A ponta nivelada não tem queda para manter, mas aceita uma informada enquanto a luva alinhar os dois tubos.</summary>
        public static bool PodeInformarNaPonta(Ponto eixo, double diametroMm) =>
            PontaNivelada(eixo) && TracadoRamal.SaidaAlinhada(eixo.X, eixo.Y, eixo.Z, MinimoUsual(diametroMm), out _);

        /// <summary>Mínimo usual do ramal de esgoto (NBR 8160): 2 % até DN 75 e 1 % a partir de DN 100.</summary>
        public static double MinimoUsual(double diametroMm) => diametroMm <= 75 + TracadoRamal.ToleranciaDeDnMm ? 2 : 1;

        public static string Sugestao(double diametroMm) =>
            $"Declividade do ramal em %. Sugestão para DN {Numero(diametroMm)}: 2% até DN 75, 1% a partir de DN 100.";

        /// <summary>Lê um percentual positivo. Vírgula ou ponto: "1,5" e "1.5" valem em qualquer formato regional.</summary>
        public static bool TentarLer(string texto, out double percentual) =>
            double.TryParse((texto ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out percentual)
            && percentual > 0 && !double.IsInfinity(percentual);

        /// <summary>Aviso para um valor abaixo do mínimo usual, que o usuário pode confirmar assim mesmo.</summary>
        public static string AbaixoDoUsual(double percentual, double diametroMm) =>
            $"Abaixo de {MinimoUsual(diametroMm)}%, o mínimo usual para DN {Numero(diametroMm)}. Confirme de novo para usar {Numero(percentual)}% assim mesmo.";
    }
}
