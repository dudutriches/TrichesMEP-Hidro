using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class AlturaDeChegadaNaPrumada
    {
        private readonly IReadOnlyList<PecaSanitaria> _origens;
        private double _menorDeficitMm = double.PositiveInfinity;
        public string Aviso { get; private set; }

        public AlturaDeChegadaNaPrumada(IReadOnlyList<PecaSanitaria> origens) => _origens = origens;

        // A reta em planta limita a cota de chegada mesmo antes de modelar os desvios e bolsas.
        public double CotaMaximaMm(Ponto posicao, double dnMm)
        {
            double queda = DeclividadeRamal.MinimoUsual(dnMm) / 100;
            return _origens.Min(p => p.SaidaMm.Z - RotaRamal.Horizontal(p.SaidaMm, posicao) * queda);
        }

        public bool FaltaAltura(double cotaNecessariaMm, double cotaMaximaMm, string local)
        {
            double deficit = cotaNecessariaMm - cotaMaximaMm;
            if (deficit <= Medida.Epsilon) return false;
            if (deficit < _menorDeficitMm)
            {
                _menorDeficitMm = deficit;
                Aviso = $"Para {local}, faltam {TextoTracadoRamal.DeficitMm(deficit)} de altura. " +
                    $"A ligação exige cota mínima de {TextoTracadoRamal.Numero(cotaNecessariaMm)} mm " +
                    $"e a chegada por gravidade alcança no máximo {TextoTracadoRamal.Numero(cotaMaximaMm)} mm.";
            }
            return true;
        }
    }
}
