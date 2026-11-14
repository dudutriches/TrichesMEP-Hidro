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
        // Peça real da curva do tipo de tubo: arestas em planta no referencial da curva e a perna até as bolsas.
        private UV[][] _arestasCurva;
        private double _pernaCurva;

        private sealed class Quadro
        {
            internal readonly Transform Transformacao;
            internal readonly XYZ Minimo, Maximo;
            // Cor: 0 borda (cor do sistema), 1 eixo da rota escolhida, 2 alternativa não escolhida.
            internal readonly (XYZ Inicio, XYZ Fim, int Cor)[] Linhas;
            // Faixas translúcidas com a largura do tubo: cada tubo e, em cor própria, a peça de cada curva.
            // O contorno traz esquerda e direita de cada vértice, intercaladas.
            internal readonly (XYZ[] Contorno, bool Curva)[] Pecas;
            internal readonly Color Cor;

            internal Quadro(Transform transformacao, XYZ minimo, XYZ maximo, (XYZ Inicio, XYZ Fim, int Cor)[] linhas,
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
        /// A cor é a do sistema do tubo de origem, quando definida. Com <paramref name="capturado"/>, um anel
        /// marca a ponta livre em que o ramal se prendeu. <paramref name="outras"/> são os eixos das rotas não
        /// escolhidas, desenhados em tracejado.</summary>
        internal void Atualizar(IReadOnlyList<XYZ> pontos, double diametroPes, Color cor = null, bool capturado = false,
            IEnumerable<XYZ[]> outras = null)
        {
            if (_descartada) throw new ObjectDisposedException(nameof(PreviaRamal));
            InvalidarQuadro();
            try
            {
                if (!VistaValida(_ui.ActiveGraphicalView) || !_servico.IsRegisteredServerId(_id))
                    throw new InvalidOperationException("O documento, a vista ou o servidor da prévia mudou.");
                Quadro quadro = Preparar(pontos, diametroPes, cor, capturado, outras);
                lock (_sincronia)
                {
                    if (_descartada) throw new ObjectDisposedException(nameof(PreviaRamal));
                    _quadro = quadro;
                }
                Redesenhar();
            }
            catch
            {
                InvalidarQuadro();
                try { if (_documento.IsValidObject) Redesenhar(); }
                catch (Exception ex) { Log.Erro("Falha ao limpar a prévia inválida do ramal.", ex); }
                throw;
            }
        }

        /// <summary>Lê, de uma curva montada em ensaio, a peça que o tipo de tubo realmente cria: arestas em planta
        /// no referencial da curva (origem no vértice, X na chegada, Y para o lado da saída). Chamar antes de reverter.</summary>
        internal double UsarCurvaReal(Document doc, ElementId curvaId, XYZ antes, XYZ vertice, XYZ depois)
        {
            if (!(doc.GetElement(curvaId) is FamilyInstance curva)) return 0;
            XYZ chegada = NaPlanta(vertice, antes).Normalize(), lado = new XYZ(-chegada.Y, chegada.X, 0);
            double sinal = lado.DotProduct(NaPlanta(depois, vertice)) < 0 ? -1 : 1;
            var arestas = new List<UV[]>();
            using (var opcoes = new Options { View = doc.GetElement(_vistaId) as View })
                LerArestas(curva.get_Geometry(opcoes), arestas, p =>
                {
                    XYZ relativo = NaPlanta(p, vertice);
                    return new UV(relativo.DotProduct(chegada), sinal * relativo.DotProduct(lado));
                });
            if (arestas.Count == 0) return 0;
            _pernaCurva = curva.MEPModel.ConnectorManager.Connectors.Cast<Connector>()
                .Max(c => NaPlanta(c.Origin, vertice).GetLength());
            _arestasCurva = arestas.ToArray();
            return _pernaCurva;
        }

        private static void LerArestas(GeometryElement geometria, List<UV[]> arestas, Func<XYZ, UV> local)
        {
            if (geometria == null) return;
            foreach (GeometryObject objeto in geometria)
            {
                if (objeto is GeometryInstance instancia) LerArestas(instancia.GetInstanceGeometry(), arestas, local);
                else if (objeto is Solid solido)
                    foreach (Edge aresta in solido.Edges) arestas.Add(aresta.Tessellate().Select(local).ToArray());
                else if (objeto is Curve linha) arestas.Add(linha.Tessellate().Select(local).ToArray());
            }
        }

        /// <summary>Retira a geometria sem remover o servidor; chamar no contexto da API Revit.</summary>
        internal void Ocultar()
        {
            // Nada publicado, nada a apagar: sem rota, a sessão chama a cada quadro e redesenharia todas as vistas.
            if (_quadro == null) return;
            InvalidarQuadro();
            if (!_descartada && _documento.IsValidObject) Redesenhar();
        }

        // Com o foco em outro painel do Revit (Navegador, Propriedades) o RefreshActiveView não repinta a planta.
        // UpdateAllOpenViews repinta nesse caso, no ciclo de mensagens seguinte.
        private void Redesenhar()
        {
            _ui.RefreshActiveView();
            if (!_desenhada) _ui.UpdateAllOpenViews();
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

        private Quadro Preparar(IReadOnlyList<XYZ> pontos, double diametroPes, Color cor, bool capturado, IEnumerable<XYZ[]> outras)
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
            // Tubos em faixa e, em cada curva, a peça da curva: a real do tipo de tubo quando o ensaio a leu.
            UV[][] curvaReal = _arestasCurva;
            var pecas = FaixaRamal.Pecas(eixo.Select(p => new Ponto(p.X, p.Y, 0)).ToArray(), diametroPes,
                    curvaReal == null ? (double?)null : _pernaCurva)
                .Select(p => (p.Contorno.Select(c => new XYZ(c.X, c.Y, 0)).ToArray(), p.Curva)).ToArray();
            if (pecas.Length == 0 || pecas.Any(p => p.Item1.Any(c => !Finito(c))))
                throw new ArgumentException("A prévia contém um trecho sem extensão em planta.");
            var linhas = new List<(XYZ Inicio, XYZ Fim, int Cor)>();
            for (int i = 1; i < eixo.Length; i++) linhas.Add((eixo[i - 1], eixo[i], 1));
            // Rotas não escolhidas: eixo tracejado. O DirectContext3D não tem traço; cada traço é um segmento.
            foreach (XYZ[] outra in outras ?? Enumerable.Empty<XYZ[]>())
                for (int i = 1; i < outra.Length; i++)
                {
                    XYZ a = NaPlanta(outra[i - 1], origemGrafica), delta = NaPlanta(outra[i], origemGrafica) - a;
                    // No máximo 400 traços por trecho: com a planta muito afastada, traços de 2,5 DN passariam do
                    // limite de índices de 16 bits do buffer e as linhas seguintes sairiam erradas.
                    double comprimento = delta.GetLength(), passo = Math.Max(2.5 * diametroPes, comprimento / 400), traco = 0.6 * passo;
                    for (double t = 0; t < comprimento; t += passo)
                        linhas.Add((a + delta * (t / comprimento), a + delta * (Math.Min(t + traco, comprimento) / comprimento), 2));
                }
            foreach (var (contorno, curva) in pecas)
            {
                if (curva && curvaReal != null) continue; // a peça real traz a própria borda
                for (int k = 2; k < contorno.Length; k++) linhas.Add((contorno[k - 2], contorno[k], 0));
                if (!curva) continue;
                // Curva nominal: os topos mostram onde ela começa e termina sobre o tubo.
                linhas.Add((contorno[0], contorno[1], 0));
                linhas.Add((contorno[contorno.Length - 2], contorno[contorno.Length - 1], 0));
            }
            // Peça real girada para cada vértice e espelhada conforme o lado da saída.
            for (int i = 1; curvaReal != null && i < eixo.Length - 1; i++)
            {
                XYZ chegada = (eixo[i] - eixo[i - 1]).Normalize(), lado = new XYZ(-chegada.Y, chegada.X, 0);
                double giro = lado.DotProduct(eixo[i + 1] - eixo[i]);
                if (Math.Abs(giro) < 1e-9) continue;
                XYZ saida = giro < 0 ? -lado : lado;
                foreach (UV[] aresta in curvaReal)
                    for (int k = 1; k < aresta.Length; k++)
                        linhas.Add((eixo[i] + chegada * aresta[k - 1].U + saida * aresta[k - 1].V,
                            eixo[i] + chegada * aresta[k].U + saida * aresta[k].V, 0));
            }
            // Ponta capturada: anel na cor do eixo em torno do destino, maior que o tubo.
            XYZ NoAnel(int k) => eixo[eixo.Length - 1]
                + new XYZ(Math.Cos(k * Math.PI / 12), Math.Sin(k * Math.PI / 12), 0) * (diametroPes * 1.2);
            for (int k = 0; capturado && k < 24; k++) linhas.Add((NoAnel(k), NoAnel(k + 1), 1));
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
                if (_documento.IsValidObject) Redesenhar();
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
                using (var alternativa = new ColorWithTransparency(70, 80, 95, 0))
                {
                    bufferVertices.Map(tamanhoVertices);
                    try
                    {
                        using (var fluxo = bufferVertices.GetVertexStreamPositionColored())
                        {
                            foreach (var linha in quadro.Linhas)
                            {
                                var cor = linha.Cor == 1 ? eixo : linha.Cor == 2 ? alternativa : borda;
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
