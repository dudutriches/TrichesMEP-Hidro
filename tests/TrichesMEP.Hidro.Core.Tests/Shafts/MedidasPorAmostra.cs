using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A geometria do conferente: definição e amostra, de 10 em 10 mm. Nada aqui chama a geometria do produto.</summary>
    internal static class MedidasPorAmostra
    {
        internal const double PassoMm = 10;

        internal static double Planta(Ponto a, Ponto b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        /// <summary>Do ponto à região: zero dentro dela, e até a borda fora dela ou num furo.</summary>
        internal static double AteMm(Ponto p, RegiaoEmPlanta regiao)
        {
            if (Dentro(p, regiao.Contorno) && !regiao.Furos.Any(f => Dentro(p, f))) return 0;
            return regiao.Furos.Append(regiao.Contorno)
                .Min(borda => borda.Select((q, i) => AteOLado(p, q, borda[(i + 1) % borda.Count])).Min());
        }

        internal static bool Dentro(Ponto p, IReadOnlyList<Ponto> borda)
        {
            bool dentro = false;
            for (int i = 0, j = borda.Count - 1; i < borda.Count; j = i++)
                if (borda[i].Y > p.Y != borda[j].Y > p.Y &&
                    p.X < (borda[j].X - borda[i].X) * (p.Y - borda[i].Y) / (borda[j].Y - borda[i].Y) + borda[i].X) dentro = !dentro;
            return dentro;
        }

        private static double AteOLado(Ponto p, Ponto a, Ponto b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (dx * dx + dy * dy);
            t = Math.Max(0, Math.Min(1, t));
            return Planta(p, new Ponto(a.X + t * dx, a.Y + t * dy, 0));
        }

        /// <summary>Os vértices e, entre eles, um ponto a cada 10 mm ou menos, com a cota.</summary>
        internal static IEnumerable<Ponto> AoLongo(IReadOnlyList<Ponto> eixo) => eixo.Skip(1).SelectMany((b, i) =>
        {
            var a = eixo[i];
            int partes = Math.Max(1, (int)Math.Ceiling((Planta(a, b) + Math.Abs(a.Z - b.Z)) / PassoMm));
            return Enumerable.Range(0, partes + 1).Select(k => new Ponto(a.X + (b.X - a.X) * k / partes, a.Y + (b.Y - a.Y) * k / partes,
                a.Z + (b.Z - a.Z) * k / partes));
        });

        /// <summary>Do ponto ao sólido do elemento, que é a região dele do fundo ao topo.</summary>
        internal static double AteOSolidoMm(Ponto p, Prisma elemento)
        {
            double naVertical = Math.Max(0, Math.Max(elemento.FundoMm - p.Z, p.Z - elemento.TopoMm));
            double naPlanta = AteMm(p, elemento.Regiao);
            return Math.Sqrt(naVertical * naVertical + naPlanta * naPlanta);
        }

        /// <summary>A malha do retângulo de quatro cantos, com as bordas recuadas ou, com recuo negativo, crescidas.</summary>
        internal static IEnumerable<Ponto> Malha(IReadOnlyList<Ponto> r, double recuoMm)
        {
            double largura = Planta(r[0], r[1]), fundo = Planta(r[1], r[2]);
            int colunas = (int)Math.Ceiling(largura / PassoMm), linhas = (int)Math.Ceiling(fundo / PassoMm);
            for (int i = 0; i <= colunas; i++)
            for (int j = 0; j <= linhas; j++)
                yield return NoRetangulo(r, recuoMm + (largura - 2 * recuoMm) * i / colunas, recuoMm + (fundo - 2 * recuoMm) * j / linhas);
        }

        /// <summary>O ponto a tantos milímetros do primeiro canto, ao longo do primeiro e do segundo lado.</summary>
        internal static Ponto NoRetangulo(IReadOnlyList<Ponto> r, double aoLongo, double paraFrente)
        {
            double largura = Planta(r[0], r[1]), fundo = Planta(r[1], r[2]);
            return new Ponto(r[0].X + (r[1].X - r[0].X) * aoLongo / largura + (r[2].X - r[1].X) * paraFrente / fundo,
                r[0].Y + (r[1].Y - r[0].Y) * aoLongo / largura + (r[2].Y - r[1].Y) * paraFrente / fundo, 0);
        }

        /// <summary>Até 600 mm em frente ao vão, dos dois lados, sem contar o recuo de cada ponta.</summary>
        internal static bool NaFrente(Ponto p, RegiaoEmPlanta vao, double recuoMm, double margemMm = 0)
        {
            var c = vao.Contorno;
            if (Planta(c[0], c[1]) < Planta(c[1], c[2])) c = new[] { c[1], c[2], c[3], c[0] };
            double largura = Planta(c[0], c[1]), espessura = Planta(c[1], c[2]);
            recuoMm = Math.Min(recuoMm, largura / 3);
            double aoLongo = ((p.X - c[0].X) * (c[1].X - c[0].X) + (p.Y - c[0].Y) * (c[1].Y - c[0].Y)) / largura;
            double paraFrente = ((p.X - c[0].X) * (c[3].X - c[0].X) + (p.Y - c[0].Y) * (c[3].Y - c[0].Y)) / espessura;
            return aoLongo > recuoMm - margemMm && aoLongo < largura - recuoMm + margemMm &&
                paraFrente > -600 - margemMm && paraFrente < espessura + 600 + margemMm;
        }

        /// <summary>O menor vão entre dois eixos, com a cota: amostra de um contra o segmento do outro.</summary>
        internal static double EntreEixosMm(IReadOnlyList<Ponto> a, IReadOnlyList<Ponto> b)
        {
            double menor = double.PositiveInfinity;
            foreach (var p in AoLongo(a))
                for (int i = 1; i < b.Count; i++)
                {
                    double dx = b[i].X - b[i - 1].X, dy = b[i].Y - b[i - 1].Y, dz = b[i].Z - b[i - 1].Z;
                    double t = (p.X - b[i - 1].X) * dx + (p.Y - b[i - 1].Y) * dy + (p.Z - b[i - 1].Z) * dz;
                    t = Math.Max(0, Math.Min(1, t / (dx * dx + dy * dy + dz * dz)));
                    double x = b[i - 1].X + t * dx - p.X, y = b[i - 1].Y + t * dy - p.Y, z = b[i - 1].Z + t * dz - p.Z;
                    menor = Math.Min(menor, x * x + y * y + z * z);
                }
            return Math.Sqrt(menor);
        }

        /// <summary>Quanto o eixo gira no vértice, em graus e no espaço.</summary>
        internal static double GiroGraus(Ponto a, Ponto b, Ponto c)
        {
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - b.X, vy = c.Y - b.Y, vz = c.Z - b.Z;
            double cosseno = (ux * vx + uy * vy + uz * vz) / Math.Sqrt((ux * ux + uy * uy + uz * uz) * (vx * vx + vy * vy + vz * vz));
            return Math.Acos(Math.Max(-1, Math.Min(1, cosseno))) * 180 / Math.PI;
        }
    }
}
