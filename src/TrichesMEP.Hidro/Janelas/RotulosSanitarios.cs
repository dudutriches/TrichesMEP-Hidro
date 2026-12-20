using System.Globalization;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Janelas
{
    internal static class RotulosSanitarios
    {
        private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

        internal static string Formatar(double valor, string formato) => valor.ToString(formato, Pt);

        internal static string Rede(TipoTrechoSanitario tipo)
        {
            if (tipo == TipoTrechoSanitario.Ventilacao) return "Ventilação";
            if (tipo == TipoTrechoSanitario.Gordura) return "Gordura";
            if (tipo == TipoTrechoSanitario.Servico) return "Serviço";
            return tipo == TipoTrechoSanitario.Esgoto ? "Esgoto" : tipo.ToString();
        }

        internal static string NomePeca(PecaSanitaria peca)
        {
            string nome;
            switch (peca.Tipo)
            {
                case TipoPecaSanitaria.Lavatorio: nome = "Lavatório"; break;
                case TipoPecaSanitaria.CaixaSifonada: nome = "Caixa sifonada"; break;
                case TipoPecaSanitaria.RaloSeco: nome = "Ralo seco"; break;
                case TipoPecaSanitaria.RaloSifonado: nome = "Ralo sifonado"; break;
                case TipoPecaSanitaria.PiaCozinha: nome = "Pia de cozinha"; break;
                case TipoPecaSanitaria.MaquinaLavarLouca: nome = "Lava-louças"; break;
                case TipoPecaSanitaria.MaquinaLavarRoupa: nome = "Lava-roupas"; break;
                case TipoPecaSanitaria.MictorioValvula:
                case TipoPecaSanitaria.MictorioCaixa:
                case TipoPecaSanitaria.MictorioAutomatico: nome = "Mictório"; break;
                default: nome = peca.Tipo.ToString(); break;
            }
            return nome + " · " + peca.Id;
        }
    }
}
