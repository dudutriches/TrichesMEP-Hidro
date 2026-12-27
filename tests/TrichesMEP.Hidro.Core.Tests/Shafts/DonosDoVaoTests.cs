using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.BanheiroDaTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class DonosDoVaoTests
    {
        private static void AssertDonos(IEnumerable<Prisma> elementos, params string[] donos) => AssertVao(elementos, (_, vao, achados) =>
        {
            Assert.Equal(donos, achados);
            Assert.Equal((750, 120), (Math.Round(vao.Lugar.Dimensoes.LarguraMm, 3), Math.Round(vao.Lugar.Dimensoes.ProfundidadeMm, 3)));
        });

        [Theory]
        [InlineData(70, 100, "banheiro")]
        [InlineData(100, 70, "norte")]
        [InlineData(79, 100, "banheiro")]
        public void DonoEOAmbienteDaParedeMaisFina(double doBanheiroMm, double doNorteMm, string dono) =>
            AssertDonos(EntreDoisAmbientes(doBanheiroMm, doNorteMm), dono);

        [Theory]
        [InlineData(90, 100, 450)] // o norte vê 300 dos 750 mm
        [InlineData(100, 90, 450)]
        [InlineData(100, 90, 300)] // vê 450
        public void EmpateDeParedeVaiParaQuemVeMais(double doBanheiroMm, double doNorteMm, double escondidoMm) =>
            AssertDonos(EntreDoisAmbientes(doBanheiroMm, doNorteMm, escondidoMm), "banheiro");

        [Theory]
        [InlineData(90, 100, 0)]
        [InlineData(80, 100, 0)]
        [InlineData(90, 100, 250)] // o norte vê 500 dos 750 mm
        public void EmpateCompletoTemDoisDonos(double doBanheiroMm, double doNorteMm, double escondidoMm) =>
            AssertDonos(EntreDoisAmbientes(doBanheiroMm, doNorteMm, escondidoMm), "banheiro", "norte");

        /// <summary>O prédio espelhado em X, com o banheiro no mesmo lugar.</summary>
        private static Prisma[] Refletido(Prisma[] elementos) => elementos.Select(e => new Prisma(e.Referencia, e.Categoria,
            new RegiaoEmPlanta(e.Regiao.Contorno.Select(p => new Ponto(1900 - p.X, p.Y, 0)).ToList()), e.FundoMm, e.TopoMm)).ToArray();

        [Theory]
        [InlineData(1000, 1575, 870, 550, "banheiro")]
        [InlineData(1000, 1625, 870, 600, "banheiro", "norte")]
        [InlineData(923, 1595, 947, 671.938, "banheiro", "norte")] // 13 raios de 827 / 16 mm
        public void QuemVeDoisTercosDoOutroTambemEDono(double inicioMm, double pilarMm, double vistoDoBanheiroMm, double vistoDoNorteMm,
            params string[] donos)
        {
            // O vão do canto, com 90 mm para o banheiro em dois lados e 100 para a sala, onde o pilar esconde a ponta dele.
            Prisma[] elementos = Com(AoNorte(2650).Concat(new[]
            {
                Parede(12, 0, 2550, 1900, 2650), Parede(20, inicioMm, 2340, 1750, 2430),
                Parede(21, inicioMm - 90, 2340, inicioMm, 2550), Pilar(3, pilarMm, 2650, 2000, 3250),
            }).ToArray());
            foreach (Prisma[] predio in new[] { elementos, Refletido(elementos) })
            {
                AssertVao(predio, (_, vao, achados) =>
                {
                    Assert.Equal(donos, achados);
                    Assert.Equal((1750 - inicioMm, 120),
                        (Math.Round(vao.Lugar.Dimensoes.LarguraMm, 3), Math.Round(vao.Lugar.Dimensoes.ProfundidadeMm, 3)));
                });
                AssertVistas(predio, FormattableString.Invariant($"banheiro 90 {vistoDoBanheiroMm}"),
                    FormattableString.Invariant($"norte 100 {vistoDoNorteMm}"), "fora 150 120");
            }
        }

        [Fact]
        public void EspelhadoDaOMesmo()
        {
            void Assertar(Prisma[] elementos, params string[] vistas)
            {
                foreach (Prisma[] predio in new[] { elementos, Refletido(elementos) })
                {
                    AssertVao(predio, (_, __, donos) => Assert.Equal(new[] { "banheiro" }, donos));
                    AssertVistas(predio, vistas);
                }
            }
            // Um bloco de 827 mm, com os 227 do canto atrás de um pilar: dos 16 raios da frente, 12 chegam ao banheiro.
            Assertar(Com(Parede(40, 923, 2430, 1750, 2550), Pilar(1, 1523, 1900, 1750, 2430)), "banheiro 0 740.25", "fora 150 947");
            // Bem na linha de um raio, a face de um pilar às costas: dos 16, só 11 chegam ao lado de fora.
            Assertar(Com(Parede(40, 950, 2430, 1750, 2550), Pilar(1, 1525, 2550, 1900, 3050)), "banheiro 0 920", "fora 150 670");
        }

        [Fact]
        public void AEspessuraEADoMeio() => AssertDonos(EntreDoisAmbientes(40, 90).Concat(new[]
        {
            // Para o banheiro, são 40 mm num nicho, 200 num trecho e 100 no resto.
            Pilar(5, 0, 2490, 725, 2550), Pilar(6, 875, 2490, 1900, 2550), Pilar(7, 1025, 2390, 1175, 2490),
        }), "norte", "banheiro");

        [Fact]
        public void RessaltoNoVaoNaoEscondeOVizinho() =>
            // O retângulo para na face do ressalto. Fora dele, o raio ainda anda 40 mm pelo vão antes da parede do norte.
            AssertVao(EntreDoisAmbientes(100, 90).Append(Pilar(5, 1200, 2730, 1325, 2770)), (planta, vao, donos) =>
            {
                Assert.Equal(80, vao.Lugar.Dimensoes.ProfundidadeMm, 3);
                Assert.Equal(new[] { "norte", "banheiro" }, donos);
            });

        [Fact]
        public void RaioQuePassaPelaFrestaDaParedeNaoConta() => AssertVistas(Com(
            // Ele cai no banheiro, e a parede solta mais adiante não é a do vão.
            Parede(20, 1000, 2426, 1355, 2436), Parede(26, 1395, 2426, 1750, 2436), Parede(21, 945, 2426, 1000, 2550),
            Parede(27, 1000, 2100, 1750, 2200)), "banheiro 10 814", "fora 150 864");

        [Fact]
        public void ParedePorDentroDoVaoTambemConta() => AssertVistas(EntreDois(10, 100)
            // A de 10 mm para o banheiro acaba 70 mm antes da ponta, e o resto é uma por dentro, com a face na linha do vão.
            .Where(e => e.Referencia != "Parede 12 (ARQ)").Append(Pilar(4, 0, 2550, 1255, 2560)).Append(Parede(12, 1255, 2560, 1325, 2570)),
            "banheiro 10 750", "fora 100 750");

        [Fact]
        public void ForaNuncaEDono() => AssertDonos(EntreDois(100, 50), "banheiro");

        [Fact]
        public void ForaVeMasNaoEDona()
        {
            AssertDonos(EntreDois(100, 50), "banheiro");
            AssertVistas(EntreDois(100, 50), "banheiro 100 750", "fora 50 750");
        }

        [Theory]
        [InlineData(1650, 100)]
        [InlineData(1675, 50)] // de 75 mm, só um raio cai no ambiente
        public void VistoSoPelaPonta(double inicioMm, double trechoMm) => AssertVistas(Com(
            // Atrás da quina do banheiro, com o começo na frente dele e o resto além da parede do leste.
            Parede(16, 1900, 2550, inicioMm + 800, 2700), Pilar(1, inicioMm - 500, 2700, inicioMm, 2820),
            Pilar(2, inicioMm + 750, 2700, inicioMm + 1250, 2820), Pilar(3, inicioMm - 500, 2820, inicioMm + 1250, 3300)),
            $"banheiro 150 {trechoMm}", "fora 150 500");

        [Theory]
        [InlineData(325, "banheiro")] // 0,465 m² na malha, que é quem decide
        [InlineData(350, "norte")] // 0,504
        public void RegiaoDeAteMeioMetroQuadradoNaoEDona(double fundoMm, string dono) => // a porta não a deixa virar vão
            AssertDonos(EntreDois(100, 70, AoNorte(2840, fundoMm).Append(Porta(31, 500, 2840 + fundoMm, 1300, 2990 + fundoMm)).ToArray()),
                dono);

        [Fact]
        public void ParedeDeMaisDe400NaoTemDono()
        {
            AssertDonos(EntreDoisAmbientes(400, 450), "banheiro");
            AssertDonos(EntreDoisAmbientes(401, 450));
        }

        [Fact]
        public void OutroVaoNaoEDono()
        {
            // Dois vãos lado a lado no canto do banheiro. As células do maior, em L por causa do pilar, somam mais de 0,5 m².
            Prisma[] doisVaos = Com(NoCanto(900, 850).Concat(new[]
            {
                Pilar(1, 1400, 2250, 1750, 2550), Parede(22, 650, 1200, 800, 1700), Parede(23, 650, 1700, 700, 2550),
            }).ToArray());
            Assert.All(Plantas, planta =>
                Assert.Equal(new[] { 1, 1 }, planta.Ambientes(doisVaos).Vaos.Select(v => v.Donos.Count)));
        }

        [Theory]
        [InlineData(50, 70, 0, "norte")]
        [InlineData(50, 70, 25, "norte")] // até uma célula entre as camadas, ali não cabe ambiente
        [InlineData(30, 110, 25, "banheiro")]
        public void ParedeEmCamadasContaInteira(double doBanheiroMm, double doNorteMm, double entreCamadasMm, string dono) =>
            AssertDonos(EntreDoisAmbientes(doBanheiroMm, doNorteMm)
                .Append(Parede(16, 0, 2500 - entreCamadasMm, 1900, 2550 - entreCamadasMm)), dono);

        [Fact]
        public void ParedeSoltaAdianteNaoEntraNaConta() =>
            AssertDonos(EntreDoisAmbientes(30, 70).Append(Parede(16, 0, 2440, 1500, 2490)), "banheiro");

        [Theory]
        [InlineData(70, 100, 1, "Parede 22 (ARQ)")] // para o banheiro, embora a primeira referência seja a dele
        [InlineData(90, 100, -1, "Parede 12 (ARQ)")] // dos dois lados há dono: costas na primeira referência
        [InlineData(450, 450, -1, "Parede 12 (ARQ)")] // sem dono
        public void AFrenteOlhaParaODono(double doBanheiroMm, double doNorteMm, double direcaoX, string apoio) =>
            AssertVao(EntreDoisAmbientes(doBanheiroMm, doNorteMm), (planta, vao, _) =>
            {
                AssertDirecao(direcaoX, 0, planta, vao);
                Assert.Equal(apoio, vao.Lugar.Apoio);
            });

        [Theory]
        [InlineData(2551, "Parede 11 (ARQ)")] // empatam a 1 mm: vale a primeira referência
        [InlineData(2552, "Parede 12 (ARQ)")]
        public void OApoioEAFaceMaisProxima(double faceDa11Mm, string apoio) => AssertVao(Com(NoCanto(750, 120)
            .Append(Parede(12, 0, 2550, 1400, 2700)).Append(Parede(11, 1400, faceDa11Mm, 1900, 2700)).ToArray()),
            (planta, vao, _) => Assert.Equal(apoio, vao.Lugar.Apoio));
    }
}
