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
    }
}
