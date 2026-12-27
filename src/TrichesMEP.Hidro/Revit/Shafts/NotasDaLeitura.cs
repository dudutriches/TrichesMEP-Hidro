using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>As pendências ou os avisos de uma leitura, sem repetir e na ordem em que apareceram.</summary>
    internal sealed class NotasDaLeitura
    {
        private const int IdsNoTexto = 5;

        private readonly List<(string Texto, ElementId Id, IReadOnlyCollection<int> Onde)> _notas =
            new List<(string, ElementId, IReadOnlyCollection<int>)>();

        internal void Somar(string texto) => Somar(texto, null, null);

        /// <summary>O mesmo texto em vários elementos vira um só, com a quantidade e os primeiros ids no fim.</summary>
        internal void Somar(string texto, ElementId id) => Somar(texto, id, null);

        /// <param name="onde">Os pavimentos que o elemento toca, pela posição deles na leitura. Nulo na nota que vale para todos, como a
        /// da fonte.</param>
        internal void Somar(string texto, ElementId id, IReadOnlyCollection<int> onde) => _notas.Add((texto, id, onde));

        internal IReadOnlyList<string> Textos() => TextosDos(null);

        /// <summary>As dos pavimentos pedidos, com cada elemento contado uma vez. Nulo pede todas.</summary>
        internal IReadOnlyList<string> TextosDos(ICollection<int> pavimentos) => _notas
            .Where(nota => pavimentos == null || nota.Onde == null || nota.Onde.Any(pavimentos.Contains))
            .GroupBy(nota => nota.Texto, nota => nota.Id)
            .Select(ids => ids.First() == null ? ids.Key : ids.Key + Contagem(ids.ToList())).ToList();

        private static string Contagem(IReadOnlyList<ElementId> ids) =>
            $": {ids.Count} (id {string.Join(", ", ids.Take(IdsNoTexto))}{(ids.Count > IdsNoTexto ? "…" : "")}).";
    }
}
