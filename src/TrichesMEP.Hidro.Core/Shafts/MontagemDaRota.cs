using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Faz a rota do caminho que a busca escolheu: os vértices com a cota do eixo, a sobra e o que o tubo cruza.</summary>
    internal static class MontagemDaRota
    {
        /// <summary>A sobra sai do perfil da rota e é igual à da busca, que usa a mesma conta a cada passo. Dela sai o quanto a grade
        /// baixou o forro, para valer contra o forro de hoje.</summary>
        /// <param name="prumada">Nula no trecho 2, que começa no centro da primeira célula.</param>
        /// <param name="caminho">As células, na ordem do escoamento, e a distância de cada uma ao começo da rota.</param>
        /// <param name="chegada">Da última célula ao shaft ou ao destino.</param>
        public static Rota Montar(GradeDeRotas grade, Ponto? prumada, PartidaDoTubo partida,
            IReadOnlyList<(int Celula, double DistanciaMm)> caminho, PontaDaRota chegada, double declividadePercentual)
        {
            var perfil = new List<PontoDoPerfil>();
            var planta = new List<Ponto>();
            void Passar(Ponto ponto, double distanciaMm, double eixoMaximoMm, double eixoMinimoMm)
            {
                planta.Add(ponto);
                perfil.Add(new PontoDoPerfil(distanciaMm, eixoMaximoMm, eixoMinimoMm));
            }
            if (prumada.HasValue)
            {
                Passar(prumada.Value, 0, partida.EixoMm, partida.EixoMinimoMm);
                // Em centésimos, como a do centro: a virada quase nele não pode ficar mais longe.
                if (partida.Virada is Ponto virada)
                    Passar(virada, Chegada.Mm(Chegada.Centesimos(Medida.Horizontal(prumada.Value, virada))), partida.EixoMm,
                        partida.EixoMinimoMm);
            }
            double QuedaAteMm(int i) =>
                (caminho[i].DistanciaMm - (i > 0 ? caminho[i - 1].DistanciaMm : 0)) * declividadePercentual / 100;
            int primeira = perfil.Count;
            var vigas = new List<string>(partida.Vigas);
            var paredes = new List<string>(partida.Paredes);
            for (int i = 0; i < caminho.Count; i++)
            {
                var (celula, distanciaMm) = caminho[i];
                double minimoMm = partida.EixoMinimoMm, maximoMm = partida.EixoMm;
                if (i > 0)
                {
                    (minimoMm, maximoMm) = grade.NoPasso(caminho[i - 1].Celula, celula, QuedaAteMm(i));
                    vigas.AddRange(grade.VigasDa(celula));
                    paredes.AddRange(grade.ParedesCruzadas(planta[planta.Count - 1], celula));
                }
                // O tubo já chega aqui na altura que a célula seguinte, o shaft ou o destino pede.
                if (i + 1 < caminho.Count)
                    maximoMm = Math.Min(maximoMm,
                        grade.NoPasso(celula, caminho[i + 1].Celula, QuedaAteMm(i + 1)).MaximoMm + QuedaAteMm(i + 1));
                else
                {
                    minimoMm = Math.Max(minimoMm, chegada.EixoMinimoMm); maximoMm = Math.Min(maximoMm, chegada.EixoMaximoMm);
                }
                Passar(grade.Centro(celula), distanciaMm, maximoMm, minimoMm);
            }
            vigas.AddRange(chegada.Vigas);
            // Da prumada também: em vez de descer logo depois dela, o tubo já sai mais baixo.
            double naPartidaMm = Math.Min(partida.EixoMm, perfil[primeira].EixoMaximoMm + QuedaAteMm(0));
            PerfilDaRota queda = PerfilDaRota.Calcular(perfil, naPartidaMm, declividadePercentual);
            var pontos = planta.Select((p, i) => new Ponto(p.X, p.Y, queda.EixosMm[i])).ToList();
            return new Rota(SemAlinhados(pontos), perfil[perfil.Count - 1].DistanciaMm, queda.SobraMm - grade.DoTubo.RebaixoDoForroMm,
                vigas.Distinct().ToList(), paredes.Distinct().ToList());
        }

        // Tira o ponto repetido e o que fica na reta entre os vizinhos, em planta e na queda.
        private static IReadOnlyList<Ponto> SemAlinhados(IReadOnlyList<Ponto> pontos)
        {
            var vertices = new List<Ponto>();
            foreach (Ponto ponto in pontos)
            {
                int ultimo = vertices.Count - 1;
                if (ultimo >= 0 && Medida.Comprimento(vertices[ultimo], ponto) <= Medida.Epsilon) continue;
                if (ultimo >= 1 && NaMesmaReta(vertices[ultimo - 1], vertices[ultimo], ponto)) vertices.RemoveAt(ultimo);
                vertices.Add(ponto);
            }
            return vertices;
        }

        private static bool NaMesmaReta(Ponto a, Ponto b, Ponto c)
        {
            const double senoDoDesvio = 1e-6;
            Ponto ab = Medida.Diferenca(b, a), bc = Medida.Diferenca(c, b);
            double x = ab.Y * bc.Z - ab.Z * bc.Y, y = ab.Z * bc.X - ab.X * bc.Z, z = ab.X * bc.Y - ab.Y * bc.X;
            return Medida.ProdutoEscalar(ab, bc) > 0 && Math.Sqrt(x * x + y * y + z * z) <=
                senoDoDesvio * Math.Sqrt(Medida.ProdutoEscalar(ab, ab) * Medida.ProdutoEscalar(bc, bc));
        }
    }
}
