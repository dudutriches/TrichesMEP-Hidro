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

        /// <summary>A prumada que desce reta até a saída e só ocupa o lugar dela em cada andar.</summary>
        internal static LocalAnalisado Reta(CaminhoDaDescida caminho, int n, Ponto ponto)
        {
            var origem = De(caminho, n, ponto);
            return new LocalAnalisado(origem.Local, origem.Verificacao, origem.Trecho1, null, origem.Avisos, 0,
                new DescidaReta(caminho, SituacaoDaDescida.ChegaAoFim, caminho.Pavimentos.Count, null, null, Array.Empty<ObstaculoDaDescida>(),
                    origem.Descida.Tubos, -1, Array.Empty<TuboPedido>(), 122), origem.Lugar);
        }

        internal static PlanoDeTransicoes Planejar(IReadOnlyList<LocalAnalisado> origens, double? peDireitoMm = 2500) =>
            AnaliseDasTransicoes.Planejar(origens, origens[0].Descida.Caminho.Pavimentos
                .Select(_ => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray(), peDireitoMm, null, 80, null, default);

        /// <summary>A proposta do plano levada para a transição e analisada no andar dela.</summary>
        /// <param name="agora">A leitura do andar, quando ela mudou depois do plano.</param>
        internal static ResultadoDaAnalise Levar(PlanoDeTransicoes plano, LocalAnalisado origem, CaminhoDaDescida agora = null,
            params ShaftExistente[] noAndar)
        {
            var nada = Array.Empty<string>();
            var tipo = new ResultadoDaAnalise(plano.Escolhidas.SelectMany(o => o.Origens).ToList(), Array.Empty<LocalAnalisado>(), nada, nada,
                null, null);
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(tipo, plano);
            return Levar(tipo, plano.Para(origem), agora ?? origem.Descida.Caminho, 2500, noAndar);
        }

        internal static ResultadoDaAnalise Levar(ResultadoDaAnalise tipo, OpcaoDeTransicao opcao, CaminhoDaDescida agora,
            double? peDireitoMm, params ShaftExistente[] noAndar)
        {
            var andar = agora.Pavimentos[opcao.Indice];
            var resto = new CaminhoDaDescida(andar, agora.Pavimentos.Skip(opcao.Indice + 1).ToList(), agora.Saida, agora.AreasSemTubo);
            return TubosDaTransicao.DoPlano(opcao, tipo).Analisar(new PedidoDeAnalise(andar.Pavimento, null,
                new AlturasInformadas(peDireitoMm, null, false, false), null, opcao.Prumadas, DimensoesDoShaft.Sugerir(opcao.Prumadas), 80,
                andar.AreasSemShaft.Concat(andar.Vagas).ToList(), agora.AreasSemTubo, Array.Empty<RegiaoEmPlanta>(),
                noAndar, Array.Empty<Ponto>(), Array.Empty<string>(), descida: resto), null, default);
        }
    }
}
