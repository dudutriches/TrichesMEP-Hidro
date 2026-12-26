using System;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Onde o esgoto deixa de descer reto: no teto de um pavimento ou no solo sob ele.</summary>
    public sealed class SaidaDoEsgoto
    {
        public SaidaDoEsgoto(string pavimento, double nivelMm, bool noSolo)
        {
            if (!Medida.Finito(nivelMm)) throw new ArgumentException("O pavimento da saída precisa de um nível finito.", nameof(nivelMm));
            Pavimento = pavimento; NivelMm = nivelMm; NoSolo = noSolo;
        }

        /// <summary>O que tem o esgoto no teto ou, com a saída no solo, o mais baixo da descida.</summary>
        public string Pavimento { get; }
        /// <summary>Do pavimento, e não do teto dele.</summary>
        public double NivelMm { get; }
        public bool NoSolo { get; }
    }
}
