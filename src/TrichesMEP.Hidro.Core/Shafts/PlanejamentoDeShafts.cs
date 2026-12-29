using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public sealed class PlanoDeTransicoes
    {
        internal PlanoDeTransicoes(IReadOnlyList<LocalAnalisado> origens, IEnumerable<OpcaoDeTransicao> escolhidas,
            IEnumerable<string> avisos, int diretas = 0)
        {
            Escolhidas = escolhidas.ToList().AsReadOnly();
            var faltam = origens.Where(o => Para(o) == null).ToList();
            // O resumo conta só o que falta inserir. O rebaixo é o do conjunto, com as reservas que já estão no modelo.
            var prontas = origens.Select(Para).Where(o => o?.NoModelo == true).Distinct().ToList();
            var novas = Escolhidas.Except(prontas).ToList();
            int comConflito = novas.Count(o => o.Simulacao.ComConflito);
            double comprimento = novas.Sum(o => o.PercursoMm);
            var juntos = AvisosDoPlano.Juntar(avisos);
            var impedimentos = juntos.Where(a => a.Contains(AnaliseDeShafts.PrumadaPresa)).ToList();
            var pendencias = juntos.Except(impedimentos).ToList();
            if (faltam.Count > 0)
                impedimentos.Insert(0, "Sem combinação até a saída para " + TextoDaDescida.Lista(faltam.Select(o => o.Lugar.Nome)) + ".");
            if (comConflito > 0)
                pendencias.Add($"Confira a montagem 3D em {comConflito} das reservas propostas. Veja os avisos de cada origem.");
            var aConferir = prontas.Where(o => o.Local.Trecho1.Count > 0 && o.Simulacao.ComConflito).ToList();
            if (aConferir.Count > 0)
                pendencias.Add($"Confira a montagem 3D até {TextoDaDescida.Lista(aConferir.Select(TextoDosInseridos.Codigo))}, já no modelo.");
            Impedimentos = impedimentos.AsReadOnly();
            Pendencias = impedimentos.Concat(pendencias).ToList().AsReadOnly();
            int antecipadas = novas.Count(o => o.Antecipada);
            string reservas = novas.Count == 1 ? "1 reserva de transição" : $"{novas.Count} reservas de transição";
            string antes = antecipadas == 1 ? "1 antecipada" : $"{antecipadas} antecipadas";
            int total = origens.Count + diretas - prontas.Sum(o => o.Origens.Count);
            string retas = diretas == 0 ? "" : diretas == 1 ? "1 passou a descer reta. " : $"{diretas} passaram a descer retas. ";
            string rebaixo = $"Maior rebaixo de {Numero(Escolhidas.Select(o => o.RebaixoMm).DefaultIfEmpty().Max())} mm.";
            string inseridas = prontas.Count == 0 ? "" : "Já inseridas: " + string.Join(", ", prontas.Select(o =>
                $"{TextoDaDescida.Lista(o.Origens.Select(l => l.Lugar.Nome))} em {TextoDosInseridos.Codigo(o)}")) + ". ";
            Resumo = inseridas + (total == 0
                ? prontas.Count == 0 ? "Nenhuma parada com todos os tubos para planejar." : "Nenhuma transição falta inserir. " + rebaixo :
                $"{total - faltam.Count} de {total} origens com proposta até a saída. " + retas +
                $"{reservas}, {antes}. " +
                $"Percurso em planta de {Numero(comprimento / 1000, "0.00")} m. " + rebaixo);
        }

        public IReadOnlyList<OpcaoDeTransicao> Escolhidas { get; }
        public string Resumo { get; }
        /// <summary>Todos os avisos do plano. Os impedimentos vêm primeiro.</summary>
        public IReadOnlyList<string> Pendencias { get; }
        /// <summary>O que deixa uma origem sem saída ou um pavimento sem desvio.</summary>
        public IReadOnlyList<string> Impedimentos { get; }
        public OpcaoDeTransicao Para(LocalAnalisado origem) => origem == null ? null :
            Escolhidas.FirstOrDefault(o => o.Origens.Any(l => l.Local == origem.Local && l.Descida == origem.Descida));
    }

    public static class PlanejamentoDeShafts
    {
        // Busca limitada por etapa. Evita o produto de todas as opções dos andares sem depender de um limite de tempo.
        private const int AlternativasMantidas = 96;

        internal static List<LocalAnalisado> DescidasRetas(IEnumerable<LocalAnalisado> linhas) =>
            linhas.Where(o => o != null && ClassificacaoDeShaft.Principal(o) && o.Descida?.ChegaAoFim == true)
                .Distinct().ToList();

        public static PlanoDeTransicoes Escolher(IReadOnlyList<LocalAnalisado> origens,
            IReadOnlyList<OpcaoDeTransicao> opcoes, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            var principais = origens.Where(o => o != null && ClassificacaoDeShaft.Principal(o)).Distinct().ToList();
            var alvos = principais.Where(TubosDaTransicao.DoTipo).ToList();
            var retas = DescidasRetas(principais);
            if (principais.Where(o => o.Descida != null).Select(o => o.Descida.Caminho).Distinct().Skip(1).Any() ||
                opcoes.Any(o => o.Origens.Any(l => !alvos.Contains(l))))
                throw new ArgumentException("Planeje apenas posições da mesma análise.");
            var porOrigem = opcoes.Where(o => !o.Simulacao.TemInterferenciaInterna && o.Local.Descida.ChegaAoFim &&
                o.Local.Descida.DeFora.Count == 0 && o.Simulacao.Eixos.Count == o.Local.Trecho1.Count &&
                !o.NoModelo && !retas.Any(o.AtingeVertical))
                .SelectMany(o => o.Origens.Select(l => (Origem: l, Opcao: o))).ToLookup(t => t.Origem, t => t.Opcao);
            // As que já estão no modelo entram antes de todas: as outras escolhem em volta delas, com o rebaixo delas na conta.
            var prontas = opcoes.Where(o => o.NoModelo).ToList();
            var combinacoes = new List<Combinacao> { prontas.Aggregate(new Combinacao(), (c, o) => new Combinacao(c, o)) };
            var processadas = new HashSet<LocalAnalisado>();
            var conflitos = new Dictionary<(OpcaoDeTransicao, OpcaoDeTransicao), bool>();
            bool Conflito(OpcaoDeTransicao a, OpcaoDeTransicao b)
            {
                if (!conflitos.TryGetValue((a, b), out bool houve)) conflitos[(a, b)] = houve = a.IncompativelCom(b);
                return houve;
            }
            foreach (var origem in alvos.Except(prontas.SelectMany(o => o.Origens)).OrderBy(o => porOrigem[o].Count()))
            {
                cancelar.ThrowIfCancellationRequested();
                var escolhas = porOrigem[origem].Where(o => !o.Origens.Any(processadas.Contains)).ToList();
                var proximas = new List<Combinacao>();
                foreach (var anterior in combinacoes)
                {
                    cancelar.ThrowIfCancellationRequested();
                    if (anterior.Escolhas.Any(o => o.Origens.Contains(origem))) { proximas.Add(anterior); continue; }
                    foreach (var candidata in escolhas)
                        if (!anterior.Escolhas.Any(o => candidata.Origens.Any(o.Origens.Contains) || Conflito(o, candidata)))
                            proximas.Add(new Combinacao(anterior, candidata));
                    proximas.Add(new Combinacao(anterior, null));
                }
                processadas.Add(origem);
                combinacoes = proximas.OrderBy(c => c.SemOpcao).ThenBy(c => c.Conflitos).ThenBy(c => c.Rebaixo)
                    .ThenBy(c => c.Alertas).ThenBy(c => c.Percurso).ThenBy(c => c.Escolhas.Count)
                    .ThenBy(c => c.Antecipadas).Take(AlternativasMantidas).ToList();
            }
            cancelar.ThrowIfCancellationRequested();
            return new PlanoDeTransicoes(alvos, combinacoes[0].Escolhas, Array.Empty<string>());
        }

        private sealed class Combinacao
        {
            internal readonly List<OpcaoDeTransicao> Escolhas = new List<OpcaoDeTransicao>();
            internal readonly int SemOpcao, Conflitos, Alertas, Antecipadas;
            internal readonly double Rebaixo, Percurso;

            internal Combinacao() { }
            internal Combinacao(Combinacao anterior, OpcaoDeTransicao opcao)
            {
                Escolhas.AddRange(anterior.Escolhas);
                SemOpcao = anterior.SemOpcao + (opcao == null ? 1 : 0);
                Conflitos = anterior.Conflitos + (opcao?.Simulacao.ComConflito == true ? 1 : 0);
                Rebaixo = Math.Max(anterior.Rebaixo, opcao?.RebaixoMm ?? 0);
                Alertas = anterior.Alertas + (opcao?.Alertas ?? 0);
                Percurso = anterior.Percurso + (opcao?.PercursoMm ?? 0);
                Antecipadas = anterior.Antecipadas + (opcao?.Antecipada == true ? 1 : 0);
                if (opcao != null) Escolhas.Add(opcao);
            }
        }
    }
}
