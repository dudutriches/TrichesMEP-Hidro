using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static class RecintoRetangular
    {
        private const double Tol = 1; // Encontro das faces do sólido, em mm.
        private static Ponto Inverter(Ponto p) => new Ponto(-p.X, -p.Y, 0);

        /// <summary>Os segmentos são as bordas físicas dos sólidos na altura de corte. Curvas aproximadas só obstruem.</summary>
        public static AmbienteImplantacao Reconhecer(string chave, Ponto sonda, Ponto piso,
            IReadOnlyList<ParedeImplantacao> segmentos, IReadOnlyCollection<ParedeImplantacao> retas)
        {
            if (segmentos == null || retas == null || retas.Count < 4) return null;
            var elegiveis = new HashSet<ParedeImplantacao>(retas);
            var eixos = new List<Ponto>();
            foreach (var w in retas.OrderByDescending(w => RotaRamal.Horizontal(w.InicioMm, w.FimMm)))
            {
                var d = Unitario(Vetor(w.InicioMm, w.FimMm));
                if (!d.HasValue || eixos.Any(x => Math.Abs(Cross(x, d.Value)) < 1e-5 || Math.Abs(Dot(x, d.Value)) < 1e-5)) continue;
                eixos.Add(d.Value);
            }
            AmbienteImplantacao encontrado = null;
            foreach (var u in eixos)
            {
                var v = new Ponto(-u.Y, u.X, 0);
                var direcoes = new[] { Inverter(u), u, Inverter(v), v };
                var ids = new int[4];
                var dist = new double[4];
                bool fechado = true;
                for (int i = 0; i < 4; i++)
                    if (!PrimeiraFace(sonda, direcoes[i], segmentos, elegiveis, out ids[i], out dist[i])) { fechado = false; break; }
                if (!fechado || ids.Distinct().Count() != 4) continue;
                double x0 = -dist[0], x1 = dist[1], y0 = -dist[2], y1 = dist[3];
                if (x1 - x0 <= 2 * Tol || y1 - y0 <= 2 * Tol) continue;
                Ponto Canto(double x, double y) => Somar(Somar(new Ponto(sonda.X, sonda.Y, piso.Z), u, x), v, y);
                var cantos = new[] {Canto(x0,y0), Canto(x1,y0), Canto(x1,y1), Canto(x0,y1)};
                var paredes = new ParedeImplantacao[4];
                int[] ordem = { 2, 1, 3, 0 };
                for (int i = 0; i < 4; i++)
                {
                    paredes[i] = new ParedeImplantacao(ids[ordem[i]], cantos[i], cantos[(i + 1) % 4]);
                    if (!Cobre(paredes[i], retas)) { fechado = false; break; }
                }
                if (!fechado || segmentos.Any(w =>
                {
                    var a = Vetor(sonda, w.InicioMm); var b = Vetor(sonda, w.FimMm);
                    double t0 = 0, t1 = 1;
                    return Intervalo(Dot(a, u), Dot(b, u), x0 + Tol, x1 - Tol, ref t0, ref t1) &&
                        Intervalo(Dot(a, v), Dot(b, v), y0 + Tol, y1 - Tol, ref t0, ref t1);
                })) continue;
                var centro = Canto((x0 + x1) / 2, (y0 + y1) / 2);
                string id = string.Format(CultureInfo.InvariantCulture, "{0}:paredes:{1}:{2:F0}:{3:F0}:{4:F0}", chave,
                    string.Join(",", ids.OrderBy(x => x)), centro.X, centro.Y, piso.Z);
                if (encontrado != null && encontrado.Id != id) return null;
                encontrado = new AmbienteImplantacao(id, new[] {cantos}, paredes);
            }
            return encontrado;
        }

        private static bool PrimeiraFace(Ponto origem, Ponto dir, IReadOnlyList<ParedeImplantacao> segmentos,
            HashSet<ParedeImplantacao> retas, out int id, out double dist)
        {
            id = 0; dist = double.PositiveInfinity;
            var primeiras = new List<ParedeImplantacao>();
            foreach (var s in segmentos)
            {
                var ab = Vetor(s.InicioMm, s.FimMm);
                double det = Cross(dir, ab);
                if (Math.Abs(det) < 1e-9) continue;
                var a = Vetor(origem, s.InicioMm);
                double t = Cross(a, ab) / det, f = Cross(a, dir) / det;
                if (f < -1e-9 || f > 1 + 1e-9 || t < 0 || t > dist + Tol) continue;
                if (t < dist - Tol) primeiras.Clear();
                dist = Math.Min(dist, t); primeiras.Add(s);
            }
            if (primeiras.Count == 0 || dist <= Tol) return false;
            int parede = primeiras[0].Id;
            if (primeiras.Any(s => s.Id != parede || !retas.Contains(s) ||
                Math.Abs(Dot(Unitario(Vetor(s.InicioMm, s.FimMm)).Value, dir)) > 1e-5)) return false;
            id = parede; return true;
        }

        private static bool Cobre(ParedeImplantacao lado, IReadOnlyCollection<ParedeImplantacao> retas)
        {
            var u = Unitario(Vetor(lado.InicioMm, lado.FimMm)).Value;
            double comprimento = RotaRamal.Horizontal(lado.InicioMm, lado.FimMm), coberto = 0;
            var faixas = retas.Where(w => w.Id == lado.Id).Select(w => new[] { Vetor(lado.InicioMm, w.InicioMm), Vetor(lado.InicioMm, w.FimMm) })
                .Where(par => Math.Abs(Cross(u, par[0])) <= Tol && Math.Abs(Cross(u, par[1])) <= Tol)
                .Select(par => new[] { Dot(u, par[0]), Dot(u, par[1]) }).OrderBy(par => par.Min());
            foreach (var par in faixas)
            {
                if (par.Min() > coberto + Tol) break;
                coberto = Math.Max(coberto, par.Max());
                if (coberto >= comprimento - Tol) return true;
            }
            return false;
        }

        private static bool Intervalo(double a, double b, double min, double max, ref double t0, ref double t1)
        {
            if (Math.Abs(b - a) < 1e-9) return a >= min && a <= max;
            double p = (min - a) / (b - a), q = (max - a) / (b - a);
            t0 = Math.Max(t0, Math.Min(p, q)); t1 = Math.Min(t1, Math.Max(p, q));
            return t0 <= t1;
        }
    }
}
