using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>De quem é cada shaft de uma etapa, entre os aparelhos que a análise leu agora.</summary>
    internal sealed class ShaftsInseridos
    {
        private readonly Dictionary<Aparelho, List<ShaftExistente>> _porAparelho = new();
        private readonly Dictionary<(Aparelho, ShaftExistente), IReadOnlyList<Ponto>> _partidas = new();

        /// <param name="lugares">Os do tipo, que dizem quem a cópia de um shaft alcança. Na transição não há.</param>
        internal ShaftsInseridos(IEnumerable<ShaftExistente> existentes, IReadOnlyList<Aparelho> aparelhos, PavimentoLido tipo, int transicao,
            IReadOnlyList<LugaresDoAparelho> lugares)
        {
            var divisorias = AparelhosDoPavimento.Divisorias(tipo);
            foreach (var shaft in existentes.Where(s => s.Atende(tipo.NivelMm, transicao)))
            {
                var ausentes = new List<TipoDeAparelho>();
                foreach (var (atendido, partida) in shaft.Identidade.Atende.Zip(shaft.Identidade.Partidas, (a, p) => (a, p)))
                {
                    // As peças de um serviço podem se separar em dois na arquitetura nova: o shaft continua sendo dos dois.
                    var donos = atendido.Pecas.Select(p => aparelhos
                            .Where(a => IdentidadeDoShaft.MesmoAparelho((a.Tipo, a.Pecas), (atendido.Tipo, new[] { p }), divisorias))
                            .OrderBy(a => a.Pecas.Min(q => Medida.Horizontal(p, q))).FirstOrDefault())
                        .Where(a => a != null).Distinct().ToList();
                    if (donos.Count == 0) ausentes.Add(atendido.Tipo);
                    foreach (var aparelho in donos)
                    {
                        Incluir(aparelho, shaft);
                        _partidas[(aparelho, shaft)] = partida;
                    }
                }
                if (ausentes.Count > 0) Avisos.Add(TextoDosInseridos.Ausentes(shaft, ausentes));
            }
            PassarCopias(lugares);
            Avisos.AddRange(aparelhos.Where(a => De(a)?.Count > 1).Select(a => TextoDosInseridos.Repetidos(a, De(a))));
        }

        internal List<string> Avisos { get; } = new();

        /// <summary>Nulo sem shaft. Com mais de um, o aprovado vem antes.</summary>
        internal IReadOnlyList<ShaftExistente> De(Aparelho aparelho) =>
            _porAparelho.TryGetValue(aparelho, out var shafts) ? shafts : null;

        /// <summary>De onde, no tipo, saíram os tubos que esta reserva recebe do grupo. Nulo sem o dado ou se ela não foi feita para ele
        /// inteiro.</summary>
        internal IReadOnlyList<Ponto> Partida(ShaftExistente reserva, IReadOnlyList<Aparelho> grupo)
        {
            var partidas = grupo.Select(a => _partidas.TryGetValue((a, reserva), out var p) ? p : null).ToList();
            return partidas.All(p => p != null && p.SequenceEqual(partidas[0])) ? partidas[0] : null;
        }

        /// <summary>O shaft com dono que mais ocupa este lugar.</summary>
        internal ShaftExistente Em(LocalDeShaft local) => _porAparelho.Values.Select(s => s[0]).Distinct()
            .Where(s => local.Sobrepoe(s.Retangulo)).OrderByDescending(s => local.AreaEmComumMm2(s.Retangulo)).FirstOrDefault();

        /// <summary>O tipo se repete, e as reservas podem ter sido feitas a partir de outro andar dele. Só o projetista sabe se a prumada
        /// é a mesma.</summary>
        internal static IEnumerable<string> DeOutroPavimento(IEnumerable<ShaftExistente> existentes, IReadOnlyList<Aparelho> aparelhos,
            CaminhoDaDescida caminho)
        {
            var divisorias = AparelhosDoPavimento.Divisorias(caminho.Analisado.Pavimento);
            return existentes.Where(s => s.Situacao != SituacaoDoShaft.Descartado && s.Identidade?.Transicao > 0 &&
                !IdentidadeDoShaft.MesmoNivel(s.Identidade.TipoMm, caminho.Analisado.Pavimento.NivelMm) &&
                s.Identidade.Atende.Any(x => aparelhos.Any(a => IdentidadeDoShaft.MesmoAparelho((a.Tipo, a.Pecas), x, divisorias))))
                .OrderBy(s => s.Codigo, StringComparer.Ordinal)
                .GroupBy(s => caminho.Pavimentos.FirstOrDefault(p =>
                    IdentidadeDoShaft.MesmoNivel(p.Pavimento.NivelMm, s.Identidade.TipoMm))?.Nome)
                .Select(g => TextoDosInseridos.DeOutroPavimento(g.Key, g));
        }

        /// <summary>Os que não têm o dado e as reservas de outro andar do tipo, onde uma destas linhas ainda pode desviar. O que está no
        /// lugar de uma linha é a prumada dela, copiada para o andar.</summary>
        internal static IReadOnlyList<(int Indice, ShaftExistente Shaft)> SemDono(IReadOnlyList<IReadOnlyList<ShaftExistente>> existentes,
            IReadOnlyList<LocalAnalisado> linhas, double tipoMm)
        {
            int andares = linhas.Where(TubosDaTransicao.DoTipo).Select(l => l.Descida.Vencidos).DefaultIfEmpty().Max();
            return existentes.Take(andares).SelectMany((shafts, i) => shafts.Where(s => s.Situacao != SituacaoDoShaft.Descartado &&
                (s.Identidade == null || s.Identidade.Transicao > 0 && !IdentidadeDoShaft.MesmoNivel(s.Identidade.TipoMm, tipoMm)) &&
                !linhas.Any(l => ClassificacaoDeShaft.Principal(l) && l.Local.Coincide(s.Retangulo))).Select(s => (i, s))).ToList();
        }

        private void Incluir(Aparelho aparelho, ShaftExistente shaft)
        {
            if (!_porAparelho.TryGetValue(aparelho, out var shafts)) _porAparelho.Add(aparelho, shafts = new List<ShaftExistente>());
            if (shafts.Contains(shaft)) return;
            shafts.Add(shaft);
            _porAparelho[aparelho] = shafts.OrderByDescending(s => s.Situacao == SituacaoDoShaft.Aprovado)
                .ThenBy(s => s.Codigo, StringComparer.Ordinal).ToList();
        }

        /// <summary>A cópia levada ao banheiro vizinho ainda diz atender o aparelho do original. Entre dois shafts do mesmo aparelho, o
        /// que só outro alcança, e de mais perto, passa a ser do outro.</summary>
        private void PassarCopias(IReadOnlyList<LugaresDoAparelho> lugares)
        {
            Aparelho Vizinho(ShaftExistente shaft, Aparelho dono)
            {
                var ali = lugares.Where(l => l.Alcanca(shaft)).Select(l => l.Aparelho).ToList();
                if (ali.Any(a => De(a)?.Contains(shaft) == true)) return null;
                var retangulo = new RegiaoEmPlanta(shaft.Retangulo);
                double AteEle(Aparelho a) => a.Pontos.Min(retangulo.DistanciaMm);
                return ali.Where(a => AteEle(a) < AteEle(dono)).OrderByDescending(a => a.Tipo == dono.Tipo).ThenBy(AteEle).FirstOrDefault();
            }
            var copias = _porAparelho.Where(p => p.Value.Count > 1).SelectMany(p =>
            {
                var delas = p.Value.Select(s => (Dono: p.Key, Shaft: s, Vizinho: Vizinho(s, p.Key))).Where(c => c.Vizinho != null).ToList();
                // Sem o original por perto, não dá para dizer qual é a cópia.
                return delas.Count < p.Value.Count ? delas : delas.Take(0);
            }).ToList();
            foreach (var (dono, shaft, _) in copias) _porAparelho[dono].Remove(shaft);
            foreach (var (_, shaft, vizinho) in copias) Incluir(vizinho, shaft);
        }
    }
}
