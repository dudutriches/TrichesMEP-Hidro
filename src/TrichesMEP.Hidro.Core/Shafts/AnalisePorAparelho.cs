using System;
using System.Collections.Generic;
using System.Linq;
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
            var avisos = pedido.AvisosDaLeitura.Concat(AnaliseDeShafts.AvisosDaDescida(pedido.Caminho)).ToList();
            if (pedido.Caminho.AreasSemTubo.Count == 0)
                avisos.Add("Nenhuma área sem tubo foi marcada: um lugar pode descer por dentro de elevador, antecâmara ou duto. Marque-os em Sem shaft e sem tubo.");
            if (andar.Aparelhos.Count == 0)
                avisos.Add("Nenhum chuveiro, pia, tanque nem lavadora foi lido neste pavimento. Escolha o tipo em Aparelhos e use Clicar aparelho.");
            int feitos = 0, semLugar = 0;
            foreach (var aparelho in andar.Aparelhos)
            {
                cancelar.ThrowIfCancellationRequested();
                var lugares = new LugaresDoAparelho(pedido, andar, aparelho, gerador, cancelar);
                if (lugares.Primeiro != null) locais.Add(lugares.Primeiro.Linha());
                locais.AddRange(lugares.Alternativas().Select(o => o.Linha(segunda: true)));
                if (lugares.SemLugar)
                {
                    semLugar++;
                    avisos.Add(lugares.Primeiro == null ? $"{aparelho.Nome}: nenhum vão a até 2 m nem canto livre a até 3 m."
                        : $"{aparelho.Nome}: nenhum canto desce. O mais perto: {TextoDaDescida.Motivo(lugares.Primeiro.Descida)}.");
                }
                progresso?.Report((double)++feitos / andar.Aparelhos.Count);
            }
            var pendencias = pedido.PendenciasDaLeitura.Concat(PendenciasDaAnalise.DoTipo(analisado.Pavimento)).Distinct().ToList();
            string resumo = $"Lidos: {Contar(andar.Aparelhos, false)}. Clicados: {Contar(andar.Aparelhos, true)}. Sem lugar: {semLugar}.";
            cancelar.ThrowIfCancellationRequested();
            return new ResultadoDaAnalise(locais, Array.Empty<LocalAnalisado>(), pendencias, avisos.Distinct().ToList(),
                new AlturasDoPavimento(analisado.Pavimento, pedido.Alturas), null, resumo);
        }

        private static string Contar(IReadOnlyList<Aparelho> aparelhos, bool clicado)
        {
            string Quantidade(TipoDeAparelho tipo, int n)
            {
                string plural = n == 1 ? "" : "s";
                return tipo == TipoDeAparelho.Servico ? $"{n} área{plural} de serviço" : $"{n} {tipo.ToString().ToLowerInvariant()}{plural}";
            }
            var grupos = aparelhos.Where(a => a.Clicado == clicado).GroupBy(a => a.Tipo);
            return string.Join(", ", grupos.Select(g => Quantidade(g.Key, g.Count())).DefaultIfEmpty("nenhum"));
        }
    }
}
