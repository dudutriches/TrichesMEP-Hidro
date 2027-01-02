using System;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>O cursor pode percorrer a rede de jusante para montante. O DN só pode aumentar no sentido físico.</summary>
    public readonly struct TransicaoRamal
    {
        private readonly double _montante, _jusante;
        private readonly bool _contra;

        public TransicaoRamal(double dnRamalMm, double dnPontaMm, bool contraEscoamento)
        {
            _contra = contraEscoamento;
            _montante = _contra ? dnPontaMm : dnRamalMm;
            _jusante = _contra ? dnRamalMm : dnPontaMm;
        }

        public bool Permitida => Medida.Positivo(_montante) && Medida.Positivo(_jusante) &&
            _montante <= _jusante + TracadoRamal.ToleranciaDeDnMm;
        public bool Necessaria => _jusante > _montante + TracadoRamal.ToleranciaDeDnMm;
        public double RecuoMaximoMm => Math.Max(_montante, _jusante);
        public double ExcentricidadeMaximaMm => Necessaria ? (_jusante - _montante) / 2 : 0;

        /// <summary>Folga adicional para a boca do tubo, ou nulo se a peça não atende ao encaixe.</summary>
        public double? FolgaDaBocaMm(double desvioMedidoMm, bool peloFundo)
        {
            double limite = ExcentricidadeMaximaMm;
            if (!(desvioMedidoMm >= 0 && desvioMedidoMm <= limite + TracadoRamal.ToleranciaDeLigacaoMm)) return null;
            // Com os fundos alinhados a diferença de raios já está nas cotas dos eixos.
            if (peloFundo) return desvioMedidoMm < limite - TracadoRamal.ToleranciaDeLigacaoMm ? (double?)null : 0;
            return Math.Min(desvioMedidoMm, limite);
        }

        // Conferir com as cotas e os diâmetros das portas reais da peça, em milímetros.
        public bool FundoSobe(double cotaRamalMm, double cotaPontaMm)
        {
            double entrada = (_contra ? cotaPontaMm : cotaRamalMm) - _montante / 2;
            double saida = (_contra ? cotaRamalMm : cotaPontaMm) - _jusante / 2;
            return saida > entrada + Medida.Epsilon;
        }

        internal string Avisar(string ajuste, bool peloFundo = false)
        {
            if (!Necessaria) return ajuste;
            string aviso = $"Transição automática de DN {Numero(_montante)} para DN {Numero(_jusante)} no sentido do escoamento.";
            if (peloFundo) aviso += " Encaixe excêntrico com os fundos alinhados.";
            return string.IsNullOrEmpty(ajuste) ? aviso : aviso + "\n" + ajuste;
        }
    }
}
