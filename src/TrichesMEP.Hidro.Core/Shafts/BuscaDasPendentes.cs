using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>A lista de lugares de cada origem é curta e nasce antes de o plano dizer quais as outras vão usar. Quem ficou sem proposta
    /// procura de novo, em volta do que o plano escolheu. As escolhas das outras não mudam.</summary>
    internal static class BuscaDasPendentes
    {
        /// <param name="opcoes">Recebe os lugares achados.</param>
        internal static PlanoDeTransicoes Completar(PlanoDeTransicoes plano, IReadOnlyList<LocalAnalisado> linhas,
            List<OpcaoDeTransicao> opcoes, IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes, double? peDireitoMm,
            double? declividade, double curvaMm, IProgress<double> progresso, CancellationToken cancelar, RodadaDeTransicoes rodada)
        {
            var retas = PlanejamentoDeShafts.DescidasRetas(linhas);
            var faltam = linhas.Where(l => TubosDaTransicao.DoTipo(l) && plano.Para(l) == null).ToList();
            double feito = 0;
            while (faltam.Count > 0)
            {
                var novas = AnaliseDasTransicoes.Gerar(faltam, retas, existentes, peDireitoMm, declividade, curvaMm,
                    new Faixa(progresso, feito, feito = (1 + feito) / 2), cancelar, new List<string>(), rodada, ocupadas: plano.Escolhidas);
                if (novas.Count == 0) break;
                opcoes.AddRange(novas);
                // As outras origens entram só com a opção que já têm: atender mais uma nunca as troca.
                var conjunto = PlanejamentoDeShafts.Escolher(linhas, plano.Escolhidas.Concat(novas).ToList(), cancelar);
                plano = new PlanoDeTransicoes(linhas, plano.Escolhidas.Union(conjunto.Escolhidas), Array.Empty<string>());
                // Duas podem ter achado o mesmo lugar. A que perdeu tenta outra vez, e cada volta atende pelo menos uma.
                faltam = faltam.Where(o => plano.Para(o) == null && novas.Any(n => n.Origens.Contains(o))).ToList();
            }
            return plano;
        }

        /// <summary>Por onde passam, no pavimento de índice i, os tubos das outras origens: os desvios dele e as prumadas que só o
        /// atravessam.</summary>
        internal static IReadOnlyList<RegiaoEmPlanta> TubosNoAndar(int i, IReadOnlyList<OpcaoDeTransicao> escolhidas,
            IEnumerable<LocalAnalisado> retas)
        {
            var prumadas = retas.SelectMany(r => TubosDaTransicao.NoAndar(r.Descida, i))
                .Concat(escolhidas.Where(o => o.Indice < i).SelectMany(o => TubosDaTransicao.NoAndar(o.Local.Descida, i - o.Indice - 1)))
                .Concat(escolhidas.Where(o => o.Indice > i).SelectMany(o => o.Origens).SelectMany(l => TubosDaTransicao.NoAndar(l.Descida, i)));
            var desvios = escolhidas.Where(o => o.Indice == i).SelectMany(o => o.Simulacao.Eixos);
            return prumadas.Select(t => Faixa(t.Centro, t.Centro, t.ExternoMm / 2))
                .Concat(desvios.SelectMany(e => Faixas(e.Pontos, e.Prumada.DiametroExternoDoDesvioMm / 2))).ToList();
        }

        /// <summary>O lugar de um tubo em planta, trecho a trecho.</summary>
        internal static IEnumerable<RegiaoEmPlanta> Faixas(IReadOnlyList<Ponto> eixo, double raioMm) =>
            eixo.Zip(eixo.Skip(1).DefaultIfEmpty(eixo[0]), (a, b) => Faixa(a, b, raioMm));

        private static RegiaoEmPlanta Faixa(Ponto a, Ponto b, double raioMm)
        {
            var direcao = Unitario(Vetor(a, b)) ?? new Ponto(1, 0, 0);
            var pontas = new[] { a, b };
            var (de, ate) = ContornosEmPlanta.Extensao(pontas, direcao);
            double lado = Dot(a, ContornosEmPlanta.Perpendicular(direcao));
            return ContornosEmPlanta.Retangulo(direcao, (de - raioMm, ate + raioMm), (lado - raioMm, lado + raioMm));
        }
    }

    /// <summary>O andamento de uma parte do cálculo, entre dois pontos da barra.</summary>
    internal sealed class Faixa : IProgress<double>
    {
        private readonly IProgress<double> _destino;
        private readonly double _de, _ate;
        internal Faixa(IProgress<double> destino, double de, double ate) { _destino = destino; _de = de; _ate = ate; }
        public void Report(double valor) => _destino?.Report(_de + (_ate - _de) * valor);
    }
}
