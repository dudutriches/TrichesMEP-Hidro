using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que falta para o shaft existir no lugar inteiro. A parte vertical segue a mesma regra na descida reta, acima do desvio e
    /// abaixo dele.</summary>
    internal static class FatosDoLugar
    {
        /// <param name="conferido">Falso com pendências na leitura do pavimento analisado.</param>
        /// <param name="causa">Por que o plano não achou saída para a origem.</param>
        internal static IReadOnlyList<FatoDoShaft> SemTransicao(LocalAnalisado linha, bool conferido, string causa = "")
        {
            var fatos = new List<FatoDoShaft>(linha.Fatos);
            var d = linha.Descida;
            if (!conferido) fatos.Add(PendenciasDaLeitura);
            if (!linha.Viavel) fatos.Add(new FatoDoShaft(MotivoDoFato.LugarReprovado, TextoDeShafts.DoMotivo(linha)));
            else if (d == null) fatos.Add(new FatoDoShaft(MotivoDoFato.DescidaNaoConferida, "A descida até a saída não foi conferida."));
            if (d == null) return fatos;

            fatos.AddRange(DaChegada(d, observacao => d.Situacao == SituacaoDaDescida.NaoDesce
                ? new FatoDoShaft(MotivoDoFato.NaoDesce, observacao, detalhe:
                    "A prumada não passa da primeira laje nesta posição. Procure outro apoio no pavimento de origem.")
                : new FatoDoShaft(MotivoDoFato.SemProposta, "Sem proposta de transição até a saída.", detalhe:
                    observacao + " " + (causa.Length > 0 ? causa : "Confira outro nível ou uma posição alternativa."))));
            fatos.AddRange(ContatosDaArquitetura.Fatos(linha));
            fatos.AddRange(DaVertical(d.Avisos, (d, d.Vencidos)));
            return fatos;
        }

        /// <summary>Se a descida chega à saída com todos os tubos.</summary>
        /// <param name="parou">O fato da que para antes, a partir do texto da parada.</param>
        private static IEnumerable<FatoDoShaft> DaChegada(DescidaReta descida, Func<string, FatoDoShaft> parou)
        {
            string observacao = TextoDaDescida.Observacao(descida);
            if (descida.Situacao == SituacaoDaDescida.NaoConferida) yield return new FatoDoShaft(MotivoDoFato.DescidaNaoConferida, observacao);
            else if (!descida.ChegaAoFim) yield return parou(observacao);
            if (descida.DeFora.Count > 0)
                yield return new FatoDoShaft(MotivoDoFato.TuboForaDaReserva, "Há tubos fora da reserva.", "Confira as dimensões.", observacao);
        }

        /// <summary>O plano só propõe desvio que chega à saída. A reserva do modelo fica onde está, e o prédio pode ter mudado embaixo
        /// dela.</summary>
        /// <param name="continuacao">O código da reserva que continua a descida. Nulo sem nenhuma.</param>
        internal static IEnumerable<FatoDoShaft> AbaixoDoDesvio(DescidaReta descida, string continuacao) =>
            DaChegada(descida, observacao => continuacao == null
                ? new FatoDoShaft(MotivoDoFato.DesvioSemSaida, "O desvio não chega à saída.",
                    "Mude a reserva de lugar ou continue a descida em outra transição.", observacao)
                : new FatoDoShaft(MotivoDoFato.ContinuaEmOutraReserva, $"A descida continua na reserva {continuacao}.",
                    "Confira nela o caminho até a saída.", observacao));

        internal static readonly FatoDoShaft PendenciasDaLeitura = new FatoDoShaft(MotivoDoFato.LeituraPendente,
            "Há pendências de leitura.", "Confira os vínculos antes de liberar.");

        internal static FatoDoShaft LeituraIncompleta(string pavimento, string detalhe = null) => new FatoDoShaft(MotivoDoFato.LeituraIncompleta,
            $"Leitura incompleta em {pavimento}.", "Confira a laje, a estrutura e a arquitetura.", detalhe, pavimento);

        /// <param name="avisos">Os da prumada inteira.</param>
        /// <param name="trechos">Cada descida reta e quantos pisos ela atravessa, a começar pelo do pavimento de onde sai.</param>
        internal static IEnumerable<FatoDoShaft> DaVertical(IEnumerable<ObstaculoDaDescida> avisos,
            params (DescidaReta Descida, int Pisos)[] trechos)
        {
            foreach (var iguais in avisos.GroupBy(a => a.Motivo))
            {
                var motivo = FatoDoShaft.Do(iguais.Key);
                if (motivo == MotivoDoFato.LeituraIncompleta)
                {
                    foreach (string andar in iguais.Select(a => a.Pavimento).Distinct()) yield return LeituraIncompleta(andar);
                    continue;
                }
                string curto = TextoDaDescida.Avisos(iguais, false).Single(), inteiro = TextoDaDescida.Avisos(iguais, true).Single();
                yield return new FatoDoShaft(motivo, curto, motivo == MotivoDoFato.ParedeNaDescida ? "Combine com a arquitetura." :
                    "Confira em corte.", inteiro == curto ? null : char.ToUpperInvariant(inteiro[0]) + inteiro.Substring(1) + ".");
            }

            var porLaje = new List<(LajeNoShaft Laje, string Andar)>();
            var pecas = new List<string>();
            foreach (var (descida, pisos) in trechos)
                for (int i = -1; i < pisos - 1; i++)
                {
                    var andar = i < 0 ? descida.Caminho.Analisado : descida.Caminho.Pavimentos[i];
                    var tubos = TubosDaTransicao.NoAndar(descida, i).ToList();
                    if (tubos.Count == 0) continue;
                    var piso = andar.Pavimento;
                    porLaje.Add((tubos.Min(t => piso.LajeDoPiso(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t))), andar.Nome));
                    var sob = piso.LajesDoPiso.Where(l => tubos.Any(t => l.Regiao.Cobre(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t)))).ToList();
                    pecas.AddRange(sob.Where(l => l.Categoria == CategoriaDoPrisma.Laje).Select(l => l.Referencia));
                    foreach (var suposta in sob.Where(l => l.Categoria == CategoriaDoPrisma.LajeSuposta))
                        yield return new FatoDoShaft(MotivoDoFato.LajeSuposta, $"{suposta.Referencia} pode não ser laje em {andar.Nome}.",
                            "Confirme com a estrutura.");
                    if (Incompleta(piso)) yield return LeituraIncompleta(andar.Nome);
                }

            foreach (var iguais in porLaje.GroupBy(p => p.Laje, p => p.Andar))
            {
                var andares = iguais.Distinct().ToList();
                string onde = andares.Count == 1 ? andares[0] : $"{andares.Count} pavimentos";
                if (iguais.Key == LajeNoShaft.Cheia)
                    yield return LajeSemFuro(onde, pecas.Count > 0 ? pecas.Distinct() : andares);
                else if (iguais.Key != LajeNoShaft.NaoLida && FatoDoShaft.Da(iguais.Key) is MotivoDoFato motivo)
                    yield return new FatoDoShaft(motivo, (motivo == MotivoDoFato.VazioGrande ? "Desce por um vazio grande da laje em "
                        : "Tubo fora da laje em ") + onde + ".", "Confira em corte.",
                        andares.Count == 1 ? null : TextoDaDescida.Lista(andares) + ".");
            }
        }

        internal static FatoDoShaft LajeSemFuro(string onde, IEnumerable<string> lajes) => new FatoDoShaft(MotivoDoFato.LajeSemFuro,
            $"Atravessa laje sem furo em {onde}.", "Peça a passagem à estrutura.",
            "Confirme a passagem em " + TextoDaDescida.Lista(lajes) + ".");

        private static bool Incompleta(PavimentoLido piso) => !piso.EstruturaLida || !piso.ArquiteturaLida ||
            !piso.LajesDoPiso.Any(l => l.Categoria == CategoriaDoPrisma.Laje) ||
            piso.LajesDoPiso.Any(l => l.Categoria == CategoriaDoPrisma.LajeSuposta);
    }
}
