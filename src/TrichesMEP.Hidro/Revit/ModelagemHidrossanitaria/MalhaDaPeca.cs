using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Triângulos do corpo de um elemento, em milímetros nas coordenadas do modelo, para a prévia 3D da peça.</summary>
    internal sealed class MalhaDaPeca
    {
        internal IReadOnlyList<Ponto> Vertices => _vertices;
        internal IReadOnlyList<int> Triangulos => _triangulos;
        internal IReadOnlyList<IReadOnlyList<Ponto>> Arestas => _arestas;

        private readonly List<Ponto> _vertices = new List<Ponto>();
        private readonly List<int> _triangulos = new List<int>();
        private readonly List<IReadOnlyList<Ponto>> _arestas = new List<IReadOnlyList<Ponto>>();

        /// <summary>Soma a peça e os componentes compartilhados dentro dela, cuja geometria o Revit não entrega com a do pai.</summary>
        internal MalhaDaPeca(FamilyInstance peca)
        {
            var fila = new Queue<FamilyInstance>(new[] { peca });
            var vistos = new HashSet<int>();
            using (var opcoes = new Options { DetailLevel = ViewDetailLevel.Fine })
                while (fila.Count > 0)
                {
                    var atual = fila.Dequeue();
                    if (atual == null || !vistos.Add(atual.Id.IntegerValue)) continue;
                    Somar(atual.get_Geometry(opcoes));
                    foreach (var id in atual.GetSubComponentIds()) fila.Enqueue(atual.Document.GetElement(id) as FamilyInstance);
                }
        }

        private void Somar(GeometryElement geometria)
        {
            if (geometria == null) return;
            foreach (GeometryObject objeto in geometria)
            {
                if (objeto is GeometryInstance instancia) Somar(instancia.GetInstanceGeometry());
                else if (objeto is Solid solido)
                {
                    foreach (Face face in solido.Faces) Somar(face.Triangulate());
                    foreach (Edge aresta in solido.Edges) _arestas.Add(aresta.Tessellate().Select(p => p.EmMm()).ToArray());
                }
                else if (objeto is Mesh malha) Somar(malha);
            }
        }

        private void Somar(Mesh malha)
        {
            if (malha == null) return;
            int primeiro = _vertices.Count;
            foreach (XYZ v in malha.Vertices) _vertices.Add(v.EmMm());
            for (int i = 0; i < malha.NumTriangles; i++)
            {
                MeshTriangle t = malha.get_Triangle(i);
                for (int j = 0; j < 3; j++) _triangulos.Add(primeiro + (int)t.get_Index(j));
            }
        }
    }
}
