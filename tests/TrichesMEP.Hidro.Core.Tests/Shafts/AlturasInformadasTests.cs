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
            Assert.Equal(esperadoMm, AlturasInformadas.TentarLerMetros(texto, out double mm) ? mm : (double?)null);
        }
    }
}
