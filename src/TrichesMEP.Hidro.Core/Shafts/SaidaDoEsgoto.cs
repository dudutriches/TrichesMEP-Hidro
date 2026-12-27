using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Onde o esgoto deixa de descer reto: no teto de um pavimento ou no solo sob ele. Duas saídas são iguais pela cota e pelo
    /// solo, e não pelo nome, que pode se repetir no prédio.</summary>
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

        /// <summary>As que dá para escolher: o teto de cada pavimento da descida, de cima para baixo, e o solo sob o último.</summary>
        /// <param name="contados">Os níveis que são pavimento, em qualquer ordem.</param>
        /// <param name="deBaixo">O primeiro da descida, mesmo que não seja contado. Sem ele, só sobra o solo sob o analisado.</param>
        public static IReadOnlyList<SaidaDoEsgoto> Opcoes(IReadOnlyList<(string Nome, double NivelMm)> contados,
            (string Nome, double NivelMm) analisado, (string Nome, double NivelMm)? deBaixo)
        {
            List<(string Nome, double NivelMm)> pavimentos = DaDescida(contados, deBaixo);
            var (maisBaixo, nivelMm) = pavimentos.Prepend(analisado).Last();
            return pavimentos.Select(p => new SaidaDoEsgoto(p.Nome, p.NivelMm, noSolo: false))
                .Append(new SaidaDoEsgoto(maisBaixo, nivelMm, noSolo: true)).ToList().AsReadOnly();
        }

        /// <summary>Os pavimentos que a descida confere até esta saída, de cima para baixo. No que tem o esgoto no teto, nada é
        /// conferido.</summary>
        public IReadOnlyList<(string Nome, double NivelMm)> Conferidos(IReadOnlyList<(string Nome, double NivelMm)> contados,
            (string Nome, double NivelMm)? deBaixo) => DaDescida(contados, deBaixo)
                .Where(p => NoSolo || Medida.SemRuido(p.NivelMm - NivelMm) > 0).ToList().AsReadOnly();

        /// <summary>A recusa quando há pavimento contado que a descida não conferiria: entre o analisado e o de baixo ou, sem o de
        /// baixo, abaixo do analisado. Nula quando não há.</summary>
        public static string Pulado(IReadOnlyList<(string Nome, double NivelMm)> contados, (string Nome, double NivelMm) analisado,
            (string Nome, double NivelMm)? deBaixo)
        {
            List<string> pulados = contados
                .Where(p => FicaAbaixo(p, analisado) && (!deBaixo.HasValue || FicaAbaixo(deBaixo.Value, p)))
                .OrderByDescending(p => p.NivelMm).Select(p => p.Nome).ToList();
            if (pulados.Count == 0) return null;
            string onde = deBaixo.HasValue ? $"entre {analisado.Nome} e {deBaixo.Value.Nome}" : $"abaixo de {analisado.Nome}";
            return $"Há pavimento {onde}: {string.Join(", ", pulados)}. " +
                (pulados.Count == 1 ? "Escolha-o em De baixo." : "Escolha o de cima em De baixo.");
        }

        public override bool Equals(object outra) => outra is SaidaDoEsgoto saida && saida.NoSolo == NoSolo &&
            Medida.SemRuido(saida.NivelMm) == Medida.SemRuido(NivelMm);

        public override int GetHashCode() => (Medida.SemRuido(NivelMm), NoSolo).GetHashCode();

        /// <summary>O de baixo e os contados sob ele, de cima para baixo.</summary>
        private static List<(string Nome, double NivelMm)> DaDescida(IEnumerable<(string Nome, double NivelMm)> contados,
            (string Nome, double NivelMm)? deBaixo) => deBaixo.HasValue
                ? contados.Where(p => FicaAbaixo(p, deBaixo.Value)).OrderByDescending(p => p.NivelMm).Prepend(deBaixo.Value).ToList()
                : new List<(string, double)>();

        // Mais perto que a distância entre pavimentos, os dois níveis são o mesmo.
        private static bool FicaAbaixo((string Nome, double NivelMm) pavimento, (string Nome, double NivelMm) doOutro) =>
            Medida.SemRuido(doOutro.NivelMm - pavimento.NivelMm) >= RegrasDaLeitura.EntrePavimentosMm;
    }
}
