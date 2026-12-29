using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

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
            var aparelhos = pecas.Where(p => PrecisaDeCaixa(p) || p.Tipo == TipoPecaSanitaria.Lavatorio).ToArray();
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
                if (!aparelhos.Any(p => p.Id == id))
                    throw new ArgumentException($"Caixa {caixa.Id}: a entrada ocupada pela peça {id} requer esse aparelho selecionado e compatível.");
                if (reservadas.ContainsKey(id))
                    throw new ArgumentException($"Peça {id}: o traçado existente aponta para mais de uma entrada de caixa.");
                reservadas.Add(id, entrada);
            }
            var candidatas = new Dictionary<PecaSanitaria, List<Ligacao>>();
            var faltas = new List<(PecaSanitaria Fonte, (double Mm, double DescidaMm)? Falta)>();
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
                    if (!string.IsNullOrWhiteSpace(caixa.UnidadeAutonoma) && !string.IsNullOrWhiteSpace(p.UnidadeAutonoma) &&
                        !string.Equals(caixa.UnidadeAutonoma.Trim(), p.UnidadeAutonoma.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    var (ligacao, falta) = AteAEntrada(p, caixa, entrada, dn);
                    faltas.Add((p, falta));
                    if (ligacao != null) opcoes.Add(ligacao);
                }
                candidatas[p] = EmOrdem(opcoes).ToList();
            }

            var obrigatorios = aparelhos.Where(p => PrecisaDeCaixa(p) || reservadas.ContainsKey(p.Id)).ToList();
            var capacidades = caixas.ToDictionary(c => c, CapacidadeDaCaixa);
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
                bool Buscar(int i)
                {
                    if (i == previstas.Length) return true;
                    // Atender primeiro a fonte que agora dispõe de menos bocas, inclusive
                    // quando uma ligação já escolhida bloqueia a passagem das vizinhas.
                    int proxima = i;
                    List<Ligacao> opcoes = null;
                    for (int j = i; j < previstas.Length; j++)
                    {
                        var alternativas = candidatas[previstas[j]].Where(Disponivel).ToList();
                        if (alternativas.Count == 0) return false;
                        if (opcoes != null && alternativas.Count >= opcoes.Count) continue;
                        proxima = j;
                        opcoes = alternativas;
                    }
                    (previstas[i], previstas[proxima]) = (previstas[proxima], previstas[i]);
                    foreach (var l in opcoes)
                    {
                        ocupadas.Add(l.Entrada);
                        selecionadas.Add(l);
                        double antes = cargas[l.Caixa];
                        cargas[l.Caixa] = antes + Carga(l.Fonte);
                        if (Buscar(i + 1)) return true;
                        cargas[l.Caixa] = antes;
                        selecionadas.RemoveAt(selecionadas.Count - 1);
                        ocupadas.Remove(l.Entrada);
                    }
                    (previstas[i], previstas[proxima]) = (previstas[proxima], previstas[i]);
                    return false;
                }
                resultado = selecionadas;
                return previstas.Sum(Carga) <= caixas.Sum(c => Math.Max(0, capacidades[c] - cargas[c])) &&
                    previstas.Length <= previstas.SelectMany(p => candidatas[p]).Select(l => l.Entrada).Distinct().Count() && Buscar(0);
            }
            if (!Resolver(obrigatorios, out var ligacoes))
                throw new ArgumentException(MotivoSemLigacao(obrigatorios, candidatas, faltas, reservadas.Keys));
            // Um lavatório sem vínculo físico pode escoar diretamente. Só incluí-lo na caixa
            // se todas as ligações já atendidas ainda tiverem uma combinação válida de bocas.
            foreach (var p in aparelhos.Where(p => !obrigatorios.Contains(p) && candidatas[p].Count > 0)
                .OrderBy(p => candidatas[p].Count).ThenBy(p => p.SaidaMm.X).ThenBy(p => p.SaidaMm.Y).ThenBy(p => p.Id))
            {
                if (!Resolver(obrigatorios.Concat(new[] { p }), out var novas)) continue;
                obrigatorios.Add(p);
                ligacoes = novas;
            }
            return ligacoes.OrderBy(l => l.Fonte.Id).ToArray();
        }

        // O ramal da peça até uma entrada ou a queda que falta para chegar a ela. Acima do teto, a sobra de cota desce a 45° onde couber.
        private static (Ligacao Ligacao, (double Mm, double DescidaMm)? Falta) AteAEntrada(PecaSanitaria p, PecaSanitaria caixa,
            EntradaCaixaSanitaria entrada, int dn, double tetoPercentual = double.PositiveInfinity)
        {
            var (caminho, falta) = LigacaoCaixaSanitaria.Calcular(p, entrada, dn, tetoPercentual);
            if (caminho == null) return (null, falta);
            var trechos = Enumerable.Range(1, caminho.Count - 1).Select(i =>
                new TrechoSanitario(caminho[i - 1], caminho[i], dn, Carga(p), TipoTrechoSanitario.Esgoto, p.Id)).ToArray();
            if (InterferenciaSanitaria.TemChoque(trechos)) return (null, null);
            return (new Ligacao
            {
                Fonte = p, Caixa = caixa, Entrada = entrada, Trechos = trechos,
                Curvas = TopologiaConexoesSanitarias.Analisar(trechos).Nos.Count(n => n.Tipo == TipoConexaoSanitaria.Joelho),
                Extensao = trechos.Sum(t => Medida.Comprimento(t.InicioMm, t.FimMm))
            }, null);
        }

        private static IEnumerable<Ligacao> EmOrdem(IEnumerable<Ligacao> opcoes) =>
            opcoes.OrderBy(l => l.Curvas).ThenBy(l => l.Extensao).ThenBy(l => l.Entrada.PontoMm.X)
                .ThenBy(l => l.Entrada.PontoMm.Y).ThenBy(l => l.Entrada.PontoMm.Z).ThenBy(l => l.Caixa.Id);

        // Cada peça sem entrada diz a sua causa. Quando uma entrada servia e só faltou queda ou altura para a descida até ela, a causa é essa,
        // com a menor medida. A descida só é a causa quando explica a falta inteira. Menos de 1 mm dela é a própria declividade.
        private static string MotivoSemLigacao(List<PecaSanitaria> obrigatorios, Dictionary<PecaSanitaria, List<Ligacao>> candidatas,
            List<(PecaSanitaria Fonte, (double Mm, double DescidaMm)? Falta)> faltas, ICollection<int> ligadas)
        {
            (double Mm, double DescidaMm)? Falta(PecaSanitaria p) =>
                faltas.Where(f => f.Fonte == p && f.Falta.HasValue).Select(f => f.Falta).OrderBy(f => f.Value.Mm).FirstOrDefault();
            string Motivo(PecaSanitaria p, (double Mm, double DescidaMm) falta)
            {
                string medida = $"até a entrada {(ligadas.Contains(p.Id) ? "existente " : "")}da caixa: faltam {FaltaDeQueda.ParaCima(falta.Mm)} mm.";
                return falta.DescidaMm < 1 || falta.Mm > falta.DescidaMm ? $"Peça {p.Id}: o ramal não tem queda {medida}"
                    : $"Peça {p.Id}: falta altura para o ramal descer {medida} A descida pede {falta.DescidaMm:0} mm além da declividade mínima.";
            }
            var semEntrada = obrigatorios.Where(p => candidatas[p].Count == 0).ToList();
            var motivos = semEntrada.Where(p => Falta(p).HasValue).Select(p => Motivo(p, Falta(p).Value)).ToList();
            var demais = semEntrada.Count == 0 ? obrigatorios : semEntrada.Where(p => !Falta(p).HasValue).ToList();
            if (demais.Count > 0)
                motivos.Add($"Peça(s) {string.Join(", ", demais.Select(p => p.Id))}: selecione uma caixa sifonada da mesma unidade autônoma com capacidade e " +
                    "entrada livre de diâmetro, orientação e cota compatíveis, ou mantenha a entrada existente identificada. " +
                    "Os ramais precisam chegar com queda e sem interferir entre si.");
            return string.Join(" ", motivos);
        }
    }
}
