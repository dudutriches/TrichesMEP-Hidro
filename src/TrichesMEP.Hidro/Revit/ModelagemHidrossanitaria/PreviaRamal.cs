using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;
using Autodesk.Revit.DB.ExternalService;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class PreviaRamal : IDirectContext3DServer, IDisposable
    {
        private readonly Guid _id = Guid.NewGuid();
        private readonly UIDocument _ui;
        private readonly Document _documento;
        private readonly ElementId _vistaId;
        private readonly MultiServerService _servico;
        private readonly bool _porDocumento;
        private readonly double? _cotaGrafica;
        private readonly object _sincronia = new object();
        private volatile Quadro _quadro;
        private volatile Quadro _quadroDesenhado;
        private volatile bool _descartada;
        private volatile bool _desenhada;
        private volatile FalhaDesenho _falhaDeDesenho;

        private sealed class Quadro
        {
            internal readonly Transform Transformacao;
            internal readonly XYZ Minimo, Maximo;
            internal readonly (XYZ Inicio, XYZ Fim, bool Eixo)[] Linhas;

            internal Quadro(Transform transformacao, XYZ minimo, XYZ maximo, (XYZ Inicio, XYZ Fim, bool Eixo)[] linhas)
            {
                Transformacao = transformacao;
                Minimo = minimo;
                Maximo = maximo;
                Linhas = linhas;
            }
        }

        private sealed class FalhaDesenho
        {
            internal readonly Quadro Quadro;
            internal readonly Exception Erro;
            internal FalhaDesenho(Quadro quadro, Exception erro) { Quadro = quadro; Erro = erro; }
        }

        internal PreviaRamal(UIDocument ui)
        {
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
            _documento = ui.Document;
            if (!(ui.ActiveGraphicalView is ViewPlan vista) || vista.ViewType != ViewType.FloorPlan || vista.IsTemplate)
                throw new InvalidOperationException("Abra uma planta de piso para conferir a prévia do ramal.");
            _vistaId = vista.Id;
            _cotaGrafica = vista.GenLevel?.ProjectElevation;
            using (var faixa = vista.GetViewRange())
            {
                const PlanViewPlane plano = PlanViewPlane.CutPlane;
                if (_documento.GetElement(faixa.GetLevelId(plano)) is Level nivel)
                    _cotaGrafica = nivel.ProjectElevation + faixa.GetOffset(plano);
            }

            _servico = ExternalServiceRegistry.GetService(GetServiceId()) as MultiServerService
                ?? throw new InvalidOperationException("Prévia gráfica indisponível no Revit.");
            var ativosLocais = _servico.GetActiveServerIds(_documento).ToList();
            _porDocumento = ativosLocais.Count > 0;
            var ativos = _porDocumento ? ativosLocais : _servico.GetActiveServerIds().ToList();
            try
            {
                // O servidor fica registrado durante a sessão, inclusive antes do primeiro destino.
                _servico.AddServer(this);
                ativos.Add(_id);
                DefinirServidoresAtivos(ativos);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal PreviaRamal(UIDocument ui, IReadOnlyList<XYZ> pontos, double diametroPes) : this(ui)
        {
            try { Atualizar(pontos, diametroPes); }
            catch { Dispose(); throw; }
        }

        /// <summary>Publica um quadro imutável; chamar somente no contexto da API Revit.</summary>
        internal void Atualizar(IReadOnlyList<XYZ> pontos, double diametroPes)
        {
            if (_descartada) throw new ObjectDisposedException(nameof(PreviaRamal));
            InvalidarQuadro();
            try
            {
                if (!VistaValida(_ui.ActiveGraphicalView) || !_servico.IsRegisteredServerId(_id))
                    throw new InvalidOperationException("O documento, a vista ou o servidor da prévia mudou.");
                Quadro quadro = Preparar(pontos, diametroPes);
                lock (_sincronia)
                {
                    if (_descartada) throw new ObjectDisposedException(nameof(PreviaRamal));
                    _quadro = quadro;
                }
                _ui.RefreshActiveView();
            }
            catch
            {
                InvalidarQuadro();
                try { if (_documento.IsValidObject) _ui.RefreshActiveView(); }
                catch (Exception ex) { Log.Erro("Falha ao limpar a prévia inválida do ramal.", ex); }
                throw;
            }
        }

        /// <summary>Retira a geometria sem remover o servidor; chamar no contexto da API Revit.</summary>
        internal void Ocultar()
        {
            InvalidarQuadro();
            if (!_descartada && _documento.IsValidObject) _ui.RefreshActiveView();
        }

        private void InvalidarQuadro()
        {
            lock (_sincronia)
            {
                _quadro = null;
                _quadroDesenhado = null;
                _desenhada = false;
                _falhaDeDesenho = null;
            }
        }

        private Quadro Preparar(IReadOnlyList<XYZ> pontos, double diametroPes)
        {
            if (pontos == null || pontos.Count < 2 || pontos.Count > 4 || pontos.Any(p => !Finito(p))
                || !(diametroPes > 0) || !Finito(diametroPes))
                throw new ArgumentException("O traçado e o diâmetro precisam ser válidos para exibir a prévia.");
            // A planta mostra o eixo e a largura do DN em projeção. A rota mantém as cotas hidráulicas.
            double cotaGrafica = _cotaGrafica ?? pontos[0].Z;
            if (!Finito(cotaGrafica)) throw new ArgumentException("A cota gráfica da prévia é inválida.");
            // Os buffers de floats recebem coordenadas relativas para manter precisão em plantas georreferenciadas.
            XYZ origemGrafica = new XYZ(pontos[0].X, pontos[0].Y, cotaGrafica);
            var linhas = new List<(XYZ Inicio, XYZ Fim, bool Eixo)>();
            for (int i = 1; i < pontos.Count; i++)
            {
                XYZ inicio = NaPlanta(pontos[i - 1], origemGrafica);
                XYZ fim = NaPlanta(pontos[i], origemGrafica);
                XYZ direcao = fim - inicio;
                if (!Finito(direcao) || !Finito(direcao.GetLength()) || direcao.IsZeroLength())
                    throw new ArgumentException("A prévia contém um trecho sem extensão em planta.");
                XYZ margem = direcao.CrossProduct(XYZ.BasisZ).Normalize() * (diametroPes / 2);
                linhas.Add((inicio, fim, true));
                linhas.Add((inicio + margem, fim + margem, false));
                linhas.Add((inicio - margem, fim - margem, false));
            }
            var vertices = linhas.SelectMany(linha => new[] { linha.Inicio, linha.Fim }).ToArray();
            XYZ minimo = origemGrafica + new XYZ(vertices.Min(p => p.X), vertices.Min(p => p.Y), -diametroPes / 2);
            XYZ maximo = origemGrafica + new XYZ(vertices.Max(p => p.X), vertices.Max(p => p.Y), diametroPes / 2);
            if (!Finito(minimo) || !Finito(maximo) || vertices.Any(p => !Finito(p) || Math.Abs(p.X) > float.MaxValue || Math.Abs(p.Y) > float.MaxValue))
                throw new ArgumentException("As coordenadas da prévia excedem os limites gráficos.");
            return new Quadro(Transform.CreateTranslation(origemGrafica), minimo, maximo, linhas.ToArray());
        }

        internal void ExigirDisponivel()
        {
            Quadro quadro = _quadro;
            FalhaDesenho falha = _falhaDeDesenho;
            if (falha != null && ReferenceEquals(falha.Quadro, quadro))
                throw new InvalidOperationException("O Revit não conseguiu desenhar a prévia do ramal.", falha.Erro);
            if (!_desenhada || !ReferenceEquals(_quadroDesenhado, quadro) || !PodeDesenhar(_ui.ActiveGraphicalView, quadro))
                throw new InvalidOperationException("A prévia do ramal não apareceu na planta. Confira o enquadramento e tente novamente.");
        }

        public void Dispose()
        {
            if (_descartada) return;
            _descartada = true;
            InvalidarQuadro();
            try
            {
                // Retira apenas este servidor da lista atual para preservar outros add-ins.
                if (_documento.IsValidObject)
                {
                    var locais = _servico.GetActiveServerIds(_documento).ToList();
                    if (locais.Remove(_id)) _servico.SetActiveServers(locais, _documento);
                }
            }
            catch (Exception ex) { Log.Erro("Falha ao desativar a prévia do ramal.", ex); }
            try
            {
                var ativos = _servico.GetActiveServerIds().ToList();
                if (ativos.Remove(_id)) _servico.SetActiveServers(ativos);
            }
            catch (Exception ex) { Log.Erro("Falha ao desativar a prévia global do ramal.", ex); }
            try
            {
                if (_servico.IsRegisteredServerId(_id))
                    _servico.RemoveServer(_id);
            }
            catch (Exception ex) { Log.Erro("Falha ao remover a prévia do ramal.", ex); }
            try
            {
                if (_documento.IsValidObject)
                    _ui.RefreshActiveView();
            }
            catch (Exception ex) { Log.Erro("Falha ao atualizar a planta após a prévia do ramal.", ex); }
        }

        private static XYZ NaPlanta(XYZ ponto, XYZ origem) => new XYZ(ponto.X - origem.X, ponto.Y - origem.Y, 0);
        private static bool Finito(double valor) => !double.IsNaN(valor) && !double.IsInfinity(valor);
        private static bool Finito(XYZ ponto) => ponto != null && Finito(ponto.X) && Finito(ponto.Y) && Finito(ponto.Z);

        private void DefinirServidoresAtivos(IList<Guid> ativos)
        {
            if (_porDocumento)
                _servico.SetActiveServers(ativos, _documento);
            else
                _servico.SetActiveServers(ativos);
        }

        private bool VistaValida(View vista) => _documento.IsValidObject && vista != null && vista.IsValidObject
            && vista.Document.Equals(_documento) && vista.Id == _vistaId;

        private bool PodeDesenhar(View vista, Quadro quadro)
        {
            FalhaDesenho falha = _falhaDeDesenho;
            return !_descartada && quadro != null && ReferenceEquals(_quadro, quadro)
                && (falha == null || !ReferenceEquals(falha.Quadro, quadro)) && VistaValida(vista);
        }

        public bool CanExecute(View vista) => PodeDesenhar(vista, _quadro);

        public Outline GetBoundingBox(View vista)
        {
            Quadro quadro = _quadro;
            return _descartada || !_documento.IsValidObject || quadro == null || (vista != null && !PodeDesenhar(vista, quadro))
                ? null : new Outline(quadro.Minimo, quadro.Maximo);
        }

        public void RenderScene(View vista, DisplayStyle displayStyle)
        {
            // Um frame usa somente o snapshot capturado, mesmo se o cursor publicar outro durante o desenho.
            Quadro quadro = _quadro;
            if (!PodeDesenhar(vista, quadro) || !DrawContext.IsAvailable() || DrawContext.IsInterrupted()) return;
            const VertexFormatBits atributos = VertexFormatBits.PositionColored;
            int vertices = quadro.Linhas.Length * 2;
            int tamanhoVertices = vertices * VertexPositionColored.GetSizeInFloats();
            int tamanhoIndices = quadro.Linhas.Length * IndexLine.GetSizeInShortInts();
            try
            {
                using (var bufferVertices = new VertexBuffer(tamanhoVertices))
                using (var bufferIndices = new IndexBuffer(tamanhoIndices))
                using (var formato = new VertexFormat(atributos))
                using (var efeito = new EffectInstance(atributos))
                using (var eixo = new ColorWithTransparency(24, 105, 230, 0))
                using (var borda = new ColorWithTransparency(30, 155, 175, 0))
                {
                    bufferVertices.Map(tamanhoVertices);
                    try
                    {
                        using (var fluxo = bufferVertices.GetVertexStreamPositionColored())
                        {
                            foreach (var linha in quadro.Linhas)
                            {
                                var cor = linha.Eixo ? eixo : borda;
                                fluxo.AddVertex(new VertexPositionColored(linha.Inicio, cor));
                                fluxo.AddVertex(new VertexPositionColored(linha.Fim, cor));
                            }
                        }
                    }
                    finally { bufferVertices.Unmap(); }

                    bufferIndices.Map(tamanhoIndices);
                    try
                    {
                        using (var fluxo = bufferIndices.GetIndexStreamLine())
                        {
                            for (int i = 0; i < quadro.Linhas.Length; i++)
                                fluxo.AddLine(new IndexLine(i * 2, i * 2 + 1));
                        }
                    }
                    finally { bufferIndices.Unmap(); }

                    DrawContext.SetWorldTransform(quadro.Transformacao);
                    try
                    {
                        DrawContext.FlushBuffer(bufferVertices, vertices, bufferIndices, tamanhoIndices, formato, efeito,
                            PrimitiveType.LineList, 0, quadro.Linhas.Length);
                        lock (_sincronia)
                        {
                            if (!_descartada && ReferenceEquals(_quadro, quadro))
                            {
                                _quadroDesenhado = quadro;
                                _desenhada = true;
                            }
                        }
                    }
                    finally { DrawContext.SetWorldTransform(Transform.Identity); }
                }
            }
            catch (Exception ex)
            {
                lock (_sincronia)
                    if (!_descartada && ReferenceEquals(_quadro, quadro))
                        _falhaDeDesenho = new FalhaDesenho(quadro, ex);
            }
        }

        public Guid GetServerId() => _id;
        public ExternalServiceId GetServiceId() => ExternalServices.BuiltInExternalServices.DirectContext3DService;
        public string GetVendorId() => "TRIC";
        public string GetName() => "TrichesMEP Hidro: prévia de ramal";
        public string GetDescription() => "Eixo e diâmetro propostos para o ramal, projetados em planta.";
        public string GetApplicationId() => string.Empty;
        public string GetSourceId() => string.Empty;
        public bool UsesHandles() => false;
        public bool UseInTransparentPass(View vista) => false;
    }
}
