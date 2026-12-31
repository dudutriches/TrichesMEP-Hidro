using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public static class AnalisePorAparelho
    {
        public static ResultadoDaAnalise Executar(PedidoPorAparelho pedido, IProgress<double> progresso, CancellationToken cancelar) =>
            Executar(pedido, progresso, cancelar, out _, out _);

        internal static ResultadoDaAnalise Executar(PedidoPorAparelho pedido, IProgress<double> progresso,
            CancellationToken cancelar, out List<LugaresDoAparelho> opcoes,
            out (GeradorDeCandidatos Gerador, AmbientesDoPavimento Ambientes,
                Dictionary<Aparelho, (string Aviso, bool Contar)> SemLugar) planta)
        {
            if (pedido == null) throw new ArgumentNullException(nameof(pedido));
            var andar = new AparelhosDoPavimento(pedido, cancelar);
            var analisado = pedido.Caminho.Analisado;
            var tubo = new PrumadaDeEntrada("Esgoto", RedeDaPrumada.Esgoto, default, 100, TuboPedido.ExternoDoDn100Mm, null);
            var gerador = new GeradorDeCandidatos(analisado.Pavimento, null, false, analisado.AreasSemShaft,
                Array.Empty<ShaftExistente>(), new[] { tubo }, analisado.Pecas);
            var avisos = pedido.AvisosDaLeitura.Concat(AnaliseDeShafts.AvisosDaDescida(pedido.Caminho)).ToList();
            if (pedido.Caminho.AreasSemTubo.Count == 0)
                avisos.Add("Nenhuma área sem tubo foi marcada: um lugar pode descer por dentro de elevador, antecâmara ou duto. Marque-os em Sem shaft e sem tubo.");
            if (andar.Aparelhos.Count == 0)
                avisos.Add("Nenhum chuveiro, pia, tanque nem lavadora foi lido neste pavimento. Escolha o tipo em Aparelhos e use Clicar aparelho.");
            int feitos = 0;
            var porAparelho = new LugaresDoAparelho[andar.Aparelhos.Count];
            CalculoEmParalelo.Para(porAparelho.Length, cancelar, i =>
            {
                porAparelho[i] = new LugaresDoAparelho(pedido, andar, andar.Aparelhos[i], gerador, cancelar);
                lock (porAparelho) progresso?.Report((double)++feitos / (2 * andar.Aparelhos.Count));
            });
            // As reservas de um aparelho influem nos seguintes. Esta parte mantém a ordem original.
            opcoes = porAparelho.ToList();
            var linhas = new LinhasDoTipo(pedido);
            var meus = linhas.MeusPontos(gerador, cancelar).ToList();
            var reservas = opcoes.Where(o => o.Primeiro != null).Select(o => o.Primeiro.Local)
                .Concat(meus.Select(m => m.Local)).ToList();
            var inseridos = new ShaftsInseridos(pedido.Existentes, andar.Aparelhos, analisado.Pavimento, 0, opcoes);
            avisos.AddRange(inseridos.Avisos);
            foreach (var lugares in opcoes)
            {
                cancelar.ThrowIfCancellationRequested();
                // Quem já tem o shaft não procura outro canto, e assim não guarda um que serviria ao vizinho.
                if (inseridos.De(lugares.Aparelho) == null) lugares.Antecipar(pedido, andar, gerador, reservas, cancelar);
                lugares.Reconhecer(inseridos, pedido, gerador);
                linhas.Incluir(lugares, avisos);
                progresso?.Report((double)++feitos / (2 * andar.Aparelhos.Count));
            }
            var pendencias = pedido.PendenciasDaLeitura.Concat(PendenciasDaAnalise.DoTipo(analisado.Pavimento)).Distinct().ToList();
            planta = (gerador, andar.Ambientes, linhas.SemLugar);
            string resumo = Resumo(andar.Aparelhos, linhas.SemLugar.Values.Count(a => a.Contar));
            var locais = linhas.Montar(meus, cancelar);
            cancelar.ThrowIfCancellationRequested();
            return new ResultadoDaAnalise(locais, Array.Empty<LocalAnalisado>(), pendencias, avisos.Distinct().ToList(),
                new AlturasDoPavimento(analisado.Pavimento, pedido.Alturas), null, resumo);
        }

        internal static string Resumo(IReadOnlyList<Aparelho> aparelhos, int faltam) =>
            $"Lidos: {Contar(aparelhos, false)}. Clicados: {Contar(aparelhos, true)}. Sem lugar: {faltam}.";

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
