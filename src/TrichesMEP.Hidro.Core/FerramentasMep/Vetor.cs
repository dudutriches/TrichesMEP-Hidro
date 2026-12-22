using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    /// <summary>Contas de vetor sobre <see cref="Ponto"/>, usado aqui também como direção.</summary>
    public static class Vetor
    {
        public static Ponto Somar(Ponto a, Ponto b) => new Ponto(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Ponto Subtrair(Ponto a, Ponto b) => Medida.Diferenca(a, b);
        public static Ponto Escalar(Ponto v, double k) => new Ponto(v.X * k, v.Y * k, v.Z * k);
        public static double Produto(Ponto a, Ponto b) => Medida.ProdutoEscalar(a, b);
        public static Ponto Vetorial(Ponto a, Ponto b) => new Ponto(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public static double Norma(Ponto v) => Math.Sqrt(Produto(v, v));

        /// <summary>Vetor nulo continua nulo, para as contas seguintes não virarem NaN.</summary>
        public static Ponto Unitario(Ponto v)
        {
            double n = Norma(v);
            return n > 1e-12 ? Escalar(v, 1 / n) : new Ponto(0, 0, 0);
        }

        /// <summary>Até 1° do prumo ainda é prumada, como em PrumadaDeDescarga: em planta, a direção dela é só o desvio do desenho.</summary>
        internal static bool Vertical(Ponto unitario) => Norma(new Ponto(unitario.X, unitario.Y, 0)) <= Math.Sin(Math.PI / 180);

        /// <summary>Rotação de Rodrigues em torno de um eixo unitário, no sentido anti-horário visto da ponta do eixo.</summary>
        public static Ponto Girar(Ponto v, Ponto eixoUnitario, double radianos)
        {
            double c = Math.Cos(radianos), s = Math.Sin(radianos);
            return Somar(Somar(Escalar(v, c), Escalar(Vetorial(eixoUnitario, v), s)),
                Escalar(eixoUnitario, Produto(eixoUnitario, v) * (1 - c)));
        }
    }
}
