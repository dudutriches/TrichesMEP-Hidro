using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    internal static class DesvioVertical45
    {
        // Três segmentos coplanares em um plano vertical. A diagonal gira 45° para baixo em relação
        // à tangente inicial; o segundo joelho devolve a tangente original antes da junção.
        internal static AlternativaRamal Calcular(UltimoTrechoRamal tubo, DerivacaoRamal principal, double percentual)
        {
            Ponto a = tubo.FixaMm, d = principal.PontoMm;
            double abscissa = RotaRamal.Horizontal(a, d), s = percentual / 100;
            if (!Medida.Positivo(abscissa) || !Medida.Positivo(s) || s >= 1) return null;
            double ux = (d.X - a.X) / abscissa, uy = (d.Y - a.Y) / abscissa;
            var sentido = new Ponto(ux, uy, -s);
            var antigo = new Ponto(tubo.LivreMm.X - a.X, tubo.LivreMm.Y - a.Y, tubo.LivreMm.Z - a.Z);
            double nominal = Math.Cos(CapturaPrincipalRamal.ToleranciaAngularGraus * Math.PI / 180);
            if (Cosseno(sentido, antigo) < nominal ||
                Cosseno(sentido, tubo.DirecaoDaLigacao) < TracadoRamal.CossenoDeAlinhamento) return null;

            bool encaixa = false;
            foreach (double angulo in new[] { 45d, 90d })
            {
                if (principal.DirecaoDoBraco(percentual, angulo, ux, uy, out Ponto braco, out _) &&
                    Cosseno(braco, sentido) >= nominal)
                {
                    encaixa = true;
                    break;
                }
            }
            if (!encaixa) return null;

            double inclinacaoDiagonal = Math.Tan(Math.Atan(s) + Math.PI / 4);
            double quedaExtra = a.Z - d.Z - s * abscissa;
            double projecaoDiagonal = quedaExtra / (inclinacaoDiagonal - s);
            double perna = (abscissa - projecaoDiagonal) / 2;
            double comprimentoDiagonal = projecaoDiagonal * Math.Sqrt(1 + inclinacaoDiagonal * inclinacaoDiagonal);
            if (!(comprimentoDiagonal >= tubo.ComprimentoMinimoMm && perna >= tubo.ComprimentoMinimoMm)) return null;

            var b = new Ponto(a.X + ux * perna, a.Y + uy * perna, a.Z - s * perna);
            var c = new Ponto(d.X - ux * perna, d.Y - uy * perna, d.Z + s * perna);
            if (!(a.Z > b.Z && b.Z > c.Z && c.Z > d.Z)) return null;
            var rota = new RotaRamal(new[] { a, b, c, d }, tubo.DiametroMm, percentual);
            return new AlternativaRamal(ReaproveitamentoRamal.IdDesvioVertical, "Desvio vertical com dois joelhos de 45°", rota);
        }

        private static double Cosseno(Ponto a, Ponto b)
        {
            double norma = Math.Sqrt((a.X * a.X + a.Y * a.Y + a.Z * a.Z) * (b.X * b.X + b.Y * b.Y + b.Z * b.Z));
            return Medida.Positivo(norma) ? (a.X * b.X + a.Y * b.Y + a.Z * b.Z) / norma : -1;
        }
    }
}
