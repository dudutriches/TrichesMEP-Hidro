using System;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    internal static class ApoioRamal
    {
        internal const int Sistema = 7;

        internal static SaidaRamal Saida(double declividade = 1, double dx = 1) =>
            new SaidaRamal(new Ponto(0, 0, 1000), dx, 0, Sistema, diametroMm: 100, declividadePercentual: declividade,
                comprimentoMinimoMm: 200);

        // Ponta de frente para uma chegada na direção (dx, dy), com o tubo seguindo na queda dada.
        internal static PontaLivreRamal Ponta(double x, double y, double z, double dx = 1, double dy = 0,
            double dn = 100, int sistema = Sistema, double quedaPercentual = 1)
        {
            double h = Math.Sqrt(dx * dx + dy * dy), dz = quedaPercentual / 100, m = Math.Sqrt(1 + dz * dz);
            return new PontaLivreRamal(11, 1, new Ponto(x, y, z), new Ponto(-dx / h / m, -dy / h / m, dz / m), dn, sistema);
        }

        // Cosseno da virada em planta que dá 45° exatos no espaço entre dois trechos na mesma declividade, em fração (0,02 = 2 %).
        internal static double CossenoDaVirada(double declividade) =>
            Math.Sqrt(.5) * (1 + declividade * declividade) - declividade * declividade;

        internal static double Horizontal(Ponto a, Ponto b) =>
            Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

        // Ângulo, em graus, entre o trecho de a até b e o trecho de b até c.
        internal static double AnguloGraus(Ponto a, Ponto b, Ponto c)
        {
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - b.X, vy = c.Y - b.Y, vz = c.Z - b.Z;
            return Math.Acos((ux * vx + uy * vy + uz * vz)
                / Math.Sqrt((ux * ux + uy * uy + uz * uz) * (vx * vx + vy * vy + vz * vz))) * 180 / Math.PI;
        }
    }
}
