using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class PerfilDaRotaTests
    {
        private const double PartidaMm = 2865, MaximoMm = 2915, MinimoMm = 2635;

        /// <summary>Rota de 8 m a 1%, com um ponto a cada 100 mm. Os limites informados valem só em <paramref name="emMm"/>.</summary>
        private static PerfilDaRota RotaDe8m(int emMm = 0, double maximoMm = MaximoMm, double minimoMm = MinimoMm)
        {
            var pontos = Enumerable.Range(0, 81).Select(i => new PontoDoPerfil(i * 100, MaximoMm, MinimoMm)).ToArray();
            pontos[emMm / 100] = new PontoDoPerfil(emMm, maximoMm, minimoMm);
            return PerfilDaRota.Calcular(pontos, PartidaMm, 1);
        }

        private static void AssertPerfil(double sobraMm, double eixoFinalMm, PerfilDaRota perfil)
        {
            Assert.Equal(sobraMm, perfil.SobraMm, 3);
            Assert.Equal(eixoFinalMm, perfil.EixoFinalMm, 3);
        }

        [Fact]
        public void RotaSemViga() => AssertPerfil(150, 2785, RotaDe8m());

        [Fact]
        public void VigaRebaixaOEixo() => AssertPerfil(30, 2665, RotaDe8m(emMm: 3000, maximoMm: 2715));

        [Fact]
        public void ForroAltoNoMeioLimitaASobra() => AssertPerfil(25, 2785, RotaDe8m(emMm: 4000, minimoMm: 2800));

        [Fact]
        public void SemAlturaDaSobraNegativa() => AssertPerfil(-15, 2620, RotaDe8m(emMm: 6000, maximoMm: 2640));

        [Fact]
        public void DepoisDaVigaNaoVoltaASubir()
        {
            IReadOnlyList<double> eixosMm = RotaDe8m(emMm: 3000, maximoMm: 2715).EixosMm;
            Assert.Equal(81, eixosMm.Count);
            Assert.Equal(eixosMm.OrderByDescending(e => e), eixosMm);
            Assert.All(eixosMm.Skip(30), e => Assert.True(e <= 2715));
        }

        [Theory]
        [InlineData(0, 2715, 2715)] // viga sobre a partida
        [InlineData(500, 2915, 2860)] // a queda conta desde a partida
        public void PrimeiroPontoSegueAMesmaRegra(double distanciaMm, double maximoMm, double eixoMm) =>
            AssertPerfil(eixoMm - MinimoMm, eixoMm,
                PerfilDaRota.Calcular(new[] { new PontoDoPerfil(distanciaMm, maximoMm, MinimoMm) }, PartidaMm, 1));

        [Fact]
        public void DegrauDaLajeRebaixaNoMesmoPonto()
        {
            PerfilDaRota perfil = PerfilDaRota.Calcular(new[]
            {
                new PontoDoPerfil(0, MaximoMm, MinimoMm),
                new PontoDoPerfil(3000, MaximoMm, MinimoMm),
                new PontoDoPerfil(3000, 2715, MinimoMm),
                new PontoDoPerfil(8000, 2715, MinimoMm),
            }, PartidaMm, 2);
            Assert.Equal(new double[] { 2865, 2805, 2715, 2615 }, perfil.EixosMm);
            AssertPerfil(-20, 2615, perfil);
        }

        [Fact]
        public void RecusaEntradaInvalida()
        {
            PontoDoPerfil inicio = new PontoDoPerfil(0, MaximoMm, MinimoMm), fim = new PontoDoPerfil(100, MaximoMm, MinimoMm);
            PontoDoPerfil[] rota = { inicio, fim };
            Assert.Throws<ArgumentException>(() => PerfilDaRota.Calcular(null, PartidaMm, 1));
            Assert.Throws<ArgumentException>(() => PerfilDaRota.Calcular(new PontoDoPerfil[0], PartidaMm, 1));
            Assert.Throws<ArgumentException>(() => PerfilDaRota.Calcular(new[] { fim, inicio }, PartidaMm, 1));
            Assert.Throws<ArgumentException>(() => PerfilDaRota.Calcular(rota, double.NaN, 1));
            Assert.Throws<ArgumentException>(() => PerfilDaRota.Calcular(rota, PartidaMm, 0));
            Assert.Throws<ArgumentException>(() => PerfilDaRota.Calcular(rota, PartidaMm, -1));
            Assert.Throws<ArgumentException>(() => PerfilDaRota.Calcular(rota, PartidaMm, double.NaN));
            Assert.Throws<ArgumentException>(() => new PontoDoPerfil(double.NaN, MaximoMm, MinimoMm));
            Assert.Throws<ArgumentException>(() => new PontoDoPerfil(0, double.PositiveInfinity, MinimoMm));
            Assert.Throws<ArgumentException>(() => new PontoDoPerfil(0, MaximoMm, double.NegativeInfinity));
        }
    }
}
