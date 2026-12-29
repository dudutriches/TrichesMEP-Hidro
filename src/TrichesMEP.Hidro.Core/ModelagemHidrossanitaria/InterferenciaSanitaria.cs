using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    internal static class InterferenciaSanitaria
    {
        private struct CaixaTrecho
        {
            internal double X0, X1, Y0, Y1, Z0, Z1, Raio;
        }

        [ThreadStatic] private static CaixaTrecho[] _bufferCaixas;

        private static CaixaTrecho[] ObterBuffer(int tamanho)
        {
            var caixas = _bufferCaixas;
            if (caixas == null || caixas.Length < tamanho)
                _bufferCaixas = caixas = new CaixaTrecho[Math.Max(16, tamanho)];
            return caixas;
        }

        internal static bool TemChoque(IReadOnlyList<TrechoSanitario> trechos, int primeiroNovo = 0)
            => TemChoqueInterno(trechos, primeiroNovo, -1);

        internal static bool TemChoqueExceto(IReadOnlyList<TrechoSanitario> trechos, int indiceIgnorado)
            => TemChoqueInterno(trechos, 0, indiceIgnorado);

        private static bool TemChoqueInterno(IReadOnlyList<TrechoSanitario> trechos, int primeiroNovo, int ignorar)
        {
            int n = trechos.Count;
            var caixas = ObterBuffer(n);
            for (int i = 0; i < n; i++)
                if (i != ignorar) caixas[i] = CalcularCaixa(trechos[i]);

            for (int i = primeiroNovo; i < n; i++)
            {
                if (i == ignorar) continue;
                var a = trechos[i];
                for (int j = 0; j < i; j++)
                {
                    if (j == ignorar) continue;
                    double folga = caixas[i].Raio + caixas[j].Raio - Medida.Epsilon;
                    if (!CaixasProximas(in caixas[i], in caixas[j], folga)) continue;
                    var b = trechos[j];
                    if (LigacaoPrevista(a, b) || TomadaNaPassagemAoColetor(a, b, trechos, ignorar)) continue;
                    if (DistanciaQuadrada(a.InicioMm, a.FimMm, b.InicioMm, b.FimMm) < folga * folga) return true;
                }
            }
            return false;
        }

        private static CaixaTrecho CalcularCaixa(TrechoSanitario t) => new CaixaTrecho
        {
            X0 = Math.Min(t.InicioMm.X, t.FimMm.X), X1 = Math.Max(t.InicioMm.X, t.FimMm.X),
            Y0 = Math.Min(t.InicioMm.Y, t.FimMm.Y), Y1 = Math.Max(t.InicioMm.Y, t.FimMm.Y),
            Z0 = Math.Min(t.InicioMm.Z, t.FimMm.Z), Z1 = Math.Max(t.InicioMm.Z, t.FimMm.Z),
            Raio = t.DnMm * 0.5
        };

        // Só medir os eixos quando as caixas estão a menos de um diâmetro médio.
        private static bool CaixasProximas(in CaixaTrecho a, in CaixaTrecho b, double folga) =>
            a.X0 - b.X1 < folga && b.X0 - a.X1 < folga &&
            a.Y0 - b.Y1 < folga && b.Y0 - a.Y1 < folga &&
            a.Z0 - b.Z1 < folga && b.Z0 - a.Z1 < folga;

        private static bool TomadaNaPassagemAoColetor(TrechoSanitario a, TrechoSanitario b,
            IReadOnlyList<TrechoSanitario> trechos, int ignorar)
        {
            // A tomada pode ser o próprio limite entre o braço da bacia e o coletor. As três
            // bocas formam uma única conexão física, mesmo que só o trecho a montante tenha ID da peça.
            var vent=a.Tipo==TipoTrechoSanitario.Ventilacao ? a : b;
            var coletor=ReferenceEquals(vent,a) ? b : a;
            if (vent.Tipo!=TipoTrechoSanitario.Ventilacao || !vent.PecaId.HasValue || coletor.PecaId.HasValue ||
                coletor.Tipo==TipoTrechoSanitario.Ventilacao || !vent.InicioMm.Equals(coletor.InicioMm) ||
                vent.FimMm.Z<=vent.InicioMm.Z || coletor.FimMm.Z>=coletor.InicioMm.Z) return false;
            var eixo=Diferenca(coletor.FimMm,coletor.InicioMm);
            for (int i = 0; i < trechos.Count; i++)
            {
                if (i == ignorar) continue;
                var t = trechos[i];
                if (t.Tipo==coletor.Tipo && t.PecaId==vent.PecaId && t.FimMm.Equals(coletor.InicioMm))
                {
                    var montante=Diferenca(t.FimMm,t.InicioMm);
                    if (ProdutoEscalar(eixo,montante)>=TracadoRamal.CossenoDeAlinhamento*Math.Sqrt(ProdutoEscalar(eixo,eixo)*ProdutoEscalar(montante,montante))) return true;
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
            if (ProdutoEscalar(u, v) >= 0.99999 * Math.Sqrt(ProdutoEscalar(u, u) * ProdutoEscalar(v, v))) return false;
            if (a.Tipo == b.Tipo)
            {
                if (a.PecaId == b.PecaId) return ai != bi;
                if (a.Tipo == TipoTrechoSanitario.Ventilacao) return ai != bi && (a.PecaId == null || b.PecaId == null);
                var juncao=a.JuncaoMedida ?? b.JuncaoMedida;
                if(!ai && !bi && juncao!=null && comum.Equals(juncao.Centro) &&
                    ((a.PecaId==juncao.IdCaixa && b.PecaId==juncao.IdBacia) ||
                     (b.PecaId==juncao.IdCaixa && a.PecaId==juncao.IdBacia))) return true;
                return (a.PecaId == null && !bi) || (b.PecaId == null && !ai);
            }
            if (a.PecaId != b.PecaId) return false;
            return (a.Tipo == TipoTrechoSanitario.Ventilacao && ai) || (b.Tipo == TipoTrechoSanitario.Ventilacao && bi);
        }

        internal static double Distancia(TrechoSanitario a, TrechoSanitario b) => Math.Sqrt(DistanciaQuadrada(a.InicioMm, a.FimMm, b.InicioMm, b.FimMm));

        // Mínimo da distância entre dois segmentos finitos, inclusive encontros de eixos fora do mesmo plano.
        internal static double DistanciaQuadrada(Ponto inicioA, Ponto fimA, Ponto inicioB, Ponto fimB)
        {
            Ponto u = Diferenca(fimA, inicioA), v = Diferenca(fimB, inicioB), w = Diferenca(inicioA, inicioB);
            double uu = ProdutoEscalar(u, u), vv = ProdutoEscalar(v, v), uv = ProdutoEscalar(u, v), uw = ProdutoEscalar(u, w), vw = ProdutoEscalar(v, w);
            double s, t;
            if (uu <= 1e-24 || vv <= 1e-24)
            {
                s = uu <= 1e-24 ? 0 : Limitar(-uw / uu);
                t = vv <= 1e-24 ? 0 : Limitar(vw / vv);
            }
            else
            {
                double det = uu * vv - uv * uv;
                s = det > 1e-12 * uu * vv ? Limitar((uv * vw - vv * uw) / det) : 0;
                t = (uv * s + vw) / vv;
                if (t < 0) { t = 0; s = Limitar(-uw / uu); }
                if (t > 1) { t = 1; s = Limitar((uv - uw) / uu); }
            }
            var delta = new Ponto(w.X + u.X * s - v.X * t, w.Y + u.Y * s - v.Y * t, w.Z + u.Z * s - v.Z * t);
            return ProdutoEscalar(delta, delta);
        }

        private static double Limitar(double n) => Math.Max(0, Math.Min(1, n));
    }
}
