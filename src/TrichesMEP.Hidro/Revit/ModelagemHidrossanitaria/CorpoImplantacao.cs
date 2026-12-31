using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class CorpoImplantacao
    {
        // Projeção conservadora do exterior dos sólidos visíveis; não inclui linhas simbólicas nem conectores.
        internal static GeometriaPecaImplantacao Ler(Element e, Transform paraHost, int id, TipoPecaSanitaria tipo, bool fixa)
        {
            var pontos = new List<Ponto>();
            bool recuperado = false;
            // Algumas famílias sanitárias só exibem o sólido no detalhe fino.
            foreach (var detalhe in new[] { ViewDetailLevel.Medium, ViewDetailLevel.Fine })
            using (var opts = new Options { DetailLevel = detalhe, IncludeNonVisibleObjects = false })
            {
                var geometria = e.get_Geometry(opts);
                foreach (var par in Solidos(geometria, paraHost))
                    foreach (Edge aresta in par.Item1.Edges)
                        foreach (XYZ p in aresta.Tessellate()) pontos.Add(par.Item2.OfPoint(p).EmMm());
                if (pontos.Count == 0) continue;
                recuperado = detalhe == ViewDetailLevel.Fine;
                break;
            }
            var f = e as FamilyInstance;
            var local = (e.Location as LocationPoint)?.Point;
            if (pontos.Count == 0 && local == null) return null;
            double z = pontos.Count == 0 ? paraHost.OfPoint(local).EmMm().Z : pontos.Min(p => p.Z);
            var casco = Envoltoria(pontos, z);
            Ponto? eixo = null;
            Ponto centro = local == null ? pontos[0] : paraHost.OfPoint(local).EmMm();
            if (casco.Count >= 3)
                centro = RetanguloOrientado(casco, out eixo);
            var frente = f == null ? null : Horizontal(paraHost.OfVector(f.FacingOrientation));
            if (recuperado && tipo == TipoPecaSanitaria.Bacia && local != null)
                frente = FrenteDaBacia(frente, paraHost.OfPoint(local).EmMm(), centro);
            // Algumas louças hospedadas por face usam FacingOrientation como eixo vertical.
            // A face vertical em que a bacia encosta define para onde ela se projeta no ambiente.
            if (!frente.HasValue && tipo == TipoPecaSanitaria.Bacia && f?.Host is Wall parede && f.HostFace != null &&
                parede.GetGeometryObjectFromReference(f.HostFace) is PlanarFace face && Math.Abs(face.FaceNormal.Z) < 1e-6)
                frente = Horizontal(paraHost.OfVector(face.FaceNormal));
            string nome = ColetorPecasSanitarias.TextoComparavel(f == null ? e.Name : ColetorPecasSanitarias.Nome(f));
            bool linear = (tipo == TipoPecaSanitaria.RaloSeco || tipo == TipoPecaSanitaria.RaloSifonado) &&
                System.Text.RegularExpressions.Regex.IsMatch(nome, @"\b(linear|canaleta)\b");
            return new GeometriaPecaImplantacao(id, tipo, centro)
            {
                Frente = frente,
                EixoLongitudinal = linear ? eixo : null,
                ContornoMm = casco,
                Fixa = fixa,
                RaloLinear = linear
            };
        }

        internal static IEnumerable<Tuple<Solid, Transform>> Solidos(GeometryElement raiz, Transform paraHost)
        {
            if (raiz == null) yield break;
            foreach (var obj in raiz)
            {
                if (obj is Solid s && s.Faces.Size > 0 && s.Edges.Size > 0)
                    yield return Tuple.Create(s, paraHost);
                if (obj is GeometryInstance i)
                    foreach (var filho in Solidos(i.GetSymbolGeometry(), paraHost.Multiply(i.Transform))) yield return filho;
            }
        }

        // Há famílias com inserção na parede e FacingOrientation voltada para trás.
        private static Ponto? FrenteDaBacia(Ponto? frente, Ponto origem, Ponto centro)
        {
            if (!frente.HasValue) return null;
            var v = frente.Value;
            double dx = centro.X - origem.X, dy = centro.Y - origem.Y;
            if (dx * v.X + dy * v.Y < -100 && Math.Abs(dx * v.Y - dy * v.X) < 1)
                return new Ponto(-v.X, -v.Y, 0);
            return v;
        }

        private static Ponto? Horizontal(XYZ direcao)
        {
            double norma = Math.Sqrt(direcao.X * direcao.X + direcao.Y * direcao.Y);
            return norma < 1e-6 ? (Ponto?)null : new Ponto(direcao.X / norma, direcao.Y / norma, 0);
        }

        internal static IReadOnlyList<Ponto> Envoltoria(IEnumerable<Ponto> pontos, double z)
        {
            var ordenados = pontos.Select(p => (x: Math.Round(p.X, 3), y: Math.Round(p.Y, 3))).Distinct()
                .OrderBy(p => p.x).ThenBy(p => p.y).Select(p => new Ponto(p.x, p.y, z)).ToList();
            if (ordenados.Count < 3) return Array.Empty<Ponto>();
            List<Ponto> Lado(IEnumerable<Ponto> sequencia)
            {
                var lado = new List<Ponto>();
                foreach (var c in sequencia)
                {
                    while (lado.Count >= 2)
                    {
                        var a = lado[lado.Count - 2]; var b = lado[lado.Count - 1];
                        if ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X) > 0) break;
                        lado.RemoveAt(lado.Count - 1);
                    }
                    lado.Add(c);
                }
                lado.RemoveAt(lado.Count - 1);
                return lado;
            }
            var casco = Lado(ordenados);
            ordenados.Reverse();
            casco.AddRange(Lado(ordenados));
            return casco.Count >= 3 ? casco.ToArray() : Array.Empty<Ponto>();
        }

        // Retângulo mínimo no plano do corpo real, preservando o eixo do ralo independentemente da rotação da instância.
        internal static Ponto RetanguloOrientado(IReadOnlyList<Ponto> casco, out Ponto? eixo)
        {
            double menor = double.PositiveInfinity;
            Ponto centro = casco[0]; eixo = null;
            for (int i = 0; i < casco.Count; i++)
            {
                var a = casco[i]; var b = casco[(i + 1) % casco.Count];
                double x = b.X - a.X, y = b.Y - a.Y, norma = Math.Sqrt(x * x + y * y);
                if (norma <= Medida.Epsilon) continue;
                x /= norma; y /= norma;
                double uMin = double.PositiveInfinity, uMax = double.NegativeInfinity;
                double vMin = double.PositiveInfinity, vMax = double.NegativeInfinity;
                foreach (var p in casco)
                {
                    double u = p.X * x + p.Y * y, v = -p.X * y + p.Y * x;
                    uMin = Math.Min(uMin, u); uMax = Math.Max(uMax, u);
                    vMin = Math.Min(vMin, v); vMax = Math.Max(vMax, v);
                }
                double du = uMax - uMin, dv = vMax - vMin;
                if (du * dv >= menor) continue;
                menor = du * dv;
                double uc = (uMin + uMax) / 2, vc = (vMin + vMax) / 2;
                centro = new Ponto(uc * x - vc * y, uc * y + vc * x, a.Z);
                eixo = Math.Abs(du - dv) < 0.05 * Math.Max(du, dv) ? (Ponto?)null :
                    du > dv ? new Ponto(x, y, 0) : new Ponto(-y, x, 0);
            }
            return centro;
        }
    }
}
