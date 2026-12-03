using System;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class PlanoDaMangueiraTests
    {
        private static Ponto Horizontal(Ponto saida, Ponto corda)
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.FerramentasMep.FamiliaEmPlano", true);
            var metodo = tipo.GetMethod("HorizontalDoPlano", BindingFlags.Static | BindingFlags.NonPublic);
            return (Ponto)metodo.Invoke(null, new object[] { saida, corda });
        }

        [Theory]
        [InlineData(400, -0.039, 1, 0)]
        [InlineData(-400, 0.039, -1, 0)]
        [InlineData(0.039, 400, 0, 1)]
        [InlineData(-0.039, -400, 0, -1)]
        [InlineData(0, 0, 1, 0)]
        public void SaidaVerticalEstabilizaAzimuteCardinalDaMangueira(double x, double y, double esperadoX, double esperadoY)
        {
            var horizontal = Horizontal(new Ponto(0, 0, 1), new Ponto(x, y, 12));
            Assert.Equal(esperadoX, horizontal.X);
            Assert.Equal(esperadoY, horizontal.Y);
            Assert.Equal(0, horizontal.Z);
        }

        [Fact]
        public void SaidaVerticalPreservaAzimuteForaDaFaixaCardinal()
        {
            double rad = 0.11 * Math.PI / 180;
            var horizontal = Horizontal(new Ponto(0, 0, -1), new Ponto(400 * Math.Cos(rad), 400 * Math.Sin(rad), 58));
            Assert.Equal(Math.Cos(rad), horizontal.X, 12);
            Assert.Equal(Math.Sin(rad), horizontal.Y, 12);
        }

        [Fact]
        public void SaidaInclinadaUsaSuaProjecaoExataMesmoQuaseCardinal()
        {
            double rad = 0.0056 * Math.PI / 180;
            var horizontal = Horizontal(new Ponto(Math.Cos(rad) / 2, Math.Sin(rad) / 2, Math.Sqrt(0.75)), new Ponto(0, 400, 0));
            Assert.Equal(Math.Cos(rad), horizontal.X, 12);
            Assert.Equal(Math.Sin(rad), horizontal.Y, 12);
        }
    }
}
