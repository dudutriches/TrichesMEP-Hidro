using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O laço do modelo com os arcos em poucas cordas: eles chegam em muitas retas curtas, e o cálculo percorre os lados
    /// de cada contorno milhares de vezes.</summary>
    internal static class ContornoEmCordas
    {
        private const double FlechaMm = 5;
        private const double GiroDeCantoGraus = 30;

        /// <summary>Ficam os cantos e, entre eles, os vértices que deixam a corda a até 5 mm do arco. Só pela flecha, um degrau
        /// de 8 mm sumiria: cada canto dele está a 4 mm da corda.</summary>
        internal static IReadOnlyList<Ponto> De(IReadOnlyList<Ponto> laco)
        {
            List<Ponto> vertices = SemRepetidos(laco);
            int total = vertices.Count;
            // Sem canto, como no círculo, a divisão parte do primeiro vértice.
            List<int> cantos = Enumerable.Range(0, total).Where(i => EhCanto(vertices, i)).DefaultIfEmpty(0).ToList();
            var ficam = new SortedSet<int>(cantos);
            // Um índice além do total é o mesmo vértice na volta seguinte. Com um canto só, o trecho vai dele até ele mesmo.
            var trechos = new Stack<(int De, int Ate)>(
                cantos.Select((canto, i) => (canto, i + 1 < cantos.Count ? cantos[i + 1] : cantos[0] + total)));
            while (trechos.Count > 0)
            {
                var (de, ate) = trechos.Pop();
                int maisAfastado = MaisAfastadoDaCorda(vertices, de, ate);
                if (maisAfastado < 0) continue;
                ficam.Add(maisAfastado % total);
                trechos.Push((de, maisAfastado)); trechos.Push((maisAfastado, ate));
            }
            return ficam.Select(i => vertices[i]).ToList();
        }

        /// <summary>Em planta e sem vértice repetido: ele não tem giro, e esconderia o canto.</summary>
        private static List<Ponto> SemRepetidos(IReadOnlyList<Ponto> laco)
        {
            var vertices = new List<Ponto>();
            Ponto anterior = laco[laco.Count - 1];
            foreach (Ponto ponto in laco)
            {
                if (Medida.Horizontal(anterior, ponto) <= Tolerancia) continue;
                vertices.Add(new Ponto(ponto.X, ponto.Y, 0));
                anterior = ponto;
            }
            return vertices;
        }

        private static bool EhCanto(List<Ponto> vertices, int i)
        {
            int total = vertices.Count;
            Ponto chega = Vetor(vertices[(i + total - 1) % total], vertices[i]);
            Ponto sai = Vetor(vertices[i], vertices[(i + 1) % total]);
            double giroGraus = Math.Abs(Math.Atan2(Cross(chega, sai), Dot(chega, sai))) * 180 / Math.PI;
            return Medida.SemRuido(giroGraus) >= GiroDeCantoGraus;
        }

        /// <summary>Negativo quando todos os vértices do trecho cabem na flecha.</summary>
        private static int MaisAfastadoDaCorda(List<Ponto> vertices, int de, int ate)
        {
            Ponto inicio = vertices[de % vertices.Count], fim = vertices[ate % vertices.Count];
            int maisAfastado = -1;
            double maiorMm = FlechaMm;
            for (int i = de + 1; i < ate; i++)
            {
                Ponto vertice = vertices[i % vertices.Count];
                double daCordaMm = Medida.Horizontal(vertice, Projetar(vertice, inicio, fim));
                if (daCordaMm <= maiorMm) continue;
                maiorMm = daCordaMm; maisAfastado = i;
            }
            return maisAfastado;
        }
    }
}
