using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    // O que a junção nova na prumada precisa saber do traçado.
    public static partial class PlanejadorSanitario
    {
        /// <summary>
        /// Rumos em que uma boca na prumada recebe o ramal desta rede, em radianos: os eixos e os giros do traçado, do mais perto ao mais longe da
        /// direção das peças, até 90° dela.
        /// </summary>
        internal static double[] RumosDaBoca(IReadOnlyList<PecaSanitaria> pecas, TipoTrechoSanitario rede, Ponto prumadaMm)
        {
            var origens = pecas.Where(p => Rede(p) == rede).ToArray();
            var saidas = origens.Except(Encaminhar(pecas).Ligacoes.Select(l => l.Fonte)).ToArray();
            var eixos = EixosDaBateria(saidas);
            // Só com saídas verticais, o traçado ensaia o alinhamento das peças e o eixo X do modelo. O eixo X fica por último: não gira com a obra.
            bool soVerticais = !saidas.Any(p => p.DirecaoSaida.HasValue && !p.SaidaVertical);
            double x = origens.Average(p => p.SaidaMm.X) - prumadaMm.X, y = origens.Average(p => p.SaidaMm.Y) - prumadaMm.Y;
            // Com as peças em volta da prumada não há direção: vale o primeiro eixo.
            double alvo = Math.Sqrt(x * x + y * y) < 1 ? eixos[0] : Math.Atan2(y, x);
            return eixos.SelectMany((eixo, i) => GirosDaBateria.Select(giro => (EixoDoModelo: soVerticais && i > 0,
                    Desvio: Math.IEEERemainder(eixo + giro * Math.PI / 180 - alvo, 2 * Math.PI))))
                .Where(r => Math.Abs(r.Desvio) <= Math.PI / 2 + 1e-9)
                // Com dois rumos à mesma distância, o anti-horário vem antes.
                .OrderBy(r => r.EixoDoModelo).ThenBy(r => Math.Round(Math.Abs(r.Desvio), 9)).ThenByDescending(r => r.Desvio)
                .Select(r => alvo + r.Desvio).ToArray();
        }

        /// <summary>O traçado tem rota até esta boca, com as peças onde estão. Sem rota, o motivo é o do planejador.</summary>
        internal static bool RamalChega(IReadOnlyList<PecaSanitaria> pecas, DestinoSanitario boca, out string motivo)
        {
            var (ligacoes, cargas, entradas) = Encaminhar(pecas);
            var saidas = pecas.Except(ligacoes.Select(l => l.Fonte)).OrderBy(p => p.Tipo).ToArray();
            void PeloLado(int lado) => CombinarRedesComDestino(saidas.GroupBy(Rede), saidas, cargas, entradas, new[] { boca }, lado);
            // Com a bacia e a caixa, o planejador custa uma prévia inteira: achada a rota, ele ainda ensaia as junções antecipadas.
            // shortcut: aqui valem só as duas primeiras tentativas dele. Elas nunca dão rota a mais, e em 2% dos tês perdem a que só sai com a
            // junção antecipada. Perguntar ao planejador inteiro quando ele responder em milissegundos.
            bool par = saidas.Select(p => p.Tipo).SequenceEqual(new[] { TipoPecaSanitaria.Bacia, TipoPecaSanitaria.CaixaSifonada });
            var tentativas = par ? new Action[] { () => PeloLado(1), () => PeloLado(-1) } : new Action[] { () => Gerar(pecas, new[] { boca }) };
            motivo = null;
            foreach (var tentar in tentativas)
                try { tentar(); return true; }
                catch (ArgumentException e) { motivo = e.Message; }
            return false;
        }
    }
}
