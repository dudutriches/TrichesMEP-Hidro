using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    internal static class LigacaoCaixaSanitaria
    {
        // Usa as normais externas das bocas. A chegada permanece do lado externo da face de entrada.
        internal static List<Ponto> Calcular(PecaSanitaria fonte, EntradaCaixaSanitaria entrada, int dn)
        {
            Ponto saida = fonte.SaidaMm, fim = entrada.PontoMm;
            var eixoFinal = entrada.Direcao;
            if (eixoFinal.HasValue && (!Medida.Finito(eixoFinal.Value) || Math.Abs(eixoFinal.Value.Z) > 0.1)) return null;
            if (eixoFinal.HasValue && Projecao(fim, saida, eixoFinal.Value) < -Medida.Epsilon) return null;
            bool vertical = fonte.DirecaoSaida.HasValue && fonte.DirecaoSaida.Value.Z < -0.999999;
            var eixoInicial = vertical ? null : fonte.DirecaoSaida;
            if (eixoInicial.HasValue && eixoInicial.Value.Z < -DeclividadeRamal.MinimoUsual(dn) / 100)
                saida = new Ponto(saida.X + 2 * dn * eixoInicial.Value.X, saida.Y + 2 * dn * eixoInicial.Value.Y,
                    saida.Z + 2 * dn * eixoInicial.Value.Z);
            foreach (double guia in new[] { 2.0, 5.0, 9.0, 15.0, 25.0 })
            {
                var vertices = new List<Ponto> { saida };
                if (eixoInicial.HasValue) vertices.Add(Deslocar(saida, eixoInicial.Value, guia * dn));
                if (eixoFinal.HasValue) vertices.Add(Deslocar(fim, eixoFinal.Value, guia * dn));
                vertices.Add(fim);
                var planta = ConcordarCurvas(vertices, dn);
                if (planta == null || (eixoFinal.HasValue && planta.Any(p => Projecao(fim, p, eixoFinal.Value) < -Medida.Epsilon))) continue;
                double comprimento = 0;
                for (int j = 1; j < planta.Count; j++) comprimento += RotaRamal.Horizontal(planta[j - 1], planta[j]);
                double declive = DeclividadeRamal.MinimoUsual(dn) / 100;
                double excesso = saida.Z - fim.Z - comprimento * declive;
                if (excesso < -1e-7 || (vertical && excesso < 2 * dn)) continue;
                // Pequeno saldo de cota cabe numa declividade constante. Reservar espaço para as duas curvas quando houver queda vertical.
                int indiceDescida = excesso < 2 * dn ? -1 : eixoInicial.HasValue ? 1 : 0;
                if (indiceDescida < 0) declive = (saida.Z - fim.Z) / comprimento;
                if (indiceDescida == planta.Count - 1)
                    planta.Insert(1, new Ponto((saida.X + fim.X) / 2, (saida.Y + fim.Y) / 2, 0));
                var rota = new List<Ponto> { fonte.SaidaMm };
                if (!saida.Equals(fonte.SaidaMm)) rota.Add(saida);
                double z = saida.Z;
                for (int j = 0; j < planta.Count; j++)
                {
                    if (j > 0)
                    {
                        z -= RotaRamal.Horizontal(planta[j - 1], planta[j]) * declive;
                        rota.Add(j == planta.Count - 1 ? fim : new Ponto(planta[j].X, planta[j].Y, z));
                    }
                    if (j == indiceDescida)
                    {
                        z -= excesso;
                        rota.Add(new Ponto(planta[j].X, planta[j].Y, z));
                    }
                }
                return rota;
            }
            return null;
        }

        private static double Projecao(Ponto a, Ponto b, Ponto dir) => (b.X - a.X) * dir.X + (b.Y - a.Y) * dir.Y;

        private static Ponto Deslocar(Ponto a, Ponto dir, double mm)
        {
            double norma = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
            return new Ponto(a.X + dir.X / norma * mm, a.Y + dir.Y / norma * mm, 0);
        }

        // Arredonda cada quina do polígono de controle; cada mudança em planta tem no máximo 45°.
        private static List<Ponto> ConcordarCurvas(List<Ponto> vertices, int dn)
        {
            var rota = new List<Ponto> { vertices[0] };
            for (int i = 1; i < vertices.Count; i++)
            {
                var a = vertices[i - 1];
                var b = vertices[i];
                double ab = RotaRamal.Horizontal(a, b);
                if (!Medida.Finito(ab) || ab < 2 * dn - 1e-7) return null;
                double ux = (b.X - a.X) / ab, uy = (b.Y - a.Y) / ab;
                var dir = new Ponto(ux, uy, 0);
                if (i == vertices.Count - 1)
                {
                    if (Projecao(rota.Last(), b, dir) < 2 * dn - 1e-7) return null;
                    rota.Add(b);
                    break;
                }
                var c = vertices[i + 1];
                double bc = RotaRamal.Horizontal(b, c);
                if (!Medida.Finito(bc) || bc < 2 * dn - 1e-7) return null;
                double vx = (c.X - b.X) / bc, vy = (c.Y - b.Y) / bc;
                double angulo = Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
                if (Math.Abs(angulo) <= Math.PI / 4 + 1e-8)
                {
                    if (Projecao(rota.Last(), b, dir) < 2 * dn - 1e-7) return null;
                    rota.Add(b);
                    continue;
                }
                if (Math.Abs(angulo) > 0.98 * Math.PI) return null;
                int passos = (int)Math.Ceiling(Math.Abs(angulo) / (Math.PI / 4));
                double raio = dn / Math.Sin(Math.Abs(angulo) / (2 * passos));
                double recuo = raio * Math.Tan(Math.Abs(angulo) / 2);
                if (recuo + 2 * dn > Math.Min(bc, Projecao(rota.Last(), b, dir))) return null;
                var inicio = new Ponto(b.X - ux * recuo, b.Y - uy * recuo, 0);
                double lado = Math.Sign(angulo), cx = inicio.X - lado * uy * raio, cy = inicio.Y + lado * ux * raio;
                double radial = Math.Atan2(inicio.Y - cy, inicio.X - cx);
                rota.Add(inicio);
                for (int j = 1; j <= passos; j++)
                    rota.Add(new Ponto(cx + raio * Math.Cos(radial + angulo * j / passos),
                        cy + raio * Math.Sin(radial + angulo * j / passos), 0));
            }
            return rota;
        }
    }
}
