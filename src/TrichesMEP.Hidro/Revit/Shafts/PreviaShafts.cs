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
    /// <summary>O local escolhido na lista, desenhado na planta ativa: o shaft, a rota do trecho 1 cheia, a do trecho 2 tracejada e os
    /// tubos que descem, em círculo, com a ventilação só no contorno. A reserva que o plano só propõe sai sem preenchimento, com o
    /// contorno tracejado. O pluvial e a ventilação no caminho do desvio saem na cor de aviso. O reprovado sai só com o shaft, em
    /// cinza. Mostrar, ocultar e descartar rodam no contexto da API; o Revit desenha em outra hora, às vezes em outra thread, o último
    /// quadro publicado.</summary>
    internal sealed class PreviaShafts : ServidorDaPrevia
    {
        private const int LinhasPorLote = 16000; // os índices do buffer têm 16 bits
        private const double PassoDoTracoMm = 300;
        private const double PassoDaPropostaMm = 60; // o lado menor de um shaft tem uns 120 mm
        private const double MeiaAlturaDaCaixaPes = 0.5; // o Revit descarta a caixa sem altura
        private const int LadosDoCirculo = 24;
        private const double BracoDaCruzMm = 100;
        private const double DoShaftAoTuboPes = 0.002; // no mesmo plano, as duas faces disputariam o pixel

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
        internal void Mostrar(PrumadaNaPlanta local)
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

        private static Quadro Montar(ViewPlan planta, PrumadaNaPlanta naPlanta)
        {
            LocalAnalisado local = naPlanta.Linha;
            Ponto centro = local.Local.Centro;
            // Longe da origem, o buffer de floats perderia precisão: as coordenadas são relativas ao centro do shaft.
            XYZ NaPlanta(Ponto p) => new XYZ((p.X - centro.X) / Medida.MmPorPe, (p.Y - centro.Y) / Medida.MmPorPe, 0);
            XYZ[][] shafts = naPlanta.Shafts.Select(shaft => shaft.Retangulo.Select(NaPlanta).ToArray()).ToArray();
            XYZ[] Borda(TuboDaDescida tubo) =>
                Circulo(tubo).Select(ponto => NaPlanta(ponto) + XYZ.BasisZ * DoShaftAoTuboPes).ToArray();
            IEnumerable<(XYZ, XYZ)> Tracejado(IReadOnlyList<XYZ> pontos, double passoMm) => Trechos(pontos)
                .SelectMany(t => LoteDaPrevia.Tracejar(t.Item1, t.Item2, passoMm / Medida.MmPorPe));
            var rotas = naPlanta.Trecho1.SelectMany(rota => Trechos(rota.Pontos.Select(NaPlanta).ToList())).ToList();
            if (naPlanta.Trecho2 != null) rotas.AddRange(Tracejado(naPlanta.Trecho2.Pontos.Select(NaPlanta).ToList(), PassoDoTracoMm));
            // O ponto do aparelho aparece também nas plantas de baixo, que não mostram a rota.
            rotas.AddRange(Cruzes(local.Lugar).Select(c => (NaPlanta(c.De), NaPlanta(c.Ate))));
            // Na cota do corte da planta, o desenho fica à vista.
            var origem = new XYZ(centro.X / Medida.MmPorPe, centro.Y / Medida.MmPorPe, CotaDoCorte(planta) ?? 0);
            var contornos = shafts.Concat(naPlanta.Tubos.Select(Borda)).SelectMany(borda => Trechos(Fechado(borda))).ToList();
            if (naPlanta.Proposta != null)
                contornos.AddRange(Tracejado(Fechado(naPlanta.Proposta.Retangulo.Select(NaPlanta)), PassoDaPropostaMm));
            return new Quadro(planta.Id, origem, shafts.Select(Faixa).ToArray(),
                naPlanta.Preenchidos.Select(tubo => Faixa(Borda(tubo))).ToArray(), contornos, rotas, local.Viavel,
                naPlanta.Atingidos.Select(tubo => Borda(tubo).Select(p => p + XYZ.BasisZ * DoShaftAoTuboPes).ToArray())
                    .ToArray()); // por cima dos outros
        }

        private static IReadOnlyList<XYZ> Fechado(IEnumerable<XYZ> borda) => borda.Append(borda.First()).ToList();

        private static IEnumerable<(XYZ, XYZ)> Trechos(IReadOnlyList<XYZ> pontos) =>
            pontos.Skip(1).Select((ponto, i) => (pontos[i], ponto));

        private static IEnumerable<(Ponto De, Ponto Ate)> Cruzes(LugarNoTipo lugar)
        {
            if (lugar == null) yield break;
            foreach (Ponto p in lugar.Aparelhos.SelectMany(a => a.Pontos))
            {
                yield return (new Ponto(p.X - BracoDaCruzMm, p.Y, 0), new Ponto(p.X + BracoDaCruzMm, p.Y, 0));
                yield return (new Ponto(p.X, p.Y - BracoDaCruzMm, 0), new Ponto(p.X, p.Y + BracoDaCruzMm, 0));
            }
        }

        /// <summary>Em sentido horário, como o retângulo do shaft.</summary>
        private static Ponto[] Circulo(TuboDaDescida tubo)
        {
            double raioMm = tubo.ExternoMm / 2, passo = -2 * Math.PI / LadosDoCirculo;
            return Enumerable.Range(0, LadosDoCirculo).Select(lado => new Ponto(tubo.Centro.X + raioMm * Math.Cos(lado * passo),
                tubo.Centro.Y + raioMm * Math.Sin(lado * passo), 0)).ToArray();
        }

        /// <summary>Os pontos em zigue-zague, como <see cref="LoteDaPrevia.EnviarFaixas"/> os espera. Com o contorno em sentido horário, a
        /// face fica voltada para quem olha a planta.</summary>
        private static T[] Faixa<T>(T[] contorno) =>
            contorno.Select((_, i) => contorno[i % 2 == 0 ? i / 2 : contorno.Length - 1 - i / 2]).ToArray();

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
                if (DrawContext.IsTransparentPass()) quadro.DesenharFaces();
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
        public override string GetDescription() => "O shaft, as rotas e os tubos do local escolhido, em planta.";

        private sealed class Quadro
        {
            internal readonly ElementId Vista;
            internal readonly XYZ Minimo, Maximo;
            private readonly Transform _transformacao;
            private readonly XYZ[][] _shafts, _tubos;
            private readonly IReadOnlyList<(XYZ De, XYZ Ate)> _contornos, _rotas;
            private readonly bool _viavel;
            private readonly XYZ[][] _atingidos;
            private readonly IReadOnlyList<(XYZ De, XYZ Ate)> _doAviso;

            /// <param name="shafts">A faixa de cada um, como as dos <paramref name="tubos"/>.</param>
            /// <param name="tubos">Só os preenchidos.</param>
            /// <param name="contornos">O de cada shaft, com o da proposta já em traços, e o de cada tubo.</param>
            /// <param name="atingidos">As bordas dos tubos no caminho do desvio.</param>
            internal Quadro(ElementId vista, XYZ origem, XYZ[][] shafts, XYZ[][] tubos, IReadOnlyList<(XYZ, XYZ)> contornos,
                IReadOnlyList<(XYZ, XYZ)> rotas, bool viavel, XYZ[][] atingidos)
            {
                Vista = vista; _transformacao = Transform.CreateTranslation(origem);
                _shafts = shafts; _tubos = tubos; _contornos = contornos; _rotas = rotas; _viavel = viavel;
                _atingidos = atingidos.Select(Faixa).ToArray();
                _doAviso = atingidos.SelectMany(borda => Trechos(Fechado(borda))).ToList();
                List<XYZ> pontos = contornos.Concat(rotas).Concat(_doAviso).SelectMany(linha => new[] { linha.Item1, linha.Item2 }).ToList();
                var folga = new XYZ(0, 0, MeiaAlturaDaCaixaPes);
                Minimo = origem + new XYZ(pontos.Min(p => p.X), pontos.Min(p => p.Y), 0) - folga;
                Maximo = origem + new XYZ(pontos.Max(p => p.X), pontos.Max(p => p.Y), 0) + folga;
            }

            internal void DesenharFaces()
            {
                if (_shafts.Length > 0)
                    using (ColorWithTransparency doShaft = CorDoShaft(165))
                        LoteDaPrevia.EnviarFaixas(_transformacao, _shafts, doShaft);
                if (_tubos.Length > 0)
                    using (ColorWithTransparency doTubo = CorDoShaft(65))
                        LoteDaPrevia.EnviarFaixas(_transformacao, _tubos, doTubo);
                if (_atingidos.Length > 0)
                    using (ColorWithTransparency doAviso = CorDoAviso(65))
                        LoteDaPrevia.EnviarFaixas(_transformacao, _atingidos, doAviso);
            }

            internal void DesenharLinhas()
            {
                using (ColorWithTransparency doShaft = CorDoShaft(0))
                using (ColorWithTransparency doAviso = CorDoAviso(0))
                using (var daRota = new ColorWithTransparency(24, 105, 230, 0))
                {
                    Enviar(_contornos, doShaft);
                    Enviar(_rotas, daRota);
                    Enviar(_doAviso, doAviso);
                }
            }

            // A cor não é o único sinal: o motivo do reprovado está na janela.
            private ColorWithTransparency CorDoShaft(uint transparencia) => _viavel
                ? new ColorWithTransparency(0, 150, 70, transparencia) : new ColorWithTransparency(120, 120, 120, transparencia);

            // A mesma dos avisos da janela, que dizem o nome do tubo.
            private static ColorWithTransparency CorDoAviso(uint transparencia) => new ColorWithTransparency(139, 69, 19, transparencia);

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
