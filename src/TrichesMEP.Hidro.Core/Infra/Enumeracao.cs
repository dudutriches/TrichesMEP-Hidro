using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Infra
{
    public static class Enumeracao
    {
        /// <summary>Itens separados por vírgula, com "e" antes do último.</summary>
        public static string Texto(IEnumerable<string> itens)
        {
            var lista = itens.ToList();
            return lista.Count < 2 ? string.Concat(lista) : string.Join(", ", lista.Take(lista.Count - 1)) + " e " + lista.Last();
        }
    }
}
