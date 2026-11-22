using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    internal static class InterferenciaSanitaria
    {
        internal static bool TemChoque(IReadOnlyList<TrechoSanitario> trechos, int primeiroNovo = 0)
        {
            for (int i = primeiroNovo; i < trechos.Count; i++)
            {
                var a = trechos[i];
                for (int j = 0; j < i; j++)
                {
                    var b = trechos[j];
                    if (LigacaoPrevista(a, b)) continue;
                    double folga = (a.DnMm + b.DnMm) / 2 - Medida.Epsilon;
                    if (DistanciaQuadrada(a, b) < folga * folga) return true;
                }
            }
            return false;
        }

        private static bool LigacaoPrevista(TrechoSanitario a, TrechoSanitario b)
        {
            // O ramal predial recebe cada braço a jusante. Ventilação só pode nascer da peça correspondente
            // (ou do ramal comum no circuito). Duas pontas coincidentes de redes independentes ainda colidem.
            bool ai = a.InicioMm.Equals(b.InicioMm) || a.InicioMm.Equals(b.FimMm);
            bool af = a.FimMm.Equals(b.InicioMm) || a.FimMm.Equals(b.FimMm);
            if (ai == af) return false;
            Ponto comum = ai ? a.InicioMm : a.FimMm;
            bool bi = b.InicioMm.Equals(comum);
            var u = Diferenca(ai ? a.FimMm : a.InicioMm, comum);
            var v = Diferenca(bi ? b.FimMm : b.InicioMm, comum);
            if (Produto(u, v) >= 0.99999 * Math.Sqrt(Produto(u, u) * Produto(v, v))) return false;
            if (a.Tipo == b.Tipo)
            {
                if (a.PecaId == b.PecaId) return ai != bi;
                if (a.Tipo == TipoTrechoSanitario.Ventilacao) return ai != bi && (a.PecaId == null || b.PecaId == null);
                return (a.PecaId == null && !bi) || (b.PecaId == null && !ai);
            }
            if (a.PecaId != b.PecaId) return false;
            return (a.Tipo == TipoTrechoSanitario.Ventilacao && ai) || (b.Tipo == TipoTrechoSanitario.Ventilacao && bi);
        }

        // Mínimo da distância entre dois segmentos finitos, inclusive encontros de eixos fora do mesmo plano.
        private static double DistanciaQuadrada(TrechoSanitario a, TrechoSanitario b)
        {
            Ponto u = Diferenca(a.FimMm, a.InicioMm), v = Diferenca(b.FimMm, b.InicioMm), w = Diferenca(a.InicioMm, b.InicioMm);
            double uu = Produto(u, u), vv = Produto(v, v), uv = Produto(u, v), uw = Produto(u, w), vw = Produto(v, w);
            double det = uu * vv - uv * uv;
            double s = det > 1e-12 * uu * vv ? Limitar((uv * vw - vv * uw) / det) : 0;
            double t = (uv * s + vw) / vv;
            if (t < 0) { t = 0; s = Limitar(-uw / uu); }
            if (t > 1) { t = 1; s = Limitar((uv - uw) / uu); }
            var delta = new Ponto(w.X + u.X * s - v.X * t, w.Y + u.Y * s - v.Y * t, w.Z + u.Z * s - v.Z * t);
            return Produto(delta, delta);
        }

        private static Ponto Diferenca(Ponto a, Ponto b) => new Ponto(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        private static double Produto(Ponto a, Ponto b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        private static double Limitar(double n) => Math.Max(0, Math.Min(1, n));
    }
}
