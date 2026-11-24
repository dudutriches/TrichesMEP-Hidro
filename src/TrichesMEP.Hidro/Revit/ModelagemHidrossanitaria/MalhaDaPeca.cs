using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Triângulos do corpo de um elemento, em milímetros nas coordenadas do modelo, para a prévia 3D da peça.</summary>
    internal static class MalhaDaPeca
    {
        /// <summary>Soma a peça e os componentes compartilhados dentro dela, cuja geometria o Revit não entrega com a do pai.</summary>
        internal static void Ler(FamilyInstance peca, List<Ponto> vertices, List<int> triangulos, List<IReadOnlyList<Ponto>> arestas)
        {
            var fila = new Queue<FamilyInstance>(new[] { peca });
            var vistos = new HashSet<int>();
            using (var opcoes = new Options { DetailLevel = ViewDetailLevel.Fine })
                while (fila.Count > 0)
                {
                    var atual = fila.Dequeue();
                    if (atual == null || !vistos.Add(atual.Id.IntegerValue)) continue;
                    Somar(atual.get_Geometry(opcoes), vertices, triangulos, arestas);
                    foreach (var id in atual.GetSubComponentIds()) fila.Enqueue(atual.Document.GetElement(id) as FamilyInstance);
                }
        }

        private static void Somar(GeometryElement geometria, List<Ponto> vertices, List<int> triangulos, List<IReadOnlyList<Ponto>> arestas)
        {
            if (geometria == null) return;
            foreach (GeometryObject objeto in geometria)
            {
                if (objeto is GeometryInstance instancia) Somar(instancia.GetInstanceGeometry(), vertices, triangulos, arestas);
                else if (objeto is Solid solido)
                {
                    foreach (Face face in solido.Faces) Somar(face.Triangulate(), vertices, triangulos);
                    foreach (Edge aresta in solido.Edges) arestas.Add(aresta.Tessellate().Select(p => p.EmMm()).ToArray());
                }
                else if (objeto is Mesh malha) Somar(malha, vertices, triangulos);
            }
        }

        private static void Somar(Mesh malha, List<Ponto> vertices, List<int> triangulos)
        {
            if (malha == null) return;
            int primeiro = vertices.Count;
            foreach (XYZ v in malha.Vertices) vertices.Add(v.EmMm());
            for (int i = 0; i < malha.NumTriangles; i++)
            {
                MeshTriangle t = malha.get_Triangle(i);
                for (int j = 0; j < 3; j++) triangulos.Add(primeiro + (int)t.get_Index(j));
            }
        }
    }
}
