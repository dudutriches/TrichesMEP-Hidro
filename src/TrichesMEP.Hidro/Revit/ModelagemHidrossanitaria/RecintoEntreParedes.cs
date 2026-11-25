using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class RecintoEntreParedes
    {
        internal static AmbienteImplantacao Ler(Document doc, Transform paraHost, Ponto sondaHostMm, Ponto pisoHostMm,
            string chaveFonte, Func<Element, bool> ativo, Func<ElementId, int> identidade)
        {
            // Alcance da busca local. Um recinto maior ou aberto precisa de delimitação espacial explícita.
            const double raioMm = 10000;
            var inv = paraHost.Inverse;
            var extremos = (from x in new[] {-raioMm, raioMm} from y in new[] {-raioMm, raioMm} from z in new[] {-2, 2}
                select inv.OfPoint(new Ponto(sondaHostMm.X + x, sondaHostMm.Y + y, sondaHostMm.Z + z).EmPes())).ToArray();
            var min = new XYZ(extremos.Min(p => p.X), extremos.Min(p => p.Y), extremos.Min(p => p.Z));
            var max = new XYZ(extremos.Max(p => p.X), extremos.Max(p => p.Y), extremos.Max(p => p.Z));
            var segmentos = new List<ParedeImplantacao>(); var retas = new List<ParedeImplantacao>();
            using (var caixa = new Outline(min,max))
            using (var filtro = new BoundingBoxIntersectsFilter(caixa))
            using (var coletor = new FilteredElementCollector(doc))
            using (var opts = new Options {DetailLevel = ViewDetailLevel.Fine})
            foreach (var parede in coletor.OfCategory(BuiltInCategory.OST_Walls).WhereElementIsNotElementType().WherePasses(filtro))
            {
                if (!ativo(parede)) continue;
                try
                {
                    var solidos = CorpoImplantacao.Solidos(parede.get_Geometry(opts), paraHost).ToArray();
                    if (solidos.Length == 0) return null;
                    foreach (var par in solidos)
                    {
                        var t = par.Item2;
                        var inversa = t.Inverse;
                        using (var plano = Plane.CreateByNormalAndOrigin(inversa.OfVector(XYZ.BasisZ), inversa.OfPoint(sondaHostMm.EmPes())))
                        using (var corte = BooleanOperationsUtils.CutWithHalfSpace(par.Item1, plano))
                        {
                            if (corte == null) return null;
                            foreach (var face in corte.Faces.Cast<Face>().OfType<PlanarFace>().Where(f =>
                                Math.Abs(t.OfPoint(f.Origin).Z * Medida.MmPorPe - sondaHostMm.Z) < 0.2 && t.OfVector(f.FaceNormal).Z < -0.99999))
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
                                            var s = new ParedeImplantacao(identidade(parede.Id), pts[i - 1], pts[i]);
                                            segmentos.Add(s);
                                            if (curva is Line) retas.Add(s);
                                        }
                                    }
                                    if (pontos.Count >= 3) loops.Add(pontos);
                                }
                                if (ColetorLayoutSanitario.ContemXY(loops, sondaHostMm)) return null;
                            }
                        }
                    }
                }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException) { return null; }
                catch (Autodesk.Revit.Exceptions.ArgumentException) { return null; }
            }
            return RecintoRetangular.Reconhecer(chaveFonte, sondaHostMm, pisoHostMm, segmentos, retas);
        }
    }
}
