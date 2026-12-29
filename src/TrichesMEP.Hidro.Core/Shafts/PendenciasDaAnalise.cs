using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que falta na estrutura ou na arquitetura lida, ou é duvidoso nela. Cada texto deixa o resultado "não conferido" e
    /// vai direto para a janela.</summary>
    internal static class PendenciasDaAnalise
    {
        private const int NomesNoTexto = 5;

        /// <summary>O que muda de um pavimento para outro no mesmo aviso: "9 (Laje 1, Laje 2)" e "12 m² (Forro 3)".</summary>
        internal static readonly Regex ContaENomes = new Regex(@"[\d.,]+( m²)? \(.*\)");

        /// <summary>A laje e as vigas entre os dois pavimentos são o piso de um e o teto do outro: com destino, faltam quando um dos
        /// lados não as leu.</summary>
        internal static IEnumerable<string> De(PedidoDeAnalise pedido, bool comDestino) =>
            Pendencias(pedido.Analisado, comDestino ? pedido.Abaixo : null, comRota: true);

        internal static IEnumerable<string> DoDesvio(PavimentoLido analisado) => Pendencias(analisado, null, comRota: true);

        internal static IEnumerable<string> DoTipo(PavimentoLido analisado) => Pendencias(analisado, null, comRota: false);

        private static IEnumerable<string> Pendencias(PavimentoLido analisado, PavimentoLido abaixo, bool comRota)
        {
            bool comDestino = abaixo != null;
            const string seHaLaje = " Se há laje ali, confira o vínculo da estrutura.";
            if (analisado.LajesDoTeto.Count == 0)
                yield return "Nenhuma laje do teto lida: o fundo da laje e o contorno do prédio não foram conferidos." + seHaLaje;
            if (analisado.LajesDoPiso.Count == 0 || abaixo?.LajesDoTeto.Count == 0)
                yield return "Nenhuma laje do piso lida: a borda e as aberturas da laje sob o shaft não foram conferidas" +
                    (comDestino ? ", e a rota até o destino não foi conferida contra ela." : ".") + seHaLaje;

            List<string> supostas = analisado.LajesDoTeto.Concat(analisado.LajesDoPiso)
                .Concat(abaixo?.LajesDoTeto ?? Array.Empty<Prisma>()).Where(l => l.Categoria == CategoriaDoPrisma.LajeSuposta)
                .Select(l => RegrasDaLeitura.SemParte(l.Referencia)).Distinct().ToList();
            if (supostas.Count > 0)
                yield return $"Pisos que podem não ser laje, contados como laje por falta de outra no lugar: {supostas.Count} " +
                    $"({Nomes(supostas)}). Confira neles o fundo da laje e o contorno. Se são lajes de " +
                    $"{Numero(RegrasDaLeitura.LajeMinimaMm)} mm ou mais, marque-os como estruturais no modelo de origem.";

            // O prédio de laje plana não tem viga, e daqui não dá para saber se ela faltou na leitura: quem responde é o usuário.
            const string seHaVigas = " contra vigas. Se o prédio tem vigas, confira o vínculo da estrutura.";
            if (comRota)
            {
                foreach (var (pavimento, nome) in new[]
                    { (analisado, AnaliseDeShafts.PavimentoAnalisado), (abaixo, AnaliseDeShafts.PavimentoDeBaixo) })
                {
                    if (pavimento == null) continue;
                    var (areaM2, forros) = pavimento.ForroSemLaje();
                    if (areaM2 > 0)
                        yield return $"Parte do forro do {nome}, {Numero(areaM2)} m² ({Nomes(forros)}), não tem laje lida em cima, e o " +
                            "entreforro ali não foi conferido. Confira o vínculo da estrutura. Se ali não há laje, como sob beiral ou " +
                            "marquise, nada falta.";
                }
                if (analisado.VigasDoTeto.Count == 0)
                    yield return "Nenhuma viga do teto lida: as rotas não foram conferidas" + seHaVigas;
            }
            if (analisado.VigasDoPiso.Count == 0 || abaixo?.VigasDoTeto.Count == 0)
                yield return "Nenhuma viga do piso lida: " + (comDestino
                    ? "a descida do shaft e a rota até o destino não foram conferidas" : "a descida do shaft não foi conferida") + seHaVigas;

            if (!analisado.ArquiteturaLida)
                yield return "Nenhuma parede, porta nem forro da arquitetura foi lido: os locais" + (comRota ? " e as rotas" : "") +
                    " não foram conferidos contra eles. Se o prédio tem arquitetura, confira o vínculo dela.";
        }

        private static string Nomes(IReadOnlyList<string> nomes) =>
            string.Join(", ", nomes.Take(NomesNoTexto)) + (nomes.Count > NomesNoTexto ? "…" : "");
    }
}
