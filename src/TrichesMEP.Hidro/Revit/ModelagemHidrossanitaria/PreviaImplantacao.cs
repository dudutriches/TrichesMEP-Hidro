using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;
using Autodesk.Revit.DB.ExternalService;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class PreviaImplantacao : IDirectContext3DServer, IDisposable
    {
        internal const int Transparencia = 98;
        private readonly Guid _id = Guid.NewGuid();
        private readonly UIDocument _ui;
        private readonly Document _doc;
        private readonly ElementId _vista;
        private readonly double? _cotaPlanta;
        private readonly MultiServerService _servico;
        private readonly Dictionary<int, Corpo> _corpos = new Dictionary<int, Corpo>();
        private volatile Quadro _quadro;
        private long _revisao, _desenhada, _passes;
        internal long RevisaoDesenhada => Interlocked.Read(ref _desenhada);
        internal long PassesTransparentes => Interlocked.Read(ref _passes);
        internal int VistaDesenhada { get; private set; }
        internal int TriangulosDesenhados { get; private set; }
        internal string Falha => _quadro?.Erro;

        private enum Tinta { Esgoto, Ventilacao, Gordura, Servico, Peca, Movida }
        private sealed class Corpo
        {
            internal readonly List<XYZ> Faces = new List<XYZ>();
            internal readonly List<XYZ> Arestas = new List<XYZ>();
        }
        private sealed class Quadro
        {
            internal long Revisao;
            internal Transform Transformacao;
            internal XYZ Min, Max;
            internal readonly List<(XYZ Ponto, Tinta Tinta)> Faces = new List<(XYZ, Tinta)>();
            internal readonly List<(XYZ Ponto, Tinta Tinta)> Arestas = new List<(XYZ, Tinta)>();
            internal volatile string Erro;
        }

        internal PreviaImplantacao(UIDocument ui, ImplantacaoSanitaria primeira)
        {
            _ui = ui; _doc = ui.Document;
            var vista = ui.ActiveGraphicalView;
            if (!(vista is ViewPlan || vista is View3D || vista is ViewSection) || vista.IsTemplate)
                throw new ArgumentException("Abra uma planta, um corte ou uma vista 3D para comparar as implantações.");
            _vista = vista.Id;
            if (vista is ViewPlan planta)
            {
                _cotaPlanta = planta.GenLevel?.ProjectElevation ?? 0;
                using (var faixa = planta.GetViewRange())
                    if (_doc.GetElement(faixa.GetLevelId(PlanViewPlane.CutPlane)) is Level nivel)
                        _cotaPlanta = nivel.ProjectElevation + faixa.GetOffset(PlanViewPlane.CutPlane);
            }
            foreach (var p in primeira.Posicoes)
            {
                if (p.Id < 0 || !(_doc.GetElement(new ElementId(p.Id)) is FamilyInstance fi)) continue;
                var corpo = new Corpo();
                using (var opts = new Options { DetailLevel = ViewDetailLevel.Medium })
                    foreach (var par in CorpoImplantacao.Solidos(fi.get_Geometry(opts), Transform.Identity))
                    {
                        if (!_cotaPlanta.HasValue)
                            foreach (Face face in par.Item1.Faces)
                                using (var mesh = face.Triangulate())
                                    for (int i = 0; i < mesh.NumTriangles; i++)
                                    {
                                        var t = mesh.get_Triangle(i);
                                        for (int j = 0; j < 3; j++) corpo.Faces.Add(par.Item2.OfPoint(t.get_Vertex(j)));
                                    }
                        foreach (Edge edge in par.Item1.Edges)
                        {
                            var pontos = edge.Tessellate();
                            for (int i = 1; i < pontos.Count; i++)
                            {
                                corpo.Arestas.Add(par.Item2.OfPoint(pontos[i - 1]));
                                corpo.Arestas.Add(par.Item2.OfPoint(pontos[i]));
                            }
                        }
                    }
                _corpos[p.Id] = corpo;
            }
            _servico = (MultiServerService)ExternalServiceRegistry.GetService(GetServiceId());
            _servico.AddServer(this);
            try
            {
                var ativos = _servico.GetActiveServerIds(_doc).ToList();
                bool local = ativos.Count > 0;
                if (!local) ativos = _servico.GetActiveServerIds().ToList();
                ativos.Add(_id);
                if (local) _servico.SetActiveServers(ativos, _doc); else _servico.SetActiveServers(ativos);
            }
            catch { Dispose(); throw; }
        }

        internal void Mostrar(ImplantacaoSanitaria proposta)
        {
            XYZ origem = proposta.Pecas[0].SaidaMm.EmPes();
            if (_cotaPlanta.HasValue) origem = new XYZ(origem.X, origem.Y, _cotaPlanta.Value);
            XYZ Local(XYZ p) => _cotaPlanta.HasValue ? new XYZ(p.X - origem.X, p.Y - origem.Y, 0) : p - origem;
            var q = new Quadro { Revisao = ++_revisao, Transformacao = Transform.CreateTranslation(origem) };
            void Face3(XYZ a, XYZ b, XYZ c, Tinta tinta)
            { q.Faces.Add((a, tinta)); q.Faces.Add((b, tinta)); q.Faces.Add((c, tinta)); }
            void Linha(XYZ a, XYZ b, Tinta tinta)
            { if (!a.IsAlmostEqualTo(b)) { q.Arestas.Add((a, tinta)); q.Arestas.Add((b, tinta)); } }
            foreach (var pos in proposta.Posicoes)
            {
                var tinta = pos.Movida ? Tinta.Movida : Tinta.Peca;
                var casco = pos.ContornoPropostoMm.Select(p => Local(p.EmPes())).ToArray();
                XYZ centro = Local(pos.CentroPropostoMm.EmPes());
                var giro = Transform.CreateRotation(XYZ.BasisZ, pos.RotacaoGraus * Math.PI / 180);
                XYZ inicial = pos.CentroOriginalMm.EmPes(), final = pos.CentroPropostoMm.EmPes();
                XYZ Mover(XYZ p) => Local(final + giro.OfVector(p - inicial));
                _corpos.TryGetValue(pos.Id, out var corpo);
                for (int i = 0; i < casco.Length; i++)
                {
                    XYZ a = casco[i], b = casco[(i + 1) % casco.Length];
                    if (_cotaPlanta.HasValue || corpo == null || corpo.Faces.Count == 0) Face3(centro, a, b, tinta);
                    Linha(a, b, tinta);
                }
                if (corpo == null) continue;
                foreach (var p in corpo.Faces) q.Faces.Add((Mover(p), tinta));
                for (int i = 0; i < corpo.Arestas.Count; i += 2)
                    Linha(Mover(corpo.Arestas[i]), Mover(corpo.Arestas[i + 1]), tinta);
            }
            foreach (var t in proposta.Rede.Trechos)
            {
                XYZ a = Local(t.InicioMm.EmPes()), b = Local(t.FimMm.EmPes());
                double raio = t.DnMm / (2 * 304.8);
                Tinta tinta = t.Tipo == TipoTrechoSanitario.Ventilacao ? Tinta.Ventilacao :
                    t.Tipo == TipoTrechoSanitario.Gordura ? Tinta.Gordura : t.Tipo == TipoTrechoSanitario.Servico ? Tinta.Servico : Tinta.Esgoto;
                if (_cotaPlanta.HasValue)
                {
                    // Pequeno desnível exclusivamente gráfico para que a rede passe sobre a película das peças.
                    a += XYZ.BasisZ * 0.002; b += XYZ.BasisZ * 0.002;
                    XYZ lado = XYZ.BasisZ.CrossProduct(b - a).Normalize() * raio;
                    if (lado.GetLength() > 1e-8)
                    {
                        Face3(a + lado, a - lado, b + lado, tinta); Face3(b + lado, a - lado, b - lado, tinta);
                        Linha(a + lado, b + lado, tinta); Linha(a - lado, b - lado, tinta);
                    }
                    foreach (var p in a.IsAlmostEqualTo(b) ? new[] { a } : new[] { a, b })
                        for (int j = 0; j < 12; j++)
                        {
                            XYZ Borda(int k) => p + new XYZ(Math.Cos(k * Math.PI / 6), Math.Sin(k * Math.PI / 6), 0) * raio;
                            Face3(p, Borda(j), Borda(j + 1), tinta);
                        }
                }
                else
                {
                    XYZ eixo = (b - a).Normalize();
                    XYZ u = eixo.CrossProduct(Math.Abs(eixo.Z) > 0.9 ? XYZ.BasisX : XYZ.BasisZ).Normalize() * raio;
                    XYZ v = eixo.CrossProduct(u);
                    XYZ Anel(int k) => u * Math.Cos(k * Math.PI / 6) + v * Math.Sin(k * Math.PI / 6);
                    for (int j = 0; j < 12; j++)
                    {
                        XYZ x = Anel(j), y = Anel(j + 1);
                        Face3(a + x, a + y, b + x, tinta); Face3(b + x, a + y, b + y, tinta);
                        Face3(a, a + y, a + x, tinta); Face3(b, b + x, b + y, tinta);
                        Linha(a + x, a + y, tinta); Linha(b + x, b + y, tinta);
                        if (j % 3 == 0) Linha(a + x, b + x, tinta);
                    }
                }
            }
            var pontos = q.Faces.Concat(q.Arestas).Select(v => v.Ponto).ToArray();
            if (q.Faces.Count == 0) throw new ArgumentException("A configuração não contém geometria que possa ser desenhada na vista.");
            var margem = new XYZ(0.01, 0.01, 0.01);
            q.Min = origem + new XYZ(pontos.Min(p => p.X), pontos.Min(p => p.Y), pontos.Min(p => p.Z)) - margem;
            q.Max = origem + new XYZ(pontos.Max(p => p.X), pontos.Max(p => p.Y), pontos.Max(p => p.Z)) + margem;
            _quadro = q;
            _ui.RefreshActiveView();
            if (RevisaoDesenhada != q.Revisao) _ui.UpdateAllOpenViews();
        }

        public bool CanExecute(View vista) => _quadro != null && vista != null && vista.Id == _vista && vista.Document.Equals(_doc);
        public Outline GetBoundingBox(View vista) { var q = _quadro; return q == null ? null : new Outline(q.Min, q.Max); }
        public void RenderScene(View vista, DisplayStyle estilo)
        {
            var q = _quadro;
            if (q == null || q.Erro != null || !CanExecute(vista) || !DrawContext.IsAvailable() || DrawContext.IsInterrupted()) return;
            bool faces = DrawContext.IsTransparentPass();
            var pontos = faces ? q.Faces : q.Arestas;
            int largura = faces ? 3 : 2;
            var cores = Paleta(faces);
            try
            {
                // Índices de 16 bits relativos a cada lote, inclusive em famílias com malhas extensas.
                for (int inicio = 0; inicio < pontos.Count; inicio += 12000)
                {
                    if (DrawContext.IsInterrupted() || !ReferenceEquals(q, _quadro)) return;
                    int quantidade = Math.Min(12000, pontos.Count - inicio);
                    PreviaRamal.Enviar(q.Transformacao, faces ? PrimitiveType.TriangleList : PrimitiveType.LineList,
                        quantidade, quantidade / largura, faces ? IndexTriangle.GetSizeInShortInts() : IndexLine.GetSizeInShortInts(),
                        vertices =>
                        {
                            for (int j = inicio; j < inicio + quantidade; j++)
                                vertices.AddVertex(new VertexPositionColored(pontos[j].Ponto, cores[(int)pontos[j].Tinta]));
                        }, indices =>
                        {
                            if (faces)
                                using (var s = indices.GetIndexStreamTriangle())
                                    for (int i = 0; i < quantidade; i += 3) s.AddTriangle(new IndexTriangle(i, i + 1, i + 2));
                            if (!faces)
                                using (var s = indices.GetIndexStreamLine())
                                    for (int i = 0; i < quantidade; i += 2) s.AddLine(new IndexLine(i, i + 1));
                        });
                }
                if (faces && ReferenceEquals(q, _quadro))
                {
                    VistaDesenhada = vista.Id.IntegerValue; TriangulosDesenhados = pontos.Count / 3;
                    Interlocked.Exchange(ref _desenhada, q.Revisao); Interlocked.Increment(ref _passes);
                }
            }
            catch (Exception ex) { q.Erro = ex.Message; Log.Erro("One Click Modelling: desenho na vista.", ex); }
            finally { foreach (var cor in cores) cor.Dispose(); }
        }

        private static ColorWithTransparency[] Paleta(bool faces)
        {
            ColorWithTransparency Cor(int r, int g, int b) => new ColorWithTransparency(
                (uint)(faces ? r : r * 0.59), (uint)(faces ? g : g * 0.59), (uint)(faces ? b : b * 0.59),
                (uint)(faces ? Transparencia : 0));
            return new[] { Cor(99, 198, 222), Cor(132, 211, 156), Cor(246, 191, 103),
                Cor(179, 165, 234), Cor(178, 215, 231), Cor(84, 214, 204) };
        }
        public void Dispose()
        {
            _quadro = null;
            void Limpar(Action acao) { try { acao(); } catch (Exception e) { Log.Erro("One Click Modelling: remoção da prévia.", e); } }
            if (_doc.IsValidObject) Limpar(() =>
            {
                var lista = _servico.GetActiveServerIds(_doc).ToList();
                if (lista.Remove(_id)) _servico.SetActiveServers(lista, _doc);
            });
            Limpar(() => { var lista = _servico.GetActiveServerIds().ToList(); if (lista.Remove(_id)) _servico.SetActiveServers(lista); });
            Limpar(() => { if (_servico.IsRegisteredServerId(_id)) _servico.RemoveServer(_id); });
            if (_doc.IsValidObject) Limpar(() => _ui.UpdateAllOpenViews());
        }
        public Guid GetServerId() => _id;
        public ExternalServiceId GetServiceId() => ExternalServices.BuiltInExternalServices.DirectContext3DService;
        public string GetVendorId() => "TRIC";
        public string GetName() => "TrichesMEP Hidro · One Click Modelling";
        public string GetDescription() => "Implantação das peças e interligações propostas";
        public string GetApplicationId() => string.Empty;
        public string GetSourceId() => string.Empty;
        public bool UsesHandles() => false;
        public bool UseInTransparentPass(View vista) => true;
    }
}
