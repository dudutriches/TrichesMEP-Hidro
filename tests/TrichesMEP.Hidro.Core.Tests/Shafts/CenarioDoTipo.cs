using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    internal static class CenarioDoTipo
    {
        internal static PecaLida Chuveiro(double x = 1400, double y = 2450, int id = 9) =>
            new PecaLida(TipoDePeca.Chuveiro, Regiao(x - 100, y - 100, x + 100, y + 100), 2000, 2200, $"Chuveiro {id} (ARQ)");

        /// <summary>Encosta no canto de dois lados: o ponto junto da parede é a média deles enquanto as folgas empatam.</summary>
        internal static PecaLida BoxNoCanto(double ladoMm, double folgaMm = 0) => new PecaLida(TipoDePeca.Chuveiro,
            Regiao(1750 - folgaMm - ladoMm, 2550 - ladoMm, 1750 - folgaMm, 2550), 0, 100, "Chuveiro 9 (ARQ)");

        internal static Prisma Parede(int id, double x, double y, double ateX, double ateY) =>
            Elemento(CategoriaDoPrisma.ParedeLeve, id, x, y, ateX, ateY, 0, 2850);

        internal static PredioEmTorre NoCanto(double largura = 750, double fundo = 120) => Padrao().Com(Tipo3,
            Parede(31, 1750 - largura, 2500 - fundo, 1750, 2550 - fundo), Parede(32, 1700 - largura, 2500 - fundo, 1750 - largura, 2550))
            .Com(Tipo3, Chuveiro(y: 2400 - fundo));

        internal static PredioEmTorre AoNorte(bool bloco) => Padrao().Com(Tipo3, Chuveiro()).Com(Tipo3,
            Parede(40, 0, 2700, 150, 5700), Parede(41, 1750, 2700, 1900, 5700), Parede(42, 0, 5700, 1900, 5850))
            .Com(Tipo3, bloco ? new[] { Parede(43, 950, 2700, 1750, 2820) }
                : new[] { Parede(44, 950, 2700, 1000, 2870), Parede(45, 1000, 2820, 1750, 2870) });

        // A parede do meio separa dois banheiros de 1600 × 2400 mm, com uma peça de cada lado, encostada nela.
        internal static PredioEmTorre DeCostas(double paredeMm, params PecaLida[] pecas) => Padrao().Com(Tipo3,
                Parede(12, 0, 2550, 1900, 2550 + paredeMm), Parede(40, 0, 2550 + paredeMm, 150, 5700),
                Parede(41, 1750, 2550 + paredeMm, 1900, 5700), Parede(42, 0, 5700, 1900, 5850))
            .Com(Tipo3, pecas);

        internal static ResultadoDaAnalise Analisar(PredioEmTorre torre, double? larguraMm = null, double? profundidadeMm = null,
            int esgoto = 1, int pluvial = 1, (TipoDeAparelho Tipo, Ponto Ponto)[] clicados = null, double graus = 0,
            ShaftExistente[] existentes = null, Ponto[] meus = null)
        {
            Ponto Girar(Ponto p) => Girado(p, graus, default);
            var pontos = (clicados ?? Array.Empty<(TipoDeAparelho, Ponto)>()).Select(p => (p.Item1, Girar(p.Item2))).ToList();
            var pedido = new PedidoPorAparelho(torre.Movido(Girar).Caminho(), pontos, larguraMm, profundidadeMm, esgoto, pluvial,
                existentes ?? Array.Empty<ShaftExistente>(), meus ?? Array.Empty<Ponto>(), AlturasInformadas.Nenhuma,
                Array.Empty<string>(), Array.Empty<string>());
            return AnalisePorAparelho.Executar(pedido, null, default);
        }
    }
}
