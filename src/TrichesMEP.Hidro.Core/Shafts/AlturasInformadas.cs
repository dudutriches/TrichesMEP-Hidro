using System;
using System.Globalization;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Alturas que o usuário digita, medidas a partir do piso acabado. Nulo é não informada.</summary>
    public sealed class AlturasInformadas
    {
        public static readonly AlturasInformadas Nenhuma = new AlturasInformadas(null, null, false, false);

        private const double MinimoMm = 500, MaximoMm = 20000;

        public AlturasInformadas(double? peDireitoMm, double? alturaAteALajeMm, bool peDireitoEmTodoOPavimento,
            bool lajeEmTodoOPavimento)
        {
            if (!Aceita(peDireitoMm) || !Aceita(alturaAteALajeMm))
                throw new ArgumentException($"A altura informada precisa ficar entre {MinimoMm} e {MaximoMm} mm.");
            PeDireitoMm = peDireitoMm; AlturaAteALajeMm = alturaAteALajeMm;
            PeDireitoEmTodoOPavimento = peDireitoEmTodoOPavimento; LajeEmTodoOPavimento = lajeEmTodoOPavimento;
        }

        public double? PeDireitoMm { get; }
        public double? AlturaAteALajeMm { get; }
        /// <summary>O pé-direito informado troca também o lido, para corrigir um forro modelado errado.</summary>
        public bool PeDireitoEmTodoOPavimento { get; }
        /// <summary>O mesmo para a altura até a laje. Uma opção não troca a leitura da outra altura.</summary>
        public bool LajeEmTodoOPavimento { get; }

        /// <summary>O que pedir quando <see cref="TentarLerMetros"/> recusa.</summary>
        public static string OQueDigitar =>
            $"Digite a altura em metros, de {Numero(MinimoMm / 1000, "0.00")} a {Numero(MaximoMm / 1000, "0.00")}, como 2,60.";

        /// <summary>Lê uma altura em metros, com vírgula ou ponto. Só aceita de 0,50 a 20,00 m, para recusar centímetros.</summary>
        public static bool TentarLerMetros(string texto, out double mm)
        {
            bool numero = double.TryParse((texto ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture,
                out double metros);
            mm = metros * 1000;
            if (numero && Aceita(mm)) return true;
            mm = 0;
            return false;
        }

        // NaN não passa em nenhuma das comparações.
        private static bool Aceita(double? mm) => mm == null || (mm >= MinimoMm && mm <= MaximoMm);
    }
}
