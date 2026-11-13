using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;
using Autodesk.Revit.DB.ExternalService;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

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
        private volatile bool _semFaixa;

        private sealed class Quadro
        {
            internal readonly Transform Transformacao;
            internal readonly XYZ Minimo, Maximo;
            internal readonly (XYZ Inicio, XYZ Fim, bool Eixo)[] Linhas;
            // Faixas translúcidas com a largura do tubo: cada tubo e, em cor própria, a peça de cada curva.
            // O contorno traz esquerda e direita de cada vértice, intercaladas.
            internal readonly (XYZ[] Contorno, bool Curva)[] Pecas;
            internal readonly Color Cor;

            internal Quadro(Transform transformacao, XYZ minimo, XYZ maximo, (XYZ Inicio, XYZ Fim, bool Eixo)[] linhas,
                (XYZ[] Contorno, bool Curva)[] pecas, Color cor)
            {
                Transformacao = transformacao;
                Minimo = minimo;
                Maximo = maximo;
                Linhas = linhas;
                Pecas = pecas;
                Cor = cor;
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

        /// <summary>Publica um quadro imutável; chamar somente no contexto da API Revit.
        /// A cor é a do sistema do tubo de origem, quando definida.</summary>
        internal void Atualizar(IReadOnlyList<XYZ> pontos, double diametroPes, Color cor = null)
        {
            if (_descartada) throw new ObjectDisposedException(nameof(PreviaRamal));
            InvalidarQuadro();
            try
            {
                if (!VistaValida(_ui.ActiveGraphicalView) || !_servico.IsRegisteredServerId(_id))
                    throw new InvalidOperationException("O documento, a vista ou o servidor da prévia mudou.");
                Quadro quadro = Preparar(pontos, diametroPes, cor);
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

        private Quadro Preparar(IReadOnlyList<XYZ> pontos, double diametroPes, Color cor)
        {
            if (pontos == null || pontos.Count < 2 || pontos.Count > 4 || pontos.Any(p => !Finito(p))
                || !(diametroPes > 0) || !Finito(diametroPes))
                throw new ArgumentException("O traçado e o diâmetro precisam ser válidos para exibir a prévia.");
            // A planta mostra o eixo e a largura do DN em projeção. A rota mantém as cotas hidráulicas.
            double cotaGrafica = _cotaGrafica ?? pontos[0].Z;
            if (!Finito(cotaGrafica)) throw new ArgumentException("A cota gráfica da prévia é inválida.");
            // Os buffers de floats recebem coordenadas relativas para manter precisão em plantas georreferenciadas.
            XYZ origemGrafica = new XYZ(pontos[0].X, pontos[0].Y, cotaGrafica);
            XYZ[] eixo = pontos.Select(p => NaPlanta(p, origemGrafica)).ToArray();
            // Bordas com junta em esquadria: a faixa fecha nas curvas sem sobrepor nem abrir.
            Ponto[] eixoEmPlanta = eixo.Select(p => new Ponto(p.X, p.Y, 0)).ToArray();
            XYZ[] faixa = FaixaRamal.Contorno(eixoEmPlanta, diametroPes).Select(p => new XYZ(p.X, p.Y, 0)).ToArray();
            var pecas = FaixaRamal.Pecas(eixoEmPlanta, diametroPes)
                .Select(p => (p.Contorno.Select(c => new XYZ(c.X, c.Y, 0)).ToArray(), p.Curva)).ToArray();
            if (faixa.Length == 0 || pecas.Length == 0 || faixa.Any(p => !Finito(p)))
                throw new ArgumentException("A prévia contém um trecho sem extensão em planta.");
            var linhas = new List<(XYZ Inicio, XYZ Fim, bool Eixo)>();
            for (int i = 1; i < eixo.Length; i++)
            {
                linhas.Add((eixo[i - 1], eixo[i], true));
                linhas.Add((faixa[2 * i - 2], faixa[2 * i], false));
                linhas.Add((faixa[2 * i - 1], faixa[2 * i + 1], false));
            }
            // Topos da peça da curva: mostram onde ela começa e termina sobre o tubo.
            foreach (var (contorno, _) in pecas.Where(p => p.Item2))
            {
                linhas.Add((contorno[0], contorno[1], false));
                linhas.Add((contorno[contorno.Length - 2], contorno[contorno.Length - 1], false));
            }
            var vertices = linhas.SelectMany(linha => new[] { linha.Inicio, linha.Fim }).ToArray();
            XYZ minimo = origemGrafica + new XYZ(vertices.Min(p => p.X), vertices.Min(p => p.Y), -diametroPes / 2);
            XYZ maximo = origemGrafica + new XYZ(vertices.Max(p => p.X), vertices.Max(p => p.Y), diametroPes / 2);
            if (!Finito(minimo) || !Finito(maximo) || vertices.Any(p => !Finito(p) || Math.Abs(p.X) > float.MaxValue || Math.Abs(p.Y) > float.MaxValue))
                throw new ArgumentException("As coordenadas da prévia excedem os limites gráficos.");
            return new Quadro(Transform.CreateTranslation(origemGrafica), minimo, maximo, linhas.ToArray(), pecas,
                cor != null && cor.IsValid ? cor : new Color(30, 155, 175));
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
            if (DrawContext.IsTransparentPass()) { DesenharFaixa(quadro); return; }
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
                using (var borda = new ColorWithTransparency(quadro.Cor.Red, quadro.Cor.Green, quadro.Cor.Blue, 0))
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

        /// <summary>Tubo mais claro: faixa translúcida com a largura do DN. É só aparência; a confirmação
        /// continua exigindo as linhas desenhadas, então uma falha aqui apenas retira a faixa.</summary>
        private void DesenharFaixa(Quadro quadro)
        {
            if (_semFaixa) return;
            const VertexFormatBits atributos = VertexFormatBits.PositionColored;
            int vertices = quadro.Pecas.Sum(p => p.Contorno.Length);
            int triangulos = quadro.Pecas.Sum(p => p.Contorno.Length - 2);
            int tamanhoVertices = vertices * VertexPositionColored.GetSizeInFloats();
            int tamanhoIndices = triangulos * IndexTriangle.GetSizeInShortInts();
            try
            {
                using (var bufferVertices = new VertexBuffer(tamanhoVertices))
                using (var bufferIndices = new IndexBuffer(tamanhoIndices))
                using (var formato = new VertexFormat(atributos))
                using (var efeito = new EffectInstance(atributos))
                using (var tubo = new ColorWithTransparency(quadro.Cor.Red, quadro.Cor.Green, quadro.Cor.Blue, 165))
                using (var curva = new ColorWithTransparency(240, 190, 80, 110)) // peça da curva em tom próprio
                {
                    bufferVertices.Map(tamanhoVertices);
                    try
                    {
                        using (var fluxo = bufferVertices.GetVertexStreamPositionColored())
                            foreach (var peca in quadro.Pecas)
                                foreach (XYZ ponto in peca.Contorno)
                                    fluxo.AddVertex(new VertexPositionColored(ponto, peca.Curva ? curva : tubo));
                    }
                    finally { bufferVertices.Unmap(); }

                    bufferIndices.Map(tamanhoIndices);
                    try
                    {
                        using (var fluxo = bufferIndices.GetIndexStreamTriangle())
                        {
                            int primeiro = 0;
                            foreach (var peca in quadro.Pecas)
                            {
                                for (int i = primeiro; i + 3 < primeiro + peca.Contorno.Length; i += 2)
                                {
                                    // Sentido anti-horário visto de cima: a face fica voltada para quem olha a planta.
                                    fluxo.AddTriangle(new IndexTriangle(i, i + 1, i + 2));
                                    fluxo.AddTriangle(new IndexTriangle(i + 1, i + 3, i + 2));
                                }
                                primeiro += peca.Contorno.Length;
                            }
                        }
                    }
                    finally { bufferIndices.Unmap(); }

                    DrawContext.SetWorldTransform(quadro.Transformacao);
                    try
                    {
                        DrawContext.FlushBuffer(bufferVertices, vertices, bufferIndices, tamanhoIndices, formato, efeito,
                            PrimitiveType.TriangleList, 0, triangulos);
                    }
                    finally { DrawContext.SetWorldTransform(Transform.Identity); }
                }
            }
            catch (Exception ex)
            {
                _semFaixa = true;
                Log.Erro("Prévia do ramal sem faixa translúcida nesta sessão.", ex);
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
        public bool UseInTransparentPass(View vista) => true;
    }
}
