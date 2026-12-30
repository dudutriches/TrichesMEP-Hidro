using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    internal static class RevisaoDoTipo
    {
        // Cada tentativa refaz as rotas nos andares alcançáveis. Para na primeira que amplia o atendimento.
        private const int MaximoDeCantosPorOrigem = 3;

        // Reaproveita os desvios das demais origens. Cada troca precisa atender mais uma sem perder as anteriores.
        internal static PlanoDeTransicoes Tentar(List<LocalAnalisado> linhas, List<LugaresDoAparelho> lugares,
            PedidoPorAparelho pedido, IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes,
            PlanoDeTransicoes plano, List<OpcaoDeTransicao> opcoes, List<string> avisos,
            Func<LocalAnalisado, List<string>, List<OpcaoDeTransicao>> calcular, CancellationToken cancelar)
        {
            if (!pedido.Caminho.Analisado.Pavimento.EstruturaLida) return plano;
            var porAparelho = lugares.ToDictionary(l => l.Aparelho);
            var pendentes = linhas.Where(l => TubosDaTransicao.DoTipo(l) && plano.Para(l) == null).ToList();
            foreach (var anterior in pendentes)
            {
                cancelar.ThrowIfCancellationRequested();
                if (plano.Para(anterior) != null || anterior.Verificacao.JaInserido != null) continue;
                foreach (var nova in Candidatas(anterior, linhas, porAparelho, pedido, existentes, cancelar))
                {
                    cancelar.ThrowIfCancellationRequested();
                    var notas = new List<string>();
                    var novas = nova.Descida.ChegaAoFim ? new List<OpcaoDeTransicao>() : calcular(nova, notas);
                    if (!nova.Descida.ChegaAoFim && novas.Count == 0) continue;
                    var tentativa = linhas.Select(l => l == anterior ? nova : l).ToList();
                    var possiveis = opcoes.Where(o => !o.Origens.Contains(anterior)).Concat(novas).ToList();
                    var conjunto = PlanejamentoDeShafts.Escolher(tentativa, possiveis, cancelar);
                    if ((!nova.Descida.ChegaAoFim && conjunto.Para(nova) == null) ||
                        plano.Escolhidas.SelectMany(o => o.Origens).Any(l => plano.Atende(l) && !conjunto.Atende(l))) continue;

                    Trocar(linhas, anterior, nova);
                    avisos.AddRange(notas);
                    avisos.Add(Descrever(anterior, nova));
                    opcoes = possiveis;
                    plano = conjunto;
                    break;
                }
            }
            return plano;
        }

        /// <summary>A reserva pode entrar antes do shaft do tipo. A linha volta ao lugar de onde os tubos dela saem, que não é o primeiro da
        /// busca quando o plano ou o refinamento o mudou. Devolve a mesma linha quando ele já não serve.</summary>
        internal static LocalAnalisado Retomar(LocalAnalisado atual, IReadOnlyList<Ponto> partida, int indice, List<LocalAnalisado> linhas,
            List<LugaresDoAparelho> lugares, PedidoPorAparelho pedido, GeradorDeCandidatos gerador)
        {
            if (atual.Verificacao.JaInserido != null || atual.Descida.ChegaAoFim || atual.Local.Coincide(partida)) return atual;
            var grupo = atual.Lugar.Aparelhos;
            var opcoes = lugares.Where(l => grupo.Contains(l.Aparelho)).Select(l => l.DaPartida(partida, pedido, gerador)).ToList();
            if (opcoes.Contains(null)) return atual;
            var nova = opcoes[0].Linha(pedido, grupo, atual.Lugar.PertoDe);
            if (!TubosDaTransicao.DoTipo(nova) || nova.Descida.Vencidos <= indice || Ocupado(nova, atual, linhas, pedido.Existentes)) return atual;
            Trocar(linhas, atual, nova);
            return nova;
        }

        private static IEnumerable<LocalAnalisado> Candidatas(LocalAnalisado anterior, List<LocalAnalisado> linhas,
            Dictionary<Aparelho, LugaresDoAparelho> lugares, PedidoPorAparelho pedido,
            IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, CancellationToken cancelar)
        {
            var grupo = anterior.Lugar.Aparelhos;
            // Não desmembra um shaft comum. O mesmo canto precisa estar ao alcance de todos os aparelhos.
            var opcoes = lugares[grupo[0]].Cantos.Where(c => c.Desce && !c.ComLouca &&
                !c.Local.Coincide(anterior.Local.Retangulo) && !c.Fatos.Except(anterior.Fatos).Any() &&
                grupo.Skip(1).All(a => lugares[a].Cantos.Any(o => o.Local.Coincide(c.Local.Retangulo))));
            return opcoes.Select(o => o.Linha(pedido, grupo, anterior.Lugar.PertoDe))
                .Where(l => Livre(l, anterior, linhas, pedido, existentes) &&
                    OpcaoDoTipo.PodeSubstituir(l.Local, l.Descida, anterior.Descida, cancelar))
                .OrderByDescending(l => l.Descida.ChegaAoFim).ThenBy(l => l.Descida.Avisos.Count)
                .ThenBy(l => l.Lugar.DistanciaMm).Take(MaximoDeCantosPorOrigem);
        }

        internal static bool Livre(LocalAnalisado nova, LocalAnalisado anterior, List<LocalAnalisado> linhas,
            PedidoPorAparelho pedido, IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes)
        {
            var descida = nova.Descida;
            // A entrada do desvio ocupa o teto do andar da parada, mesmo sem atravessar seu piso.
            return (descida.ChegaAoFim || TubosDaTransicao.DoTipo(nova)) &&
                !Ocupado(nova, anterior, linhas, pedido.Existentes.Concat(existentes.Take(descida.Vencidos).SelectMany(p => p)));
        }

        private static bool Ocupado(LocalAnalisado nova, LocalAnalisado anterior, List<LocalAnalisado> linhas,
            IEnumerable<ShaftExistente> existentes) =>
            linhas.Any(l => l != anterior && !l.Lugar.SegundaLinha && nova.Local.Sobrepoe(l.Local.Retangulo)) ||
            existentes.Any(e => e.Situacao != SituacaoDoShaft.Descartado && nova.Local.Sobrepoe(e.Retangulo));

        internal static void Trocar(List<LocalAnalisado> linhas, LocalAnalisado anterior, LocalAnalisado nova)
        {
            int indice = linhas.IndexOf(anterior);
            var lugar = anterior.Lugar;
            var antes = new LugarNoTipo("posição anterior de " + lugar.Nome, lugar.Aparelhos, lugar.DistanciaMm,
                true, lugar.VaoFechado, lugar.PertoDe);
            var segunda = new LocalAnalisado(anterior.Local, anterior.Verificacao, anterior.Trecho1, null, anterior.Fatos,
                0, anterior.Descida, antes);
            linhas[indice] = nova;
            linhas.RemoveAll(l => l.Lugar.SegundaLinha && l.Lugar.Aparelhos.Any(lugar.Aparelhos.Contains) &&
                l.Local.Coincide(nova.Local.Retangulo));
            linhas.Insert(indice + 1, segunda);
        }

        internal static string Descrever(LocalAnalisado antes, LocalAnalisado depois, string objetivo = null)
        {
            double deslocamento = Medida.Horizontal(antes.Local.Centro, depois.Local.Centro);
            string Distancia(LocalAnalisado l) => Numero(l.Lugar.DistanciaMm.Value / 1000, "0.00") + " m";
            string destino = objetivo ?? (depois.Descida.ChegaAoFim ? "descer direto" : "viabilizar a transição");
            return $"A posição sugerida para {antes.Lugar.Nome} mudou {Numero(deslocamento / 1000, "0.00")} m no tipo para {destino}. " +
                $"Novo apoio em {TextoDeShafts.DoLocal(depois.Local)}. Distância ao aparelho de {Distancia(antes)} para " +
                $"{Distancia(depois)}. Confira o ramal e a posição anterior na lista.";
        }
    }
}
