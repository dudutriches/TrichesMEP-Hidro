using System;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Textos do Analisar Shafts.</summary>
    public static class TextoDeShafts
    {
        /// <summary>A situação pelo nome escrito na família. Vazia ou desconhecida conta como Sugerido.</summary>
        public static SituacaoDoShaft SituacaoDe(string texto) =>
            // Enum.TryParse leria "1" como Aprovado.
            Enum.GetValues(typeof(SituacaoDoShaft)).Cast<SituacaoDoShaft>()
                .Where(s => string.Equals(s.ToString(), texto?.Trim(), StringComparison.OrdinalIgnoreCase))
                .DefaultIfEmpty(SituacaoDoShaft.Sugerido).First();
    }
}
