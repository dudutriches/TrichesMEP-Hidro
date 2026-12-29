using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>A linha que parou vira o pedido da próxima análise. O usuário abre a planta e decide quando analisar.</summary>
    internal static class TransicaoDoShaft
    {
        internal static string Levar(EstadoDeShafts estado, JanelaShafts janela, EscolhaNaVista escolha, LocalAnalisado local,
            IReadOnlyList<int> plantas, Func<bool> aindaVale)
        {
            if (!estado.PodeInserir || !aindaVale())
            {
                estado.Mudou();
                throw new InvalidOperationException(TextoDeShafts.AnaliseDesatualizada);
            }
            var plano = janela.PlanoParaTransicao;
            var grupo = plano?.Origens ?? janela.GrupoParaTransicao;
            bool compartilhar = grupo?.Count > 1;
            if (plano != null ? !grupo.Any(o => o.Local == local?.Local && o.Descida == local.Descida) : compartilhar && grupo[0] != local)
                throw new InvalidOperationException(TextoDeShafts.AnaliseDesatualizada);
            var transicao = plano != null ? TubosDaTransicao.DoPlano(plano, janela.Resultado) :
                compartilhar ? TubosDaTransicao.DoGrupo(grupo) : TubosDaTransicao.De(local);
            var (analisado, acima, abaixo) = transicao.Niveis;
            // O índice −1 do caminho é a primeira planta. A planta que só recebe o esgoto no teto não foi atravessada.
            int Id(int indice) => indice + 1 < plantas.Count ? plantas[indice + 1]
                : (janela.Escolhas ?? throw new InvalidOperationException(janela.MotivoParaNaoAnalisar)).PavimentoDaSaida
                    ?? throw new InvalidOperationException(TextoDeShafts.AnaliseDesatualizada);
            int nivel = Id(analisado), deCima = Id(acima);
            int? deBaixo = abaixo.HasValue ? Id(abaixo.Value) : (int?)null;

            escolha.TrocarPorPontos(transicao, compartilhar || plano != null);
            janela.NaTransicao(nivel, deCima, deBaixo);
            Log.Info($"Analisar Shafts: transição levada para o nível id {nivel}, {analisado + 1} abaixo do analisado, " +
                $"com {transicao.Tubos.Count} tubos.");
            string destino = local.Descida.Caminho.Pavimentos[analisado].Nome;
            string mensagem = $"Abra uma planta de piso de {destino} e clique em Analisar.";
            if (plano != null) return plano.Descricao + " " + mensagem;
            if (compartilhar) return $"{grupo.Count} origens e {transicao.Tubos.Count} tubos para comparar. " + mensagem;
            string fora = string.Join(", ", local.Descida.DeFora.Where(t => t.Rede != RedeDaPrumada.Ventilacao)
                .Select(t => TextoDeShafts.DaRede(t.Rede)));
            return fora.Length == 0 ? mensagem : mensagem + $" Fora do shaft: {fora}. Se ele desce por aqui, clique o ponto dele.";
        }
    }
}
