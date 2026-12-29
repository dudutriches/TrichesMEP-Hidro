using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O resultado combinado dos prédios da suíte, em predios-sorteados.txt: uma linha por aparelho e uma por proposta, depois do
    /// refino e da busca. O conferente diz se a proposta está certa. Esta lista diz se ela continua tão boa quanto era.</summary>
    internal static class ReferenciaDosPredios
    {
        private const string Arquivo = "predios-sorteados.txt";

        internal static IReadOnlyList<string> Combinado()
        {
            using var leitor = new StreamReader(typeof(ReferenciaDosPredios).Assembly.GetManifestResourceStream(Arquivo));
            return leitor.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>Grava a lista nova ao lado dos testes, para trocar a do projeto quando a mudança for desejada.</summary>
        internal static string Gravar(IEnumerable<string> linhas)
        {
            string caminho = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Arquivo);
            File.WriteAllLines(caminho, linhas);
            return caminho;
        }

        internal static IEnumerable<string> De(PredioAnalisado r)
        {
            var final = r.ComBusca ?? r.Refinado;
            var estudo = r.Busca ?? r.Estudo;
            var classes = estudo?.Classificacoes(final);
            var linhas = ConferenteDoTipo.Principais(final).Select((l, i) =>
            {
                var o = final.Plano.Para(l);
                string desvio = o == null ? "" : $" | desvia no {o.Indice + 1}º andar abaixo, " +
                    $"em {Mm(o.Simulacao.Eixos.Sum(e => e.PercursoMm))} mm, baixa {Mm(o.RebaixoMm)} mm, " +
                    $"chega em {Em(o.Local.Local.Centro)}";
                string classe = classes == null ? "" : $" | {classes[i].Rotulo}. {classes[i].Motivo}";
                return $"{l.Lugar.Nome} em {Em(l.Local.Centro)} | vence {l.Descida.Vencidos}{desvio}{classe}";
            });
            // As propostas que só valem juntas saem numa linha só.
            var propostas = estudo?.Alteracoes.Select(a => "proposta " + a.Nome) ?? Enumerable.Empty<string>();
            return linhas.Concat(propostas).Select(l => $"{r.Predio.Semente} | {l}").ToList();
        }

        private static string Em(Ponto p) => $"{Mm(p.X)};{Mm(p.Y)}";

        // O primeiro arredondamento tira o ruído da conta, que mudaria o meio milímetro.
        private static string Mm(double valor) => Math.Round(Math.Round(valor, 3), MidpointRounding.AwayFromZero).ToString("0");
    }
}
