using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Um tubo da prumada, como lido no modelo.</summary>
    public sealed class TrechoDaPrumada
    {
        public TrechoDaPrumada(int elementoId, Ponto baseMm, double topoMm, double dnMm, double zMinimoMm, double distanciaDoCliqueMm, bool livre)
        {
            ElementoId = elementoId; BaseMm = baseMm; TopoMm = topoMm; DnMm = dnMm;
            ZMinimoMm = zMinimoMm; DistanciaDoCliqueMm = distanciaDoCliqueMm; Livre = livre;
        }

        public int ElementoId { get; }
        public Ponto BaseMm { get; }
        public double TopoMm { get; }
        public double DnMm { get; }
        /// <summary>Cota mais baixa que ainda é do pavimento das peças.</summary>
        public double ZMinimoMm { get; }
        /// <summary>Zero em todos quando ninguém clicou na prumada.</summary>
        public double DistanciaDoCliqueMm { get; }
        /// <summary>O comando pode cortar este tubo e ligar o ramal nele.</summary>
        public bool Livre { get; }
    }

    /// <summary>Em que altura da prumada entra a junção que recebe o ramal de esgoto.</summary>
    public static class EntradaNaPrumada
    {
        /// <summary>
        /// A altura do centro da junção em cada trecho livre que a recebe, na ordem de ensaio: primeiro os trechos em que cabe a altura pedida, do
        /// mais perto do clique ao mais longe; depois os que só a recebem mais abaixo, da junção mais alta para a mais baixa. O motivo só vem
        /// quando a causa é a falta de tubo livre nessa altura.
        /// </summary>
        public static IReadOnlyList<(TrechoDaPrumada Trecho, double ZMm)> Alturas(IReadOnlyCollection<TrechoDaPrumada> trechos,
            IReadOnlyCollection<PecaSanitaria> pecas, double dnMm, out string motivo)
        {
            var lugares = trechos.Select(t => new Lugar(t, pecas, dnMm)).ToArray();
            motivo = lugares.Any(l => l.Cabe) ? null : TuboQueFalta(lugares, pecas, dnMm);
            return lugares.Where(l => l.Cabe && l.Trecho.Livre)
                .OrderBy(l => l.Desce).ThenBy(l => l.Desce ? -l.ZMm : l.Trecho.DistanciaDoCliqueMm)
                .Select(l => (l.Trecho, l.ZMm)).ToArray();
        }

        private static string TuboQueFalta(IEnumerable<Lugar> lugares, IEnumerable<PecaSanitaria> pecas, double dnMm)
        {
            // O tubo mais perto da altura pedida dá o DN e o pavimento do que falta ali.
            var perto = lugares.Where(l => l.TemAltura).OrderBy(l => l.AteAAlturaMm).FirstOrDefault();
            if (perto == null) return null;
            var peca = pecas.OrderBy(p => Chegada(p, perto.Trecho, dnMm)).First();
            string deCima = Centimetros(peca.SaidaMm.Z - perto.PedidaMm, "0"), deBaixo = Centimetros(peca.SaidaMm.Z - perto.PisoMm, "0");
            string daSaida = $"abaixo da saída da peça {peca.Id}.";
            // Um tubo mais comprido, mas ainda preso, traria a recusa sem a causa. A medida pedida só vale para o DN dito aqui.
            string preso = perto.Trecho.Livre ? "" : " O comando também precisa poder cortar esse tubo: desafixado, fora de grupo e com " +
                $"DN {Math.Max(perto.Trecho.DnMm, dnMm):0}.";
            // Os 2 cm a mais cobrem o arredondamento das medidas.
            return "Nenhum trecho livre da prumada tem 2 DN de cada lado na altura do ramal. Para a junção caber, a prumada precisa de um tubo sem " +
                $"emenda de {Centimetros(2 * perto.FolgaMm + 20, "0")} ou mais, com o meio " + (deCima == deBaixo ? $"{deCima} {daSaida}" :
                $"entre {deCima} e {deBaixo} {daSaida} Quanto mais baixo, mais queda sobra para o ramal.") + preso;
        }

        // Cota em que o ramal desta peça chega ao eixo da prumada com a queda mínima.
        private static double Chegada(PecaSanitaria peca, TrechoDaPrumada trecho, double dnMm) =>
            peca.SaidaMm.Z - Medida.Horizontal(peca.SaidaMm, trecho.BaseMm) * DeclividadeRamal.MinimoUsual(dnMm) / 100;

        private sealed class Lugar
        {
            internal Lugar(TrechoDaPrumada trecho, IEnumerable<PecaSanitaria> pecas, double dnMm)
            {
                Trecho = trecho;
                // Tubo reservado para o corpo da junção: acima e abaixo do centro, e entre o centro e a cota em que o ramal chega.
                FolgaMm = EncaminhamentoVentilacao.MargemNasPontas(Math.Max(trecho.DnMm, dnMm));
                // A 1 mm do limite do pavimento, a boca na altura do centro ainda passa na conferência do ensaio.
                PisoMm = trecho.ZMinimoMm + 1;
                double limite = pecas.Min(p => Chegada(p, trecho, dnMm));
                PedidaMm = Math.Max(limite - FolgaMm, PisoMm);
                ZMm = Math.Min(PedidaMm, trecho.TopoMm - FolgaMm);
                TemAltura = PedidaMm <= limite;
                Cabe = TemAltura && ZMm >= PisoMm && ZMm > trecho.BaseMm.Z + FolgaMm;
            }

            internal TrechoDaPrumada Trecho { get; }
            internal double FolgaMm { get; }
            internal double PisoMm { get; }
            internal double PedidaMm { get; }
            internal double ZMm { get; }
            // Falso quando o ramal, com a queda mínima, já chega abaixo do pavimento.
            internal bool TemAltura { get; }
            internal bool Cabe { get; }
            internal bool Desce => ZMm < PedidaMm;
            internal double AteAAlturaMm => Math.Max(Trecho.BaseMm.Z - PedidaMm, PedidaMm - Trecho.TopoMm);
        }
    }
}
