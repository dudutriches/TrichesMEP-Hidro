using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Prédio dos testes, com 10 × 8 m em planta, do nível 0 ao 3150. Cada variação devolve um retrato novo.</summary>
    internal static class PredioFicticio
    {
        internal static PavimentoLido Padrao() => Pavimento(Elementos());

        internal static PavimentoLido SemForro() => Sem("F1");
        internal static PavimentoLido SemPiso() => Sem("A1");
        internal static PavimentoLido SemLajeDoTeto() => Sem("L1");

        /// <summary>O prédio padrão com estes elementos, cada um no lugar do que tiver a mesma referência.</summary>
        internal static PavimentoLido Com(params Prisma[] elementos) =>
            Pavimento(Elementos().Where(e => elementos.All(novo => novo.Referencia != e.Referencia)).Concat(elementos));

        /// <summary>Uma viga de fachada a fachada para cada par de fundo e topo.</summary>
        internal static PavimentoLido ComVigas(params (double FundoMm, double TopoMm)[] vigas) =>
            Pavimento(Elementos().Concat(vigas.Select((v, i) =>
                Bloco($"V{i + 1}", CategoriaDoPrisma.Viga, 3000, 0, 3200, 8000, v.FundoMm, v.TopoMm))));

        /// <summary>Um elemento a mais, de referência "X1".</summary>
        internal static PavimentoLido ComElemento(CategoriaDoPrisma categoria, double fundoMm, double topoMm) =>
            Pavimento(Elementos().Append(Bloco("X1", categoria, 7000, 4000, 7300, 4300, fundoMm, topoMm)));

        /// <summary>Laje do teto em dois painéis, com uma viga de 200 mm no vão entre eles, e mais estes elementos.</summary>
        internal static PavimentoLido LajeEmPaineis(params Prisma[] outros) => Com(new[]
        {
            Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 4900, 8000, 3000, 3150),
            Bloco("L2", CategoriaDoPrisma.Laje, 5100, 0, 10000, 8000, 3000, 3150),
            Bloco("V1", CategoriaDoPrisma.Viga, 4900, 0, 5100, 8000, 2800, 3150),
        }.Concat(outros).ToArray());

        /// <summary>Planta em L sem laje lida: piso e forro até y = 3000 e, daí em diante, só até x = 4000. No canto vazio há
        /// apenas uma viga do teto e o piso do pavimento de baixo.</summary>
        internal static PavimentoLido EmLSemLaje() => Pavimento(new[]
        {
            new Prisma("A1", CategoriaDoPrisma.Piso, new RegiaoEmPlanta(new[]
            {
                new Ponto(0, 0, 0), new Ponto(10000, 0, 0), new Ponto(10000, 3000, 0),
                new Ponto(4000, 3000, 0), new Ponto(4000, 8000, 0), new Ponto(0, 8000, 0),
            }), -50, 0),
            Bloco("A0", CategoriaDoPrisma.Piso, 4000, 3000, 10000, 8000, -3200, -3150),
            Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 3000, 2500, 2550),
            Bloco("F2", CategoriaDoPrisma.Forro, 0, 3000, 4000, 8000, 2500, 2550),
            Bloco("V1", CategoriaDoPrisma.Viga, 9800, 3000, 10000, 8000, 2600, 3150),
        });

        /// <summary>Laje do teto com um furo quadrado, a partir de (1000, 1000).</summary>
        internal static Prisma LajeComFuro(double ladoMm = 1000) => new Prisma("L1", CategoriaDoPrisma.Laje,
            new RegiaoEmPlanta(Retangulo(0, 0, 10000, 8000), new[] { Retangulo(1000, 1000, 1000 + ladoMm, 1000 + ladoMm) }), 3000, 3150);

        internal static Prisma Bloco(string referencia, CategoriaDoPrisma categoria, double x0, double y0, double x1, double y1,
            double fundoMm, double topoMm) =>
            new Prisma(referencia, categoria, new RegiaoEmPlanta(Retangulo(x0, y0, x1, y1)), fundoMm, topoMm);

        internal static Ponto[] Retangulo(double x0, double y0, double x1, double y1) =>
            new[] { new Ponto(x0, y0, 0), new Ponto(x1, y0, 0), new Ponto(x1, y1, 0), new Ponto(x0, y1, 0) };

        private static PavimentoLido Sem(string referencia) => Pavimento(Elementos().Where(e => e.Referencia != referencia));

        private static PavimentoLido Pavimento(IEnumerable<Prisma> elementos) => new PavimentoLido(0, 3150, elementos.ToList());

        private static IEnumerable<Prisma> Elementos() => new[]
        {
            Bloco("L0", CategoriaDoPrisma.Laje, 0, 0, 10000, 8000, -150, 0),
            Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 10000, 8000, 3000, 3150),
            Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 2500, 2550),
            Bloco("A1", CategoriaDoPrisma.Piso, 0, 0, 10000, 8000, -50, 0),
            Bloco("P1", CategoriaDoPrisma.Pilar, 4850, 3850, 5150, 4150, 0, 3000),
        };
    }
}
