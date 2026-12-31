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
            return lote.Marcados.Count == 0 ? $"Inserir {reservas}?"
                : $"Inserir {Quantas(lote.Marcados.Count, "shaft", "shafts")} em {caminho.Analisado.Nome} e {reservas}?";
        }

        internal static string Pendente(LoteDoTipo lote, ResultadoDaAnalise tipo, CaminhoDaDescida caminho) => string.Join("\n",
            Pendencias(lote, tipo).Concat(DoModelo(lote, caminho)).Append(Falta(lote)).Append("Entram todos ou nenhum. Um Ctrl+Z desfaz tudo.").Where(l => l != null));

        private static IEnumerable<string> Pendencias(LoteDoTipo lote, ResultadoDaAnalise tipo)
        {
            string leitura = tipo.Quadro?.DaLeitura(Nomes, "");
            if (!string.IsNullOrEmpty(leitura)) yield return leitura;
            var classes = tipo.Locais.Where(l => lote.Marcados.Contains(l) || lote.Reservas.Contains(tipo.Plano.Para(l)))
                .Select(tipo.Classificacao).Where(c => c != null).GroupBy(c => c.Classe).OrderByDescending(g => g.Key).ToList();
            if (classes.Count > 0)
            {
                string conta = string.Join(" · ", classes.Select(g => ClassificacaoDeShaft.Contar(g.Key, g.Count())));
                yield return classes[0].Key <= ClasseDeShaft.SoPedirOFuro ? $"{conta}."
                    : $"{conta}. {ClassificacaoDeShaft.RotuloDe(classes[0].Key)}: {Nomes(classes[0].Select(c => c.Nome))}.";
            }
            if (lote.Reservas.OrderByDescending(o => o.PercursoMm).FirstOrDefault() is OpcaoDeTransicao longa)
                yield return $"Maior percurso de desvio: {Numero(longa.PercursoMm / 1000, "0.00")} m em {Nome(longa)}.";
            var forros = lote.Reservas.Select(o => (Reserva: o, Forro: ForroNoDesvio.Sobras(o, tipo.Classes.Alturas(o)))).ToList();
            string baixa = Rebaixos(forros.Select(f => (f.Reserva, f.Forro.BaixaMm)));
            if (baixa != null) yield return "O forro baixa em " + baixa;
            string baixaria = Rebaixos(forros.Where(f => f.Forro.SemLeitura).Select(f => (f.Reserva, f.Reserva.RebaixoMm)));
            if (baixaria != null) yield return $"Pelo pé-direito informado, o forro não lido baixaria em {baixaria} Meça antes.";
            var justas = lote.Reservas.Where(o => o.Local.SobraMm >= 0 && o.Local.SobraMm < LocalEmAnalise.SobraQueAvisaMm).ToList();
            if (justas.Count > 0)
                yield return $"Sobra de queda menor que {Numero(LocalEmAnalise.SobraQueAvisaMm)} mm em {Nomes(justas.Select(Nome))}.";
            var semBolsas = lote.Reservas.Where(o => o.PlanoInicial).ToList();
            if (semBolsas.Count > 0)
                yield return tipo.Estudo == null
                    ? $"As bolsas e as curvas ainda não foram conferidas. Para isso, {(tipo.PodeRefinar ? "" : "analise de novo e ")}use antes Refinar soluções."
                    : $"Falta conferir as bolsas e as curvas em {Nomes(semBolsas.Select(Nome))}.";
        }

        private static IEnumerable<string> DoModelo(LoteDoTipo lote, CaminhoDaDescida caminho)
        {
            if (lote.AConferir.Count > 0) yield return string.Join(" ", lote.AConferir);
            foreach (var g in lote.SemDono.GroupBy(s => s.Indice, s => TextoDosInseridos.Codigo(s.Shaft)))
                yield return $"Em {caminho.Pavimentos[g.Key].Nome}, {TextoDosInseridos.PodeSerReserva(g.ToList())}. Confira antes.";
        }

        // "3 reservas: 154 mm em Pia 1, o maior." Nulo quando o forro fica como está em todas.
        private static string Rebaixos(IEnumerable<(OpcaoDeTransicao Reserva, double Mm)> reservas)
        {
            var baixam = reservas.Where(r => r.Mm > 0).OrderByDescending(r => r.Mm).ToList();
            return baixam.Count == 0 ? null : $"{Quantas(baixam.Count, "reserva", "reservas")}: {Numero(baixam[0].Mm)} mm em " +
                Nome(baixam[0].Reserva) + (baixam.Count > 1 ? ", o maior." : ".");
        }

        internal static string Falta(LoteDoTipo lote)
        {
            var frases = lote.SemMarca.Select(par => $"A reserva comum de {Nome(par.Reserva)} fica de fora: " +
                $"{TextoDaDescida.Lista(par.Faltam.Select(o => o.Lugar.Nome))} não {(par.Faltam.Count == 1 ? "está marcado" : "estão marcados")}.").ToList();
            if (lote.Duvidosas.Count > 0)
                frases.Add($"Fica de fora o desvio de {Nomes(lote.Duvidosas.Select(Nome))}. Confira e, se for o caso, use Levar para a transição.");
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
