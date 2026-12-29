using System;
using System.Collections.Generic;
using System.Linq;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que o usuário lê antes e depois de inserir o tipo com os desvios. Conta por classe e só dá o nome do que está pior.</summary>
    internal static class TextoDoLote
    {
        private const int NomesNoTexto = 4;

        internal static string Pergunta(LoteDoTipo lote, CaminhoDaDescida caminho)
        {
            string andares = string.Join(", ", lote.Reservas.GroupBy(o => o.Indice)
                .Select(g => $"{g.Count()} em {caminho.Pavimentos[g.Key].Nome}"));
            string reservas = lote.Reservas.Count == 0 ? "nenhuma reserva de desvio"
                : Quantas(lote.Reservas.Count, "reserva de desvio", "reservas de desvio") + $" ({andares})";
            return $"Inserir {Quantas(lote.Marcados.Count, "shaft", "shafts")} em {caminho.Analisado.Nome} e {reservas}?";
        }

        internal static string Pendente(LoteDoTipo lote, ResultadoDaAnalise tipo) => string.Join("\n",
            Pendencias(lote, tipo).Append(Falta(lote)).Append("Entram todos ou nenhum. Um Ctrl+Z desfaz tudo.").Where(l => l != null));

        private static IEnumerable<string> Pendencias(LoteDoTipo lote, ResultadoDaAnalise tipo)
        {
            string leitura = tipo.Quadro?.DaLeitura(Nomes, "");
            if (!string.IsNullOrEmpty(leitura)) yield return leitura;
            var classes = lote.Marcados.Select(tipo.Classificacao).Where(c => c != null).GroupBy(c => c.Classe)
                .OrderByDescending(g => g.Key).ToList();
            if (classes.Count > 0)
            {
                string conta = string.Join(" · ", classes.Select(g => ClassificacaoDeShaft.Contar(g.Key, g.Count())));
                yield return classes[0].Key <= ClasseDeShaft.SoPedirOFuro ? $"{conta}."
                    : $"{conta}. {ClassificacaoDeShaft.RotuloDe(classes[0].Key)}: {Nomes(classes[0].Select(c => c.Nome))}.";
            }
            var rebaixos = lote.Reservas.Where(o => o.RebaixoMm > 0).OrderByDescending(o => o.RebaixoMm).ToList();
            if (rebaixos.Count > 0)
                yield return $"O forro baixa em {Quantas(rebaixos.Count, "reserva", "reservas")}: {Numero(rebaixos[0].RebaixoMm)} mm em " +
                    $"{Nome(rebaixos[0])}" + (rebaixos.Count > 1 ? ", o maior." : ".");
            var justas = lote.Reservas.Where(o => o.Local.SobraMm >= 0 && o.Local.SobraMm < LocalEmAnalise.SobraQueAvisaMm).ToList();
            if (justas.Count > 0)
                yield return $"Sobra de queda menor que {Numero(LocalEmAnalise.SobraQueAvisaMm)} mm em {Nomes(justas.Select(Nome))}.";
            var semBolsas = lote.Reservas.Where(o => o.PlanoInicial).ToList();
            if (semBolsas.Count > 0)
                yield return tipo.Estudo == null
                    ? "As bolsas e as curvas ainda não foram conferidas. Para isso, use antes Refinar soluções."
                    : $"Falta conferir as bolsas e as curvas em {Nomes(semBolsas.Select(Nome))}.";
        }

        internal static string Falta(LoteDoTipo lote)
        {
            var frases = lote.SemMarca.Select(par => $"A reserva comum de {Nome(par.Reserva)} fica de fora: " +
                $"{TextoDaDescida.Lista(par.Faltam.Select(o => o.Lugar.Nome))} não {(par.Faltam.Count == 1 ? "está marcado" : "estão marcados")}.").ToList();
            if (lote.SemProposta.Count > 0) frases.Add($"Falta o desvio de {Nomes(lote.SemProposta.Select(o => TextoDeShafts.Nome(o.Lugar)))}.");
            return frases.Count == 0 ? null : string.Join(" ", frases);
        }

        internal static string Recusa(OpcaoDeTransicao reserva, string motivo) =>
            $"Desvio de {Nome(reserva)}, em {reserva.Local.Descida.Caminho.Analisado.Nome}: {motivo}";

        private static string Nome(OpcaoDeTransicao reserva) => AlteracaoDeShafts.Nomes(reserva);

        private static string Nomes(IEnumerable<string> nomes)
        {
            var todos = nomes.ToList();
            // Um nome pode ser "Pia 1 e Serviço 1".
            return todos.Count <= NomesNoTexto ? string.Join("; ", todos)
                : string.Join("; ", todos.Take(NomesNoTexto - 1)) + $"; e mais {todos.Count - NomesNoTexto + 1}";
        }

        private static string Quantas(int n, string uma, string varias) => $"{n} {(n == 1 ? uma : varias)}";
    }
}
