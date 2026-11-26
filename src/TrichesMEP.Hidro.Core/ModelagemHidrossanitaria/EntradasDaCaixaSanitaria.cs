using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static partial class PlanejadorSanitario
    {
        private sealed class Ligacao
        {
            public PecaSanitaria Fonte, Caixa;
            public EntradaCaixaSanitaria Entrada;
            public TrechoSanitario[] Trechos;
            public int Curvas;
            public double Extensao;
        }

        private static IReadOnlyList<Ligacao> LigarEntradas(IReadOnlyList<PecaSanitaria> pecas)
        {
            var caixas = pecas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada).ToArray();
            var reservadas = new Dictionary<int, EntradaCaixaSanitaria>();
            foreach (var caixa in caixas)
            foreach (var entrada in caixa.Entradas)
            {
                var fontes = (entrada.FontesLigadas ?? Array.Empty<int>()).Distinct().ToArray();
                if (fontes.Length > 1)
                    throw new ArgumentException($"Caixa {caixa.Id}: a mesma entrada recebe as peças {string.Join(", ", fontes)}. " +
                        "Preserve o coletor a montante. O estudo de ramais individuais não pode reproduzir essa ligação compartilhada.");
                if (fontes.Length == 0) continue;
                int id = fontes[0];
                if (!pecas.Any(p => p.Id == id && (p.Tipo == TipoPecaSanitaria.Lavatorio || PrecisaDeCaixa(p,caixas))))
                    throw new ArgumentException($"Caixa {caixa.Id}: a entrada ocupada pela peça {id} requer esse aparelho selecionado e compatível.");
                if (reservadas.ContainsKey(id))
                    throw new ArgumentException($"Peça {id}: o traçado existente aponta para mais de uma entrada de caixa.");
                reservadas.Add(id, entrada);
            }
            // Uma entrada ocupada do executivo fixa a ligação. Para bocas livres, um lavatório
            // com fecho próprio comprovado pode seguir para o coletor sem uma segunda caixa.
            var aparelhos = pecas.Where(p => reservadas.ContainsKey(p.Id) || PrecisaDeCaixa(p,caixas)).ToArray();
            var candidatas = new Dictionary<PecaSanitaria, List<Ligacao>>();
            foreach (var p in aparelhos)
            {
                reservadas.TryGetValue(p.Id, out var entradaExistente);
                var opcoes = new List<Ligacao>();
                int dn = Diametro(p);
                foreach (var caixa in caixas)
                foreach (var entrada in caixa.Entradas)
                {
                    if (entradaExistente != null ? entrada != entradaExistente : (entrada.FontesLigadas?.Count ?? 0) != 0) continue;
                    if (entrada.DnMm + TracadoRamal.ToleranciaDeDnMm < dn) continue;
                    if (!MesmaUnidade(p,caixa)) continue;
                    var caminho = LigacaoCaixaSanitaria.Calcular(p, entrada, dn);
                    if (caminho == null) continue;
                    var trechos = Enumerable.Range(1, caminho.Count - 1).Select(i =>
                        new TrechoSanitario(caminho[i - 1], caminho[i], dn, Carga(p), TipoTrechoSanitario.Esgoto, p.Id)).ToArray();
                    if (InterferenciaSanitaria.TemChoque(trechos)) continue;
                    opcoes.Add(new Ligacao
                    {
                        Fonte = p, Caixa = caixa, Entrada = entrada, Trechos = trechos,
                        Curvas = TopologiaConexoesSanitarias.Analisar(trechos).Nos.Count(n => n.Tipo == TipoConexaoSanitaria.Joelho),
                        Extensao = trechos.Sum(t => Comprimento(t.InicioMm, t.FimMm))
                    });
                }
                candidatas[p] = opcoes.OrderBy(l => l.Curvas).ThenBy(l => l.Extensao).ThenBy(l => l.Entrada.PontoMm.X)
                    .ThenBy(l => l.Entrada.PontoMm.Y).ThenBy(l => l.Entrada.PontoMm.Z).ThenBy(l => l.Caixa.Id).ToList();
            }

            // Faixas de UHC do corpo e da saída, limitadas a 15 UHC por caixa.
            var capacidades = caixas.ToDictionary(c => c, c => new[] { 3, 6, 10, 15 }
                .Where(carga => DnRamal(carga, 40) <= c.DnMm + TracadoRamal.ToleranciaDeDnMm &&
                    (!c.DiametroCorpoMm.HasValue || c.DiametroCorpoMm.Value + 1e-7 >= CorpoMinimo(carga)))
                .DefaultIfEmpty(0).Max());
            var choques = new Dictionary<(Ligacao, Ligacao), bool>();
            bool Compativeis(Ligacao a, Ligacao b)
            {
                if (!choques.TryGetValue((a, b), out bool choque) && !choques.TryGetValue((b, a), out choque))
                    choques[(a, b)] = choque = InterferenciaSanitaria.TemChoque(a.Trechos.Concat(b.Trechos).ToArray(), a.Trechos.Length);
                return !choque;
            }
            bool Resolver(IEnumerable<PecaSanitaria> fontes, out List<Ligacao> resultado)
            {
                var previstas = fontes.OrderBy(p => candidatas[p].Count).ThenBy(p => p.SaidaMm.X)
                    .ThenBy(p => p.SaidaMm.Y).ThenBy(p => p.SaidaMm.Z).ThenBy(p => p.Id).ToArray();
                var selecionadas = new List<Ligacao>();
                var ocupadas = new HashSet<EntradaCaixaSanitaria>();
                var cargas = caixas.ToDictionary(c => c, Carga);
                bool Disponivel(Ligacao l)
                {
                    if (ocupadas.Contains(l.Entrada)) return false;
                    double carga = cargas[l.Caixa] + Carga(l.Fonte);
                    return carga <= capacidades[l.Caixa] && selecionadas.All(outra => Compativeis(l, outra));
                }
                List<Ligacao> melhor = null;
                var menorCusto = (Curvas: int.MaxValue, Extensao: double.PositiveInfinity);
                void Buscar(int i, int curvas, double extensao)
                {
                    if (i == previstas.Length)
                    {
                        if ((curvas, extensao).CompareTo(menorCusto) < 0)
                        {
                            melhor = new List<Ligacao>(selecionadas);
                            menorCusto = (curvas, extensao);
                        }
                        return;
                    }
                    // Atender primeiro a fonte que agora dispõe de menos bocas, inclusive
                    // quando uma ligação já escolhida bloqueia a passagem das vizinhas.
                    int proxima = i;
                    List<Ligacao> opcoes = null;
                    int minimoCurvas = curvas;
                    double minimoExtensao = extensao;
                    for (int j = i; j < previstas.Length; j++)
                    {
                        var alternativas = candidatas[previstas[j]].Where(Disponivel).ToList();
                        if (alternativas.Count == 0) return;
                        // Mesmo que cada aparelho recebesse sua primeira escolha, esta combinação
                        // não poderia ser mais barata. Não é necessário ensaiar suas permutações.
                        minimoCurvas += alternativas[0].Curvas;
                        minimoExtensao += alternativas[0].Extensao;
                        if (opcoes != null && alternativas.Count >= opcoes.Count) continue;
                        proxima = j;
                        opcoes = alternativas;
                    }
                    if ((minimoCurvas, minimoExtensao).CompareTo(menorCusto) >= 0) return;
                    (previstas[i], previstas[proxima]) = (previstas[proxima], previstas[i]);
                    foreach (var l in opcoes)
                    {
                        ocupadas.Add(l.Entrada);
                        selecionadas.Add(l);
                        double antes = cargas[l.Caixa];
                        cargas[l.Caixa] = antes + Carga(l.Fonte);
                        Buscar(i + 1, curvas + l.Curvas, extensao + l.Extensao);
                        cargas[l.Caixa] = antes;
                        selecionadas.RemoveAt(selecionadas.Count - 1);
                        ocupadas.Remove(l.Entrada);
                        if ((minimoCurvas, minimoExtensao).CompareTo(menorCusto) >= 0) break;
                    }
                    (previstas[i], previstas[proxima]) = (previstas[proxima], previstas[i]);
                }
                if (previstas.Sum(Carga) <= caixas.Sum(c => Math.Max(0, capacidades[c] - cargas[c])) &&
                    previstas.Length <= previstas.SelectMany(p => candidatas[p]).Select(l => l.Entrada).Distinct().Count())
                    Buscar(0, 0, 0);
                resultado = melhor;
                return melhor != null;
            }
            if (!Resolver(aparelhos, out var ligacoes))
            {
                var ids = aparelhos.Where(p => candidatas[p].Count == 0).Select(p => p.Id).ToArray();
                string fontes = string.Join(", ", ids.Length > 0 ? ids : aparelhos.Select(p => p.Id));
                throw new ArgumentException($"Peça(s) {fontes}: selecione uma caixa sifonada da mesma unidade autônoma com capacidade e entrada livre " +
                    "de diâmetro, orientação e cota compatíveis, ou mantenha a entrada existente identificada. Os ramais precisam chegar sem interferir entre si.");
            }
            return ligacoes.OrderBy(l => l.Fonte.Id).ToArray();
        }
    }
}
