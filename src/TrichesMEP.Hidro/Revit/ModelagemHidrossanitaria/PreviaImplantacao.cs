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
        internal const int Transparencia = 150;
        private const int TonsDeLuz = 8;
        private readonly Guid _id = Guid.NewGuid();
        private readonly UIDocument _ui;
        private readonly Document _doc;
        private readonly ElementId _vista;
        private readonly double? _cotaPlanta;
        private readonly MultiServerService _servico;
        private IReadOnlyDictionary<int, GeometriaVisualFamilia> _familias;
        private readonly int[] _selecaoNaAbertura;
        internal AparelhosDaUltimaPrevia Cena { get; private set; }
        private volatile Quadro _quadro;
        private long _revisao, _desenhada, _passes;
        internal long RevisaoDesenhada => Interlocked.Read(ref _desenhada);
        internal long RevisaoPreparada => _quadro?.Revisao ?? 0;
        internal long PassesTransparentes => Interlocked.Read(ref _passes);
        internal int VistaDesenhada { get; private set; }
        internal int TriangulosDesenhados { get; private set; }
        internal int FamiliasDesenhadas => _quadro?.Familias ?? 0;
        internal int ArestasDeFamilias => _quadro?.ArestasDeFamilias ?? 0;
        internal int TriangulosDeFamilias => _quadro?.TriangulosDeFamilias ?? 0;
        internal int ConexoesDesenhadas => _quadro?.Conexoes ?? 0;
        internal string AvisoDeVisibilidade { get; private set; }
        internal string Falha => _quadro?.Erro;

        private enum Tinta { Esgoto, Ventilacao, Gordura, Servico, Peca, Movida, ConexaoEsgoto, ConexaoVentilacao, ConexaoGordura, ConexaoServico }
        private static readonly (int R, int G, int B)[] Cores = {
            (99,198,222), (132,211,156), (246,191,103), (179,165,234), (178,215,231), (84,214,204),
            (65,169,199), (83,177,125), (216,158,78), (146,127,208) };
        private sealed class Quadro
        {
            internal long Revisao;
            internal int Familias, ArestasDeFamilias, TriangulosDeFamilias;
            internal int Conexoes;
            internal readonly List<byte> LuzPorTriangulo = new List<byte>();
            internal Transform Transformacao;
            internal XYZ Min, Max;
            internal readonly List<(XYZ Ponto, Tinta Tinta)> Faces = new List<(XYZ, Tinta)>();
            internal readonly List<(XYZ Ponto, Tinta Tinta)> Arestas = new List<(XYZ, Tinta)>();
            internal volatile string Erro;
        }

        internal PreviaImplantacao(UIApplication app, ImplantacaoSanitaria primeira, IReadOnlyDictionary<int, GeometriaVisualFamilia> familias)
        {
            _ui = app.ActiveUIDocument; _doc = _ui.Document;
            var vista = _ui.ActiveGraphicalView;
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
            if (familias == null) _selecaoNaAbertura = _ui.Selection.GetElementIds().Select(id=>id.IntegerValue).ToArray();
            AtualizarFamilias(app,primeira,familias);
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

        internal bool RevalidarCena(UIApplication app,ImplantacaoSanitaria opcao)
        {
            if (_selecaoNaAbertura == null || Cena?.Corresponde(_ui) == true) return true;
            AtualizarFamilias(app,opcao,null);
            return false;
        }

        private void AtualizarFamilias(UIApplication app,ImplantacaoSanitaria opcao,IReadOnlyDictionary<int,GeometriaVisualFamilia> fornecidas)
        {
            _familias = fornecidas ?? AparelhosDaUltimaPrevia.CapturarNaSessao(app,_ui.ActiveGraphicalView,opcao.Posicoes.Select(p=>p.Id),
                opcao.Rede.DestinosAtendidos.Select(d=>d.ElementoId),_selecaoNaAbertura);
            Cena = fornecidas == null ? AparelhosDaUltimaPrevia.DaCaptura(_familias) : null;
            var invisiveis = opcao.Pecas.Select(p=>p.Id).Where(id=>!_familias.TryGetValue(id,out var f) || f.Arestas.Count+f.Faces.Count==0)
                .Select(id=>_doc.GetElement(new ElementId(id)) is FamilyInstance fi ? fi.Symbol.FamilyName+" ("+id+")" : id.ToString()).ToArray();
            AvisoDeVisibilidade = invisiveis.Length == 0 ? null : "Sem representação visível nesta vista: "+string.Join(", ",invisiveis);
        }

        internal void Mostrar(ImplantacaoSanitaria proposta, MontagemVisualDaPrevia montagem)
        {
            XYZ origem = proposta.Pecas[0].SaidaMm.EmPes();
            if (_cotaPlanta.HasValue) origem = new XYZ(origem.X, origem.Y, _cotaPlanta.Value);
            XYZ Local(XYZ p) => _cotaPlanta.HasValue ? new XYZ(p.X - origem.X, p.Y - origem.Y, 0) : p - origem;
            var q = new Quadro { Revisao = ++_revisao, Transformacao = Transform.CreateTranslation(origem) };
            void Face3(XYZ a, XYZ b, XYZ c, Tinta tinta)
            { q.Faces.Add((a, tinta)); q.Faces.Add((b, tinta)); q.Faces.Add((c, tinta)); }
            void Linha(XYZ a, XYZ b, Tinta tinta)
            { if (!a.IsAlmostEqualTo(b)) { q.Arestas.Add((a, tinta)); q.Arestas.Add((b, tinta)); } }
            bool DesenharFamilia(GeometriaVisualFamilia corpo, Func<XYZ, XYZ> transformar, Tinta tinta)
            {
                if (corpo == null) return false;
                int arestasAntes = q.Arestas.Count;
                foreach (var p in corpo.Faces) q.Faces.Add((transformar(p), tinta));
                for (int i = 0; i < corpo.Arestas.Count; i += 2)
                    Linha(transformar(corpo.Arestas[i]), transformar(corpo.Arestas[i + 1]), tinta);
                return corpo.Faces.Count > 0 || q.Arestas.Count > arestasAntes;
            }
            foreach (var pos in proposta.Posicoes)
            {
                if (!_familias.TryGetValue(pos.Id, out var corpo)) continue;
                var tinta = pos.Movida ? Tinta.Movida : Tinta.Peca;
                var giro = Transform.CreateRotation(XYZ.BasisZ, pos.RotacaoGraus * Math.PI / 180);
                XYZ inicial = pos.CentroOriginalMm.EmPes(), final = pos.CentroPropostoMm.EmPes();
                XYZ Mover(XYZ p) => Local(final + giro.OfVector(p - inicial));
                if (DesenharFamilia(corpo, Mover, tinta)) q.Familias++;
            }
            q.ArestasDeFamilias = q.Arestas.Count / 2;
            q.TriangulosDeFamilias = q.Faces.Count / 3;
            foreach (var conexao in montagem.Conexoes)
            {
                var tinta = (Tinta)((int)Tinta.ConexaoEsgoto + (int)CorDoSistema(conexao.Sistema));
                if (DesenharFamilia(conexao.Geometria, Local, tinta)) q.Conexoes++;
            }
            if (_doc.GetElement(_vista) is View3D vista3D)
            {
                var luz = (vista3D.ViewDirection + vista3D.UpDirection - vista3D.RightDirection * 0.7).Normalize();
                for (int i = 0; i < q.Faces.Count; i += 3)
                {
                    var normal = (q.Faces[i + 1].Ponto - q.Faces[i].Ponto).CrossProduct(q.Faces[i + 2].Ponto - q.Faces[i].Ponto).Normalize();
                    q.LuzPorTriangulo.Add((byte)Math.Round((TonsDeLuz - 1) * Math.Min(1, Math.Abs(normal.DotProduct(luz)))));
                }
            }
            var eixos = montagem.Tubos.ToLookup(eixo => eixo.IndiceTrecho);
            for (int indice = 0; indice < proposta.Rede.Trechos.Count; indice++)
            {
                var t = proposta.Rede.Trechos[indice];
                if (!eixos.Contains(indice)) DesenharTubo(t, t.InicioMm.EmPes(), t.FimMm.EmPes());
                else foreach (var eixo in eixos[indice].Where(e => !e.CobertoPelaCurva)) DesenharTubo(t, eixo.Inicio, eixo.Fim);
            }
            void DesenharTubo(TrechoSanitario t, XYZ inicio, XYZ fim)
            {
                XYZ a = Local(inicio), b = Local(fim);
                double raio = t.DnMm / (2 * 304.8);
                Tinta tinta = CorDoSistema(t.Tipo);
                if (_cotaPlanta.HasValue)
                {
                    // Desempate gráfico no plano de projeção das famílias.
                    a += XYZ.BasisZ * 0.002; b += XYZ.BasisZ * 0.002;
                    XYZ lado = XYZ.BasisZ.CrossProduct(b - a).Normalize() * raio;
                    if (lado.GetLength() > 1e-8)
                    {
                        Face3(a + lado, a - lado, b + lado, tinta); Face3(b + lado, a - lado, b - lado, tinta);
                        Linha(a + lado, b + lado, tinta); Linha(a - lado, b - lado, tinta);
                    }
                    // Só a projeção de um tubo vertical é um disco. As outras pontas terminam na boca da conexão.
                    if (a.IsAlmostEqualTo(b))
                        for (int j = 0; j < 12; j++)
                        {
                            XYZ Borda(int k) => a + new XYZ(Math.Cos(k * Math.PI / 6), Math.Sin(k * Math.PI / 6), 0) * raio;
                            Face3(a, Borda(j), Borda(j + 1), tinta);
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
            var cores = Paleta(faces, faces && q.LuzPorTriangulo.Count > 0);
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
                            {
                                int cor = (int)pontos[j].Tinta;
                                if (faces && j / 3 < q.LuzPorTriangulo.Count)
                                    cor = Cores.Length + (cor - (int)Tinta.Peca) * TonsDeLuz + q.LuzPorTriangulo[j / 3];
                                vertices.AddVertex(new VertexPositionColored(pontos[j].Ponto, cores[cor]));
                            }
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

        private static Tinta CorDoSistema(TipoTrechoSanitario sistema) =>
            sistema == TipoTrechoSanitario.Ventilacao ? Tinta.Ventilacao :
            sistema == TipoTrechoSanitario.Gordura ? Tinta.Gordura : sistema == TipoTrechoSanitario.Servico ? Tinta.Servico : Tinta.Esgoto;

        private static ColorWithTransparency[] Paleta(bool faces, bool sombrear)
        {
            ColorWithTransparency Cor(int r, int g, int b) => new ColorWithTransparency(
                (uint)(faces ? r : r * 0.59), (uint)(faces ? g : g * 0.59), (uint)(faces ? b : b * 0.59),
                (uint)(faces ? Transparencia : 0));
            var cores = Cores.Select((c, i) =>
                !faces && i == (int)Tinta.Peca ? new ColorWithTransparency(73, 147, 168, 0) :
                !faces && i == (int)Tinta.Movida ? new ColorWithTransparency(31, 152, 140, 0) : Cor(c.R, c.G, c.B)).ToList();
            if (sombrear)
                foreach (var cor in Cores.Skip((int)Tinta.Peca))
                    for (int tom = 0; tom < TonsDeLuz; tom++)
                    {
                        double k = 0.55 + 0.45 * tom / (TonsDeLuz - 1);
                        cores.Add(new ColorWithTransparency((uint)(cor.R * k), (uint)(cor.G * k), (uint)(cor.B * k), 65));
                    }
            return cores.ToArray();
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
