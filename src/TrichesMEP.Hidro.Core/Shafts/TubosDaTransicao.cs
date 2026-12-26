using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que a linha que parou num pavimento leva para a análise da transição, feita nele: os tubos e os três níveis.</summary>
    public sealed class TubosDaTransicao
    {
        private TubosDaTransicao(DescidaReta descida)
        {
            CaminhoDaDescida caminho = descida.Caminho;
            int parada = descida.Vencidos - 1; // a primeira barreira vencida é a laje do analisado
            bool sobreOSolo = caminho.Saida.NoSolo && parada == caminho.Pavimentos.Count - 1;
            Tubos = descida.Tubos.Where(t => t.Rede != RedeDaPrumada.Ventilacao || parada < descida.VentilacaoAte).ToList().AsReadOnly();
            Niveis = (parada, parada - 1, sobreOSolo ? (int?)null : parada + 1);
        }

        /// <summary>Com a rede, o diâmetro e a posição da descida. A ventilação só vai quando ainda há aparelho no pavimento da parada ou
        /// abaixo dele.</summary>
        public IReadOnlyList<TuboDaDescida> Tubos { get; }
        /// <summary>Índices em <see cref="CaminhoDaDescida.Pavimentos"/>, porque o nome de um nível pode se repetir. Em Acima, −1 é o
        /// analisado de antes. Em Abaixo, o que passa do último é o pavimento da saída, e nulo é Nenhum, com o esgoto no solo.</summary>
        public (int Analisado, int Acima, int? Abaixo) Niveis { get; }

        /// <summary>O texto para o usuário quando não dá para levar. Nulo quando dá.</summary>
        /// <param name="local">Nulo sem linha selecionada.</param>
        public static string MotivoParaNaoLevar(LocalAnalisado local) => local == null
            ? "Selecione na lista uma linha que parou num pavimento."
            : local.Descida?.Situacao switch
            {
                SituacaoDaDescida.Para => null,
                SituacaoDaDescida.ChegaAoFim => "Este lugar chega reto à saída: não há transição.",
                SituacaoDaDescida.NaoDesce => "Este lugar não desce da laje do pavimento.",
                SituacaoDaDescida.NaoConferida => "A descida deste lugar não foi conferida.",
                _ when !local.Viavel => "Este lugar foi reprovado: não há prumada para levar.",
                _ => "A descida deste lugar não foi calculada. Informe onde o esgoto sai, sem Destino, e analise de novo.",
            };

        /// <summary>Recusa com <see cref="InvalidOperationException"/> e o texto de <see cref="MotivoParaNaoLevar"/>.</summary>
        public static TubosDaTransicao De(LocalAnalisado local)
        {
            string motivo = MotivoParaNaoLevar(local);
            if (motivo != null) throw new InvalidOperationException(motivo);
            return new TubosDaTransicao(local.Descida);
        }
    }
}
