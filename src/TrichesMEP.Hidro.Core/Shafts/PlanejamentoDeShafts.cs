using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    public sealed class PlanoDeTransicoes
    {
        /// <param name="linhas">As do tipo. O plano separa as origens que atende.</param>
        internal PlanoDeTransicoes(IEnumerable<LocalAnalisado> linhas, IEnumerable<OpcaoDeTransicao> escolhidas,
            IEnumerable<string> avisos, int diretas = 0,
            IReadOnlyDictionary<(LocalAnalisado, int), (string Andar, string Causa)> causas = null, bool inicial = false)
        {
            _inicial = inicial;
            _avisos = avisos.ToList();
            _diretas = diretas;
            Causas = causas ?? new Dictionary<(LocalAnalisado, int), (string, string)>();
            Escolhidas = escolhidas.ToList().AsReadOnly();
            var principais = linhas.ToList();
            var origens = principais.Where(TubosDaTransicao.DoTipo).ToList();
            _faltam = origens.Where(o => Para(o) == null).ToList();
            // O resumo conta só o que falta inserir. O rebaixo é o do conjunto, com as reservas que já estão no modelo.
            var prontas = origens.Select(Para).Where(o => o?.NoModelo == true).Distinct().ToList();
            var novas = Escolhidas.Except(prontas).ToList();
            // A recusa do andar inteiro sai uma vez: na frase da origem que ficou sem proposta ou, sem ela, sozinha.
            var ditas = new HashSet<string>(_faltam.SelectMany(DosAndares).Select(c => $"{c.Andar} · {c.Causa}"));
            var gerais = AvisosDoPlano.Juntar(_avisos.Where(a => !ditas.Contains(a)), principais);
            _cruzamentos = CruzamentoNoPlano.De(principais, Escolhidas);
            Impedimentos = SemSaida(principais).Concat(_cruzamentos.Select(c => c.Frase)).Concat(gerais.Where(a => a.Contains(AnaliseDeShafts.PrumadaPresa))).ToList().AsReadOnly();
            Pendencias = Impedimentos.Union(gerais).Concat(AConferir(novas, prontas)).ToList().AsReadOnly();
            Resumo = Resumir(origens.Count + diretas - prontas.Sum(o => o.Origens.Count), diretas, novas, prontas);
        }

        /// <summary>O plano depois que reservas entraram no modelo. Refinar passa a pedir outra análise: o que falta conferir fica em cada
        /// lugar.</summary>
        /// <param name="linhas">As de agora: a que entrou no modelo é outro objeto, do mesmo lugar.</param>
        /// <param name="perdidas">As origens que ficaram sem a proposta, o andar em que ela estava e por quê.</param>
        internal PlanoDeTransicoes Com(IReadOnlyList<LocalAnalisado> linhas, IEnumerable<OpcaoDeTransicao> escolhidas,
            IEnumerable<(LocalAnalisado Origem, int Indice, string Causa)> perdidas, IEnumerable<string> avisos)
        {
            LocalAnalisado Linha(LocalAnalisado origem) => linhas.FirstOrDefault(l => l.Lugar == origem.Lugar) ?? origem;
            var causas = new Dictionary<(LocalAnalisado, int), (string, string)>();
            foreach (var causa in Causas) causas[(Linha(causa.Key.Item1), causa.Key.Item2)] = causa.Value;
            foreach (var (origem, indice, causa) in perdidas)
                causas[(Linha(origem), indice)] = (origem.Descida.Caminho.Pavimentos[indice].Nome, causa);
            return new PlanoDeTransicoes(linhas, escolhidas,
                _avisos.Where(a => a != RefinamentoDeShafts.PontosAConferir).Concat(avisos), _diretas, causas);
        }

        private IEnumerable<string> SemSaida(IEnumerable<LocalAnalisado> principais)
        {
            foreach (var g in _faltam.GroupBy(CausaDe, o => o.Lugar.Nome))
                yield return $"Sem combinação até a saída para {TextoDaDescida.Lista(g)}.{(g.Key.Length == 0 ? "" : " " + g.Key)}";
            var fora = principais.Where(TubosDaTransicao.ForaDoPlano).Select(o => o.Lugar.Nome).ToList();
            if (fora.Count > 0)
                yield return (fora.Count == 1 ? "1 origem ficou" : $"{fora.Count} origens ficaram") + " fora do plano por ter tubo de " +
                    $"fora do shaft: {TextoDaDescida.Lista(fora)}. Aumente o shaft no tipo e analise de novo.";
        }

        private IEnumerable<string> AConferir(IEnumerable<OpcaoDeTransicao> novas, IEnumerable<OpcaoDeTransicao> prontas)
        {
            if (_inicial && novas.Any())
                yield return "Plano inicial. Use Refinar soluções para conferir as reservas, as bolsas e as curvas antes de inserir.";
            int comConflito = novas.Count(o => o.Simulacao.ComConflito);
            if (comConflito > 0)
                yield return $"Confira a montagem 3D em {comConflito} das reservas propostas. Veja os avisos de cada origem.";
            var inseridas = prontas.Where(o => !o.SemRota && o.Simulacao.ComConflito && !o.Simulacao.TemInterferenciaInterna).ToList();
            if (inseridas.Count > 0)
                yield return $"Confira a montagem 3D até {TextoDaDescida.Lista(inseridas.Select(TextoDosInseridos.Codigo))}, já no modelo.";
            int passam = Escolhidas.Count(o => NoCaminho(o).Count > 0);
            if (passam > 0)
                yield return $"{(passam == 1 ? "1 desvio passa" : $"{passam} desvios passam")} pelo lugar do pluvial ou da ventilação. " +
                    (_inicial ? "Use Refinar soluções para ver quais tubos." : "Veja quais tubos em cada sugestão.");
        }

        private string Resumir(int total, int diretas, IReadOnlyList<OpcaoDeTransicao> novas, IReadOnlyList<OpcaoDeTransicao> prontas)
        {
            string rebaixo = $"Maior rebaixo de {Numero(Escolhidas.Select(o => o.RebaixoMm).DefaultIfEmpty().Max())} mm.";
            string inseridas = prontas.Count == 0 ? "" : "Já inseridas: " + string.Join(", ", prontas.Select(o =>
                $"{TextoDaDescida.Lista(o.Origens.Select(l => l.Lugar.Nome))} em {TextoDosInseridos.Codigo(o)}")) + ". ";
            if (total == 0)
                return prontas.Count == 0 ? "Nenhuma parada com todos os tubos para planejar."
                    : inseridas + "Nenhuma transição falta inserir. " + rebaixo;
            int antecipadas = novas.Count(o => o.Antecipada);
            string retas = diretas == 0 ? "" : diretas == 1 ? "1 passou a descer reta. " : $"{diretas} passaram a descer retas. ";
            return $"{inseridas}{total - _faltam.Count} de {total} origens com proposta até a saída{SoComRota(novas)} {retas}" +
                (novas.Count == 1 ? "1 reserva de transição, " : $"{novas.Count} reservas de transição, ") +
                (antecipadas == 1 ? "1 antecipada. " : $"{antecipadas} antecipadas. ") +
                $"Percurso em planta de {Numero(novas.Sum(o => o.PercursoMm) / 1000, "0.00")} m. {rebaixo}";
        }

        public IReadOnlyList<OpcaoDeTransicao> Escolhidas { get; }
        public string Resumo { get; }
        /// <summary>Todos os avisos do plano. Os impedimentos vêm primeiro.</summary>
        public IReadOnlyList<string> Pendencias { get; }
        /// <summary>O que deixa uma origem sem saída ou um pavimento sem desvio, e os tubos no mesmo lugar.</summary>
        public IReadOnlyList<string> Impedimentos { get; }
        private readonly bool _inicial;
        private readonly IReadOnlyList<string> _avisos;
        private readonly int _diretas;
        private readonly IReadOnlyList<LocalAnalisado> _faltam;
        private readonly IReadOnlyList<CruzamentoNoPlano> _cruzamentos;

        /// <summary>O estudo só traça esgoto, gordura e serviço. Os outros tubos do desvio só têm o lugar guardado no shaft novo.</summary>
        private static string SoComRota(IEnumerable<OpcaoDeTransicao> novas)
        {
            var sem = novas.SelectMany(o => o.Prumadas).Where(p => !p.TemRota).Select(p => p.Rede).Distinct().ToList();
            if (sem.Count == 0) return ".";
            return " para esgoto, gordura e serviço. " + (sem.Count > 1 ? "O pluvial e a ventilação ainda precisam"
                : sem[0] == RedeDaPrumada.Pluvial ? "O pluvial ainda precisa" : "A ventilação ainda precisa") + " de rota até o shaft novo.";
        }

        /// <summary>De quem é a prumada por onde a proposta passa, quando essa origem ficou sem proposta. Nulo sem nenhuma.</summary>
        public string AvisoDaPendente(OpcaoDeTransicao opcao)
        {
            var donas = _faltam.Where(f => f.Descida.Vencidos > opcao.Indice && opcao.AtingeVertical(f)).Select(f => f.Lugar.Nome).ToList();
            string codigo = opcao.NoModelo ? TextoDosInseridos.Codigo(opcao) : null;
            return donas.Count == 0 ? null : $"{codigo ?? "A proposta"} ocupa o lugar da prumada de {TextoDaDescida.Lista(donas)}, que " +
                (donas.Count == 1 ? "ficou sem proposta. Resolva essa origem" : "ficaram sem proposta. Resolva essas origens") +
                (codigo == null ? " antes de inserir." : $" ou mude {codigo} de lugar.");
        }

        /// <summary>O pluvial e a ventilação, do próprio shaft e dos outros desvios do andar, por cujo lugar este passa em planta. As
        /// descidas retas e as que passam a caminho de outro andar o plano já evita.</summary>
        public IReadOnlyList<TuboNoCaminho> NoCaminho(OpcaoDeTransicao opcao) => opcao.Simulacao.NoCaminho
            .Concat(Escolhidas.Where(o => o != opcao && o.Indice == opcao.Indice).SelectMany(o => TuboNoCaminho.De(
                opcao.Simulacao.Eixos, o.Prumadas, o.Local.Descida.Tubos, AlteracaoDeShafts.Nomes(o)))).ToList().AsReadOnly();

        /// <summary>O que o conjunto dos desvios acrescenta aos fatos de cada lugar.</summary>
        internal IEnumerable<FatoDoShaft> Fatos(LocalAnalisado linha)
        {
            foreach (var cruzamento in _cruzamentos.SelectMany(c => c.Fatos(linha))) yield return cruzamento;
            if (!(Para(linha) is OpcaoDeTransicao opcao)) yield break;
            if (TuboNoCaminho.Aviso(NoCaminho(opcao)) is string caminho) yield return new FatoDoShaft(MotivoDoFato.TuboNoCaminho, caminho);
            if (AvisoDaPendente(opcao) is string pendente) yield return new FatoDoShaft(MotivoDoFato.PrumadaPendente, pendente);
        }

        /// <summary>Quais são esses tubos e o que fazer. Nulo sem nenhum e no plano inicial, que só dá a contagem.</summary>
        public string AvisoDoCaminho(OpcaoDeTransicao opcao) => _inicial ? null : TuboNoCaminho.Aviso(NoCaminho(opcao));

        internal IReadOnlyDictionary<(LocalAnalisado, int), (string Andar, string Causa)> Causas { get; }
        /// <summary>De cada andar por que a origem poderia sair, de cima para baixo. Vazia quando nada foi registrado.</summary>
        internal string CausaDe(LocalAnalisado origem) => string.Join(" ", DosAndares(origem).GroupBy(c => c.Causa, c => c.Andar)
            .Select(g => $"{TextoDaDescida.Lista(g)} · {g.Key}"));
        private IEnumerable<(string Andar, string Causa)> DosAndares(LocalAnalisado origem) =>
            Enumerable.Range(0, origem.Descida?.Vencidos ?? 0).Where(i => Causas.ContainsKey((origem, i))).Select(i => Causas[(origem, i)]);
        /// <summary>Há desvio até um lugar que serve junto dos outros.</summary>
        internal bool Atende(LocalAnalisado origem) => Para(origem) is OpcaoDeTransicao o && !o.SemRota;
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
            // A reserva do modelo não sai do lugar, mesmo sem rota que sirva: a origem dela só escolhe a rota, e o lugar, a descida e a
            // prumada dela valem para todas as outras.
            var fixas = opcoes.Where(o => o.SemRota).ToList();
            var jaProntas = new HashSet<LocalAnalisado>(opcoes.Where(o => o.NoModelo).SelectMany(o => o.Origens));
            bool Serve(OpcaoDeTransicao o) => o.Simulacao.Monta(o.Local) && !retas.Any(o.AtingeVertical) &&
                (o.NoModelo || o.Local.Descida.ChegaAoFim && o.Local.Descida.DeFora.Count == 0 && !o.Origens.Any(jaProntas.Contains)) &&
                !fixas.Any(f => f.Origens[0] != o.Origens[0] && o.IncompativelCom(f));
            var porOrigem = opcoes.Where(o => o.SemRota || Serve(o))
                .SelectMany(o => o.Origens.Select(l => (Origem: l, Opcao: o))).ToLookup(t => t.Origem, t => t.Opcao);
            var combinacoes = new List<Combinacao> { new Combinacao() };
            var processadas = new HashSet<LocalAnalisado>();
            var conflitos = new Dictionary<(OpcaoDeTransicao, OpcaoDeTransicao), bool>();
            bool Conflito(OpcaoDeTransicao a, OpcaoDeTransicao b)
            {
                if (a.SemRota || b.SemRota) return false; // Serve já conferiu
                if (!conflitos.TryGetValue((a, b), out bool houve)) conflitos[(a, b)] = houve = a.IncompativelCom(b);
                return houve;
            }
            foreach (var origem in alvos.OrderBy(o => !jaProntas.Contains(o)).ThenBy(o => porOrigem[o].Count()))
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
                    if (!escolhas.Any(o => o.SemRota)) proximas.Add(new Combinacao(anterior, null));
                }
                processadas.Add(origem);
                combinacoes = proximas.OrderBy(c => c.Ordem).Take(AlternativasMantidas).ToList();
            }
            var todas = porOrigem.SelectMany(g => g).Distinct().ToList();
            var escolhida = Trocar(combinacoes[0], todas, Conflito, cancelar);
            // shortcut: só com reserva inserida, para não mudar os planos já medidos. Vale para todos quando eles forem medidos de novo.
            if (jaProntas.Count > 0) escolhida = Ceder(escolhida, porOrigem, Conflito, cancelar);
            return new PlanoDeTransicoes(principais, escolhida.Escolhas, Array.Empty<string>());
        }

        /// <summary>A busca limitada pode descartar cedo a escolha que o conjunto pediria no fim. Troca uma de cada vez, só quando a
        /// ordem do plano melhora, e por isso termina.</summary>
        private static Combinacao Trocar(Combinacao melhor, IReadOnlyList<OpcaoDeTransicao> candidatas,
            Func<OpcaoDeTransicao, OpcaoDeTransicao, bool> conflito, CancellationToken cancelar)
        {
            for (bool trocou = true; trocou;)
            {
                trocou = false;
                foreach (var candidata in candidatas)
                {
                    cancelar.ThrowIfCancellationRequested();
                    if (melhor.Escolhas.Contains(candidata)) continue;
                    var ficam = melhor.Escolhas.Where(o => !candidata.Origens.Any(o.Origens.Contains)).ToList();
                    if (ficam.Any(o => conflito(o, candidata))) continue;
                    var nova = Combinacao.De(ficam.Append(candidata), melhor.Origens);
                    if (nova.Ordem.CompareTo(melhor.Ordem) >= 0) continue;
                    melhor = nova;
                    trocou = true;
                }
            }
            return melhor;
        }

        /// <summary>Aceitar uma proposta não pode custar a de outra origem só porque a busca é limitada. Quem ficou sem proposta entra, e
        /// quem o bloqueava procura outro lugar. Só vale se o plano atende mais origens, e por isso termina.</summary>
        private static Combinacao Ceder(Combinacao melhor, ILookup<LocalAnalisado, OpcaoDeTransicao> porOrigem,
            Func<OpcaoDeTransicao, OpcaoDeTransicao, bool> conflito, CancellationToken cancelar)
        {
            for (bool cedeu = true; cedeu && melhor.SemOpcao > 0;)
            {
                cedeu = false;
                var atual = melhor;
                foreach (var candidata in porOrigem.Where(g => !atual.Atende(g.Key)).SelectMany(g => g).Distinct())
                {
                    cancelar.ThrowIfCancellationRequested();
                    var saem = atual.Escolhas.Where(o => candidata.Origens.Any(o.Origens.Contains) || conflito(o, candidata)).ToList();
                    var nova = Combinacao.De(atual.Escolhas.Except(saem).Append(candidata), atual.Origens);
                    foreach (var origem in saem.SelectMany(o => o.Origens))
                    {
                        if (nova.Atende(origem)) continue;
                        nova = porOrigem[origem].Where(o => !nova.Escolhas.Any(e => o.Origens.Any(e.Origens.Contains) || conflito(e, o)))
                            .Select(o => Combinacao.De(nova.Escolhas.Append(o), atual.Origens)).OrderBy(c => c.Ordem).FirstOrDefault() ?? nova;
                    }
                    if (nova.SemOpcao >= atual.SemOpcao || nova.Ordem.CompareTo(melhor.Ordem) >= 0) continue;
                    melhor = nova;
                    cedeu = true;
                }
            }
            return melhor;
        }

        private sealed class Combinacao
        {
            internal readonly List<OpcaoDeTransicao> Escolhas = new List<OpcaoDeTransicao>();
            internal readonly int SemOpcao, Conflitos, Alertas, Rebaixadas, Antecipadas;
            internal readonly double Rebaixo, Percurso;

            /// <summary>A ordem do plano, do que pesa mais ao que pesa menos. O maior rebaixo conta de 10 em 10 mm: poucos milímetros não
            /// valem um aviso a mais. O forro que serve fica como está, mesmo quando outra reserva já baixa o dela. Depois disso a
            /// prumada segue reta enquanto pode, e percurso menor não antecipa o desvio. Antes de tudo vem o que já está no
            /// modelo: uma proposta nova não tira a rota dele.</summary>
            internal (int, int, int, double, int, int, int, double, int) Ordem => (NoModeloSemRota, SemOpcao, Conflitos,
                Math.Ceiling(Medida.SemRuido(Rebaixo) / 10), Alertas, Rebaixadas, Antecipadas, Medida.SemRuido(Percurso), Escolhas.Count);
            internal int Origens => SemOpcao + Escolhas.Where(o => !o.SemRota).Sum(o => o.Origens.Count);
            private int NoModeloSemRota => Escolhas.Count(o => o.SemRota);
            internal bool Atende(LocalAnalisado origem) => Escolhas.Any(o => !o.SemRota && o.Origens.Contains(origem));

            internal static Combinacao De(IEnumerable<OpcaoDeTransicao> escolhas, int origens)
            {
                var conjunto = escolhas.Aggregate(new Combinacao(), (c, o) => new Combinacao(c, o));
                while (conjunto.Origens < origens) conjunto = new Combinacao(conjunto, null);
                return conjunto;
            }

            internal Combinacao() { }
            internal Combinacao(Combinacao anterior, OpcaoDeTransicao opcao)
            {
                Escolhas.AddRange(anterior.Escolhas);
                SemOpcao = anterior.SemOpcao + (opcao == null ? 1 : opcao.SemRota ? opcao.Origens.Count : 0);
                Conflitos = anterior.Conflitos + (opcao?.Simulacao.ComConflito == true ? 1 : 0);
                Rebaixo = Math.Max(anterior.Rebaixo, opcao?.RebaixoMm ?? 0);
                Alertas = anterior.Alertas + (opcao?.Alertas ?? 0);
                Rebaixadas = anterior.Rebaixadas + (opcao?.RebaixoMm > 0 ? 1 : 0);
                Percurso = anterior.Percurso + (opcao?.PercursoMm ?? 0);
                Antecipadas = anterior.Antecipadas + (opcao?.Antecipada == true ? 1 : 0);
                if (opcao != null) Escolhas.Add(opcao);
            }
        }
    }
}
