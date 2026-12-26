using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Que pavimentos ler até a saída do esgoto e o que vale em cada um. Só contas, sem perguntar nada ao Revit.</summary>
    internal static class CaminhoDaSessao
    {
        /// <summary>Os níveis a ler além do analisado e do de baixo, de cima para baixo. O pavimento que só tem o esgoto no teto entra
        /// porque a transição do último que a prumada atravessa o lê em "De baixo": sem ele, a volta ao tipo leria tudo de novo.</summary>
        /// <param name="daSaida">O nível do que só tem o esgoto no teto. Nulo com o esgoto no solo e sem a saída.</param>
        internal static IReadOnlyList<int> MaisAbaixo(IReadOnlyList<int> conferidos, int? daSaida) =>
            (daSaida is int nivel ? conferidos.Append(nivel) : conferidos).Skip(1).ToList(); // o primeiro é sempre o de baixo

        /// <summary>Dos pavimentos da análise, de cima para baixo, os que a prumada atravessa: o que só tem o esgoto no teto sai.</summary>
        internal static IReadOnlyList<T> Atravessados<T>(IReadOnlyList<T> daAnalise, SaidaDoEsgoto saida) =>
            saida == null || saida.NoSolo ? daAnalise : daAnalise.Take(daAnalise.Count - 1).ToList();

        /// <summary>Dos pavimentos da análise, os de que ela depende, de onde vêm as pendências e os avisos: os que a prumada atravessa e,
        /// sempre, o de baixo. O que só tem o esgoto no teto fica de fora, a não ser que seja o de baixo.</summary>
        internal static IReadOnlyList<T> DasNotas<T>(IReadOnlyList<T> daAnalise, SaidaDoEsgoto saida) =>
            Atravessados(daAnalise, saida).Union(daAnalise.Take(2)).ToList(); // os dois primeiros são o analisado e o de baixo

        /// <summary>Onde vale a região "Sem shaft": no pavimento a que pertence a planta em que foi desenhada ou, se ela não é de nenhum,
        /// no analisado. Nulo quando a descida não passa pelo pavimento da planta: a região não conta.</summary>
        /// <param name="plantaMm">A cota do nível da planta. Nula quando a vista não tem nível.</param>
        /// <param name="pavimentos">Os do prédio, com os da descida entre eles.</param>
        internal static int? PavimentoDaRegiao(double? plantaMm, int analisado, IReadOnlyList<int> conferidos,
            IReadOnlyList<(int Id, double NivelMm)> pavimentos)
        {
            List<(int Id, double NivelMm)> daDescida = pavimentos.Where(p => p.Id == analisado || conferidos.Contains(p.Id)).ToList();
            double? daPlantaMm = MaisPerto(plantaMm, daDescida.Concat(pavimentos)); // no empate, o da descida
            if (daPlantaMm == null) return analisado;
            // O contado a menos de 1,5 m do analisado ou do de baixo escolhidos é o mesmo pavimento que eles.
            double? naDescidaMm = MaisPerto(daPlantaMm, daDescida);
            return naDescidaMm == null ? (int?)null : daDescida.First(p => p.NivelMm == naDescidaMm).Id;
        }

        private static double? MaisPerto(double? nivelMm, IEnumerable<(int Id, double NivelMm)> pavimentos) =>
            nivelMm is double mm ? RegrasDaLeitura.PavimentoDoNivel(mm, pavimentos.Select(p => p.NivelMm)) : null;

        /// <summary>O caminho e os avisos das regiões "Sem shaft" que não contam nele.</summary>
        /// <param name="atravessados">O analisado e, de cima para baixo, os outros do caminho.</param>
        /// <param name="semShaft">Cada região com as áreas dela e a cota do nível da planta em que foi desenhada.</param>
        /// <param name="doPredio">Os pavimentos do prédio, com os <paramref name="atravessados"/> entre eles.</param>
        internal static (CaminhoDaDescida Caminho, IReadOnlyList<string> Avisos) Montar(SaidaDoEsgoto saida,
            IReadOnlyList<(int Id, string Nome, LeituraDoPavimento Lido)> atravessados,
            IReadOnlyList<(double? PlantaMm, IReadOnlyList<RegiaoEmPlanta> Areas)> semShaft, IReadOnlyList<RegiaoEmPlanta> semTubo,
            IReadOnlyList<(int Id, string Nome, double NivelMm)> doPredio)
        {
            int analisado = atravessados[0].Id;
            List<int> conferidos = atravessados.Skip(1).Select(pavimento => pavimento.Id).ToList();
            List<(int Id, double NivelMm)> cotas = doPredio.Select(p => (p.Id, p.NivelMm)).ToList();
            var regioes = semShaft.ToLookup(regiao => PavimentoDaRegiao(regiao.PlantaMm, analisado, conferidos, cotas));
            List<PavimentoDaDescida> pavimentos = atravessados.Select(p => new PavimentoDaDescida(p.Nome, p.Lido.Pavimento,
                regioes[p.Id].SelectMany(regiao => regiao.Areas).ToList(), p.Lido.Vagas, p.Lido.Pecas)).ToList();
            List<string> avisos = regioes[null].GroupBy(regiao => MaisPerto(regiao.PlantaMm, cotas))
                .Select(daPlanta => NaoContou(daPlanta.Count(), doPredio.First(p => p.NivelMm == daPlanta.Key).Nome)).ToList();
            return (new CaminhoDaDescida(pavimentos[0], pavimentos.Skip(1).ToList(), saida, semTubo), avisos);
        }

        private static string NaoContou(int regioes, string pavimento) => regioes == 1
            ? $"1 região Sem shaft da planta de {pavimento} não contou: a descida não passa por esse pavimento."
            : $"{regioes} regiões Sem shaft da planta de {pavimento} não contaram: a descida não passa por esse pavimento.";
    }
}
