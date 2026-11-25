using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Encontro em planta entre o traçado mostrado e o corpo de outro tubo. A compatibilidade
    /// da conexão e as cotas são avaliadas depois, pelo mesmo caminho usado para um clique no eixo.</summary>
    public static class ToqueRamal
    {
        public static DerivacaoRamal NoProlongamento(UltimoTrechoRamal ultimo, DerivacaoRamal alvo, double raio)
        {
            if (ultimo == null || alvo == null) return null;
            Ponto a = ultimo.FixaMm, b = ultimo.LivreMm, c = alvo.Trecho.InicioMm, d = alvo.Trecho.FimMm;
            double ux=b.X-a.X, uy=b.Y-a.Y, vx=d.X-c.X, vy=d.Y-c.Y, det=ux*vy-uy*vx;
            if (Math.Abs(det) < 1e-9) return null;
            double t=((c.X-a.X)*vy-(c.Y-a.Y)*vx)/det;
            if (t<=0) return null;
            var cruzamento=alvo.Trecho.Projetar(a.X+t*ux,a.Y+t*uy,0);
            return cruzamento!=null && RotaRamal.Horizontal(cruzamento.PontoMm,alvo.PontoMm)<=raio ? cruzamento : null;
        }

        public static DerivacaoRamal Encontrar(IReadOnlyList<Ponto> rota, Ponto inicioDoDesenho, Ponto cursor,
            double dn, IReadOnlyCollection<TrechoPrincipalRamal> tubos)
        {
            if (rota == null || rota.Count < 2 || tubos == null || !Medida.Positivo(dn)) return null;
            DerivacaoRamal melhor = null;
            double menor = double.PositiveInfinity;
            foreach (var tubo in tubos)
            {
                Ponto c = tubo.InicioMm, d = tubo.FimMm;
                double vx = d.X - c.X, vy = d.Y - c.Y;
                double largura = (dn + tubo.DiametroMm) / 2;
                for (int i = 1; i < rota.Count; i++)
                {
                    Ponto a = rota[i - 1], b = rota[i];
                    double ux = b.X - a.X, uy = b.Y - a.Y;
                    double dx = c.X - a.X, dy = c.Y - a.Y;
                    double det = ux * vy - uy * vx;
                    if (Math.Abs(det) > 1e-9)
                    {
                        double t = (dx * vy - dy * vx) / det;
                        double s = (dx * uy - dy * ux) / det;
                        if (t >= 0 && t <= 1 && s >= 0 && s <= 1)
                            Considerar(tubo.Projetar(c.X + s * vx, c.Y + s * vy, 0), null);
                    }
                    // Quando a borda encosta antes de os eixos cruzarem, a boca pertence ao ponto
                    // projetado na principal. Vale também para tubos que se aproximam paralelamente.
                    Considerar(tubo.Projetar(a.X, a.Y, 0), a);
                    Considerar(tubo.Projetar(b.X, b.Y, 0), b);
                }
                void Considerar(DerivacaoRamal candidata, Ponto? ponta)
                {
                    if (candidata == null) return;
                    Ponto p = candidata.PontoMm;
                    if (ponta.HasValue && RotaRamal.Horizontal(ponta.Value, p) > largura) return;
                    if (RotaRamal.Horizontal(inicioDoDesenho, p) <= largura &&
                        RotaRamal.Horizontal(cursor, p) > largura) return;
                    double dist = RotaRamal.Horizontal(cursor, p);
                    if (dist < menor) { melhor = candidata; menor = dist; }
                }
            }
            return melhor;
        }
    }
}
