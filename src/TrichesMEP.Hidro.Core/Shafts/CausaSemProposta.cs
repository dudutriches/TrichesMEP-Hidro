using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Por que uma origem ficou sem proposta num andar e o que o projetista pode mudar. Vale o passo mais adiante a que alguma
    /// posição chegou: a que nem é livre não explica a falha das que são.</summary>
    internal static class CausaSemProposta
    {
        private const string TestarOutroLugar = "Teste outro lugar com Meu ponto no estudo do andar.";

        /// <summary>Nenhuma posição ficou livre em planta.</summary>
        internal static string DaPlanta(IReadOnlyCollection<MotivoDeDescarte> impedidas)
        {
            // Toda face da fachada tem um lado fora da laje: esse motivo só explica quando não há outro.
            var dentro = impedidas.Where(m => m != MotivoDeDescarte.ForaDaLaje).ToList();
            var motivo = dentro.Count == 0 ? MotivoDeDescarte.ForaDaLaje : MaisComum(dentro);
            string acao = motivo switch
            {
                MotivoDeDescarte.ForaDaLaje => "Confira se a laje do andar foi lida inteira.",
                MotivoDeDescarte.AreaSemShaft => "Reveja as áreas marcadas e as vagas do andar.",
                _ => TestarOutroLugar
            };
            return $"Nenhum lugar livre para a reserva. Motivo mais comum: {TextoDeShafts.NomeCurto(motivo)}. {acao}";
        }

        /// <summary>Há lugar livre, mas nenhum serve ao plano.</summary>
        /// <param name="tubosCruzados">Alguma posição completa só falhou porque os tubos da própria origem se cruzam.</param>
        /// <param name="inserido">Código do shaft sugerido que já ocupa uma posição que serviria. Nulo sem nenhuma.</param>
        internal static string DasPosicoes(IReadOnlyList<LocalAnalisado> posicoes, bool tubosCruzados, string inserido)
        {
            var comRota = posicoes.Where(l => l.Viavel).ToList();
            if (comRota.Count == 0) return MaisComum(posicoes.Select(TextoDeShafts.DoMotivo));
            var chegam = comRota.Where(l => l.Descida.ChegaAoFim).ToList();
            if (chegam.Count == 0)
                return MaisComum(comRota.Select(l => l.Descida.Situacao == SituacaoDaDescida.Para
                    ? $"A reserva nova para de novo no {TextoDaDescida.Valor(l.Descida)} ({TextoDaDescida.DaParada(l.Descida, false)}). " +
                        "Resolva essa parada ou desvie por etapas com Levar para a transição."
                    : $"A descida da reserva nova não foi conferida: {TextoDaDescida.DaParada(l.Descida, false)}. Confira os vínculos."));
            if (chegam.All(l => l.Descida.DeFora.Count > 0))
                return $"Na reserva nova, {MaisComum(chegam.Select(l => TextoDaDescida.DosDeFora(l.Descida)))}. " +
                    "Aumente a largura no estudo do andar.";
            if (inserido != null)
                return $"O lugar da reserva já tem {Codigo("um shaft sugerido", "o shaft sugerido", inserido)}. " +
                    "Marque-o como Descartado para o plano usar o lugar.";
            if (tubosCruzados)
                return "Os tubos desta origem se cruzam em todas as posições que chegam à saída. No estudo do andar, analise um tubo por shaft.";
            return "As curvas do desvio não puderam ser montadas em nenhuma posição. " + TestarOutroLugar;
        }

        /// <summary>As posições servem sozinhas, mas o prédio já tem algo no lugar delas.</summary>
        internal static string DosVizinhos(IReadOnlyList<LocalAnalisado> posicoes, IReadOnlyList<ShaftExistente> aprovados,
            IReadOnlyList<OpcaoDeTransicao> livres, IReadOnlyList<LocalAnalisado> retas)
        {
            if (livres.Count == 0)
            {
                string codigo = MaisComum(posicoes.SelectMany(l => aprovados.Where(s => l.Local.Sobrepoe(s.Retangulo))).Select(s => s.Codigo ?? ""));
                return $"A reserva nova desceria sobre {Codigo("um shaft aprovado", "o shaft aprovado", codigo)}, mais abaixo. " +
                    "Reveja a situação dele. " + TestarOutroLugar;
            }
            return DaReta(livres, retas);
        }

        private static string DaReta(IEnumerable<OpcaoDeTransicao> opcoes, IReadOnlyList<LocalAnalisado> retas) =>
            $"O desvio passaria pela descida reta de {MaisComum(opcoes.SelectMany(o => retas.Where(o.AtingeVertical)).Select(l => l.Lugar.Nome))}. " +
            TestarOutroLugar;

        /// <summary>O andar tinha posições para a origem, e a proposta ou a descida reta de outra ficou no lugar ou no caminho.</summary>
        internal static void Ocupadas(IDictionary<(LocalAnalisado, int), (string Andar, string Causa)> causas,
            IReadOnlyList<LocalAnalisado> linhas, PlanoDeTransicoes plano, IReadOnlyList<OpcaoDeTransicao> opcoes)
        {
            var retas = PlanejamentoDeShafts.DescidasRetas(linhas);
            foreach (var origem in linhas.Where(l => TubosDaTransicao.DoTipo(l) && plano.Para(l) == null))
            foreach (var noAndar in opcoes.Where(o => o.Origens.Contains(origem)).GroupBy(o => o.Indice))
            {
                if (causas.ContainsKey((origem, noAndar.Key))) continue;
                var choques = noAndar.SelectMany(o => plano.Escolhidas.Where(o.IncompativelCom)
                    .Select(dona => (Dona: dona, NoLugar: o.Local.Local.Sobrepoe(dona.Local.Local.Retangulo)))).ToList();
                var andares = origem.Descida.Caminho.Pavimentos;
                if (choques.Count > 0)
                {
                    var (dona, noLugar) = MaisComum(choques);
                    causas[(origem, noAndar.Key)] = (andares[noAndar.Key].Nome, DoChoque(dona, noLugar, andares[dona.Indice].Nome));
                }
                else if (noAndar.Any(o => retas.Any(o.AtingeVertical)))
                    causas[(origem, noAndar.Key)] = (andares[noAndar.Key].Nome, DaReta(noAndar, retas));
            }
        }

        /// <summary>O que tira o lugar ou o caminho da origem é a reserva desta outra, proposta ou já no modelo.</summary>
        internal static string DoChoque(OpcaoDeTransicao dona, bool noLugar, string andar)
        {
            string nomes = AlteracaoDeShafts.Nomes(dona), codigo = dona.NoModelo ? TextoDosInseridos.Codigo(dona) : null;
            if (codigo != null)
                return (noLugar ? $"O lugar que serve já tem a reserva {codigo}, de {nomes}. Estude outro lugar"
                    : $"O caminho desta origem bate na reserva {codigo}, de {nomes}, em {andar}. Estude outro desvio") +
                    $" com Levar para a transição ou marque {codigo} como Descartado.";
            return noLugar
                ? $"O lugar que serve foi usado na proposta de {nomes}. Estude as origens juntas ou outro lugar com Levar para a transição."
                : $"O caminho desta origem bate na proposta de {nomes} em {andar}. " +
                    "Estude outro desvio para uma delas com Levar para a transição.";
        }

        private static string Codigo(string sem, string com, string codigo) => string.IsNullOrEmpty(codigo) ? sem : $"{com} {codigo}";

        // No empate vale a primeira, na ordem das posições.
        private static T MaisComum<T>(IEnumerable<T> itens) => itens.GroupBy(i => i).OrderByDescending(g => g.Count()).First().Key;
    }
}
