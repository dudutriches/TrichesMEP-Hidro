using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Os avisos de cada pavimento, "Tipo 2 · texto", numa frase por assunto.</summary>
    internal static class AvisosDoPlano
    {
        private const string Entre = " · ";

        /// <param name="linhas">Do caminho delas vem a ordem dos pavimentos, de cima para baixo.</param>
        internal static List<string> Juntar(IEnumerable<string> avisos, IEnumerable<LocalAnalisado> linhas)
        {
            var andares = linhas.FirstOrDefault(l => l.Descida != null)?.Descida.Caminho.Pavimentos.Select(p => p.Nome).ToList()
                ?? new List<string>();
            return avisos.Distinct().Select(Separar).GroupBy(a => a.Assunto)
                .Select(g => Frase(g.OrderBy(a => andares.IndexOf(a.Pavimento)).ToList())).ToList();
        }

        // O assunto é o texto sem o que muda de um pavimento para outro.
        private static (string Assunto, string Texto, string Pavimento, string Muda) Separar(string aviso)
        {
            int corte = aviso.IndexOf(Entre, StringComparison.Ordinal);
            if (corte < 0) return (aviso, aviso, null, "");
            string texto = aviso.Substring(corte + Entre.Length);
            string muda = PendenciasDaAnalise.ContaENomes.Match(texto).Value;
            return (Entre + (muda == "" ? texto : texto.Replace(muda, "")), texto, aviso.Substring(0, corte), muda);
        }

        private static string Frase(IReadOnlyList<(string Assunto, string Texto, string Pavimento, string Muda)> iguais)
        {
            var (_, texto, pavimento, muda) = iguais[0];
            if (pavimento == null) return texto;
            return iguais.All(a => a.Muda == muda)
                ? TextoDaDescida.Lista(iguais.Select(a => a.Pavimento)) + Entre + texto
                : texto.Replace(muda, TextoDaDescida.Lista(iguais.Select(a => $"{a.Muda} em {a.Pavimento}")));
        }
    }
}
