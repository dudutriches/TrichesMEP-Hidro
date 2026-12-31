using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>A lista de lugares e de rotas de cada origem é curta e nasce antes de o plano dizer quais as outras vão usar. Quem ficou sem
    /// proposta procura de novo, em volta do que o plano escolheu.</summary>
    internal sealed class BuscaDasPendentes
    {
        private const int RotasTentadas = 3;
        private readonly List<LocalAnalisado> _linhas, _retas;
        private readonly List<OpcaoDeTransicao> _opcoes;
        private readonly ReservasProntas _prontas;
        private readonly Func<IReadOnlyList<LocalAnalisado>, IReadOnlyList<OpcaoDeTransicao>, IProgress<double>, List<OpcaoDeTransicao>> _propor;
        private readonly IProgress<double> _progresso;
        private readonly CancellationToken _cancelar;
        private double _feito;

        /// <param name="opcoes">Recebe os lugares e as rotas achados.</param>
        /// <param name="propor">Os lugares novos para estas origens em volta destas opções. A reserva do modelo só procura outra rota.</param>
        internal BuscaDasPendentes(List<LocalAnalisado> linhas, List<OpcaoDeTransicao> opcoes, ReservasProntas prontas,
            Func<IReadOnlyList<LocalAnalisado>, IReadOnlyList<OpcaoDeTransicao>, IProgress<double>, List<OpcaoDeTransicao>> propor,
            IProgress<double> progresso, CancellationToken cancelar)
        {
            _linhas = linhas;
            _retas = PlanejamentoDeShafts.DescidasRetas(linhas);
            (_opcoes, _prontas, _propor, _progresso, _cancelar) = (opcoes, prontas, propor, progresso, cancelar);
        }

        internal PlanoDeTransicoes Completar(PlanoDeTransicoes plano)
        {
            plano = Preencher(plano, Pendentes(plano));
            // A ordem das escolhas pode fechar a passagem de quem só tinha uma. Ela passa, e quem estava no caminho dá a volta.
            foreach (var origem in Pendentes(plano)) plano = DarPassagem(plano, origem);
            return plano;
        }

        private PlanoDeTransicoes Preencher(PlanoDeTransicoes plano, List<LocalAnalisado> faltam)
        {
            while (faltam.Count > 0)
            {
                var novas = EmVolta(plano, faltam);
                if (novas.Count == 0) break;
                // As outras origens entram só com a opção que já têm: atender mais uma nunca as troca.
                var conjunto = Escolher(plano.Escolhidas.Concat(novas)).Escolhidas;
                plano = new PlanoDeTransicoes(_linhas, plano.Escolhidas.Where(conjunto.Contains).Union(conjunto), Array.Empty<string>());
                // Duas podem ter achado o mesmo lugar. A que perdeu tenta outra vez, e cada volta atende pelo menos uma.
                faltam = Pendentes(plano).Where(o => novas.Any(n => n.Origens.Contains(o))).ToList();
            }
            return plano;
        }

        private List<LocalAnalisado> Pendentes(PlanoDeTransicoes plano) =>
            _linhas.Where(l => TubosDaTransicao.DoTipo(l) && !plano.Atende(l)).ToList();

        private PlanoDeTransicoes Escolher(IEnumerable<OpcaoDeTransicao> opcoes) =>
            PlanejamentoDeShafts.Escolher(_linhas, opcoes.Concat(_prontas.SemRota).Distinct().ToList(), _cancelar);

        private List<OpcaoDeTransicao> EmVolta(PlanoDeTransicoes plano, IReadOnlyList<LocalAnalisado> origens)
        {
            var novas = plano.Escolhidas.Where(o => o.SemRota && o.Origens.Any(origens.Contains))
                .Select(o => _prontas.EmVolta(o, plano.Escolhidas.Where(e => e != o).ToList(), _retas, _cancelar)).Where(o => o != null).ToList();
            var semLugar = origens.Where(o => plano.Para(o) == null).ToList();
            if (semLugar.Count > 0)
                novas.AddRange(_propor(semLugar, plano.Escolhidas, new Faixa(_progresso, _feito, _feito = (1 + _feito) / 2)));
            _opcoes.AddRange(novas);
            return novas;
        }

        private PlanoDeTransicoes DarPassagem(PlanoDeTransicoes plano, LocalAnalisado origem)
        {
            if (plano.Atende(origem)) return plano;
            foreach (var rota in _opcoes.Where(o => !o.SemRota && o.Origens.Contains(origem) && o.Simulacao.Monta(o.Local)).Take(RotasTentadas).ToList())
            {
                _cancelar.ThrowIfCancellationRequested();
                var saem = plano.Escolhidas.Where(o => o.Origens.Any(rota.Origens.Contains) || o.IncompativelCom(rota)).ToList();
                var semEles = Escolher(plano.Escolhidas.Except(saem).Append(rota));
                if (!semEles.Atende(origem)) continue; // bate no que não muda
                var novo = Preencher(semEles, saem.SelectMany(o => o.Origens).Where(o => !semEles.Atende(o)).ToList());
                if (Pendentes(novo).Count < Pendentes(plano).Count && PreservaMontagens(plano, novo, saem)) return novo;
            }
            return plano;
        }

        // Só as reservas deslocadas pagam pela prova de montagem. Basta a primeira solução comercial compatível.
        private bool PreservaMontagens(PlanoDeTransicoes antes, PlanoDeTransicoes depois, List<OpcaoDeTransicao> saem)
        {
            bool Monta(OpcaoDeTransicao opcao, PlanoDeTransicoes plano) => opcao != null && !opcao.SemRota &&
                _prontas.AdmiteMontagem(opcao, candidata => !_retas.Any(candidata.AtingeVertical) &&
                    !plano.Escolhidas.Any(o => o != opcao && candidata.IncompativelCom(o)), _cancelar);

            foreach (var anterior in saem)
            {
                if (anterior.SemRota || depois.Escolhidas.Contains(anterior)) continue;
                if (anterior.Origens.Select(depois.Para).Distinct().Any(o => !Monta(o, depois)) && Monta(anterior, antes))
                    return false;
            }
            return true;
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
