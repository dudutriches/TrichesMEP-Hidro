using System;
using System.Collections.Generic;
using System.Threading;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public static class AnalisePorAparelho
    {
        public static ResultadoDaAnalise Executar(PedidoPorAparelho pedido, IProgress<double> progresso, CancellationToken cancelar)
        {
            if (pedido == null) throw new ArgumentNullException(nameof(pedido));
            var andar = new AparelhosDoPavimento(pedido, cancelar);
            var analisado = pedido.Caminho.Analisado;
            var tubo = new PrumadaDeEntrada("Esgoto", RedeDaPrumada.Esgoto, default, 100, TuboPedido.ExternoDoDn100Mm, null);
            var gerador = new GeradorDeCandidatos(analisado.Pavimento, null, false, analisado.AreasSemShaft,
                Array.Empty<ShaftExistente>(), new[] { tubo });
            var locais = new List<LocalAnalisado>();
            int feitos = 0;
            foreach (var aparelho in andar.Aparelhos)
            {
                cancelar.ThrowIfCancellationRequested();
                var lugares = new LugaresDoAparelho(pedido, andar, aparelho, gerador, cancelar);
                if (lugares.Primeiro != null) locais.Add(lugares.Primeiro.Linha());
                progresso?.Report((double)++feitos / andar.Aparelhos.Count);
            }
            return new ResultadoDaAnalise(locais, Array.Empty<LocalAnalisado>(), pedido.PendenciasDaLeitura, pedido.AvisosDaLeitura,
                new AlturasDoPavimento(analisado.Pavimento, pedido.Alturas), null);
        }
    }
}
