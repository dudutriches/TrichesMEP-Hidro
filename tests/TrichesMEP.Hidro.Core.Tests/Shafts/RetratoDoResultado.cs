using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using static TrichesMEP.Hidro.Core.Tests.Shafts.MedidasPorAmostra;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O que o projetista vê de um resultado, sem nome nem número que dependa da planta: de cada aparelho, onde fica o
    /// shaft, até onde ele desce, em que andar desvia e para onde. Serve para comparar o mesmo prédio lido de outro jeito.</summary>
    internal sealed class RetratoDoResultado
    {
        private const double MesmoLugarMm = 1;
        private readonly List<(string Texto, Ponto Tipo, double DistanciaMm, Ponto? Reserva)> _aparelhos;

        internal RetratoDoResultado(PredioSorteado predio, ResultadoDaAnalise r) => _aparelhos = predio.Aparelhos.Select((x, i) =>
        {
            var linha = LinhaDe(predio, r, i);
            if (linha == null) return ($"{x.Tipo} {i} sem linha", default, 0, (Ponto?)null);
            var o = r.Plano?.Para(linha);
            string desvio = o == null ? "" : $", desvia no andar {o.Indice} com rebaixo de {o.RebaixoMm:0} mm";
            return ($"{x.Tipo} {i} vence {linha.Descida.Vencidos}{desvio}", linha.Local.Centro,
                linha.Lugar.DistanciaMm ?? 0, o?.Local.Local.Centro);
        }).ToList();

        /// <summary>A linha principal do aparelho que o gerador pôs neste ponto. O produto mostra o ponto junto da parede.</summary>
        internal static LocalAnalisado LinhaDe(PredioSorteado predio, ResultadoDaAnalise r, int aparelho)
        {
            var (tipo, centro) = predio.Aparelhos[aparelho];
            return ConferenteDoTipo.Principais(r).FirstOrDefault(l => l.Lugar.Aparelhos.Any(a => a.Tipo == tipo &&
                Planta(ConferenteDoTipo.DoGerador(predio, a), centro) == 0));
        }

        /// <summary>O que mudou do original para este, com cada ponto do original levado para onde ele estaria aqui. No
        /// espelho, dois cantos à mesma distância trocam de vez, porque o desempate é o da esquerda.</summary>
        internal IEnumerable<string> Diferencas(RetratoDoResultado original, Func<Ponto, Ponto> mover, bool noEspelho = false)
        {
            for (int i = 0; i < _aparelhos.Count; i++)
            {
                var (antes, depois) = (original._aparelhos[i], _aparelhos[i]);
                double andou = Planta(mover(antes.Tipo), depois.Tipo);
                if (antes.Texto != depois.Texto) yield return $"\"{antes.Texto}\" virou \"{depois.Texto}\"";
                else if (andou > MesmoLugarMm && !(noEspelho && Math.Abs(antes.DistanciaMm - depois.DistanciaMm) < 1))
                    yield return $"{antes.Texto}: o shaft mudou {andou:0} mm";
                else if (antes.Reserva is Ponto a && depois.Reserva is Ponto b && Planta(mover(a), b) > MesmoLugarMm)
                    yield return $"{antes.Texto}: a reserva mudou {Planta(mover(a), b):0} mm";
            }
        }
    }
}
