using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ShaftsInseridosTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Dois chuveiros iguais a 25 cm, um de cada lado da parede: cada shaft inserido segue com o dele.</summary>
    public sealed class AparelhosDeCostasTests
    {
        private const double ParedeMm = 210;

        private static PredioEmTorre Torre(bool sul = true, bool norte = true, double paredeMm = ParedeMm) => DeCostas(paredeMm,
            new[] { sul ? Chuveiro() : null, norte ? Chuveiro(y: 2650 + paredeMm, id: 10) : null }.Where(p => p != null).ToArray());

        private static ResultadoDaAnalise Analisar(PredioEmTorre torre, params ShaftExistente[] existentes) =>
            CenarioDoTipo.Analisar(torre, larguraMm: 400, existentes: existentes);

        private static LocalAnalisado[] Principais(ResultadoDaAnalise r) => r.Locais.Where(l => !l.Lugar.SegundaLinha).ToArray();

        private static ShaftAInserir[] Preparar(ResultadoDaAnalise r, ShaftExistente[] doModelo, params LocalAnalisado[] linhas) =>
            ShaftAInserir.Preparar(linhas, doModelo.Select(s => s.Codigo), doModelo, r.AlturasDoAnalisado).ToArray();

        // De cada chuveiro lido, do sul para o norte, o código do shaft na linha dele.
        private static string[] Codigos(ResultadoDaAnalise r) => Principais(r)
            .SelectMany(l => l.Lugar.Aparelhos.Select(a => (a.Pontos[0].Y, l.Verificacao.JaInserido)))
            .OrderBy(a => a.Y).Select(a => a.JaInserido).ToArray();

        [Theory]
        [InlineData(90)]
        [InlineData(ParedeMm)]
        public void CadaUmFicaComOSeuShaft(double paredeMm)
        {
            var antes = Analisar(Torre(paredeMm: paredeMm));
            var pontos = Principais(antes).Select(l => Assert.Single(l.Lugar.Aparelhos).Pontos[0]).ToArray();
            Assert.Equal(2, pontos.Length);
            Assert.True(Math.Abs(pontos[0].Y - pontos[1].Y) < 300);

            // Os dois de uma vez ou um depois do outro.
            var shafts = Preparar(antes, Array.Empty<ShaftExistente>(), Principais(antes)).Select(s => NoModelo(s))
                .OrderBy(s => s.Identidade.Atende[0].Ponto.Y).ToArray();
            Preparar(antes, shafts.Take(1).ToArray(), Principais(antes)
                .Where(l => l.Lugar.Aparelhos[0].Pontos[0].Y > shafts[0].Identidade.Atende[0].Ponto.Y).ToArray());

            for (int vez = 0; vez < 3; vez++)
            {
                var torre = Torre(paredeMm: paredeMm).Embaralhado(vez);
                var lidos = vez == 1 ? shafts.Reverse().ToArray() : shafts;
                Assert.Equal(shafts.Select(s => s.Codigo), Codigos(Analisar(torre, lidos)));
                Assert.Equal(new[] { shafts[0].Codigo, null }, Codigos(Analisar(torre, shafts[0])));
                Assert.Equal(new[] { null, shafts[1].Codigo }, Codigos(Analisar(torre, shafts[1])));
            }
        }

        [Fact]
        public void SemODeleOShaftNaoPassaParaOVizinhoDeCostas()
        {
            var antes = Analisar(Torre());
            var sul = NoModelo(Preparar(antes, Array.Empty<ShaftExistente>(),
                Principais(antes).OrderBy(l => l.Lugar.Aparelhos[0].Pontos[0].Y).First()).Single());
            var depois = Analisar(Torre(sul: false), sul);
            Assert.Null(Assert.Single(Principais(depois)).Verificacao.JaInserido);
            Assert.Contains(depois.Avisos, a => a.StartsWith("O aparelho de SH-01 (chuveiro) não foi encontrado"));
        }

        /// <summary>A parede engrossou para dentro do box, e o ponto gravado ficou no meio dela.</summary>
        [Fact]
        public void AParedeQueEngrossouNaoTiraOShaftDoAparelho()
        {
            var antes = Analisar(Torre(norte: false));
            var sul = NoModelo(Preparar(antes, Array.Empty<ShaftExistente>(), Principais(antes)).Single());
            var torre = Torre(sul: false, norte: false).Com(Tipo3, Parede(12, 0, 2400, 1900, 2550 + ParedeMm))
                .Com(Tipo3, Chuveiro(y: 2300));
            Assert.Equal(new[] { sul.Codigo }, Codigos(Analisar(torre, sul)));
        }

        [Theory]
        [InlineData("SH-02")]
        [InlineData("SH-01")] // o Revit repete o código na cópia
        public void ACopiaNoLugarDoOutroSaiEmAviso(string codigoDaCopia)
        {
            var antes = Analisar(Torre());
            var linhas = Principais(antes).OrderBy(l => l.Lugar.Aparelhos[0].Pontos[0].Y).ToArray();
            var sul = NoModelo(Preparar(antes, Array.Empty<ShaftExistente>(), linhas[0]).Single());
            var copia = new ShaftExistente(codigoDaCopia, SituacaoDoShaft.Sugerido, linhas[1].Local.Retangulo, sul.Identidade, 9000);
            var depois = Analisar(Torre(), sul, copia);
            Assert.Equal(new[] { "SH-01", codigoDaCopia }, Codigos(depois));
            MesmoRetangulo(sul.Retangulo, Principais(depois).Single(l => l.Lugar.Aparelhos[0].Pontos[0].Y < 2550).Local.Retangulo);
            Assert.Contains(depois.Avisos, a => a.Contains($"tem mais de um shaft no modelo: SH-01 e {codigoDaCopia}."));
        }

        /// <summary>Uma viga para os dois no mesmo andar, e cada um ganha a própria reserva.</summary>
        [Fact]
        public void AsReservasDeTransicaoTambemNaoSeConfundem()
        {
            var torre = Torre().Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1500, 3000, 3700, -500, 0));
            var pedido = ReservasProntasTests.Pedido(torre);
            var antes = ReservasProntasTests.Planejar(pedido);
            Assert.Equal(2, antes.Plano.Escolhidas.Count);
            var reservas = antes.Plano.Escolhidas.Select((o, i) => ReservasProntasTests.NoModelo(o, $"SH-{i + 1:00}")).ToArray();
            string[] Prontas(params (int, ShaftExistente)[] doModelo)
            {
                var r = ReservasProntasTests.Planejar(pedido, doModelo);
                return antes.Plano.Escolhidas.Select(o => r.Plano.Para(ReservasProntasTests.Origem(r, o.Origens[0].Lugar.Aparelhos[0].Nome)))
                    .Select(o => o?.Local.Verificacao.JaInserido).ToArray();
            }
            Assert.Equal(new[] { "SH-01", "SH-02" }, Prontas(reservas));
            Assert.Equal(new[] { "SH-01", null }, Prontas(reservas[0]));
            Assert.Equal(new[] { null, "SH-02" }, Prontas(reservas[1]));

            // A segunda reserva entra depois da primeira.
            var segunda = antes.Plano.Escolhidas[1];
            var daTransicao = TubosDaTransicao.DoPlano(segunda).Identidade(null);
            Assert.Single(ShaftAInserir.Preparar(new[] { segunda.Local }, Array.Empty<string>(), Array.Empty<ShaftExistente>(),
                new AlturasDoPavimento(segunda.Local.Descida.Caminho.Analisado.Pavimento, new AlturasInformadas(2500, null, false, false)),
                daTransicao, new[] { reservas[0].Shaft }));
        }
    }
}
