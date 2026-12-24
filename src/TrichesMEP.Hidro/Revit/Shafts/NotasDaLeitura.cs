using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>As pendências ou os avisos de uma leitura, sem repetir e na ordem em que apareceram.</summary>
    internal sealed class NotasDaLeitura
    {
        private const int IdsNoTexto = 5;

        private readonly List<(string Texto, ElementId Id)> _notas = new List<(string, ElementId)>();

        internal void Somar(string texto) => _notas.Add((texto, null));

        /// <summary>O mesmo texto em vários elementos vira um só, com a quantidade e os primeiros ids no fim.</summary>
        internal void Somar(string texto, ElementId id) => _notas.Add((texto, id));

        internal IReadOnlyList<string> Textos() => _notas.GroupBy(nota => nota.Texto, nota => nota.Id)
            .Select(ids => ids.First() == null ? ids.Key : ids.Key + Contagem(ids.ToList())).ToList();

        private static string Contagem(IReadOnlyList<ElementId> ids) =>
            $": {ids.Count} (id {string.Join(", ", ids.Take(IdsNoTexto))}{(ids.Count > IdsNoTexto ? "…" : "")}).";
    }
}
