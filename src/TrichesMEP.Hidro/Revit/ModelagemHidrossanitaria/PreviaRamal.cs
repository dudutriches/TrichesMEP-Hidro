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
        private readonly Transform _transformacao;
        private readonly XYZ _minimo;
        private readonly XYZ _maximo;
        private readonly (XYZ Inicio, XYZ Fim, bool Eixo)[] _linhas;
        private volatile bool _descartada;
        private volatile bool _desenhada;
        private volatile Exception _falhaDeDesenho;

        internal PreviaRamal(UIDocument ui, IReadOnlyList<XYZ> pontos, double diametroPes)
        {
            _ui = ui ?? throw new ArgumentNullException(nameof(ui));
            _documento = ui.Document;
            if (!(ui.ActiveGraphicalView is ViewPlan vista) || vista.ViewType != ViewType.FloorPlan || vista.IsTemplate)
                throw new InvalidOperationException("Abra uma planta de piso para conferir a prévia do ramal.");
            _vistaId = vista.Id;
            if (pontos == null || pontos.Count < 2 || pontos.Count > 3 || pontos.Any(p => p == null)
                || !(diametroPes > 0) || double.IsInfinity(diametroPes))
                throw new ArgumentException("O traçado e o diâmetro precisam ser válidos para exibir a prévia.");

            // A planta mostra o eixo e a largura do DN em projeção. A rota mantém as cotas hidráulicas.
            double cotaGrafica = vista.GenLevel?.ProjectElevation ?? pontos[0].Z;
            using (var faixa = vista.GetViewRange())
            {
                const PlanViewPlane plano = PlanViewPlane.CutPlane;
                if (_documento.GetElement(faixa.GetLevelId(plano)) is Level nivel)
                    cotaGrafica = nivel.ProjectElevation + faixa.GetOffset(plano);
            }
            // Os buffers de floats recebem coordenadas relativas para manter precisão em plantas georreferenciadas.
            XYZ origemGrafica = new XYZ(pontos[0].X, pontos[0].Y, cotaGrafica);
            _transformacao = Transform.CreateTranslation(origemGrafica);
            var linhas = new List<(XYZ Inicio, XYZ Fim, bool Eixo)>();
            for (int i = 1; i < pontos.Count; i++)
            {
                XYZ inicio = NaPlanta(pontos[i - 1], origemGrafica);
                XYZ fim = NaPlanta(pontos[i], origemGrafica);
                XYZ direcao = fim - inicio;
                if (direcao.IsZeroLength())
                    throw new ArgumentException("A prévia contém um trecho sem extensão em planta.");
                XYZ margem = direcao.CrossProduct(XYZ.BasisZ).Normalize() * (diametroPes / 2);
                linhas.Add((inicio, fim, true));
                linhas.Add((inicio + margem, fim + margem, false));
                linhas.Add((inicio - margem, fim - margem, false));
            }
            _linhas = linhas.ToArray();
            var vertices = _linhas.SelectMany(linha => new[] { linha.Inicio, linha.Fim }).ToArray();
            _minimo = origemGrafica + new XYZ(vertices.Min(p => p.X), vertices.Min(p => p.Y), -diametroPes / 2);
            _maximo = origemGrafica + new XYZ(vertices.Max(p => p.X), vertices.Max(p => p.Y), diametroPes / 2);

            _servico = ExternalServiceRegistry.GetService(GetServiceId()) as MultiServerService
                ?? throw new InvalidOperationException("Prévia gráfica indisponível no Revit.");
            var ativosLocais = _servico.GetActiveServerIds(_documento).ToList();
            _porDocumento = ativosLocais.Count > 0;
            var ativos = _porDocumento ? ativosLocais : _servico.GetActiveServerIds().ToList();
            _servico.AddServer(this);
            try
            {
                ativos.Add(_id);
                DefinirServidoresAtivos(ativos);
                _ui.RefreshActiveView();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void ExigirDisponivel()
        {
            if (_falhaDeDesenho != null)
                throw new InvalidOperationException("O Revit não conseguiu desenhar a prévia do ramal.", _falhaDeDesenho);
            if (!_desenhada || !CanExecute(_ui.ActiveGraphicalView))
                throw new InvalidOperationException("A prévia do ramal não apareceu na planta. Confira o enquadramento e tente novamente.");
        }

        public void Dispose()
        {
            if (_descartada) return;
            _descartada = true;
            try
            {
                // Retira apenas este servidor da lista atual para preservar outros add-ins.
                if (!_porDocumento || _documento.IsValidObject)
                {
                    var ativos = (_porDocumento ? _servico.GetActiveServerIds(_documento) : _servico.GetActiveServerIds()).ToList();
                    if (ativos.Remove(_id))
                        DefinirServidoresAtivos(ativos);
                }
            }
            catch (Exception ex) { Log.Erro("Falha ao desativar a prévia do ramal.", ex); }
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

        private void DefinirServidoresAtivos(IList<Guid> ativos)
        {
            if (_porDocumento)
                _servico.SetActiveServers(ativos, _documento);
            else
                _servico.SetActiveServers(ativos);
        }

        public bool CanExecute(View vista) => !_descartada && _falhaDeDesenho == null
            && _documento.IsValidObject && vista != null && vista.IsValidObject
            && vista.Document.Equals(_documento) && vista.Id == _vistaId;

        public Outline GetBoundingBox(View vista) => _descartada || (vista != null && !CanExecute(vista))
            ? null : new Outline(_minimo, _maximo);

        public void RenderScene(View vista, DisplayStyle displayStyle)
        {
            if (!CanExecute(vista) || !DrawContext.IsAvailable() || DrawContext.IsInterrupted()) return;
            const VertexFormatBits atributos = VertexFormatBits.PositionColored;
            int vertices = _linhas.Length * 2;
            int tamanhoVertices = vertices * VertexPositionColored.GetSizeInFloats();
            int tamanhoIndices = _linhas.Length * IndexLine.GetSizeInShortInts();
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
                            foreach (var linha in _linhas)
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
                            for (int i = 0; i < _linhas.Length; i++)
                                fluxo.AddLine(new IndexLine(i * 2, i * 2 + 1));
                        }
                    }
                    finally { bufferIndices.Unmap(); }

                    DrawContext.SetWorldTransform(_transformacao);
                    try
                    {
                        DrawContext.FlushBuffer(bufferVertices, vertices, bufferIndices, tamanhoIndices, formato, efeito,
                            PrimitiveType.LineList, 0, _linhas.Length);
                        _desenhada = true;
                    }
                    finally { DrawContext.SetWorldTransform(Transform.Identity); }
                }
            }
            catch (Exception ex) { _falhaDeDesenho = ex; }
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
