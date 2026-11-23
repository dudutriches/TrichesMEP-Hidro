using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    internal static class ContornoImplantacao
    {
        internal const double Tolerancia = 0.1; // mm em planta
        internal static double Dot(Ponto a, Ponto b) => a.X * b.X + a.Y * b.Y;
        internal static double Cross(Ponto a, Ponto b) => a.X * b.Y - a.Y * b.X;
        internal static Ponto Vetor(Ponto a, Ponto b) => new Ponto(b.X - a.X, b.Y - a.Y, 0);
        internal static Ponto Somar(Ponto a, Ponto u, double d) => new Ponto(a.X + u.X * d, a.Y + u.Y * d, a.Z);
        internal static Ponto? Unitario(Ponto? v)
        {
            if (!v.HasValue || !Medida.Finito(v.Value)) return null;
            double n = Math.Sqrt(Dot(v.Value, v.Value));
            return n < 1e-8 ? (Ponto?)null : new Ponto(v.Value.X / n, v.Value.Y / n, 0);
        }
        internal static bool Valido(IReadOnlyList<Ponto> p)
        {
            if (p == null || p.Count < 3 || p.Any(v => !Medida.Finito(v))) return false;
            double areaDupla = 0;
            for (int i = 1; i + 1 < p.Count; i++) areaDupla += Cross(Vetor(p[0], p[i]), Vetor(p[0], p[i + 1]));
            return Math.Abs(areaDupla) > Tolerancia;
        }
        internal static Ponto Projetar(Ponto p, Ponto a, Ponto b)
        {
            var ab = Vetor(a, b);
            double n = Dot(ab, ab), f = n <= 0 ? 0 : Math.Max(0, Math.Min(1, Dot(Vetor(a, p), ab) / n));
            return Somar(a, ab, f);
        }
        private static bool Interior(Ponto p, IReadOnlyList<Ponto> poligono)
        {
            bool dentro = false;
            for (int i = 0, j = poligono.Count - 1; i < poligono.Count; j = i++)
            {
                var a = poligono[i]; var b = poligono[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < a.X + (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y)) dentro = !dentro;
            }
            return dentro;
        }
        internal static bool Contem(AmbienteImplantacao ambiente, Ponto p) => ambiente.ContornosMm.Count(c => Interior(p, c)) % 2 == 1;

        private static bool Cruzam(Ponto a, Ponto b, Ponto c, Ponto d)
        {
            if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) - Tolerancia || Math.Max(c.X, d.X) < Math.Min(a.X, b.X) - Tolerancia ||
                Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) - Tolerancia || Math.Max(c.Y, d.Y) < Math.Min(a.Y, b.Y) - Tolerancia) return false;
            var ab = Vetor(a, b); var cd = Vetor(c, d);
            if (Cross(ab, Vetor(a, c)) * Cross(ab, Vetor(a, d)) < 0 && Cross(cd, Vetor(c, a)) * Cross(cd, Vetor(c, b)) < 0) return true;
            return RotaRamal.Horizontal(a, Projetar(a, c, d)) <= Tolerancia || RotaRamal.Horizontal(b, Projetar(b, c, d)) <= Tolerancia ||
                RotaRamal.Horizontal(c, Projetar(c, a, b)) <= Tolerancia || RotaRamal.Horizontal(d, Projetar(d, a, b)) <= Tolerancia;
        }
        private static bool BordasSeTocam(IReadOnlyList<Ponto> a, IReadOnlyList<Ponto> b)
        {
            for (int i = 0; i < a.Count; i++)
                for (int j = 0; j < b.Count; j++)
                    if (Cruzam(a[i], a[(i + 1) % a.Count], b[j], b[(j + 1) % b.Count])) return true;
            return false;
        }
        internal static bool Sobrepoe(IReadOnlyList<Ponto> a, IReadOnlyList<Ponto> b) =>
            BordasSeTocam(a, b) || Interior(a[0], b) || Interior(b[0], a);

        internal static bool Cabe(AmbienteImplantacao ambiente, IReadOnlyList<Ponto> corpo) =>
            Valido(corpo) && corpo.All(p => Contem(ambiente, p)) &&
            !ambiente.ContornosMm.Any(c => BordasSeTocam(corpo, c) || Interior(c[0], corpo));

        // Primeira fronteira em frente ao ponto. Uma abertura, divisória virtual ou furo não vira uma parede presumida.
        internal static Ponto? PrimeiraFronteira(AmbienteImplantacao ambiente, Ponto origem, Ponto unitario)
        {
            double menor = double.PositiveInfinity;
            foreach (var c in ambiente.ContornosMm)
                for (int i = 0; i < c.Count; i++)
                {
                    var b = Vetor(c[i], c[(i + 1) % c.Count]);
                    double det = Cross(unitario, b);
                    if (Math.Abs(det) < 1e-8) continue;
                    var q = Vetor(origem, c[i]);
                    double t = Cross(q, b) / det, f = Cross(q, unitario) / det;
                    if (t > Tolerancia && f >= -1e-8 && f <= 1 + 1e-8) menor = Math.Min(menor, t);
                }
            return double.IsPositiveInfinity(menor) ? (Ponto?)null : Somar(origem, unitario, menor);
        }
    }
}
