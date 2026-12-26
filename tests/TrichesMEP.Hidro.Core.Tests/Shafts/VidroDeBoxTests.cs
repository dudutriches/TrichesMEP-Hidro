using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.BanheiroDaTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class VidroDeBoxTests
    {
        /// <summary>Um box de 900 × 900 mm no canto nordeste, com o chuveiro dentro.</summary>
        private static readonly Prisma[] Fechamento = { Porta(41, 850, 1640, 1750, 1650), Porta(42, 840, 1640, 850, 2550) };

        private static string Painel(int id) => $"Porta ou janela {id} (ARQ)";

        /// <summary>Em cada planta, viram box só estes painéis; sem nenhum, voltam o mesmo pavimento e as mesmas peças. O chuveiro tem
        /// 200 × 200 mm e encosta na parede norte.</summary>
        private static void AssertBox(Prisma[] elementos, double chuveiroXMm, int[] paineis, params int[] viram)
        {
            foreach (BanheiroDaTorre planta in Plantas)
            {
                PavimentoLido pavimento = planta.Pavimento(elementos);
                PecaLida[] pecas = { planta.Chuveiro(chuveiroXMm, 2350, chuveiroXMm + 200, 2550) };
                var (depois, todas) = VidroDeBox.Separar(pavimento, paineis.Select(Painel).ToList(), pecas, CancellationToken.None);
                if (viram.Length == 0)
                {
                    Assert.Same(pavimento, depois);
                    Assert.Same(pecas, todas);
                    continue;
                }
                List<Prisma> vidros = viram.Select(id => pavimento.Elementos.Single(e => e.Referencia == Painel(id))).ToList();
                Assert.Equal(pavimento.Elementos.Except(vidros), depois.Elementos);
                Assert.Equal((pavimento.NivelMm, pavimento.NivelAcimaMm), (depois.NivelMm, depois.NivelAcimaMm));
                Assert.Same(pecas[0], todas[0]);
                Assert.Equal(viram.Zip(vidros, (id, v) => (TipoDePeca.Box, v.Regiao, v.FundoMm, v.TopoMm, $"Vidro de box {id} (ARQ)")),
                    todas.Skip(1).Select(p => (p.Tipo, p.Corpo, p.FundoMm, p.TopoMm, p.Referencia)));
            }
        }

        [Theory]
        [InlineData(1440)] // a 900 mm do chuveiro
        [InlineData(1340)] // a 1000
        public void PainelQueNaoSeparaEBox(double yMm) => // com um pilar a 100 mm dele, do outro lado
            AssertBox(Com(Porta(41, 750, yMm, 1750, yMm + 10), Pilar(1, 1150, yMm - 300, 1350, yMm - 100)), 1300, new[] { 41 }, 41);

        [Fact]
        public void PainelLongeDoChuveiroNaoEOlhado() =>
            AssertBox(Com(Porta(41, 750, 1339, 1750, 1349)), 1300, new[] { 41 });

        [Fact]
        public void PainelQueFechaSoOChuveiroEBox() => AssertBox(Com(Fechamento), 1300, new[] { 41, 42 }, 41, 42);

        [Fact]
        public void JanelaNoBoxNaoEPorta()
        {
            // A janela, com peitoril de 1100 mm, fica na parede norte, dentro do box.
            AssertBox(Com(Fechamento.Append(Porta(31, 1000, 2550, 1600, 2700, 1100)).ToArray()), 1300, new[] { 41, 42 }, 41, 42);
            // Com o fundo no piso, é uma porta, e o vidro separa dois ambientes.
            AssertBox(Com(Fechamento.Append(Porta(31, 1000, 2550, 1600, 2700)).ToArray()), 1300, new[] { 41, 42 });
        }

        [Fact]
        public void JanelaDoBanheiroContinuaJanela()
        {
            Prisma[] naFachada =
            {
                Parede(15, 1750, 150, 1900, 2100), Porta(41, 1750, 2100, 1900, 2500), Parede(16, 1750, 2500, 1900, 2550),
            };
            AssertBox(Com(naFachada), 950, new[] { 41 }); // a 600 mm
            Prisma[] entreDoisComPorta = { Porta(41, 150, 1640, 1750, 1650), Porta(31, 0, 1800, 150, 2500) };
            AssertBox(Com(entreDoisComPorta), 1300, new[] { 41 });
            AssertBox(Com(Porta(41, 1000, 2620, 1600, 2630)), 1300, new[] { 41 }); // no meio de uma parede sem o vão dela
        }

        [Fact]
        public void PainelForaDoBoxContinuaJanela()
        {
            // O box fechado não tem porta, mas o painel da parede leste, a menos de 1 m do chuveiro, é do resto do banheiro.
            Prisma[] elementos = Com(Fechamento.Concat(new[]
            {
                Parede(15, 1750, 150, 1900, 1050), Porta(43, 1750, 1050, 1900, 1550), Parede(16, 1750, 1550, 1900, 2550),
            }).ToArray());
            AssertBox(elementos, 1300, new[] { 41, 42, 43 }, 41, 42);
        }

        [Fact]
        public void RegiaoQueChegaABordaContaComoComPorta()
        {
            // O ambiente do chuveiro vai além da malha local, e a porta dele pode estar lá.
            Prisma[] comprido =
            {
                Parede(12, 0, 7500, 1900, 7650), Parede(14, 0, 150, 150, 7500), Parede(15, 1750, 150, 1900, 7500),
                Porta(41, 150, 1640, 1750, 1650),
            };
            AssertBox(Com(comprido), 800, new[] { 41 });
        }

        [Fact]
        public void SemChuveiroNadaMuda()
        {
            PavimentoLido pavimento = new BanheiroDaTorre().Pavimento(Com(Fechamento));
            PecaLida[] pecas = { new PecaLida(TipoDePeca.Banheira, pavimento.Elementos[0].Regiao, 9000, 9500, "Banheira 9 (ARQ)") };
            var (depois, todas) = VidroDeBox.Separar(pavimento, new[] { Painel(41), Painel(42) }, pecas, CancellationToken.None);
            Assert.Same(pavimento, depois);
            Assert.Same(pecas, todas);
        }

        [Fact]
        public void CancelarInterrompe()
        {
            var planta = new BanheiroDaTorre();
            Assert.Throws<OperationCanceledException>(() => VidroDeBox.Separar(planta.Pavimento(Com(Fechamento)), new[] { Painel(41) },
                new[] { planta.Chuveiro(1300, 2350, 1500, 2550) }, new CancellationToken(true)));
        }
    }
}
