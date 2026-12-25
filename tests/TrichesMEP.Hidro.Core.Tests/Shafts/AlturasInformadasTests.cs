using System;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class AlturasInformadasTests
    {
        [Theory]
        [InlineData("2,60", 2600.0)]
        [InlineData("2.60", 2600.0)]
        [InlineData("0,50", 500.0)]
        [InlineData("20,00", 20000.0)]
        [InlineData("0,499", null)]
        [InlineData("20,001", null)]
        [InlineData("260", null)] // centímetros
        [InlineData("", null)]
        [InlineData(null, null)]
        [InlineData("-1", null)]
        [InlineData("NaN", null)]
        public void LeMetrosComVirgulaOuPonto(string texto, double? esperadoMm)
        {
            Assert.Equal(esperadoMm.HasValue, AlturasInformadas.TentarLerMetros(texto, out double mm));
            Assert.Equal(esperadoMm ?? 0, mm); // a recusa não devolve o número lido
        }

        [Fact] // os três números são dos aceitos acima
        public void OTextoDoCampoDizOsLimites() =>
            Assert.Equal("Digite a altura em metros, de 0,50 a 20,00, como 2,60.", AlturasInformadas.OQueDigitar);

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(-1.0)]
        [InlineData(260.0)] // centímetros
        [InlineData(260000.0)] // "260" lido em metros
        public void RecusaAlturaForaDaFaixa(double alturaMm)
        {
            Assert.Throws<ArgumentException>(() => new AlturasInformadas(alturaMm, null, false, false));
            Assert.Throws<ArgumentException>(() => new AlturasInformadas(null, alturaMm, false, false));
        }
    }
}
