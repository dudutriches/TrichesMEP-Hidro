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

        internal ShaftsInseridos(IEnumerable<ShaftExistente> existentes, IReadOnlyList<Aparelho> aparelhos, double tipoMm, int transicao)
        {
            foreach (var shaft in existentes.Where(s => s.Atende(tipoMm, transicao))
                .OrderByDescending(s => s.Situacao == SituacaoDoShaft.Aprovado).ThenBy(s => s.Codigo, StringComparer.Ordinal))
            {
                var ausentes = new List<TipoDeAparelho>();
                foreach (var atendido in shaft.Identidade.Atende)
                {
                    // As peças de um serviço podem se separar em dois na arquitetura nova: o shaft continua sendo dos dois.
                    var donos = atendido.Pecas.Select(p => aparelhos
                            .Where(a => IdentidadeDoShaft.MesmoAparelho((a.Tipo, a.Pecas), (atendido.Tipo, new[] { p })))
                            .OrderBy(a => a.Pecas.Min(q => Medida.Horizontal(p, q))).FirstOrDefault())
                        .Where(a => a != null).Distinct().ToList();
                    if (donos.Count == 0) ausentes.Add(atendido.Tipo);
                    foreach (var aparelho in donos) Incluir(aparelho, shaft);
                }
                if (ausentes.Count > 0) Avisos.Add(TextoDosInseridos.Ausentes(shaft, ausentes));
            }
            Avisos.AddRange(aparelhos.Where(a => De(a)?.Count > 1).Select(a => TextoDosInseridos.Repetidos(a, De(a))));
        }

        private void Incluir(Aparelho aparelho, ShaftExistente shaft)
        {
            if (!_porAparelho.TryGetValue(aparelho, out var shafts)) _porAparelho.Add(aparelho, shafts = new List<ShaftExistente>());
            if (!shafts.Contains(shaft)) shafts.Add(shaft);
        }

        internal List<string> Avisos { get; } = new();

        /// <summary>Nulo sem shaft. Com mais de um, o aprovado vem antes.</summary>
        internal IReadOnlyList<ShaftExistente> De(Aparelho aparelho) =>
            _porAparelho.TryGetValue(aparelho, out var shafts) ? shafts : null;

        /// <summary>O shaft com dono que mais ocupa este lugar.</summary>
        internal ShaftExistente Em(LocalDeShaft local) => _porAparelho.Values.Select(s => s[0]).Distinct()
            .Where(s => local.Sobrepoe(s.Retangulo)).OrderByDescending(s => local.AreaEmComumMm2(s.Retangulo)).FirstOrDefault();
    }
}
