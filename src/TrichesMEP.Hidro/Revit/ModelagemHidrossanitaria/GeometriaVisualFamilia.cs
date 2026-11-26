using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class GeometriaVisualFamilia
    {
        private readonly List<XYZ> _faces = new List<XYZ>();
        private readonly List<XYZ> _arestas = new List<XYZ>();
        internal IReadOnlyList<XYZ> Faces => _faces;
        internal IReadOnlyList<XYZ> Arestas => _arestas;
        internal string Origem { get; }
        internal int TrechosCurvosRefinados { get; private set; }
        internal int SimbolosCircularesCompletos { get; private set; }
        private readonly HashSet<int> _poligonaisInteirasComDoisVertices = new HashSet<int>();
        private GeometriaVisualFamilia(string origem) { Origem = origem; }

        // O corte da planta pode excluir completamente um joelho abaixo da laje. O fantasma de
        // montagem pode exibir o corpo tridimensional daquela conexão já ajustada pelo Revit.
        internal static GeometriaVisualFamilia CorpoFisicoDaConexao(FamilyInstance conexao)
        {
            if (conexao?.Category?.Id.IntegerValue != (int)BuiltInCategory.OST_PipeFitting) return null;
            var corpo = new GeometriaVisualFamilia("Revit · corpo físico da conexão fora do traçado da vista");
            void Ler(GeometryElement geometria,Transform t)
            {
                if (geometria == null) return;
                foreach (var obj in geometria)
                {
                    if (obj is GeometryInstance gi)
                        Ler(gi.GetSymbolGeometry(),t.Multiply(gi.Transform));
                    else if (obj is Solid solido && solido.Faces.Size > 0)
                    {
                        foreach (Face face in solido.Faces)
                            using (var malha = face.Triangulate(1)) AdicionarMalha(malha,t);
                        foreach (Edge aresta in solido.Edges)
                        {
                            var pontos = aresta.Tessellate();
                            for (int i=1;i<pontos.Count;i++)
                            { corpo._arestas.Add(t.OfPoint(pontos[i-1])); corpo._arestas.Add(t.OfPoint(pontos[i])); }
                        }
                    }
                    else if (obj is Mesh malha) AdicionarMalha(malha,t);
                }
            }
            void AdicionarMalha(Mesh malha,Transform t)
            {
                for (int i=0;i<malha.NumTriangles;i++)
                {
                    var tri = malha.get_Triangle(i);
                    for (int j=0;j<3;j++) corpo._faces.Add(t.OfPoint(tri.get_Vertex(j)));
                }
            }
            using (var op = new Options { DetailLevel=ViewDetailLevel.Fine, IncludeNonVisibleObjects=false })
                Ler(conexao.get_Geometry(op),Transform.Identity);
            return corpo._faces.Count > 0 ? corpo : null;
        }

        // Coordenadas internas do documento (pés); os dados permanecem válidos após desfazer as peças do ensaio.
        internal static IReadOnlyDictionary<int, GeometriaVisualFamilia> Capturar(Document doc, View vista, IEnumerable<int> ids)
        {
            var donos = new Dictionary<int, int>();
            var ancestrais = new HashSet<int>();
            var elementos = ids.Where(i => i > 0).Distinct().Select(id => doc.GetElement(new ElementId(id)) as FamilyInstance)
                .Where(f => f != null).ToList();
            foreach (var f in elementos) donos[f.Id.IntegerValue] = f.Id.IntegerValue;
            foreach (var f in elementos)
            {
                for (var pai = f.SuperComponent as FamilyInstance; pai != null && ancestrais.Add(pai.Id.IntegerValue); pai = pai.SuperComponent as FamilyInstance) { }
                var filhos = new Queue<ElementId>(f.GetSubComponentIds());
                while (filhos.Count > 0)
                {
                    var id = filhos.Dequeue();
                    if (donos.ContainsKey(id.IntegerValue)) continue;
                    donos[id.IntegerValue] = f.Id.IntegerValue;
                    if (doc.GetElement(id) is FamilyInstance filho)
                        foreach (var neto in filho.GetSubComponentIds()) filhos.Enqueue(neto);
                }
            }
            bool tresD = vista is View3D;
            var corpos = elementos.ToDictionary(f => f.Id.IntegerValue, f => new GeometriaVisualFamilia(
                tresD ? "Revit · geometria visível em 3D" : "Revit · traçado visível da vista"));
            if (corpos.Count == 0) return corpos;
            Contexto contexto = tresD ? (Contexto)new Contexto3D(doc, vista, donos, corpos, ancestrais) : new Contexto2D(doc, vista, donos, corpos, ancestrais);
            using (var exportador = new CustomExporter(doc, contexto))
            {
                exportador.ShouldStopOnError = true;
                // Nas vistas 2D os contornos visíveis chegam após a remoção de linhas ocultas. Símbolos
                // de anotação, ao contrário, só fornecem OnCurve/OnPolyline com a geometria habilitada.
                exportador.IncludeGeometricObjects = !tresD;
                if (!tresD) exportador.Export2DIncludingAnnotationObjects = true;
                exportador.Export(vista);
            }
            // Captura interrompida pelo limite de tempo: quem chamou usa o corpo físico ou avisa a peça sem representação.
            if (contexto.Desistiu) return new Dictionary<int, GeometriaVisualFamilia>();
            if (contexto is Contexto2D planta) planta.RefinarTrechosVisiveis(elementos, corpos);
            return corpos.Where(p => p.Value._faces.Count > 0 || p.Value._arestas.Count > 0)
                .ToDictionary(p => p.Key, p => p.Value);
        }

        private abstract class Contexto : IExportContextBase
        {
            protected readonly Document Doc;
            protected readonly View Vista;
            private readonly Dictionary<int, int> _donos;
            private readonly Dictionary<int, GeometriaVisualFamilia> _corpos;
            private readonly HashSet<int> _ancestrais;
            private readonly Stack<(int Id, GeometriaVisualFamilia Corpo, bool Anotacao, FamilyInstance Familia, Transform Entrada)> _elementos =
                new Stack<(int, GeometriaVisualFamilia, bool, FamilyInstance, Transform)>();
            private readonly Stack<(Transform Matriz, bool Anotacao, int Simbolo)> _instancias = new Stack<(Transform, bool, int)>();
            protected Transform Matriz => _instancias.Count == 0 ? Transform.Identity : _instancias.Peek().Matriz;
            protected GeometriaVisualFamilia Corpo => _elementos.Count == 0 ? null : _elementos.Peek().Corpo;
            private bool Anotacao => (_elementos.Count > 0 && _elementos.Peek().Anotacao) ||
                (_instancias.Count > 0 && _instancias.Peek().Anotacao);

            protected Contexto(Document doc, View vista, Dictionary<int,int> donos, Dictionary<int,GeometriaVisualFamilia> corpos, HashSet<int> ancestrais)
            { Doc = doc; Vista = vista; _donos = donos; _corpos = corpos; _ancestrais = ancestrais; }

            protected RenderNodeAction IniciarElemento(Document doc, ElementId id)
            {
                if (doc == null || !doc.Equals(Doc)) return RenderNodeAction.Skip;
                var destino = _donos.TryGetValue(id.IntegerValue, out int dono) ? _corpos[dono] : Corpo;
                if (destino == null)
                {
                    if (!_ancestrais.Contains(id.IntegerValue)) return RenderNodeAction.Skip;
                    _elementos.Push((id.IntegerValue, null, false, null, Matriz));
                    return RenderNodeAction.Proceed;
                }
                var elemento = doc.GetElement(id);
                var familia = elemento as FamilyInstance ?? (_elementos.Count > 0 ? _elementos.Peek().Familia : null);
                _elementos.Push((id.IntegerValue, destino, elemento?.Category?.CategoryType == CategoryType.Annotation, familia, Matriz));
                return RenderNodeAction.Proceed;
            }
            protected void FinalizarElemento(ElementId id)
            {
                if (_elementos.Count > 0 && _elementos.Peek().Id == id.IntegerValue) _elementos.Pop();
            }
            public RenderNodeAction OnInstanceBegin(InstanceNode node)
            {
                var t = Matriz.Multiply(node.GetTransform());
                bool anotacao = Anotacao;
                int idSimbolo = ElementId.InvalidElementId.IntegerValue;
                if (Corpo != null && this is Contexto2D)
                    using (var simbolo = node.GetSymbolGeometryId())
                    {
                        if (simbolo != null) idSimbolo = simbolo.SymbolId.IntegerValue;
                        var categoria = simbolo == null ? null : Doc.GetElement(simbolo.SymbolId)?.Category;
                        anotacao |= categoria?.CategoryType == CategoryType.Annotation;
                        var elemento = _elementos.Peek();
                        // Um nó de importação pode vir direto do espaço local da família. A matriz
                        // adicional só se aplica enquanto esse nó está ativo e se a pilha do Revit
                        // ainda não incluiu o símbolo hospedeiro. Segmentos HLR pós-oclusão são globais.
                        if (categoria?.Id.IntegerValue == (int)BuiltInCategory.OST_ImportObjectStyles && elemento.Familia != null &&
                            !_instancias.Any(i => i.Simbolo == elemento.Familia.Symbol.Id.IntegerValue))
                            t = elemento.Familia.GetTotalTransform().Multiply(elemento.Entrada.Inverse.Multiply(t));
                    }
                _instancias.Push((t, anotacao, idSimbolo));
                return RenderNodeAction.Proceed;
            }
            public void OnInstanceEnd(InstanceNode node) { if (_instancias.Count > 0) _instancias.Pop(); }
            public RenderNodeAction OnElementBegin(ElementId id) => IniciarElemento(Doc, id);
            public void OnElementEnd(ElementId id) => FinalizarElemento(id);
            public RenderNodeAction OnLinkBegin(LinkNode node) => RenderNodeAction.Skip;
            public void OnLinkEnd(LinkNode node) { }
            public void OnPolymesh(PolymeshTopology mesh)
            {
                var corpo = Corpo;
                if (corpo == null) return;
                var t = Matriz;
                var pts = mesh.GetPoints().Select(t.OfPoint).ToArray();
                foreach (var f in mesh.GetFacets())
                {
                    corpo._faces.Add(pts[f.V1]); corpo._faces.Add(pts[f.V2]); corpo._faces.Add(pts[f.V3]);
                }
            }
            private void Linha(XYZ a, XYZ b)
            {
                var corpo = Corpo;
                if (corpo == null || a.DistanceTo(b) < 1e-9) return;
                corpo._arestas.Add(a); corpo._arestas.Add(b);
            }
            private void Poligonal(IList<XYZ> pts, bool preenchida)
            {
                if (Corpo == null || pts.Count < 2) return;
                var t = Matriz;
                var pontos = pts.Select(t.OfPoint).ToList();
                for (int i = 1; i < pontos.Count; i++) Linha(pontos[i - 1], pontos[i]);
                if (!preenchida || pontos.Count < 3) return;
                Linha(pontos[pontos.Count - 1], pontos[0]);
                if (pontos[0].DistanceTo(pontos[pontos.Count - 1]) < 1e-9) pontos.RemoveAt(pontos.Count - 1);
                Preencher(pontos, Corpo._faces, Vista.RightDirection, Vista.UpDirection);
            }
            public void OnLineSegment(LineSegment linha)
            {
                if (Corpo != null) Linha(Matriz.OfPoint(linha.StartPoint), Matriz.OfPoint(linha.EndPoint));
            }
            public void OnPolylineSegments(PolylineSegments poli)
            {
                var corpo = Corpo;
                if (corpo == null) return;
                var pontos = poli.GetVertices();
                int indice = corpo._arestas.Count;
                Poligonal(pontos, poli.IsFilled);
                if (!poli.IsFilled && pontos.Count == 2 && corpo._arestas.Count == indice + 2 &&
                    Math.Abs(poli.StartParameter) < 1e-9 && Math.Abs(poli.EndParameter - 1) < 1e-9 &&
                    Math.Abs(poli.StartLocalParameter) < 1e-9 && Math.Abs(poli.EndLocalParameter - 1) < 1e-9)
                    corpo._poligonaisInteirasComDoisVertices.Add(indice);
            }
            public virtual RenderNodeAction OnCurve(CurveNode curva)
            {
                if (Corpo != null && Anotacao) { using (var c = curva.GetCurve()) Poligonal(c.Tessellate(), false); }
                return RenderNodeAction.Proceed;
            }
            public RenderNodeAction OnPolyline(PolylineNode poli)
            {
                if (Corpo != null && Anotacao) { using (var c = poli.GetPolyline()) Poligonal(c.GetCoordinates(), false); }
                return RenderNodeAction.Proceed;
            }
            public bool Start() => true;
            public void Finish() { }
            // Uma exportação 2D da vista aberta chegou a prender o Revit por 15 min (24/11/2026); as normais levam até 4 s.
            // shortcut: o Revit só consulta IsCanceled entre elementos, então um único elemento lento ainda prende a tela.
            private readonly System.Diagnostics.Stopwatch _relogio = System.Diagnostics.Stopwatch.StartNew();
            internal bool Desistiu { get; private set; }
            public bool IsCanceled() => Desistiu || (Desistiu = _relogio.Elapsed > TimeSpan.FromSeconds(10));
            public RenderNodeAction OnViewBegin(ViewNode node)
            {
                // A própria instância pode ocupar poucos pixels no zoom inicial; requisitar a malha
                // de maior resolução do exportador conserva as curvas ao aproximar a prévia.
                node.LevelOfDetail = 15;
                return RenderNodeAction.Proceed;
            }
            public void OnViewEnd(ElementId id) { }
            public RenderNodeAction OnFaceBegin(FaceNode node) => RenderNodeAction.Proceed;
            public void OnFaceEnd(FaceNode node) { }
            public void OnRPC(RPCNode node) { }
            public void OnLight(LightNode node) { }
            public void OnMaterial(MaterialNode node) { }
            public void OnText(TextNode node) { }
        }

        private sealed class Contexto2D : Contexto, IExportContext2D
        {
            private readonly Dictionary<GeometriaVisualFamilia,CurvasVisiveisFamilia> _curvas = new Dictionary<GeometriaVisualFamilia,CurvasVisiveisFamilia>();
            internal Contexto2D(Document d, View v, Dictionary<int,int> ids, Dictionary<int,GeometriaVisualFamilia> c, HashSet<int> a) : base(d,v,ids,c,a) { }
            public RenderNodeAction OnElementBegin2D(ElementNode n) => IniciarElemento(n.Document, n.ElementId);
            public void OnElementEnd2D(ElementNode n) { if (n.Document != null && n.Document.Equals(Doc)) FinalizarElemento(n.ElementId); }
            private void Registrar(Curve curva)
            {
                if (!_curvas.TryGetValue(Corpo, out var curvas)) _curvas.Add(Corpo, curvas = new CurvasVisiveisFamilia(Vista.RightDirection, Vista.UpDirection));
                curvas.Registrar(curva, Matriz);
            }
            public override RenderNodeAction OnCurve(CurveNode n)
            {
                if (Corpo != null) using (var curva = n.GetCurve()) Registrar(curva);
                return base.OnCurve(n);
            }
            public RenderNodeAction OnFaceEdge2D(FaceEdgeNode n)
            {
                if (Corpo != null) using (var curva = n.GetFaceEdge().AsCurve()) Registrar(curva);
                return RenderNodeAction.Proceed;
            }
            public RenderNodeAction OnFaceSilhouette2D(FaceSilhouetteNode n)
            {
                if (Corpo != null)
                    foreach (var loop in n.GetFace().GetEdgesAsCurveLoops())
                        foreach (var curva in loop) using (curva) Registrar(curva);
                return RenderNodeAction.Proceed;
            }
            internal void RefinarTrechosVisiveis(IEnumerable<FamilyInstance> familias, Dictionary<int,GeometriaVisualFamilia> corpos)
            {
                using (var op = new Options { View = Vista, IncludeNonVisibleObjects = false })
                using (var modelo = new Options { DetailLevel = Vista.DetailLevel == ViewDetailLevel.Undefined ? ViewDetailLevel.Medium : Vista.DetailLevel })
                    foreach (var familia in familias)
                    {
                        var corpo = corpos[familia.Id.IntegerValue];
                        if (corpo._arestas.Count == 0) continue;
                        if (!_curvas.TryGetValue(corpo, out var curvas)) _curvas.Add(corpo, curvas = new CurvasVisiveisFamilia(Vista.RightDirection, Vista.UpDirection));
                        // Linhas simbólicas já podem estar em coordenadas do projeto no callback
                        // OnCurve. O percurso da própria instância na vista preserva os referenciais
                        // documentados de GeometryInstance e inclui os símbolos da família aninhada.
                        curvas.RegistrarSimbolos(familia.get_Geometry(op), Transform.Identity, Doc);
                        if (corpo._poligonaisInteirasComDoisVertices.Count > 0 && curvas.TemCirculosDaVista)
                            curvas.ExcluirCirculosDeModelo(familia.get_Geometry(modelo), Transform.Identity);
                    }
                foreach (var item in _curvas)
                {
                    var corpo = item.Key;
                    corpo.TrechosCurvosRefinados = item.Value.Refinar(corpo._arestas, corpo._poligonaisInteirasComDoisVertices, out int completos);
                    corpo.SimbolosCircularesCompletos = completos;
                }
            }
        }
        private sealed class Contexto3D : Contexto, IModelExportContext
        {
            internal Contexto3D(Document d, View v, Dictionary<int,int> ids, Dictionary<int,GeometriaVisualFamilia> c, HashSet<int> a) : base(d,v,ids,c,a) { }
            public RenderNodeAction OnPoint(PointNode n) => RenderNodeAction.Skip;
        }

        // Triangula somente as poligonais que o próprio exportador identifica como preenchidas.
        private static void Preencher(List<XYZ> pontos, List<XYZ> faces, XYZ x, XYZ y)
        {
            if (pontos.Count < 3) return;
            var p = pontos.Select(a => new UV((a-pontos[0]).DotProduct(x), (a-pontos[0]).DotProduct(y))).ToList();
            double Cruz(UV a, UV b, UV c) => (b.U-a.U)*(c.V-a.V)-(b.V-a.V)*(c.U-a.U);
            double area = 0;
            for (int i = 1; i + 1 < p.Count; i++) area += Cruz(p[0],p[i],p[i+1]);
            if (Math.Abs(area) < 1e-12) return;
            double sinal = Math.Sign(area);
            var indices = Enumerable.Range(0,p.Count).ToList();
            var malha = new List<XYZ>();
            while (indices.Count >= 3)
            {
                bool cortou = false;
                for (int i = 0; i < indices.Count; i++)
                {
                    int a = indices[(i+indices.Count-1)%indices.Count], b = indices[i], c = indices[(i+1)%indices.Count];
                    if (sinal*Cruz(p[a],p[b],p[c]) <= 1e-12 || indices.Any(k => k != a && k != b && k != c &&
                        sinal*Cruz(p[a],p[b],p[k]) >= -1e-12 && sinal*Cruz(p[b],p[c],p[k]) >= -1e-12 && sinal*Cruz(p[c],p[a],p[k]) >= -1e-12)) continue;
                    malha.Add(pontos[a]); malha.Add(pontos[b]); malha.Add(pontos[c]);
                    indices.RemoveAt(i); cortou = true; break;
                }
                if (!cortou) return;
            }
            faces.AddRange(malha);
        }
    }
}
