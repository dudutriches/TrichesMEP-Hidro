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

        /// <summary>Onde vale a região "Sem shaft": no pavimento da planta em que foi desenhada, se ele é do caminho, ou no analisado.
        /// </summary>
        internal static int PavimentoDaRegiao(int? nivelDaPlanta, int analisado, IReadOnlyList<int> conferidos) =>
            nivelDaPlanta is int nivel && conferidos.Contains(nivel) ? nivel : analisado;

        /// <param name="atravessados">O analisado e, de cima para baixo, os outros do caminho.</param>
        /// <param name="semShaft">Cada área com o nível da planta em que foi desenhada.</param>
        internal static CaminhoDaDescida Montar(SaidaDoEsgoto saida,
            IReadOnlyList<(int Id, string Nome, LeituraDoPavimento Lido)> atravessados,
            IReadOnlyList<(int? NivelDaPlanta, RegiaoEmPlanta Area)> semShaft, IReadOnlyList<RegiaoEmPlanta> semTubo)
        {
            int analisado = atravessados[0].Id;
            List<int> conferidos = atravessados.Skip(1).Select(pavimento => pavimento.Id).ToList();
            ILookup<int, RegiaoEmPlanta> areas = semShaft.ToLookup(
                regiao => PavimentoDaRegiao(regiao.NivelDaPlanta, analisado, conferidos), regiao => regiao.Area);
            List<PavimentoDaDescida> pavimentos = atravessados.Select(p => new PavimentoDaDescida(p.Nome, p.Lido.Pavimento,
                areas[p.Id].ToList(), p.Lido.Vagas, p.Lido.Pecas)).ToList();
            return new CaminhoDaDescida(pavimentos[0], pavimentos.Skip(1).ToList(), saida, semTubo);
        }
    }
}
