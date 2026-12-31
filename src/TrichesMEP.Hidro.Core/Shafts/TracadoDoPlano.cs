using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O desvio do plano no estudo do andar. O plano escolheu cada rota em volta dos tubos das outras origens, que esse estudo não
    /// vê: sozinho, ele voltaria ao caminho mais curto e passaria por eles.</summary>
    internal static class TracadoDoPlano
    {
        /// <summary>O lugar com o traçado do plano, conferido na leitura de agora. Quando ela não deixa repetir, o mais parecido.</summary>
        /// <param name="lugar">A mesma reserva, com as rotas que o estudo achou sozinho.</param>
        internal static LocalAnalisado Repetir(OpcaoDeTransicao doPlano, LocalAnalisado lugar, PedidoDeAnalise pedido,
            AlturasDoPavimento alturas, CancellationToken cancelar)
        {
            if (lugar.Simulacao == null) return lugar;
            // A reserva que já entrou no modelo tem os mesmos tubos. Só a conferência do plano recusa o lugar ocupado.
            if (lugar.Verificacao.JaInserido is string codigo)
                return Repetir(doPlano, lugar.ComoInserido(null), pedido, alturas, cancelar)
                    .ComoInserido(codigo, soPeloLugar: lugar.Verificacao.SoPeloLugar);
            var tubos = doPlano.Origens.SelectMany(o => TubosDaTransicao.NoAndar(o.Descida, doPlano.Indice)).ToList();
            bool mesmosTubos = pedido.Prumadas.Count == tubos.Count && tubos.Zip(pedido.Prumadas, TransicaoCompartilhada.MesmoTubo).All(t => t);
            if (mesmosTubos && MontagemDasTransicoes.MesmoTracado(doPlano.Local, lugar)) return lugar;
            // A análise individual respeita a escolha de manter o traçado da grade.
            bool montar = mesmosTubos && !doPlano.PlanoInicial;
            var grades = new GradesDaTransicao(pedido.Descida, new Lazy<AlturasDoPavimento>(() => alturas), pedido.DescidaDaCurvaMm);
            if (montar && MontagemDasTransicoes.Repetir(doPlano, lugar, pedido.Prumadas, alturas, pedido.DescidaDaCurvaMm, cancelar)
                is OpcaoDeTransicao montada) return montada.Local;
            if (mesmosTubos && PelasRotas(doPlano.Local.Trecho1, lugar, pedido, grades, cancelar) is LocalAnalisado igual) return igual;
            // Se no plano um dos tubos dava a volta no outro, dá também aqui.
            if (lugar.Simulacao.TemInterferenciaInterna)
                lugar = VoltaNoOutroTubo.Tracar(new[] { lugar }, pedido, grades, _ => true, cancelar) ?? lugar;
            return !montar ? lugar : MontagemDasTransicoes.Tentar(new OpcaoDeTransicao(doPlano.Origens, doPlano.Indice, lugar,
                pedido.Prumadas, pedido.DescidaDaCurvaMm), alturas, pedido.DescidaDaCurvaMm, cancelar, _ => true, fixarPartida: true)
                ?.Local ?? lugar;
        }

        // Nulo quando algum tubo não passa mais por onde o plano o levou.
        private static LocalAnalisado PelasRotas(IReadOnlyList<Rota> doPlano, LocalAnalisado lugar, PedidoDeAnalise pedido,
            GradesDaTransicao grades, CancellationToken cancelar)
        {
            var tubos = pedido.Prumadas.Where(p => p.TemRota).ToList();
            var pontos = tubos.Select(t => t.Ponto).ToList();
            GradeDeRotas Grade(double externoMm, double rebaixoMm) => grades.Obter(pontos, externoMm, rebaixoMm, pedido.SemTuboNoAnalisado);
            var rotas = tubos.Zip(doPlano, (tubo, rota) => new[] { 0, AnaliseDeShafts.RebaixoMaximoDoForroMm }
                .Select(rebaixoMm => RotaRepetida.Em(Grade(tubo.DiametroExternoDoDesvioMm, rebaixoMm), rota, tubo, lugar.Local, pedido.Prumadas))
                .FirstOrDefault(r => r != null)).ToList();
            if (rotas.Count != tubos.Count || rotas.Contains(null)) return null;
            var local = LocalEmAnalise.ComRotas(lugar, pedido.Prumadas, rotas, tubos.Select(t => t.Rede).Distinct().Count());
            return AnaliseDeShafts.ConferirMontagem(new[] { local }, pedido, tubos.Select(t => t.DiametroExternoDoDesvioMm).Distinct()
                .ToDictionary(d => d, d => Grade(d, 0)), true, null, null, cancelar, out _, out _).FirstOrDefault();
        }
    }
}
