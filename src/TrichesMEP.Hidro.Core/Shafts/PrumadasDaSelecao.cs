using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Tubo vertical escolhido na planta: uma prumada inteira ou um pedaço dela.</summary>
    public sealed class TuboDaSelecao
    {
        public TuboDaSelecao(int id, RedeDaPrumada rede, Ponto noNivelDeCima, double dnMm, double? diametroExternoMm, double topoMm)
        {
            if (!Medida.Finito(noNivelDeCima) || !Medida.Positivo(dnMm) ||
                (diametroExternoMm.HasValue && !Medida.Positivo(diametroExternoMm.Value)) || !Medida.Finito(topoMm))
                throw new ArgumentException($"O tubo {id} precisa de ponto e topo finitos e de DN e diâmetro externo positivos.");
            Id = id; Rede = rede; NoNivelDeCima = noNivelDeCima; DnMm = dnMm; DiametroExternoMm = diametroExternoMm; TopoMm = topoMm;
        }

        public int Id { get; }
        public RedeDaPrumada Rede { get; }
        /// <summary>Em planta, onde o eixo cruza a cota do nível de cima.</summary>
        public Ponto NoNivelDeCima { get; }
        public double DnMm { get; }
        /// <summary>Nulo quando não foi lido.</summary>
        public double? DiametroExternoMm { get; }
        /// <summary>Cota absoluta da ponta de cima.</summary>
        public double TopoMm { get; }
    }

    /// <summary>Junta os tubos escolhidos em prumadas: o mesmo tubo de queda costuma vir em pedaços.</summary>
    public static class PrumadasDaSelecao
    {
        private const double DoDnAoExternoMm = 10; // sem o externo lido, a mesma estimativa de PrumadaDeEntrada
        private const double FaltaQueAvisaMm = 100; // do topo da prumada ao nível de cima

        /// <summary>As prumadas saem na ordem da primeira escolha, e a ordem dos pedaços não muda nenhuma delas. Avisa sobre a
        /// que termina abaixo do nível de cima.</summary>
        /// <param name="declividadePercentual">A mesma para todas. Nula, vale a mínima de cada DN.</param>
        public static (IReadOnlyList<PrumadaDeEntrada> Prumadas, IReadOnlyList<string> Avisos) Juntar(
            IReadOnlyList<TuboDaSelecao> tubos, double nivelDeCimaMm, double? declividadePercentual)
        {
            if (!Medida.Finito(nivelDeCimaMm)) throw new ArgumentException("O nível de cima precisa ser finito.", nameof(nivelDeCimaMm));
            var prumadas = new List<PrumadaDeEntrada>();
            var avisos = new List<string>();
            foreach (List<TuboDaSelecao> pedacos in PorPrumada(tubos))
            {
                TuboDaSelecao maisAlto = pedacos.OrderByDescending(t => t.TopoMm).ThenBy(t => t.Id).First();
                // Entre os de mesmo DN, o maior externo lido.
                var (dnMm, diametroExternoMm) = pedacos.Max(t => (t.DnMm, t.DiametroExternoMm));
                string nome = $"{DaRede(maisAlto.Rede)} {pedacos.Min(t => t.Id)}";
                prumadas.Add(new PrumadaDeEntrada(nome, maisAlto.Rede, maisAlto.NoNivelDeCima, dnMm, diametroExternoMm,
                    declividadePercentual));
                // A conversão de pés traz ruído: 100 mm exatos não avisam.
                if (nivelDeCimaMm - maisAlto.TopoMm > FaltaQueAvisaMm + Medida.Epsilon)
                    avisos.Add($"A prumada {nome} termina abaixo do nível de cima: confira se ela chega pela laje.");
            }
            return (prumadas.AsReadOnly(), avisos.AsReadOnly());
        }

        // Com B perto de A e de C, os três são a mesma prumada, mesmo com A longe de C. Assim, a ordem da escolha não muda os
        // grupos.
        private static IEnumerable<List<TuboDaSelecao>> PorPrumada(IReadOnlyList<TuboDaSelecao> tubos)
        {
            List<TuboDaSelecao> restantes = tubos.ToList();
            while (restantes.Count > 0)
            {
                var pedacos = new List<TuboDaSelecao> { restantes[0] };
                restantes.RemoveAt(0);
                // O grupo cresce durante o laço: cada pedaço traz os que estão perto dele.
                for (int i = 0; i < pedacos.Count; i++)
                    foreach (TuboDaSelecao outro in restantes.Where(t => MesmaPrumada(pedacos[i], t)).ToList())
                    { pedacos.Add(outro); restantes.Remove(outro); }
                yield return pedacos;
            }
        }

        // Dois tubos com os eixos mais perto que isso não cabem lado a lado: são pedaços do mesmo.
        private static bool MesmaPrumada(TuboDaSelecao a, TuboDaSelecao b) => a.Rede == b.Rede &&
            Medida.Horizontal(a.NoNivelDeCima, b.NoNivelDeCima) < Math.Min(DiametroExternoMm(a), DiametroExternoMm(b)) / 2;

        private static double DiametroExternoMm(TuboDaSelecao tubo) => tubo.DiametroExternoMm ?? tubo.DnMm + DoDnAoExternoMm;

        private static string DaRede(RedeDaPrumada rede) => rede switch
        {
            RedeDaPrumada.Servico => "Serviço",
            RedeDaPrumada.Ventilacao => "Ventilação",
            _ => rede.ToString() // Esgoto e Gordura
        };
    }
}
