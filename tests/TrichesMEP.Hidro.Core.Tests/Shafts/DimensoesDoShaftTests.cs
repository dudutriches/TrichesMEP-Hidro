using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class DimensoesDoShaftTests
    {
        private static PrumadaDeEntrada Prumada(double dnMm, double? externoMm, RedeDaPrumada rede = RedeDaPrumada.Esgoto,
            double? declividadePercentual = null) =>
            new PrumadaDeEntrada("TQ", rede, new Ponto(1000, 1000, 0), dnMm, externoMm, declividadePercentual);

        private static void AssertTamanho(double larguraMm, double profundidadeMm, params PrumadaDeEntrada[] prumadas)
        {
            DimensoesDoShaft sugerido = DimensoesDoShaft.Sugerir(prumadas);
            Assert.Equal(larguraMm, sugerido.LarguraMm, 6);
            Assert.Equal(profundidadeMm, sugerido.ProfundidadeMm, 6);
        }

        [Fact]
        public void SugereTamanhoPelaFila()
        {
            AssertTamanho(530, 210, Enumerable.Repeat(Prumada(100, 110), 3).ToArray());
        }

        [Fact]
        public void Dn75UsaODesvioDe100()
        {
            PrumadaDeEntrada prumada = Prumada(75, 75);
            Assert.Equal(100, prumada.DnDoDesvioMm);
            Assert.Equal(110, prumada.DiametroExternoDoDesvioMm);
            AssertTamanho(210, 210, prumada);
        }

        [Fact]
        public void SemExternoLidoEstimaPeloDn()
        {
            Assert.Equal(160, Prumada(150, null).DiametroExternoDoDesvioMm);
            Assert.Equal(114, Prumada(100, 114).DiametroExternoDoDesvioMm);
        }

        [Theory]
        [InlineData(210, 50)]
        [InlineData(130, 10)]
        [InlineData(100, -5)]
        public void DistanciaDoTuboABorda(double profundidadeMm, double esperadoMm)
        {
            var prumadas = new[] { Prumada(100, 110), Prumada(100, 110) };
            Assert.Equal(esperadoMm, new DimensoesDoShaft(370, profundidadeMm).DoTuboABordaMm(prumadas), 6);
        }

        [Fact]
        public void LarguraJustaTambemAproximaOTuboDaBorda()
        {
            Assert.Equal(20, new DimensoesDoShaft(280, 210).DoTuboABordaMm(new[] { Prumada(100, 110), Prumada(100, 110) }), 6);
        }

        [Fact]
        public void VentilacaoOcupaEspacoSemRota()
        {
            PrumadaDeEntrada ventilacao = Prumada(75, 75, RedeDaPrumada.Ventilacao);
            Assert.False(ventilacao.TemRota);
            Assert.Equal(75, ventilacao.DnDoDesvioMm);
            Assert.True(Prumada(100, 110).TemRota);
            AssertTamanho(335, 210, Prumada(100, 110), ventilacao);
        }

        [Theory]
        [InlineData(100, 0.5, 1)]
        [InlineData(100, null, 1)]
        [InlineData(100, 2.5, 2.5)]
        [InlineData(75, 1.0, 1)] // o desvio é DN 100
        [InlineData(50, null, 1)]
        public void DeclividadeNaoFicaAbaixoDoMinimo(double dnMm, double? informada, double esperada)
        {
            Assert.Equal(esperada, Prumada(dnMm, null, declividadePercentual: informada).DeclividadePercentual);
        }

        [Theory]
        [InlineData(0, 110.0, null)]
        [InlineData(double.NaN, 110.0, null)]
        [InlineData(100, 0.0, null)]
        [InlineData(100, 110.0, 0.0)]
        [InlineData(100, 110.0, double.PositiveInfinity)]
        public void PrumadaRecusaMedidaInvalida(double dnMm, double? externoMm, double? declividadePercentual)
        {
            Assert.Throws<ArgumentException>(() => Prumada(dnMm, externoMm, declividadePercentual: declividadePercentual));
        }

        [Theory]
        [InlineData(0, 210)]
        [InlineData(210, -1)]
        [InlineData(double.NaN, 210)]
        public void TamanhoRecusaMedidaInvalida(double larguraMm, double profundidadeMm)
        {
            Assert.Throws<ArgumentException>(() => new DimensoesDoShaft(larguraMm, profundidadeMm));
        }

        [Fact]
        public void SemPrumadaNaoHaTamanho()
        {
            Assert.Throws<ArgumentException>(() => DimensoesDoShaft.Sugerir(new PrumadaDeEntrada[0]));
        }
    }
}
