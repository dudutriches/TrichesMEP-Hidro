using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Diagnostico
{
    /// <summary>A lista da aba Verificações da janela e de Achados no relatório JSON.</summary>
    public static class AchadosDiagnostico
    {
        public static IReadOnlyList<AchadoDiagnostico> Listar(IEnumerable<AchadoDiagnostico> achadosPortas, PremissasDiagnostico premissas) =>
            achadosPortas.Concat(AnalisadorPremissas.Analisar(premissas)).ToArray();
    }
}
