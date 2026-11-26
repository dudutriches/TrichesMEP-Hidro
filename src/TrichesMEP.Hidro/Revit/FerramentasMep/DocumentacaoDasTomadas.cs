using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal sealed class DocumentacaoDasTomadas
    {
        private readonly HashSet<ElementId> _tomadas;
        private readonly Dictionary<ElementId, EstadoDaEtiqueta> _etiquetas = new Dictionary<ElementId, EstadoDaEtiqueta>();
        private readonly Dictionary<ElementId, HashSet<ElementId>> _selecoes = new Dictionary<ElementId, HashSet<ElementId>>();

        internal DocumentacaoDasTomadas(Document doc, IEnumerable<ElementId> tomadas)
        {
            _tomadas = new HashSet<ElementId>(tomadas);
            if (_tomadas.Count == 0) return;
            foreach (IndependentTag etiqueta in new FilteredElementCollector(doc).OfClass(typeof(IndependentTag)))
                if (_tomadas.Overlaps(etiqueta.GetTaggedLocalElementIds()))
                    _etiquetas.Add(etiqueta.Id, new EstadoDaEtiqueta(etiqueta));

            foreach (SelectionFilterElement selecao in new FilteredElementCollector(doc).OfClass(typeof(SelectionFilterElement)))
            {
                var membros = selecao.GetElementIds();
                if (_tomadas.Overlaps(membros)) _selecoes.Add(selecao.Id, new HashSet<ElementId>(membros));
            }
        }

        // O Revit pode trocar a instância hospedada e remover sua etiqueta ao confirmar a transação.
        internal bool Preservada(Document doc) =>
            _tomadas.All(id => doc.GetElement(id) != null) &&
            _etiquetas.All(par => doc.GetElement(par.Key) is IndependentTag tag && par.Value.Confere(tag)) &&
            _selecoes.All(par => doc.GetElement(par.Key) is SelectionFilterElement selecao &&
                par.Value.SetEquals(selecao.GetElementIds()));

        private sealed class EstadoDaEtiqueta
        {
            private const double ToleranciaPosicaoPes = 0.001 / Medida.MmPorPe;
            private readonly ElementId _vista, _tipo;
            private readonly XYZ _cabeca;
            private readonly TagOrientation _orientacao;
            private readonly bool _orfa, _lider, _fixada;
            private readonly LeaderEndCondition? _extremidadeDoLider;
            private readonly LeadersPresentationMode? _apresentacaoDosLideres;
            private readonly bool _cotovelosUnidos;
            private readonly EstadoDaReferencia[] _referencias;

            internal EstadoDaEtiqueta(IndependentTag tag)
            {
                _vista = tag.OwnerViewId;
                _tipo = tag.GetTypeId();
                _cabeca = tag.TagHeadPosition;
                _orientacao = tag.TagOrientation;
                _orfa = tag.IsOrphaned;
                _lider = tag.HasLeader;
                _fixada = tag.Pinned;
                _extremidadeDoLider = _lider ? (LeaderEndCondition?)tag.LeaderEndCondition : null;
                _apresentacaoDosLideres = _lider ? (LeadersPresentationMode?)tag.LeadersPresentationMode : null;
                _cotovelosUnidos = _lider && tag.MultiLeader && tag.MergeElbows;
                _referencias = Referencias(tag);
            }

            internal bool Confere(IndependentTag tag) =>
                tag.OwnerViewId == _vista && tag.GetTypeId() == _tipo && tag.TagOrientation == _orientacao &&
                tag.IsOrphaned == _orfa && tag.HasLeader == _lider && tag.Pinned == _fixada &&
                (!_lider || (tag.LeaderEndCondition == _extremidadeDoLider && tag.LeadersPresentationMode == _apresentacaoDosLideres &&
                    (tag.MultiLeader && tag.MergeElbows) == _cotovelosUnidos)) &&
                tag.TagHeadPosition.DistanceTo(_cabeca) <= ToleranciaPosicaoPes &&
                ConferirReferencias(Referencias(tag));

            private bool ConferirReferencias(EstadoDaReferencia[] atuais) =>
                _referencias.Length == atuais.Length && _referencias.Zip(atuais, (antes, atual) => antes.Confere(atual)).All(confere => confere);

            // A referência estável inclui o elemento vinculado e a face ou o subelemento anotado.
            private EstadoDaReferencia[] Referencias(IndependentTag tag) => tag.GetTaggedReferences()
                .Select(referencia => new EstadoDaReferencia(tag, referencia, _extremidadeDoLider))
                .OrderBy(referencia => referencia.Chave, StringComparer.Ordinal).ToArray();

            private sealed class EstadoDaReferencia
            {
                internal string Chave { get; }
                private readonly bool _liderVisivel;
                private readonly XYZ _cotovelo, _ponta;

                internal EstadoDaReferencia(IndependentTag tag, Reference referencia, LeaderEndCondition? extremidade)
                {
                    Chave = referencia.ConvertToStableRepresentation(tag.Document);
                    _liderVisivel = extremidade.HasValue && tag.IsLeaderVisible(referencia);
                    if (!_liderVisivel) return;
                    if (tag.HasLeaderElbow(referencia)) _cotovelo = tag.GetLeaderElbow(referencia);
                    if (extremidade == LeaderEndCondition.Free) _ponta = tag.GetLeaderEnd(referencia);
                }

                internal bool Confere(EstadoDaReferencia atual) => StringComparer.Ordinal.Equals(Chave, atual.Chave) &&
                    _liderVisivel == atual._liderVisivel && MesmaPosicao(_cotovelo, atual._cotovelo) && MesmaPosicao(_ponta, atual._ponta);

                private static bool MesmaPosicao(XYZ antes, XYZ depois) => antes == null ? depois == null :
                    depois != null && antes.DistanceTo(depois) <= ToleranciaPosicaoPes;
            }
        }
    }
}
