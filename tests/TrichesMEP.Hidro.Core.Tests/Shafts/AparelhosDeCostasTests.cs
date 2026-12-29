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

        /// <summary>A viga do Primeiro toma as duas quinas junto da parede do meio. Cada um troca de canto do seu lado, e inserir um não
        /// muda o outro.</summary>
        [Fact]
        public void CadaUmEvitaODesvioDoSeuLado()
        {
            var torre = DeCostas(ParedeMm, Chuveiro(1100), Chuveiro(1100, 2650 + ParedeMm, 10))
                .Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 81, 1000, 2100, 1900, 3300, -500, 0));
            var antes = Analisar(torre);
            var linhas = Principais(antes).OrderBy(l => l.Lugar.Aparelhos[0].Pontos[0].Y).ToArray();
            Assert.All(linhas, l => Assert.EndsWith("evita desvio em Primeiro", TextoDeShafts.DoLocal(l)));
            Assert.True(linhas[0].Local.Centro.Y < 2550 && linhas[1].Local.Centro.Y > 2550 + ParedeMm);

            var shafts = Preparar(antes, Array.Empty<ShaftExistente>(), linhas).Select(s => NoModelo(s)).ToArray();
            Assert.Equal(new[] { "SH-01", "SH-02" }, Codigos(Analisar(torre, shafts)));
            for (int i = 0; i < 2; i++)
            {
                var depois = Analisar(torre, shafts[i]);
                var outra = Principais(depois).Single(l => l.Verificacao.JaInserido == null);
                Assert.Equal(TextoDeShafts.DoLocal(linhas[1 - i]), TextoDeShafts.DoLocal(outra));
                MesmoRetangulo(linhas[1 - i].Local.Retangulo, outra.Local.Retangulo);
            }
        }

        /// <summary>Dois banheiros dividem um vão, e a viga para o shaft dele na primeira laje. A busca separa o grupo, com uma descida reta
        /// de cada lado, e a análise seguinte acha cada shaft no aparelho dele.</summary>
        [Fact]
        public void DoisPresosNoMesmoVaoGanhamUmaDescidaDeCadaLado()
        {
            var torre = new[] { Tipo2, Primeiro, Terreo }.Aggregate(Padrao(), (t, nivel) =>
                    t.Com(nivel, Parede(40, 0, 2700, 150, 5700), Parede(41, 1750, 2700, 1900, 5700)))
                .Com(Tipo3, Parede(40, 0, 2700, 150, 5700), Parede(41, 1750, 2700, 1900, 5700), Parede(42, 0, 5700, 1900, 5850),
                    Parede(45, 150, 2950, 1750, 3100),
                    Elemento(CategoriaDoPrisma.Viga, 96, 0, 0, 1900, 850, -500, 0), Elemento(CategoriaDoPrisma.Viga, 97, 0, 1800, 1900, 4000, -500, 0),
                    Elemento(CategoriaDoPrisma.Viga, 98, 0, 5000, 1900, 5850, -500, 0))
                .Com(Tipo3, Chuveiro(1000, 2400), Chuveiro(1000, 3250, 10));
            var pedido = ReservasProntasTests.Pedido(torre);
            var antes = ReservasProntasTests.Planejar(pedido);
            Assert.Equal(2, Assert.Single(Principais(antes)).Lugar.Aparelhos.Count);
            var busca = antes.BuscarAlternativas(null, default);
            Assert.StartsWith("Separar o grupo em 2 reservas", Assert.Single(busca.Alteracoes).Motivo);
            var aceito = busca.Aplicar(busca.Alteracoes);
            var linhas = Principais(aceito).OrderBy(l => l.Lugar.Aparelhos[0].Pontos[0].Y).ToArray();
            Assert.Equal(2, linhas.Length);
            Assert.All(linhas, l => Assert.True(l.Descida.ChegaAoFim));
            Assert.True(linhas[0].Local.Centro.Y < 2550 && linhas[1].Local.Centro.Y > 3100);

            var shafts = Preparar(aceito, Array.Empty<ShaftExistente>(), linhas).Select(s => NoModelo(s)).ToArray();
            var comOsDois = ReservasProntasTests.Planejar(new PedidoPorAparelho(torre.Caminho(), Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, 1,
                shafts, Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false), Array.Empty<string>(), Array.Empty<string>()));
            Assert.Equal(new[] { "SH-01", "SH-02" }, Codigos(comOsDois));
            Assert.False(comOsDois.PodeBuscarAlternativas);
            Assert.DoesNotContain(comOsDois.Avisos, a => a.Contains("SH-0"));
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
