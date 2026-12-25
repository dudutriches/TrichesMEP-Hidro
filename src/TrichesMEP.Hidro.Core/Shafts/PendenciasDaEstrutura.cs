using System;
using System.Collections.Generic;
using System.Linq;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que falta na estrutura lida, ou é duvidoso nela. Cada texto deixa o resultado "não conferido" e vai direto para a
    /// janela.</summary>
    internal static class PendenciasDaEstrutura
    {
        private const int PisosNoTexto = 5;

        /// <summary>A laje e as vigas entre os dois pavimentos são o piso de um e o teto do outro: com destino, faltam quando um dos
        /// lados não as leu.</summary>
        internal static IEnumerable<string> De(PedidoDeAnalise pedido, bool comDestino)
        {
            PavimentoLido analisado = pedido.Analisado, abaixo = comDestino ? pedido.Abaixo : null;
            if (analisado.LajesDoTeto.Count == 0)
                yield return "Nenhuma laje do teto lida: o fundo da laje e o contorno do prédio não foram conferidos.";
            if (analisado.LajesDoPiso.Count == 0 || abaixo?.LajesDoTeto.Count == 0)
                yield return "Nenhuma laje do piso lida: a borda e as aberturas da laje sob o shaft não foram conferidas" +
                    (comDestino ? ", e a rota até o destino não foi conferida contra ela." : ".");

            List<string> supostas = analisado.LajesDoTeto.Concat(analisado.LajesDoPiso)
                .Concat(abaixo?.LajesDoTeto ?? Array.Empty<Prisma>()).Where(l => l.Categoria == CategoriaDoPrisma.LajeSuposta)
                .Select(l => RegrasDaLeitura.SemParte(l.Referencia)).Distinct().ToList();
            if (supostas.Count > 0)
                yield return $"Pisos que podem não ser laje, contados como laje por falta de outra no lugar: {supostas.Count} " +
                    $"({string.Join(", ", supostas.Take(PisosNoTexto))}{(supostas.Count > PisosNoTexto ? "…" : "")}). " +
                    "Confira neles o fundo da laje e o contorno.";

            foreach (var (pavimento, nome) in new[]
                { (analisado, AnaliseDeShafts.PavimentoAnalisado), (abaixo, AnaliseDeShafts.PavimentoDeBaixo) })
            {
                double forroM2 = pavimento?.ForroSemLajeM2() ?? 0;
                if (forroM2 > 0)
                    yield return $"Parte do forro do {nome}, {Numero(forroM2)} m², não tem laje lida em cima, e o entreforro ali não " +
                        "foi conferido. Confira o vínculo da estrutura.";
            }

            // O prédio de laje plana não tem viga, e daqui não dá para saber se ela faltou na leitura: quem responde é o usuário.
            const string seHaVigas = " contra vigas. Se o prédio tem vigas, confira o vínculo da estrutura.";
            if (analisado.VigasDoTeto.Count == 0)
                yield return "Nenhuma viga do teto lida: as rotas não foram conferidas" + seHaVigas;
            if (analisado.VigasDoPiso.Count == 0 || abaixo?.VigasDoTeto.Count == 0)
                yield return "Nenhuma viga do piso lida: " + (comDestino
                    ? "a descida do shaft e a rota até o destino não foram conferidas" : "a descida do shaft não foi conferida") + seHaVigas;
        }
    }
}
