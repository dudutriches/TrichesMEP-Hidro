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
        // Amostra real do cotovelo no referencial da curva; a perna mede o recuo até as bolsas.
        private PecaFisicaRamal _curvaReal;
        private double _pernaCurva;
        private readonly CatalogoJuncaoPrevia _juncoes = new CatalogoJuncaoPrevia();

        // Borda na cor do sistema, eixo da rota escolhida e eixo tracejado das rotas não escolhidas.
        private enum Traco { Borda, Eixo, Alternativa, Peca }

        private sealed class Quadro
        {
            internal readonly Transform Transformacao;
            internal readonly XYZ Minimo, Maximo;
            internal readonly (XYZ Inicio, XYZ Fim, Traco Traco)[] Linhas;
            // Cada tubo é uma faixa; as peças de conexão têm suas próprias faces trianguladas em Faces.
            internal readonly XYZ[][] Tubos;
            internal readonly Color Cor;
            internal readonly XYZ[] Faces;
            internal readonly bool Proposta;

            internal Quadro(Transform transformacao, XYZ minimo, XYZ maximo, (XYZ Inicio, XYZ Fim, Traco Traco)[] linhas,
                XYZ[][] tubos, Color cor, XYZ[] faces, bool proposta)
            {
                Transformacao = transformacao;
                Minimo = minimo;
                Maximo = maximo;
                Linhas = linhas;
                Tubos = tubos;
                Cor = cor;
                Faces = faces;
                Proposta = proposta;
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
            ViewPlan vista = PlantaDePiso(ui.ActiveGraphicalView)
                ?? throw new InvalidOperationException("Abra uma planta de piso para conferir a prévia do ramal.");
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

        /// <summary>A vista como planta de piso, a única em que o traçado trabalha; nulo se não for.</summary>
        internal static ViewPlan PlantaDePiso(View vista) =>
            vista is ViewPlan planta && planta.ViewType == ViewType.FloorPlan && !planta.IsTemplate ? planta : null;

        /// <summary>Publica um quadro imutável; chamar somente no contexto da API Revit.
        /// A cor é a do sistema do tubo de origem, quando definida. Com <paramref name="capturado"/>, um anel
        /// marca a ponta livre em que o ramal se prendeu. <paramref name="outras"/> são os eixos das rotas não
        /// escolhidas, desenhados em tracejado.</summary>
        internal void Atualizar(IReadOnlyList<XYZ> pontos, double diametroPes, Color cor, bool capturado, IEnumerable<XYZ[]> outras,
            GeometriaMontagemRamal geometria = null) =>
            Publicar(() => Preparar(pontos, diametroPes, cor, capturado, outras, geometria));

        internal XYZ BocaDaProposta { get; private set; }
        internal bool TemCurvaReal => _curvaReal != null;
        internal bool DesenhouQuadro => _desenhada && ReferenceEquals(_quadroDesenhado, _quadro);
        internal string FamiliaCurva => _curvaReal?.Familia;
        internal bool CursorNaMontante { get; set; }
        internal string MostrarContato(DerivacaoRamal contato, Ponto afluenteMm, double dnRamoMm, double anguloGraus, Color cor,
            double? declividade = null)
        {
            PecaFisicaRamal peca = _juncoes.Obter(_documento, contato, afluenteMm, dnRamoMm, anguloGraus, out string mensagem, declividade);
            BocaDaProposta = peca?.BocaLateral;
            Publicar(() => Preparar(new[] { contato.PontoMm.EmPes() }, dnRamoMm / Medida.MmPorPe, cor, true,
                Array.Empty<XYZ[]>(), null, true, peca));
            return mensagem;
        }

        private void Publicar(Func<Quadro> preparar)
        {
            if (_descartada) throw new ObjectDisposedException(nameof(PreviaRamal));
            InvalidarQuadro();
            try
            {
                if (!VistaValida(_ui.ActiveGraphicalView) || !_servico.IsRegisteredServerId(_id))
                    throw new InvalidOperationException("O documento, a vista ou o servidor da prévia mudou.");
                Quadro quadro = preparar();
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
                catch (Exception ex) { Log.Erro("Traçar Ramal: falha ao limpar a prévia inválida.", ex); }
                throw;
            }
        }

        /// <summary>Lê, de uma curva montada em ensaio, a peça que o tipo de tubo realmente cria: arestas em planta
        /// no referencial da curva. Chamar antes de reverter. Devolve a perna da peça, em pés; zero quando a peça não
        /// tem geometria legível nesta vista.</summary>
        internal double UsarCurvaReal(ElementId curvaId, XYZ antes, XYZ vertice, XYZ depois)
        {
            if (!(_documento.GetElement(curvaId) is FamilyInstance curva)) return 0;
            ReferencialDaCurva(antes, vertice, depois, out XYZ chegada, out XYZ saida, out _);
            _curvaReal = PecaFisicaRamal.Ler(curva).Transformar(p =>
            {
                XYZ relativo = p - vertice;
                return new XYZ(relativo.DotProduct(chegada), relativo.DotProduct(saida), relativo.Z);
            });
            _pernaCurva = curva.MEPModel.ConnectorManager.Connectors.Cast<Connector>()
                .Where(c => c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping)
                .Max(c => NaPlanta(c.Origin, vertice).GetLength());
            return _pernaCurva;
        }

        /// <summary>Retira a geometria sem remover o servidor; chamar no contexto da API Revit.</summary>
        internal void Ocultar()
        {
            // Nada publicado, nada a apagar: sem rota, a sessão chama a cada atualização e redesenharia todas as vistas.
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

        private Quadro Preparar(IReadOnlyList<XYZ> pontos, double diametroPes, Color cor, bool capturado, IEnumerable<XYZ[]> outras,
            GeometriaMontagemRamal geometria, bool proposta = false, PecaFisicaRamal contato = null)
        {
            if (pontos == null || pontos.Count < (proposta ? 1 : 2) || pontos.Any(p => !p.Finito())
                || !Medida.Positivo(diametroPes))
                throw new ArgumentException("O traçado e o diâmetro precisam ser válidos para exibir a prévia.");
            // A planta mostra o eixo e a largura do DN em projeção. A rota mantém as cotas hidráulicas.
            double cotaGrafica = _cotaGrafica ?? pontos[0].Z;
            if (!Medida.Finito(cotaGrafica)) throw new ArgumentException("A cota gráfica da prévia é inválida.");
            // Os buffers de floats recebem coordenadas relativas para manter precisão em plantas georreferenciadas.
            XYZ origemGrafica = new XYZ(pontos[0].X, pontos[0].Y, cotaGrafica);
            XYZ[] eixo = pontos.Select(p => NaPlanta(p, origemGrafica)).ToArray();
            Ponto Plano(XYZ p) => new Ponto(p.X, p.Y, 0);
            XYZ[] Faixa(Ponto[] contorno) => contorno.Select(c => new XYZ(c.X, c.Y, 0)).ToArray();
            var tubos = geometria == null
                ? FaixaRamal.Pecas(eixo.Select(Plano).ToArray(), diametroPes, _pernaCurva).Where(p => !p.Curva)
                    .Select(p => Faixa(p.Contorno)).ToArray()
                : geometria.Tubos.Select(t => Faixa(FaixaRamal.Contorno(new[] { Plano(NaPlanta(t.Inicio, origemGrafica)),
                    Plano(NaPlanta(t.Fim, origemGrafica)) }, t.Diametro))).ToArray();
            if ((!proposta && tubos.Length == 0) || tubos.Any(p => p.Length < 4 || p.Any(c => !c.Finito())))
                throw new ArgumentException("A prévia contém um trecho sem extensão em planta.");
            var linhas = new List<(XYZ Inicio, XYZ Fim, Traco Traco)>();
            for (int i = 1; i < eixo.Length; i++) linhas.Add((eixo[i - 1], eixo[i], Traco.Eixo));
            if (!proposta && eixo.Length > 1)
            {
                // A rota vem de montante para jusante inclusive quando o usuário desenha no sentido inverso.
                int i = Enumerable.Range(1, eixo.Length - 1).OrderByDescending(n => eixo[n].DistanceTo(eixo[n-1])).First();
                XYZ delta = eixo[i] - eixo[i-1], direcao = delta.Normalize();
                XYZ ponta = (eixo[i] + eixo[i-1]) * 0.5;
                double comp = Math.Min(diametroPes * 1.25, delta.GetLength() * 0.18);
                XYZ baseSeta = ponta - direcao * comp, lateral = XYZ.BasisZ.CrossProduct(direcao) * (comp * 0.45);
                linhas.Add((baseSeta + lateral, ponta, Traco.Eixo));
                linhas.Add((baseSeta - lateral, ponta, Traco.Eixo));
            }
            // Rotas não escolhidas: eixo tracejado. O DirectContext3D não tem traço; cada traço é um segmento.
            foreach (XYZ[] outra in outras)
                for (int i = 1; i < outra.Length; i++)
                {
                    XYZ a = NaPlanta(outra[i - 1], origemGrafica), delta = NaPlanta(outra[i], origemGrafica) - a;
                    // No máximo 400 traços por trecho: com a planta muito afastada, traços de 2,5 DN passariam do
                    // limite de índices de 16 bits do buffer e as linhas seguintes sairiam erradas.
                    double comprimento = delta.GetLength(), passo = Math.Max(2.5 * diametroPes, comprimento / 400), traco = 0.6 * passo;
                    for (double t = 0; t < comprimento; t += passo)
                        linhas.Add((a + delta * (t / comprimento), a + delta * (Math.Min(t + traco, comprimento) / comprimento), Traco.Alternativa));
                }
            foreach (var contorno in tubos)
                for (int k = 2; k < contorno.Length; k++) linhas.Add((contorno[k - 2], contorno[k], Traco.Borda));
            var faces = new List<XYZ>();
            void Inserir(PecaFisicaRamal fisica, Func<XYZ, XYZ> projetar)
            {
                var bordasDaMalha = fisica.Arestas.Length == 0
                    ? new Dictionary<((long, long, long), (long, long, long)), (XYZ Inicio, XYZ Fim)>() : null;
                (long, long, long) Chave(XYZ p) => ((long)Math.Round(p.X * 1e6), (long)Math.Round(p.Y * 1e6), (long)Math.Round(p.Z * 1e6));
                void Borda(XYZ a, XYZ b, XYZ pa, XYZ pb)
                {
                    var ia = Chave(a); var ib = Chave(b);
                    var chave = ia.CompareTo(ib) < 0 ? (ia, ib) : (ib, ia);
                    if (!bordasDaMalha.Remove(chave)) bordasDaMalha.Add(chave, (pa, pb));
                }
                foreach (XYZ[] aresta in fisica.Arestas)
                    for (int k = 1; k < aresta.Length; k++)
                        linhas.Add((projetar(aresta[k - 1]), projetar(aresta[k]), Traco.Peca));
                // Uma só pele vista de cima: não escurecer a projeção repetindo as faces do verso.
                for (int j = 0; j < fisica.Triangulos.Length; j += 3)
                {
                    XYZ a = projetar(fisica.Triangulos[j]), b = projetar(fisica.Triangulos[j+1]), c = projetar(fisica.Triangulos[j+2]);
                    if ((b.X-a.X)*(c.Y-a.Y) - (b.Y-a.Y)*(c.X-a.X) <= 1e-12) continue;
                    faces.Add(a); faces.Add(b); faces.Add(c);
                    if (bordasDaMalha != null)
                    {
                        Borda(fisica.Triangulos[j], fisica.Triangulos[j+1], a, b);
                        Borda(fisica.Triangulos[j+1], fisica.Triangulos[j+2], b, c);
                        Borda(fisica.Triangulos[j+2], fisica.Triangulos[j], c, a);
                    }
                }
                if (bordasDaMalha != null)
                    foreach (var segmento in bordasDaMalha.Values) linhas.Add((segmento.Inicio, segmento.Fim, Traco.Peca));
            }
            if (geometria != null)
                foreach (var fisica in geometria.Pecas) Inserir(fisica, p => NaPlanta(p, origemGrafica));
            if (contato != null) Inserir(contato, p => NaPlanta(p, origemGrafica));
            for (int i = 1; geometria == null && _curvaReal != null && i < eixo.Length - 1; i++)
            {
                ReferencialDaCurva(eixo[i - 1], eixo[i], eixo[i + 1], out XYZ chegada, out XYZ saida, out double giro);
                if (Math.Abs(giro) < 1e-9) continue;
                Inserir(_curvaReal, p => eixo[i] + chegada * p.X + saida * p.Y);
            }
            XYZ NoAnel(int k) => eixo[CursorNaMontante ? 0 : eixo.Length - 1]
                + new XYZ(Math.Cos(k * Math.PI / 12), Math.Sin(k * Math.PI / 12), 0) * (diametroPes * 1.2);
            for (int k = 0; capturado && k < 24; k++) linhas.Add((NoAnel(k), NoAnel(k + 1), Traco.Eixo));
            var vertices = linhas.SelectMany(linha => new[] { linha.Inicio, linha.Fim }).Concat(faces).ToArray();
            XYZ minimo = origemGrafica + new XYZ(vertices.Min(p => p.X), vertices.Min(p => p.Y), -diametroPes / 2);
            XYZ maximo = origemGrafica + new XYZ(vertices.Max(p => p.X), vertices.Max(p => p.Y), diametroPes / 2);
            if (!minimo.Finito() || !maximo.Finito() || vertices.Any(p => !p.Finito() || Math.Abs(p.X) > float.MaxValue || Math.Abs(p.Y) > float.MaxValue))
                throw new ArgumentException("As coordenadas da prévia excedem os limites gráficos.");
            return new Quadro(Transform.CreateTranslation(origemGrafica), minimo, maximo, linhas.ToArray(), tubos,
                cor != null && cor.IsValid ? cor : new Color(30, 155, 175), faces.ToArray(), proposta);
        }

        internal void ExigirDisponivel()
        {
            Quadro quadro = _quadro;
            if (quadro?.Proposta == true) throw new InvalidOperationException("A posição indicada é uma proposta de conexão. Ainda não há uma rota para confirmar.");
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
            catch (Exception ex) { Log.Erro("Traçar Ramal: falha ao desativar a prévia.", ex); }
            try
            {
                var ativos = _servico.GetActiveServerIds().ToList();
                if (ativos.Remove(_id)) _servico.SetActiveServers(ativos);
            }
            catch (Exception ex) { Log.Erro("Traçar Ramal: falha ao desativar a prévia global.", ex); }
            try
            {
                if (_servico.IsRegisteredServerId(_id))
                    _servico.RemoveServer(_id);
            }
            catch (Exception ex) { Log.Erro("Traçar Ramal: falha ao remover a prévia.", ex); }
            try
            {
                if (_documento.IsValidObject) Redesenhar();
            }
            catch (Exception ex) { Log.Erro("Traçar Ramal: falha ao atualizar a planta após a prévia.", ex); }
        }

        private static XYZ NaPlanta(XYZ ponto, XYZ origem) => new XYZ(ponto.X - origem.X, ponto.Y - origem.Y, 0);

        // Referencial da curva em planta, o mesmo na leitura da peça real e no desenho: origem no vértice, X na chegada
        // e Y para o lado em que a rota sai dele. O giro é a componente do trecho seguinte na normal à esquerda da
        // chegada: zero quando a rota não vira no vértice.
        private static void ReferencialDaCurva(XYZ antes, XYZ vertice, XYZ depois, out XYZ chegada, out XYZ saida, out double giro)
        {
            chegada = NaPlanta(vertice, antes).Normalize();
            XYZ lado = new XYZ(-chegada.Y, chegada.X, 0);
            giro = lado.DotProduct(NaPlanta(depois, vertice));
            saida = giro < 0 ? -lado : lado;
        }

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
            try
            {
                using (var eixo = quadro.Proposta ? new ColorWithTransparency(211, 133, 12, 0) : new ColorWithTransparency(24, 105, 230, 0))
                using (var borda = new ColorWithTransparency(quadro.Cor.Red, quadro.Cor.Green, quadro.Cor.Blue, 0))
                using (var alternativa = new ColorWithTransparency(70, 80, 95, 0))
                using (var peca = quadro.Proposta ? new ColorWithTransparency(211, 133, 12, 0) : new ColorWithTransparency(110, 73, 16, 0))
                for (int primeiro = 0; primeiro < quadro.Linhas.Length; primeiro += 16000)
                {
                    int quantidade = Math.Min(16000, quadro.Linhas.Length - primeiro);
                    Enviar(quadro.Transformacao, PrimitiveType.LineList, quantidade * 2, quantidade,
                        IndexLine.GetSizeInShortInts(),
                        vertices =>
                        {
                            for (int i = primeiro; i < primeiro + quantidade; i++)
                            {
                                var linha = quadro.Linhas[i];
                                var cor = linha.Traco == Traco.Eixo ? eixo : linha.Traco == Traco.Peca ? peca :
                                    linha.Traco == Traco.Alternativa ? alternativa : borda;
                                vertices.AddVertex(new VertexPositionColored(linha.Inicio, cor));
                                vertices.AddVertex(new VertexPositionColored(linha.Fim, cor));
                            }
                        },
                        buffer =>
                        {
                            using (var indices = buffer.GetIndexStreamLine())
                                for (int i = 0; i < quantidade; i++) indices.AddLine(new IndexLine(i * 2, i * 2 + 1));
                        });
                }
                lock (_sincronia)
                {
                    if (!_descartada && ReferenceEquals(_quadro, quadro))
                    {
                        _quadroDesenhado = quadro;
                        _desenhada = true;
                    }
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
            try
            {
                // O DirectContext3D usa índices de 16 bits. Os triângulos da família podem exceder um buffer.
                using (var material = quadro.Proposta ? new ColorWithTransparency(243, 163, 42, 160) : new ColorWithTransparency(238, 190, 93, 110))
                for (int primeiro = 0; primeiro < quadro.Faces.Length; primeiro += 30000)
                {
                    int quantidade = Math.Min(30000, quadro.Faces.Length - primeiro);
                    Enviar(quadro.Transformacao, PrimitiveType.TriangleList, quantidade, quantidade / 3, IndexTriangle.GetSizeInShortInts(),
                        vertices =>
                        {
                            for (int i = primeiro; i < primeiro + quantidade; i++) vertices.AddVertex(new VertexPositionColored(quadro.Faces[i], material));
                        }, buffer =>
                        {
                            using (var indices = buffer.GetIndexStreamTriangle())
                                for (int i = 0; i < quantidade; i += 3) indices.AddTriangle(new IndexTriangle(i, i + 1, i + 2));
                        });
                }
                if (quadro.Tubos.Length == 0) return;
                using (var tubo = new ColorWithTransparency(quadro.Cor.Red, quadro.Cor.Green, quadro.Cor.Blue, 165))
                    Enviar(quadro.Transformacao, PrimitiveType.TriangleList, quadro.Tubos.Sum(p => p.Length),
                        quadro.Tubos.Sum(p => p.Length - 2), IndexTriangle.GetSizeInShortInts(),
                        vertices =>
                        {
                            foreach (var contorno in quadro.Tubos)
                                foreach (XYZ ponto in contorno)
                                    vertices.AddVertex(new VertexPositionColored(ponto, tubo));
                        },
                        buffer =>
                        {
                            using (var indices = buffer.GetIndexStreamTriangle())
                            {
                                int primeiro = 0;
                                foreach (var contorno in quadro.Tubos)
                                {
                                    for (int i = primeiro; i + 3 < primeiro + contorno.Length; i += 2)
                                    {
                                        // Sentido anti-horário visto de cima: a face fica voltada para quem olha a planta.
                                        indices.AddTriangle(new IndexTriangle(i, i + 1, i + 2));
                                        indices.AddTriangle(new IndexTriangle(i + 1, i + 3, i + 2));
                                    }
                                    primeiro += contorno.Length;
                                }
                            }
                        });
            }
            catch (Exception ex)
            {
                _semFaixa = true;
                Log.Erro("Traçar Ramal: prévia sem faixa translúcida nesta sessão.", ex);
            }
        }

        internal static void Enviar(Transform transformacao, PrimitiveType tipo, int vertices, int primitivas, int inteirosPorPrimitiva,
            Action<VertexStreamPositionColored> preencherVertices, Action<IndexBuffer> preencherIndices)
        {
            const VertexFormatBits atributos = VertexFormatBits.PositionColored;
            int tamanhoVertices = vertices * VertexPositionColored.GetSizeInFloats();
            int tamanhoIndices = primitivas * inteirosPorPrimitiva;
            using (var bufferVertices = new VertexBuffer(tamanhoVertices))
            using (var bufferIndices = new IndexBuffer(tamanhoIndices))
            using (var formato = new VertexFormat(atributos))
            using (var efeito = new EffectInstance(atributos))
            {
                bufferVertices.Map(tamanhoVertices);
                try
                {
                    using (var fluxo = bufferVertices.GetVertexStreamPositionColored()) preencherVertices(fluxo);
                }
                finally { bufferVertices.Unmap(); }

                bufferIndices.Map(tamanhoIndices);
                try { preencherIndices(bufferIndices); }
                finally { bufferIndices.Unmap(); }

                DrawContext.SetWorldTransform(transformacao);
                try
                {
                    DrawContext.FlushBuffer(bufferVertices, vertices, bufferIndices, tamanhoIndices, formato, efeito, tipo, 0, primitivas);
                }
                // Desfeita depois do envio: senão a transformação do quadro valeria para o resto da cena.
                finally { DrawContext.SetWorldTransform(Transform.Identity); }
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
