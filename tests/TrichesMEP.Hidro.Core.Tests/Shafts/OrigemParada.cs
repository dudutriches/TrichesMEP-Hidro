using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Uma prumada do tipo que já parou numa viga: o ponto de partida do plano, sem depender da busca de lugares.</summary>
    internal static class OrigemParada
    {
        internal static LocalAnalisado De(CaminhoDaDescida caminho, int n, Ponto ponto, int pavimentosVencidos = 1,
            params TuboDaDescida[] outros)
        {
            var local = new LocalDeShaft(ponto, new Ponto(1, 0, 0), new DimensoesDoShaft(200, 120), "Parede 12 (ARQ)", 0, false);
            var aparelho = new Aparelho(TipoDeAparelho.Chuveiro, n, new[] { ponto }, 1, false);
            string parada = caminho.Pavimentos[pavimentosVencidos - 1].Nome;
            var descida = new DescidaReta(caminho, SituacaoDaDescida.Para, pavimentosVencidos, parada,
                new ObstaculoDaDescida(MotivoDaDescida.Estrutura, "Viga 89 (EST)", null, parada), Array.Empty<ObstaculoDaDescida>(),
                outros.Prepend(new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, ponto)).ToList(),
                outros.Any(t => t.Rede == RedeDaPrumada.Ventilacao) ? caminho.Pavimentos.Count : -1, Array.Empty<TuboPedido>(), 122);
            return new LocalAnalisado(local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                Array.Empty<Rota>(), null, Array.Empty<string>(), 1, descida,
                new LugarNoTipo(aparelho.Nome, new[] { aparelho }, 0, false, false, null));
        }

        internal static PlanoDeTransicoes Planejar(IReadOnlyList<LocalAnalisado> origens, double? peDireitoMm = 2500) =>
            AnaliseDasTransicoes.Planejar(origens, origens[0].Descida.Caminho.Pavimentos
                .Select(_ => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray(), peDireitoMm, null, 80, null, default);
    }
}
