using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Quando cada um faz o caminho mais curto, os dois tubos da origem podem se cruzar em todos os lugares. Aqui um deles passa ao
    /// lado da prumada do outro, e o outro dá a volta nele.</summary>
    internal static class VoltaNoOutroTubo
    {
        private const int LugaresTentados = 6;
        private const double VoltaMaximaMm = 5000; // o que o contorno pode somar ao caminho mais curto de cada tubo

        /// <summary>A melhor posição que serve com um dos dois dando a volta, ou nulo. Cada volta é tentada com
        /// espaço para as bolsas das curvas entre os tubos e só com a folga da fila.</summary>
        /// <param name="lugares">Os que serviriam sem o cruzamento, do melhor ao pior. Vale um por face.</param>
        /// <param name="livre">Se a posição cabe em volta do que o plano já escolheu.</param>
        internal static LocalAnalisado Tracar(IEnumerable<LocalAnalisado> lugares, PedidoDeAnalise pedido, GradesDaTransicao grades,
            Func<LocalAnalisado, bool> livre, CancellationToken cancelar)
        {
            var tentados = lugares.GroupBy(l => (l.Local.Apoio, l.Local.Face)).Select(g => g.First()).Take(LugaresTentados).ToList();
            var comBolsas = Tracar(tentados, pedido, grades, livre, true, cancelar);
            var semBolsas = Tracar(tentados, pedido, grades, livre, false, cancelar);
            return comBolsas == null || semBolsas == null ? comBolsas ?? semBolsas : Melhor(semBolsas, comBolsas);
        }

        private static LocalAnalisado Tracar(IReadOnlyList<LocalAnalisado> tentados, PedidoDeAnalise pedido, GradesDaTransicao grades,
            Func<LocalAnalisado, bool> livre, bool comBolsas, CancellationToken cancelar)
        {
            var tubos = pedido.Prumadas.Where(p => p.TemRota).ToList();
            if (tubos.Count != 2 || tentados.Count == 0) return null;
            var pontos = tubos.Select(t => t.Ponto).ToList();
            int redes = tubos.Select(t => t.Rede).Distinct().Count();
            // Até cada lugar, o primeiro tubo faz a mesma busca, que só depende da prumada do outro.
            var aoLado = tubos.Select((t, i) => Buscas(t, new[] { pontos[1 - i] }, tubos[1 - i], tentados,
                tentados.Max(l => l.Trecho1[i].ComprimentoMm))).ToArray();
            var livres = tubos.Select(t => t.DiametroExternoDoDesvioMm).Distinct()
                .ToDictionary(d => d, d => grades.Obter(pontos, d, 0, pedido.SemTuboNoAnalisado));
            LocalAnalisado melhor = null;
            foreach (var lugar in tentados)
            {
                // Dar a volta só alonga e abaixa a rota: daqui em diante, nenhum lugar passa à frente do que já serviu.
                if (melhor != null && Melhor(melhor, lugar) == melhor) break;
                for (int i = 0; i < 2; i++)
                {
                    cancelar.ThrowIfCancellationRequested();
                    PrumadaDeEntrada primeiro = tubos[i], outro = tubos[1 - i];
                    var direta = Ate(aoLado[i], primeiro, lugar, lugar.Trecho1[i]);
                    if (direta == null) continue;
                    Rota maisCurta = lugar.Trecho1[1 - i];
                    var eixo = AteOShaft(direta.Pontos, lugar.Local, RaioDaFaixaMm(primeiro, outro, comBolsas));
                    var volta = Ate(Buscas(outro, eixo, primeiro, new[] { lugar }, maisCurta.ComprimentoMm), outro, lugar, maisCurta);
                    if (volta == null) continue;
                    var local = LocalEmAnalise.ComRotas(lugar, pedido.Prumadas, i == 0 ? new[] { direta, volta } : new[] { volta, direta }, redes);
                    if (Serve(local)) melhor = melhor == null ? local : Melhor(melhor, local);
                }
            }
            return melhor;

            // A conferência de qualquer posição do plano, com os volumes dos dois tubos.
            bool Serve(LocalAnalisado local)
            {
                local.Simulacao = SimulacaoDoDesvio.ComGrades(local, pedido.Prumadas, pedido.DescidaDaCurvaMm, livres);
                return local.Simulacao.Monta(local) && livre(local);
            }

            // Uma busca com o forro de hoje e outra com ele mais baixo, em volta do eixo do outro tubo.
            Lazy<BuscaDeRotas>[] Buscas(PrumadaDeEntrada tubo, IReadOnlyList<Ponto> eixo, PrumadaDeEntrada doEixo,
                IReadOnlyList<LocalAnalisado> ate, double maisCurtaMm)
            {
                var shafts = ate.Select(l => l.Local).ToList();
                var emVolta = grades.EmVolta(BuscaDasPendentes.Faixas(eixo, RaioDaFaixaMm(doEixo, tubo, comBolsas)).ToList());
                return new[] { 0, AnaliseDeShafts.RebaixoMaximoDoForroMm }.Select(rebaixoMm => new Lazy<BuscaDeRotas>(() =>
                    BuscaDeRotas.AteOsShafts(emVolta.Obter(pontos, tubo.DiametroExternoDoDesvioMm, rebaixoMm, pedido.SemTuboNoAnalisado),
                        tubo, shafts, maisCurtaMm + VoltaMaximaMm, cancelar))).ToArray();
            }

            // O tubo que já pedia o forro mais baixo no caminho mais curto não passa com o de hoje dando a volta. A busca comum vai até o
            // lugar mais longe: o limite deste se confere aqui.
            Rota Ate(Lazy<BuscaDeRotas>[] buscas, PrumadaDeEntrada tubo, LocalAnalisado lugar, Rota maisCurta) =>
                buscas.Skip(maisCurta.SobraMm < 0 ? 1 : 0).Select(b => b.Value.Ate(lugar.Local, pedido.Prumadas,
                    PareamentoDePrumadas.AlvoNoShaft(lugar.Local, pedido.Prumadas, tubo)).Rota)
                    .FirstOrDefault(r => r != null && r.ComprimentoMm <= maisCurta.ComprimentoMm + VoltaMaximaMm);
        }

        private static LocalAnalisado Melhor(LocalAnalisado a, LocalAnalisado b) => AnaliseDeShafts.Ordenar(new[] { a, b })[0];

        // Os dois saem e chegam lado a lado: em volta do irmão, o tubo guarda a folga da fila, e não a de um obstáculo.
        private static double RaioDaFaixaMm(PrumadaDeEntrada doEixo, PrumadaDeEntrada outro, bool comBolsas)
        {
            double raio = doEixo.DiametroExternoDoDesvioMm / 2;
            // A grade já soma o raio do outro tubo. Da bolsa dele só falta a saliência.
            if (comBolsas)
                raio = PosicoesNaLaje.RaioDaBolsaMm(doEixo.DnDoDesvioMm, doEixo.DiametroExternoDoDesvioMm)
                    + PosicoesNaLaje.RaioDaBolsaMm(outro.DnDoDesvioMm, outro.DiametroExternoDoDesvioMm) - outro.DiametroExternoDoDesvioMm / 2;
            return Math.Max(1, raio + ArranjoDosTubos.FolgaMm - GradeDeRotas.FolgaDeObstaculoMm);
        }

        // A faixa do primeiro tubo acaba na borda do shaft. Dentro dele, a conferência dos volumes decide.
        private static IReadOnlyList<Ponto> AteOShaft(IReadOnlyList<Ponto> eixo, LocalDeShaft shaft, double raioMm)
        {
            var regiao = new RegiaoEmPlanta(shaft.Retangulo);
            int dentro = Enumerable.Range(1, eixo.Count - 1).FirstOrDefault(i => regiao.Contem(eixo[i]));
            if (dentro == 0) return eixo;
            Ponto de = eixo[dentro - 1], ate = eixo[dentro];
            double naBorda = regiao.Cruzamentos(de, ate).DefaultIfEmpty(0).Min() - raioMm / Medida.Horizontal(de, ate);
            var fora = eixo.Take(dentro).ToList();
            if (naBorda > 0) fora.Add(Somar(de, Vetor(de, ate), naBorda));
            return fora;
        }
    }
}
