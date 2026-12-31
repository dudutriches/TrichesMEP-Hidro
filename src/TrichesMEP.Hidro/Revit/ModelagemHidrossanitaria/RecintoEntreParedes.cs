using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class RecintoEntreParedes
    {
        // Uma instância por fonte e seleção. Nunca reter objetos de geometria do Revit entre leituras.
        private sealed class Secao
        {
            internal readonly List<ParedeImplantacao> Lados = new List<ParedeImplantacao>();
            internal readonly List<ParedeImplantacao> Retas = new List<ParedeImplantacao>();
            internal readonly List<List<IReadOnlyList<Ponto>>> Faces = new List<List<IReadOnlyList<Ponto>>>();
        }

        private readonly Dictionary<(int Id, double Z), Secao> _cortes = new Dictionary<(int, double), Secao>();
        private readonly List<AmbienteImplantacao> _fechados = new List<AmbienteImplantacao>();

        internal AmbienteImplantacao Ler(Document doc, Transform paraHost, Ponto sondaHostMm, Ponto pisoHostMm,
            string chaveFonte, Func<Element, bool> ativo, Func<ElementId, int> identidade)
        {
            // O recinto já foi conferido por inteiro nessa mesma fonte, fase e seleção.
            foreach (var sala in _fechados)
                if (MesmaSala(sala, sondaHostMm, pisoHostMm.Z)) return sala;
            var inv = paraHost.Inverse;
            var sonda = inv.OfPoint(sondaHostMm.EmPes()).EmMm();
            var piso = inv.OfPoint(pisoHostMm.EmPes()).EmMm();
            using (var opts = new Options { DetailLevel = ViewDetailLevel.Fine })
            {
                if (Math.Abs(paraHost.BasisZ.Z - 1) > 1e-8) return null;
                // Primeiro o entorno imediato. Só recorra aos 10 m se o corte não fechou uma sala com porta.
                var local = ComPortas(doc, sonda, piso, chaveFonte, ativo, opts);
                if (local != null)
                {
                    var pontos = local.ContornosMm[0].Select(p => paraHost.OfPoint(p.EmPes()).EmMm()).ToArray();
                    var fechado = new AmbienteImplantacao(local.Id, new[] { pontos }, local.Paredes.Select(w => Transformar(w, paraHost, identidade)).ToList());
                    _fechados.Add(fechado);
                    return fechado;
                }
                var paredes = Proximos(doc, sonda, 10000, BuiltInCategory.OST_Walls, ativo);
                if (paredes.Count < 4) return null;
                var secoes = paredes.Select(p => Cortar(p, sonda.Z, opts)).ToList();
                if (secoes.All(s => s != null))
                {
                    if (secoes.Any(s => s.Faces.Any(f => ColetorLayoutSanitario.ContemXY(f, sonda)))) return null;
                    ParedeImplantacao NoHost(ParedeImplantacao w) => Transformar(w, paraHost, identidade);
                    var retas = secoes.SelectMany(s => s.Retas).ToDictionary(w => w, NoHost);
                    var lados = secoes.SelectMany(s => s.Lados).Select(w => retas.TryGetValue(w, out var r) ? r : NoHost(w)).ToList();
                    var sala = RecintoRetangular.Reconhecer(chaveFonte, sondaHostMm, pisoHostMm, lados, retas.Values);
                    if (sala != null) return sala;
                }
                return null;
            }
        }

        private static bool MesmaSala(AmbienteImplantacao sala, Ponto sonda, double piso)
        {
            var pontos = sala.ContornosMm[0];
            if (Math.Abs(pontos[0].Z - piso) > Medida.Epsilon ||
                !ColetorLayoutSanitario.ContemXY(sala.ContornosMm, sonda)) return false;
            // Se a sonda cair na própria face ou no vão, mantenha a leitura completa.
            for (int i = 0; i < pontos.Count; i++)
            {
                var a = pontos[i]; var b = pontos[(i + 1) % pontos.Count];
                double x = b.X - a.X, y = b.Y - a.Y;
                if (Math.Abs((sonda.X - a.X) * y - (sonda.Y - a.Y) * x) <= Math.Sqrt(x*x + y*y)) return false;
            }
            return true;
        }

        private static ParedeImplantacao Transformar(ParedeImplantacao w, Transform t, Func<ElementId, int> identidade) =>
            new ParedeImplantacao(identidade(new ElementId(w.Id)), t.OfPoint(w.InicioMm.EmPes()).EmMm(), t.OfPoint(w.FimMm.EmPes()).EmMm());

        private static List<Element> Proximos(Document doc, Ponto p, double raio, BuiltInCategory categoria, Func<Element, bool> ativo)
        {
            var delta = new XYZ(raio, raio, 2) / Medida.MmPorPe;
            using (var caixa = new Outline(p.EmPes() - delta, p.EmPes() + delta))
            using (var filtro = new BoundingBoxIntersectsFilter(caixa))
            using (var coletor = new FilteredElementCollector(doc))
                return coletor.OfCategory(categoria).WhereElementIsNotElementType().WherePasses(filtro).Where(ativo).ToList();
        }

        private AmbienteImplantacao ComPortas(Document doc, Ponto sonda, Ponto piso, string fonte, Func<Element, bool> ativo, Options opts)
        {
            const double raio = 3500;
            var portas = Proximos(doc, sonda, raio, BuiltInCategory.OST_Doors, ativo)
                .Select(e => e.get_BoundingBox(null)).Where(b => b != null).ToList();
            if (portas.Count == 0) return null;
            var baixo = new Ponto(sonda.X, sonda.Y, piso.Z + 100);
            var paredes = Proximos(doc, sonda, raio, BuiltInCategory.OST_Walls, ativo)
                .Concat(Proximos(doc, baixo, raio, BuiltInCategory.OST_Walls, ativo)).GroupBy(p => p.Id.IntegerValue);
            var faces = new List<ParedeImplantacao>();
            var incertas = new List<BoundingBoxXYZ>();
            foreach (var grupo in paredes)
            foreach (double z in new[] { baixo.Z, sonda.Z })
            {
                var parede = grupo.First();
                var secao = Cortar(parede, z, opts);
                if (secao == null || secao.Lados.Count != secao.Retas.Count || !RecintoOrtogonal.Alinhadas(secao.Retas))
                    incertas.Add(parede.get_BoundingBox(null));
                else
                {
                    if (secao.Faces.Any(f => ColetorLayoutSanitario.ContemXY(f, sonda))) return null;
                    faces.AddRange(secao.Retas);
                }
            }
            var sala = RecintoOrtogonal.Reconhecer(fonte, sonda, piso.Z, faces,
                vao => portas.Any(p => ConfirmaPorta(doc, vao, p, opts)));
            if (sala == null) return null;
            var pontos = sala.ContornosMm[0];
            if (pontos.Any(p => Math.Abs(p.X - sonda.X) >= raio || Math.Abs(p.Y - sonda.Y) >= raio)) return null;
            return incertas.Any(b => b == null || Sobrepoe(b, pontos)) ? null : sala;
        }

        private static bool Sobrepoe(BoundingBoxXYZ b, IReadOnlyList<Ponto> pontos)
        {
            var min = b.Min.EmMm(); var max = b.Max.EmMm();
            return min.X <= pontos.Max(p => p.X) && min.Y <= pontos.Max(p => p.Y) &&
                max.X >= pontos.Min(p => p.X) && max.Y >= pontos.Min(p => p.Y);
        }

        private bool ConfirmaPorta(Document doc, ParedeImplantacao vao, BoundingBoxXYZ porta, Options opts)
        {
            var a = vao.InicioMm; var b = vao.FimMm;
            var min = porta.Min.EmMm(); var max = porta.Max.EmMm();
            if (a.X < min.X - 1 || a.Y < min.Y - 1 || b.X > max.X + 1 || b.Y > max.Y + 1) return false;
            // A abertura deve atravessar a parede da própria porta e ter uma verga contínua acima do marco.
            var alta = Cortar(doc.GetElement(new ElementId(vao.Id)), max.Z + 10, opts);
            return alta != null && alta.Retas.Any(r => CobreVao(r, a, b));
        }

        private static bool CobreVao(ParedeImplantacao reta, Ponto a, Ponto b)
        {
            var p = reta.InicioMm; var q = reta.FimMm;
            if (a.X == b.X)
                return Math.Abs(p.X - a.X) < 1 && Math.Abs(q.X - a.X) < 1 &&
                    Math.Min(p.Y,q.Y) <= a.Y + 1 && Math.Max(p.Y,q.Y) >= b.Y - 1;
            return Math.Abs(p.Y - a.Y) < 1 && Math.Abs(q.Y - a.Y) < 1 &&
                Math.Min(p.X,q.X) <= a.X + 1 && Math.Max(p.X,q.X) >= b.X - 1;
        }

        private Secao Cortar(Element parede, double z, Options opts)
        {
            var chave = (parede.Id.IntegerValue, z);
            if (_cortes.TryGetValue(chave, out var secao)) return secao;
            try
            {
                foreach (var par in CorpoImplantacao.Solidos(parede.get_Geometry(opts), Transform.Identity))
                {
                    if (secao == null) secao = new Secao();
                    var t = par.Item2;
                    var inv = t.Inverse;
                    using (var plano = Plane.CreateByNormalAndOrigin(inv.OfVector(XYZ.BasisZ), inv.OfPoint(new XYZ(0,0,z / Medida.MmPorPe))))
                    using (var corte = BooleanOperationsUtils.CutWithHalfSpace(par.Item1, plano))
                    {
                        if (corte == null) return _cortes[chave] = null;
                        foreach (var face in corte.Faces.Cast<Face>().OfType<PlanarFace>().Where(f =>
                            Math.Abs(t.OfPoint(f.Origin).Z * Medida.MmPorPe - z) < 0.2 && t.OfVector(f.FaceNormal).Z < -0.99999))
                            LerFace(secao, face, t, parede.Id.IntegerValue);
                    }
                }
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { secao = null; }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { secao = null; }
            return _cortes[chave] = secao;
        }

        private static void LerFace(Secao secao, PlanarFace face, Transform t, int id)
        {
            var loops = new List<IReadOnlyList<Ponto>>();
            foreach (var loop in face.GetEdgesAsCurveLoops())
            {
                var pontos = new List<Ponto>();
                foreach (var curva in loop)
                {
                    var pts = curva.Tessellate().Select(p => t.OfPoint(p).EmMm()).ToArray();
                    pontos.AddRange(pts.Take(pts.Length - 1));
                    for (int i = 1; i < pts.Length; i++)
                    {
                        var s = new ParedeImplantacao(id, pts[i - 1], pts[i]);
                        secao.Lados.Add(s);
                        if (curva is Line) secao.Retas.Add(s);
                    }
                }
                if (pontos.Count >= 3) loops.Add(pontos);
            }
            secao.Faces.Add(loops);
        }
    }
}
