using System;

namespace TrichesMEP.Hidro.Core.Geometria
{
    public static class Medida
    {
        public const double Epsilon = 0.001; // mm
        public const double MmPorPe = 304.8;

        public static bool Finito(double valor) => !double.IsNaN(valor) && !double.IsInfinity(valor);
        public static bool Finito(double? valor) => valor.HasValue && Finito(valor.Value);
        public static bool Finito(Ponto ponto) => Finito(ponto.X) && Finito(ponto.Y) && Finito(ponto.Z);
        public static bool Positivo(double valor) => Finito(valor) && valor > 0;

        /// <summary>Arredonda à sexta casa: duas medidas que só o ruído da conta separa passam a empatar.</summary>
        internal static double SemRuido(double valor) => Math.Round(valor, 6);

        internal static Ponto Diferenca(Ponto a, Ponto b) => new Ponto(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        internal static double ProdutoEscalar(Ponto a, Ponto b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        internal static double Horizontal(Ponto a, Ponto b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        internal static double Comprimento(Ponto a, Ponto b)
        {
            double horizontal = Horizontal(a, b), dz = b.Z - a.Z;
            return Math.Sqrt(horizontal * horizontal + dz * dz);
        }
    }
}
