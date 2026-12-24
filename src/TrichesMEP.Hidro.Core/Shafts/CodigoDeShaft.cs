using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O código do shaft inserido: SH-01, SH-02 e assim por diante.</summary>
    public static class CodigoDeShaft
    {
        /// <summary>Os primeiros números que nenhum shaft usa.</summary>
        /// <param name="emUso">Os do projeto inteiro. O usuário os edita na família: valem com minúscula ou espaço em volta, e o
        /// vazio e o nulo não ocupam número.</param>
        public static IReadOnlyList<string> Proximos(IEnumerable<string> emUso, int quantidade)
        {
            var usados = new HashSet<string>(emUso.Select(c => c?.Trim()), StringComparer.OrdinalIgnoreCase);
            return Enumerable.Range(1, int.MaxValue).Select(n => $"SH-{n:00}").Where(c => !usados.Contains(c)).Take(quantidade).ToList();
        }
    }
}
