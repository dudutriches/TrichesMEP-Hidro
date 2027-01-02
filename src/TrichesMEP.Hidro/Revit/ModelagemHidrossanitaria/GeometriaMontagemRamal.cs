using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class FalhaReversaoPrevia : Exception
    {
        internal FalhaReversaoPrevia() : base("O Revit não confirmou a reversão do ensaio das peças.") { }
    }

    /// <summary>Coordenadas da família efetivamente criada. Nenhuma face, aresta ou instância do documento escapa ao rollback.</summary>
    internal sealed class PecaFisicaRamal
    {
        internal readonly string Familia;
        internal readonly XYZ[][] Arestas;
        internal readonly XYZ[] Triangulos;

        internal readonly XYZ BocaLateral;
        private PecaFisicaRamal(string familia, XYZ[][] arestas, XYZ[] triangulos, XYZ bocaLateral = null)
        { Familia = familia; Arestas = arestas; Triangulos = triangulos; BocaLateral = bocaLateral; }
        internal PecaFisicaRamal ComBoca(XYZ boca) => new PecaFisicaRamal(Familia, Arestas, Triangulos, boca);

        internal PecaFisicaRamal Transformar(Func<XYZ, XYZ> transformar) => new PecaFisicaRamal(Familia,
            Arestas.Select(a => a.Select(transformar).ToArray()).ToArray(), Triangulos.Select(transformar).ToArray(),
            BocaLateral == null ? null : transformar(BocaLateral));

        internal static PecaFisicaRamal Ler(FamilyInstance instancia)
        {
            var arestas = new List<XYZ[]>();
            var triangulos = new List<XYZ>();
            void Malha(Mesh malha, Transform t)
            {
                if (malha == null) return;
                for (int i = 0; i < malha.NumTriangles; i++)
                {
                    MeshTriangle face = malha.get_Triangle(i);
                    for (int j = 0; j < 3; j++) triangulos.Add(t.OfPoint(face.get_Vertex(j)));
                }
            }
            void Ler(GeometryElement geometria, Transform t)
            {
                if (geometria == null) return;
                foreach (GeometryObject objeto in geometria)
                {
                    if (objeto is GeometryInstance aninhada) Ler(aninhada.GetSymbolGeometry(), t.Multiply(aninhada.Transform));
                    else if (objeto is Solid solido)
                    {
                        foreach (Edge aresta in solido.Edges) arestas.Add(aresta.Tessellate().Select(t.OfPoint).ToArray());
                        foreach (Face face in solido.Faces) Malha(face.Triangulate(), t);
                    }
                    else if (objeto is Mesh malha) Malha(malha, t);
                    else if (objeto is Curve linha && linha.IsBound) arestas.Add(linha.Tessellate().Select(t.OfPoint).ToArray());
                }
            }
            using (var opcoes = new Options { DetailLevel = ViewDetailLevel.Fine })
                Ler(instancia.get_Geometry(opcoes), Transform.Identity);
            if (triangulos.Count == 0 && !arestas.Any(a => a.Length >= 2))
                throw new InvalidOperationException($"A família {instancia.Symbol.FamilyName} não forneceu geometria para a prévia.");
            return new PecaFisicaRamal(instancia.Symbol.FamilyName, arestas.ToArray(), triangulos.ToArray());
        }
    }

    internal sealed class GeometriaMontagemRamal
    {
        internal readonly (XYZ Inicio, XYZ Fim, double Diametro)[] Tubos;
        internal readonly PecaFisicaRamal[] Pecas;
        private GeometriaMontagemRamal(Document doc, ResultadoMontagemRamal resultado)
        {
            Tubos = resultado.TubosIds.Select(id =>
            {
                var tubo = (Pipe)doc.GetElement(id);
                Curve eixo = ((LocationCurve)tubo.Location).Curve;
                double diametro = tubo.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER)?.AsDouble() ?? 0;
                return (eixo.GetEndPoint(0), eixo.GetEndPoint(1), diametro > 0 ? diametro : tubo.Diameter);
            }).ToArray();
            Pecas = resultado.ConexoesIds.OfType<ElementId>().Distinct().Select(id => PecaFisicaRamal.Ler((FamilyInstance)doc.GetElement(id))).ToArray();
        }

        /// <summary>Executar no contexto da API, protegendo a sessão das notificações do próprio ensaio.</summary>
        internal static GeometriaMontagemRamal Ensaiar(Document doc, Func<ResultadoMontagemRamal> montar)
        {
            using (var grupo = new TransactionGroup(doc, "Conferir as peças da prévia do ramal"))
            {
                if (grupo.Start() != TransactionStatus.Started) throw new InvalidOperationException("Não foi possível iniciar a prévia das peças.");
                try { return new GeometriaMontagemRamal(doc, montar()); }
                finally
                {
                    if (grupo.RollBack() != TransactionStatus.RolledBack)
                        throw new FalhaReversaoPrevia();
                }
            }
        }
    }
}
