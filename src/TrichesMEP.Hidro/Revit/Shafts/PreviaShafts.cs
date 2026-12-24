using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>O local escolhido na lista, desenhado na planta ativa: o shaft, a rota do trecho 1 cheia e a do trecho 2
    /// tracejada. O reprovado sai só com o shaft, em cinza. Mostrar, ocultar e descartar rodam no contexto da API; o Revit
    /// desenha em outra hora, às vezes em outra thread, o último quadro publicado.</summary>
    internal sealed class PreviaShafts : ServidorDaPrevia
    {
        private const int LinhasPorLote = 16000; // os índices do buffer têm 16 bits
        private const int TracosPorTrecho = 400;
        private const double PassoDoTracoMm = 300, ParteCheiaDoTraco = 0.6;
        private const double MeiaAlturaDaCaixaPes = 0.5; // o Revit descarta a caixa sem altura

        private readonly Guid _id = Guid.NewGuid();
        private readonly UIDocument _ui;
        private readonly Document _doc;
        private volatile Quadro _quadro, _desenhado, _falhou;
        private volatile bool _descartada;

        internal PreviaShafts(UIDocument ui)
        {
            _ui = ui;
            _doc = ui.Document;
            Ativar(_doc);
        }

        /// <summary>Troca o que está desenhado pelo local. Sem planta de piso ativa, não desenha nada.</summary>
        internal void Mostrar(LocalAnalisado local)
        {
            ViewPlan planta = PreviaRamal.PlantaDePiso(_ui.ActiveGraphicalView);
            if (planta == null || (_quadro != null && _quadro.Vista != planta.Id)) Ocultar();
            if (planta == null) return;
            _quadro = Montar(planta, local);
            Redesenhar();
        }

        internal void Ocultar()
        {
            if (_quadro == null) return;
            _quadro = null;
            if (_doc.IsValidObject) Redesenhar();
        }

        public override void Dispose()
        {
            if (_descartada) return;
            _descartada = true;
            _quadro = null;
            Desativar(_doc, "Analisar Shafts", Redesenhar);
        }

        // Com o foco na janela ou em outro painel, o RefreshActiveView pode não repintar a planta.
        private void Redesenhar()
        {
            _ui.RefreshActiveView();
            if (_quadro == null || !ReferenceEquals(_desenhado, _quadro)) _ui.UpdateAllOpenViews();
        }

        private static Quadro Montar(ViewPlan planta, LocalAnalisado local)
        {
            Ponto centro = local.Local.Centro;
            // Longe da origem, o buffer de floats perderia precisão: as coordenadas são relativas ao centro do shaft.
            XYZ NaPlanta(Ponto p) => new XYZ((p.X - centro.X) / Medida.MmPorPe, (p.Y - centro.Y) / Medida.MmPorPe, 0);
            XYZ[] cantos = local.Local.Retangulo.Select(NaPlanta).ToArray();
            var contorno = Enumerable.Range(0, 4).Select(i => (cantos[i], cantos[(i + 1) % 4])).ToList();
            var rotas = new List<(XYZ, XYZ)>();
            foreach (Rota rota in local.Trecho1) rotas.AddRange(Trechos(rota.Pontos.Select(NaPlanta).ToList()));
            if (local.Trecho2 != null)
                rotas.AddRange(Trechos(local.Trecho2.Pontos.Select(NaPlanta).ToList()).SelectMany(Tracejar));
            // Na cota do corte da planta, o desenho fica à vista.
            var origem = new XYZ(centro.X / Medida.MmPorPe, centro.Y / Medida.MmPorPe, CotaDoCorte(planta) ?? 0);
            return new Quadro(planta.Id, origem, cantos, contorno, rotas, local.Viavel);
        }

        private static IEnumerable<(XYZ, XYZ)> Trechos(IReadOnlyList<XYZ> pontos) =>
            pontos.Skip(1).Select((ponto, i) => (pontos[i], ponto));

        // O DirectContext3D não tem tracejado: cada traço é um segmento.
        private static IEnumerable<(XYZ, XYZ)> Tracejar((XYZ De, XYZ Ate) trecho)
        {
            XYZ direcao = trecho.Ate - trecho.De;
            double comprimento = direcao.GetLength();
            if (comprimento == 0) yield break;
            double passo = Math.Max(PassoDoTracoMm / Medida.MmPorPe, comprimento / TracosPorTrecho);
            for (double inicio = 0; inicio < comprimento; inicio += passo)
                yield return (trecho.De + direcao * (inicio / comprimento),
                    trecho.De + direcao * (Math.Min(inicio + passo * ParteCheiaDoTraco, comprimento) / comprimento));
        }

        private bool PodeDesenhar(View vista, Quadro quadro) =>
            !_descartada && quadro != null && !ReferenceEquals(_falhou, quadro) && _doc.IsValidObject &&
            vista != null && vista.IsValidObject && vista.Id == quadro.Vista && vista.Document.Equals(_doc);

        public override bool CanExecute(View vista) => PodeDesenhar(vista, _quadro);

        // Sem vista, o Revit pede a caixa que vale para todas.
        public override Outline GetBoundingBox(View vista)
        {
            Quadro quadro = _quadro;
            bool vale = quadro != null && (vista == null || PodeDesenhar(vista, quadro));
            return vale ? new Outline(quadro.Minimo, quadro.Maximo) : null;
        }

        public override void RenderScene(View vista, DisplayStyle estilo)
        {
            Quadro quadro = _quadro; // o mesmo até o fim, mesmo que a sessão publique outro
            if (!PodeDesenhar(vista, quadro) || !DrawContext.IsAvailable() || DrawContext.IsInterrupted()) return;
            try
            {
                if (DrawContext.IsTransparentPass()) quadro.DesenharShaft();
                else quadro.DesenharLinhas();
                _desenhado = quadro;
            }
            catch (Exception ex)
            {
                _falhou = quadro;
                Log.Erro("Analisar Shafts: o Revit não desenhou a prévia do local.", ex);
            }
        }

        public override Guid GetServerId() => _id;
        public override string GetName() => "TrichesMEP Hidro: prévia do Analisar Shafts";
        public override string GetDescription() => "O shaft e as rotas do local escolhido, em planta.";

        private sealed class Quadro
        {
            internal readonly ElementId Vista;
            internal readonly XYZ Minimo, Maximo;
            private readonly Transform _transformacao;
            private readonly XYZ[] _cantos;
            private readonly IReadOnlyList<(XYZ De, XYZ Ate)> _contorno, _rotas;
            private readonly bool _viavel;

            internal Quadro(ElementId vista, XYZ origem, XYZ[] cantos, IReadOnlyList<(XYZ, XYZ)> contorno,
                IReadOnlyList<(XYZ, XYZ)> rotas, bool viavel)
            {
                Vista = vista; _transformacao = Transform.CreateTranslation(origem);
                _cantos = cantos; _contorno = contorno; _rotas = rotas; _viavel = viavel;
                List<XYZ> pontos = contorno.Concat(rotas).SelectMany(linha => new[] { linha.Item1, linha.Item2 }).ToList();
                var folga = new XYZ(0, 0, MeiaAlturaDaCaixaPes);
                Minimo = origem + new XYZ(pontos.Min(p => p.X), pontos.Min(p => p.Y), 0) - folga;
                Maximo = origem + new XYZ(pontos.Max(p => p.X), pontos.Max(p => p.Y), 0) + folga;
            }

            internal void DesenharShaft()
            {
                // Os cantos em zigue-zague formam a faixa, com a face voltada para quem olha a planta.
                var faixa = new[] { _cantos[0], _cantos[3], _cantos[1], _cantos[2] };
                using (ColorWithTransparency cor = CorDoShaft(165))
                    LoteDaPrevia.EnviarFaixas(_transformacao, new[] { faixa }, cor);
            }

            internal void DesenharLinhas()
            {
                using (ColorWithTransparency doShaft = CorDoShaft(0))
                using (var daRota = new ColorWithTransparency(24, 105, 230, 0))
                {
                    Enviar(_contorno, doShaft);
                    Enviar(_rotas, daRota);
                }
            }

            // A cor não é o único sinal: o motivo do reprovado está na janela.
            private ColorWithTransparency CorDoShaft(uint transparencia) => _viavel
                ? new ColorWithTransparency(0, 150, 70, transparencia) : new ColorWithTransparency(120, 120, 120, transparencia);

            private void Enviar(IReadOnlyList<(XYZ De, XYZ Ate)> linhas, ColorWithTransparency cor)
            {
                for (int primeira = 0; primeira < linhas.Count; primeira += LinhasPorLote)
                {
                    int ultima = Math.Min(primeira + LinhasPorLote, linhas.Count);
                    LoteDaPrevia.EnviarVertices(_transformacao, faces: false, (ultima - primeira) * 2, vertices =>
                    {
                        for (int i = primeira; i < ultima; i++)
                        {
                            vertices.AddVertex(new VertexPositionColored(linhas[i].De, cor));
                            vertices.AddVertex(new VertexPositionColored(linhas[i].Ate, cor));
                        }
                    });
                }
            }
        }
    }
}
