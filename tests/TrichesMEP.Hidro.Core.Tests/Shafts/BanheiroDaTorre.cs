using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O Tipo 3 da torre: um banheiro de 1600 × 2400 mm por dentro, de (150, 150) a (1750, 2550), com a porta na parede
    /// sul. Quem testa escreve e lê sempre na planta reta; o giro e a distância da origem ficam aqui.</summary>
    internal sealed class BanheiroDaTorre
    {
        internal const double NivelMm = 9000;
        private readonly double _cosseno, _seno, _longeMm;

        internal BanheiroDaTorre(double graus = 0, double longeMm = 0)
        {
            _cosseno = Math.Cos(graus * Math.PI / 180); _seno = Math.Sin(graus * Math.PI / 180); _longeMm = longeMm;
        }

        /// <summary>Reta, a 30° e a 90° e, a 30°, a 100 km da origem.</summary>
        internal static IEnumerable<BanheiroDaTorre> Plantas => new[]
        {
            new BanheiroDaTorre(), new BanheiroDaTorre(30), new BanheiroDaTorre(90), new BanheiroDaTorre(30, 1e8),
        };

        internal static Prisma Parede(int id, double x0, double y0, double x1, double y1, double fundoMm = 0, double topoMm = 2850) =>
            PredioFicticio.Bloco($"Parede {id} (ARQ)", CategoriaDoPrisma.ParedeLeve, x0, y0, x1, y1, NivelMm + fundoMm, NivelMm + topoMm);

        internal static Prisma Pilar(int id, double x0, double y0, double x1, double y1) =>
            PredioFicticio.Bloco($"Pilar {id} (EST)", CategoriaDoPrisma.Pilar, x0, y0, x1, y1, NivelMm, NivelMm + 2850);

        internal static Prisma Porta(int id, double x0, double y0, double x1, double y1, double fundoMm = 0) => PredioFicticio.Bloco(
            $"Porta ou janela {id} (ARQ)", CategoriaDoPrisma.PortaOuJanela, x0, y0, x1, y1, NivelMm + fundoMm, NivelMm + 2100);

        /// <summary>O banheiro com estes elementos, cada um no lugar do que tem a mesma referência.</summary>
        internal static Prisma[] Com(params Prisma[] outros) => new[]
        {
            PredioFicticio.Bloco("Laje 1 (EST)", CategoriaDoPrisma.Laje, 0, 0, 10000, 8000, NivelMm - 150, NivelMm),
            Parede(12, 0, 2550, 1900, 2700), Parede(13, 0, 0, 1900, 150),
            Parede(14, 0, 150, 150, 2550), Parede(15, 1750, 150, 1900, 2550), Porta(30, 200, 0, 900, 150),
        }.Where(e => outros.All(outro => outro.Referencia != e.Referencia)).Concat(outros).ToArray();

        /// <summary>As duas paredes de 50 mm que, com as do norte e do leste, fecham um vão com estas medidas.</summary>
        internal static Prisma[] NoCanto(double xMm, double yMm) => new[]
        {
            Parede(20, 1750 - xMm, 2500 - yMm, 1750, 2550 - yMm), Parede(21, 1700 - xMm, 2500 - yMm, 1750 - xMm, 2550),
        };

        /// <summary>As paredes que fecham outro ambiente ao norte, a partir desta face.</summary>
        internal static Prisma[] AoNorte(double faceMm = 2700, double fundoMm = 2000) => new[]
        {
            Parede(23, 0, faceMm, 150, faceMm + fundoMm), Parede(24, 1750, faceMm, 1900, faceMm + fundoMm),
            Parede(25, 0, faceMm + fundoMm, 1900, faceMm + fundoMm + 150),
        };

        /// <summary>Um vão de 750 × 120 entre o banheiro e o que houver ao norte. As pontas dele são maciças: só os lados maiores
        /// têm ambiente adiante.</summary>
        internal static Prisma[] EntreDois(double doBanheiroMm, double doNorteMm, params Prisma[] aoNorte)
        {
            double inicioMm = 2550 + doBanheiroMm, fimMm = inicioMm + 120;
            return Com(new[]
            {
                Parede(12, 0, 2550, 1900, inicioMm), Pilar(1, 0, inicioMm, 575, fimMm), Pilar(2, 1325, inicioMm, 1900, fimMm),
                Parede(22, 0, fimMm, 1900, fimMm + doNorteMm),
            }.Concat(aoNorte).ToArray());
        }

        /// <summary>O mesmo, com outro ambiente ao norte e um pilar que esconde dele o começo do vão.</summary>
        internal static Prisma[] EntreDoisAmbientes(double doBanheiroMm, double doNorteMm, double escondidoMm = 0)
        {
            double faceMm = 2670 + doBanheiroMm + doNorteMm;
            return EntreDois(doBanheiroMm, doNorteMm,
                AoNorte(faceMm).Append(Pilar(3, 475, faceMm, 575 + escondidoMm, faceMm + 500)).ToArray());
        }

        /// <summary>Em cada planta, o único vão destes elementos e os seus donos, ditos por "banheiro", "norte" e "fora".</summary>
        internal static void AssertVao(IEnumerable<Prisma> elementos, Action<BanheiroDaTorre, VaoFechado, IReadOnlyList<string>> conferir)
        {
            foreach (BanheiroDaTorre planta in Plantas)
            {
                AmbientesDoPavimento ambientes = planta.Ambientes(elementos);
                VaoFechado vao = Assert.Single(ambientes.Vaos);
                conferir(planta, vao, vao.Donos.Select(d => planta.Nome(ambientes, d)).ToList());
            }
        }

        /// <summary>Em cada planta, as vistas do único vão, na ordem: o ambiente, a parede e o trecho, como "banheiro 90 870".</summary>
        internal static void AssertVistas(IEnumerable<Prisma> elementos, params string[] vistas)
        {
            foreach (BanheiroDaTorre planta in Plantas)
            {
                AmbientesDoPavimento ambientes = planta.Ambientes(elementos);
                Assert.Equal(vistas, Assert.Single(ambientes.Vaos).Vistas.Select(v => FormattableString.Invariant(
                    $"{planta.Nome(ambientes, v.Ambiente)} {v.ParedeMm:0.###} {v.TrechoMm:0.###}")));
            }
        }

        private string Nome(AmbientesDoPavimento ambientes, int ambiente) => ambiente == AmbientesDoPavimento.Fora ? "fora"
            : ambiente == ambientes.De(Em(900, 600)) ? "banheiro" : "norte";

        internal static void AssertDirecao(double x, double y, BanheiroDaTorre planta, VaoFechado vao)
        {
            var (direcaoX, direcaoY) = planta.DeVolta(vao.Lugar.Direcao.X, vao.Lugar.Direcao.Y);
            Assert.Equal((x, y), (Math.Round(direcaoX, 6) + 0.0, Math.Round(direcaoY, 6) + 0.0));
        }

        internal Ponto Em(double x, double y) => new Ponto(_longeMm + x * _cosseno - y * _seno, _longeMm + x * _seno + y * _cosseno, 0);

        internal (double X, double Y) DeVolta(Ponto ponto) => DeVolta(ponto.X - _longeMm, ponto.Y - _longeMm);

        /// <summary>De uma direção, que o deslocamento não muda.</summary>
        internal (double X, double Y) DeVolta(double x, double y) => (x * _cosseno + y * _seno, y * _cosseno - x * _seno);

        internal RegiaoEmPlanta Regiao(RegiaoEmPlanta reta) => new RegiaoEmPlanta(reta.Contorno.Select(p => Em(p.X, p.Y)).ToList(),
            reta.Furos.Select(furo => (IReadOnlyList<Ponto>)furo.Select(p => Em(p.X, p.Y)).ToList()).ToList());

        internal Prisma Elemento(Prisma reto) =>
            new Prisma(reto.Referencia, reto.Categoria, Regiao(reto.Regiao), reto.FundoMm, reto.TopoMm);

        internal PavimentoLido Pavimento(IEnumerable<Prisma> elementos) =>
            new PavimentoLido(NivelMm, NivelMm + 3000, elementos.Select(Elemento).ToList());

        internal PecaLida Chuveiro(double x0, double y0, double x1, double y1) => new PecaLida(TipoDePeca.Chuveiro,
            Regiao(new RegiaoEmPlanta(PredioFicticio.Retangulo(x0, y0, x1, y1))), NivelMm + 2000, NivelMm + 2200, "Chuveiro 9 (ARQ)");

        internal AmbientesDoPavimento Ambientes(IEnumerable<Prisma> elementos) =>
            new AmbientesDoPavimento(Pavimento(elementos), new[] { Em(1400, 2400) }, CancellationToken.None);
    }
}
