using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Tubo de pluvial ou de ventilação, que o estudo não traça, no lugar por onde um desvio passa em planta. Só o corte diz se
    /// os dois cabem em alturas diferentes.</summary>
    public sealed class TuboNoCaminho
    {
        private TuboNoCaminho(TuboDaDescida tubo, bool naChegada, string vizinho)
        {
            Tubo = tubo; NaChegada = naChegada; Vizinho = vizinho;
        }

        public TuboDaDescida Tubo { get; }
        /// <summary>No shaft novo. Falso no de cima, de onde o desvio parte.</summary>
        public bool NaChegada { get; }
        /// <summary>As origens do outro desvio, dono do tubo. Nulo quando ele é do próprio shaft.</summary>
        public string Vizinho { get; }

        /// <summary>"ventilação do shaft de Chuveiro 2, na chegada".</summary>
        public string Nome => $"{DoShaft}, {Onde}";
        private string DoShaft => (Tubo.Rede == RedeDaPrumada.Pluvial ? "pluvial" : "ventilação") +
            (Vizinho == null ? " do próprio shaft" : $" do shaft de {Vizinho}");
        private string Onde => NaChegada ? "na chegada" : "na partida";

        /// <param name="prumadas">As que chegam pela laje de cima.</param>
        /// <param name="tubos">Os que descem no shaft novo.</param>
        internal static IEnumerable<TuboNoCaminho> De(IReadOnlyList<EixoDoDesvio> eixos, IEnumerable<PrumadaDeEntrada> prumadas,
            IEnumerable<TuboDaDescida> tubos, string vizinho) =>
            prumadas.Select(p => new TuboNoCaminho(new TuboDaDescida(p.Rede, p.DnMm, p.DiametroExternoDoDesvioMm, p.Ponto), false, vizinho))
                .Concat(tubos.Select(t => new TuboNoCaminho(t, true, vizinho)))
                .Where(t => t.Tubo.Rede is RedeDaPrumada.Pluvial or RedeDaPrumada.Ventilacao && eixos.Any(e => e.AtingeVertical(t.Tubo)));

        /// <summary>Quais são e o que fazer. Nulo sem nenhum.</summary>
        internal static string Aviso(IReadOnlyList<TuboNoCaminho> tubos) => tubos.Count == 0 ? null :
            "O desvio passa pelo lugar " + string.Join("; ", tubos
                .GroupBy(t => (t.Tubo.Rede == RedeDaPrumada.Pluvial ? "do " : "da ") + t.DoShaft, t => t.Onde)
                .Select(g => $"{g.Key}, {TextoDaDescida.Lista(g.Distinct())}")) +
            ". Troque a ordem dos tubos no shaft ou confira em corte.";
    }
}
