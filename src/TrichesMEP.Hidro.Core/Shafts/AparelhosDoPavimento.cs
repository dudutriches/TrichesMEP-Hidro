using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Os aparelhos lidos e clicados do pavimento tipo, com as repetições e os serviços reunidos.</summary>
    internal sealed class AparelhosDoPavimento
    {
        internal const double RepetidoMm = 300;
        private const double MesmoServicoMm = 1500;
        private const double EmpateDosLadosMm = 1;
        private readonly IReadOnlyList<RegiaoEmPlanta> _divisorias;

        internal AparelhosDoPavimento(PedidoPorAparelho pedido, CancellationToken cancelar)
        {
            cancelar.ThrowIfCancellationRequested();
            PavimentoDaDescida andar = pedido.Caminho.Analisado;
            var pecas = andar.Pecas.Where(p => p.Tipo is TipoDePeca.Chuveiro or TipoDePeca.Pia or TipoDePeca.Tanque or TipoDePeca.Lavadora)
                .ToList();
            var perto = pecas.Select(Centro).Concat(pedido.Clicados.Select(c => c.Ponto)).Concat(pedido.PontosDoUsuario)
                .OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
            Ambientes = new AmbientesDoPavimento(andar.Pavimento, perto, cancelar);
            _divisorias = Divisorias(andar.Pavimento);

            var grupos = new List<(TipoDeAparelho Tipo, int Ambiente, IReadOnlyList<Ponto> Pontos, bool Clicado, List<Ponto> Pecas)>();
            foreach (var (tipo, ponto) in pedido.Clicados)
            {
                cancelar.ThrowIfCancellationRequested();
                var clique = Ambientes.MaisProximo(ponto, ponto);
                grupos.Add((tipo, clique.Ambiente, new[] { clique.Ponto }, true, new List<Ponto> { ponto }));
            }
            foreach (var lido in Lidos(pecas, cancelar))
            {
                // O clique substitui a sugestão do modelo. Dois cliques continuam sendo dois pedidos.
                var clique = grupos.Where(g => g.Clicado && g.Tipo == lido.Tipo && g.Ambiente == lido.Ambiente &&
                        lido.Pontos.Any(p => MesmaPeca(g.Pontos[0], p, _divisorias)))
                    .OrderBy(g => lido.Pontos.Min(p => Medida.Horizontal(g.Pontos[0], p))).FirstOrDefault();
                // O clique some quando a janela fecha, e a peça fica.
                if (clique.Clicado) clique.Pecas.AddRange(lido.Pecas);
                else grupos.Add((lido.Tipo, lido.Ambiente, lido.Pontos, false, lido.Pecas));
            }
            Aparelhos = grupos.GroupBy(g => g.Tipo).OrderBy(t => t.Key).SelectMany(tipo => tipo
                .Select(g => (Grupo: g, Meio: Aparelho.Media(g.Pontos)))
                .OrderBy(g => Math.Round(Medida.SemRuido(g.Meio.X))).ThenBy(g => Math.Round(Medida.SemRuido(g.Meio.Y)))
                .ThenBy(g => g.Meio.X).ThenBy(g => g.Meio.Y)
                .Select((g, i) => new Aparelho(tipo.Key, i + 1, g.Grupo.Pontos, g.Grupo.Ambiente, g.Grupo.Clicado,
                    g.Grupo.Pecas)))
                .ToList().AsReadOnly();
        }

        internal AmbientesDoPavimento Ambientes { get; }
        internal IReadOnlyList<Aparelho> Aparelhos { get; }

        /// <summary>O leitor já entrega o menor retângulo em planta.</summary>
        internal static Ponto Centro(PecaLida peca) => Aparelho.Media(peca.Corpo.Contorno);

        private IEnumerable<(TipoDeAparelho Tipo, int Ambiente, IReadOnlyList<Ponto> Pontos, List<Ponto> Pecas)> Lidos(
            IReadOnlyList<PecaLida> pecas, CancellationToken cancelar)
        {
            var lidos = pecas.Select(peca =>
            {
                cancelar.ThrowIfCancellationRequested();
                var local = Ambientes.MaisProximo(JuntoDaParede(peca, _divisorias), Centro(peca));
                return (peca.Tipo, local.Ambiente, local.Ponto, Pecas: new List<Ponto> { Centro(peca) });
            }).OrderBy(l => l.Ponto.X).ThenBy(l => l.Ponto.Y).ToList();

            var unicos = Ligados(lidos, (a, b) => a.Tipo == b.Tipo && a.Ambiente == b.Ambiente &&
                MesmaPeca(a.Ponto, b.Ponto, _divisorias), cancelar).Select(grupo =>
            {
                var primeiro = grupo[0];
                if (grupo.Count == 1) return primeiro;
                Ponto media = Aparelho.Media(grupo.Select(p => p.Ponto).ToList());
                var local = Ambientes.MaisProximo(media, media);
                return (primeiro.Tipo, local.Ambiente, local.Ponto, Pecas: grupo.SelectMany(p => p.Pecas).ToList());
            }).ToList();

            bool Servico(TipoDePeca tipo) => tipo is TipoDePeca.Tanque or TipoDePeca.Lavadora;
            foreach (var grupo in Ligados(unicos, (a, b) => Servico(a.Tipo) && Servico(b.Tipo) && a.Ambiente == b.Ambiente &&
                Medida.SemRuido(Medida.Horizontal(a.Ponto, b.Ponto)) <= MesmoServicoMm, cancelar))
            {
                TipoDeAparelho tipo = grupo[0].Tipo switch
                {
                    TipoDePeca.Chuveiro => TipoDeAparelho.Chuveiro,
                    TipoDePeca.Pia => TipoDeAparelho.Pia,
                    _ => TipoDeAparelho.Servico
                };
                // A lavadora pode ligar dois tanques, mas só dá um ponto ao serviço quando ele não tem tanque.
                bool temTanque = grupo.Any(p => p.Tipo == TipoDePeca.Tanque);
                var pontos = grupo.Where(p => !temTanque || p.Tipo == TipoDePeca.Tanque).Select(p => p.Ponto)
                    .OrderBy(p => Math.Round(Medida.SemRuido(p.X))).ThenBy(p => Math.Round(Medida.SemRuido(p.Y))).ToList();
                yield return (tipo, grupo[0].Ambiente, pontos, grupo.SelectMany(p => p.Pecas).ToList());
            }
        }

        /// <summary>As paredes e os pilares que separam dois aparelhos.</summary>
        internal static IReadOnlyList<RegiaoEmPlanta> Divisorias(PavimentoLido pavimento) => MalhaDePlanta.BarreirasDe(pavimento)
            .Where(e => e.Categoria != CategoriaDoPrisma.PortaOuJanela).Select(e => e.Regiao).ToList();

        /// <summary>A mesma peça, lida, clicada ou gravada outra vez. Com uma parede inteira no meio, são duas peças de costas. O ponto
        /// dentro da parede não está do outro lado dela: a arquitetura mudou, e a peça é a mesma.</summary>
        internal static bool MesmaPeca(Ponto a, Ponto b, IEnumerable<RegiaoEmPlanta> divisorias)
        {
            if (Medida.SemRuido(Medida.Horizontal(a, b)) >= RepetidoMm) return false;
            Ponto[] entreEles = { a, b };
            var noMeio = divisorias.Where(d => d.Sobrepoe(entreEles)).ToList();
            return noMeio.Count == 0 || noMeio.Any(d => d.Contem(a) || d.Contem(b));
        }

        /// <summary>O meio do lado mais próximo da parede ou pilar. A distância negativa distingue o quanto o corpo entrou na parede.
        /// Com lados empatados, vale a média deles.</summary>
        private static Ponto JuntoDaParede(PecaLida peca, IReadOnlyList<RegiaoEmPlanta> paredes)
        {
            if (paredes.Count == 0) return Centro(peca);
            var lados = peca.Corpo.Lados.Select(l =>
            {
                var meio = new Ponto((l.De.X + l.Ate.X) / 2, (l.De.Y + l.Ate.Y) / 2, 0);
                double ateAParedeMm = double.PositiveInfinity;
                foreach (var parede in paredes)
                    if (parede.CaixaPertoDe(peca.Corpo, Math.Max(0, ateAParedeMm)))
                        ateAParedeMm = Math.Min(ateAParedeMm, parede.DistanciaComSinalMm(meio));
                return (Meio: meio, Mm: ateAParedeMm);
            }).ToList();
            double menorMm = lados.Min(l => l.Mm);
            return Aparelho.Media(lados.Where(l => Medida.SemRuido(l.Mm - menorMm) <= EmpateDosLadosMm).Select(l => l.Meio).ToList());
        }

        /// <summary>O grupo inclui os vizinhos dos vizinhos. Medir a partir da média a cada passo dependeria da ordem da leitura.</summary>
        internal static IEnumerable<List<T>> Ligados<T>(IReadOnlyList<T> itens, Func<T, T, bool> juntos, CancellationToken cancelar)
        {
            var entrou = new bool[itens.Count];
            for (int i = 0; i < itens.Count; i++)
            {
                if (entrou[i]) continue;
                var grupo = new List<T> { itens[i] };
                entrou[i] = true;
                for (int atual = 0; atual < grupo.Count; atual++)
                {
                    cancelar.ThrowIfCancellationRequested();
                    for (int j = i + 1; j < itens.Count; j++)
                    {
                        if (entrou[j] || !juntos(grupo[atual], itens[j])) continue;
                        grupo.Add(itens[j]);
                        entrou[j] = true;
                    }
                }
                yield return grupo;
            }
        }
    }
}
