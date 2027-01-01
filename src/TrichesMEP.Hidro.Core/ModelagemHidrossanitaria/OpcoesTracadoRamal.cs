using System.Globalization;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class OpcoesTracadoRamal
    {
        public OpcoesTracadoRamal(double? declividadePercentual, double? diametroMm, bool contraEscoamento)
        {
            DeclividadePercentual = declividadePercentual; DiametroMm = diametroMm; ContraEscoamento = contraEscoamento;
        }
        public double? DeclividadePercentual { get; }
        public double? DiametroMm { get; }
        public bool ContraEscoamento { get; }

        public static OpcoesTracadoRamal ParaTuboNivelado(double dnMm, bool ventilacao) =>
            new OpcoesTracadoRamal(ventilacao ? TracadoAtePrumada.AclivePercentual : DeclividadeRamal.MinimoUsual(dnMm),
                dnMm, ventilacao);

        public string ValidarAjuste(double dnOrigem, bool corpo)
        {
            if (!DiametroMm.HasValue) return "Informe o DN do ramal.";
            if (!Medida.Positivo(DeclividadePercentual.GetValueOrDefault())) return "Informe uma inclinação maior que zero.";
            return ValidarDiametro(dnOrigem, corpo);
        }

        public static bool LerDiametro(string texto, out double? dn)
        {
            dn = null;
            if (string.IsNullOrWhiteSpace(texto)) return true;
            if (!double.TryParse(texto.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double valor) ||
                !Medida.Positivo(valor)) return false;
            dn = valor;
            return true;
        }

        public string ValidarDiametro(double dnPrincipal, bool corpo)
        {
            if (!DiametroMm.HasValue) return null;
            double dn = DiametroMm.Value;
            if (!Medida.Positivo(dn)) return "Informe um DN positivo para o ramal.";
            if (corpo) return dn > dnPrincipal + TracadoRamal.ToleranciaDeDnMm
                ? $"O ramal DN {Numero(dn)} precisa de uma principal com DN igual ou maior. O tubo escolhido é DN {Numero(dnPrincipal)}." : null;
            return System.Math.Abs(dn - dnPrincipal) > TracadoRamal.ToleranciaDeDnMm
                ? $"A ponta é DN {Numero(dnPrincipal)}. Para ligar um ramal DN {Numero(dn)} por derivação, selecione o corpo do tubo, a pelo menos dois diâmetros da extremidade." : null;
        }
    }
}
