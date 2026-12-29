using System;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // Duas peças seguidas precisam caber inteiras na perna. A largura da bolsa não mede esse comprimento.
    internal static class EspacoEntreCurvas
    {
        // Do centro à face da bolsa, nas cotas do catálogo público da Tigre para a Série R:
        // https://www.tigre.com.br/en/product/node-403 (45°, cota C) e node-404 (90°, cota A).
        // As peças da Série Normal são menores e também cabem. O desvio nunca é menor que DN 100.
        // shortcut: acima de DN 150 a medida cresce com o diâmetro. Traga a cota do catálogo quando houver desvio maior.
        private static readonly (double DnMm, double De45Mm, double De90Mm)[] Joelhos =
        {
            (100, 82.7, 109.8), (150, 104.6, 146)
        };

        // Entre as pontas, o traçado comercial só gira 45°. Em cada ponta, um joelho de 90° liga à prumada.
        internal static double MinimoMm(double dn, int perna, int pernas) =>
            Joelho(dn, perna == 0) + Joelho(dn, perna == pernas - 1);

        private static double Joelho(double dn, bool noventa)
        {
            var peca = Joelhos.FirstOrDefault(j => j.DnMm >= dn - 0.5);
            if (peca.DnMm == 0) peca = Joelhos.Last();
            return (noventa ? peca.De90Mm : peca.De45Mm) * Math.Max(1, dn / peca.DnMm);
        }
    }
}
