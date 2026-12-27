using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class CodigoDeShaftTests
    {
        [Fact]
        public void SemNenhumEmUsoComecaEmUm() => Assert.Equal(new[] { "SH-01", "SH-02" }, CodigoDeShaft.Proximos(new string[0], 2));

        [Fact]
        public void UsaPrimeiroOsNumerosQueFaltam() =>
            Assert.Equal(new[] { "SH-02", "SH-04", "SH-05" }, CodigoDeShaft.Proximos(new[] { "SH-01", "SH-03", "X" }, 3));

        [Fact]
        public void DepoisDe99Vem100() =>
            Assert.Equal(new[] { "SH-100" }, CodigoDeShaft.Proximos(Enumerable.Range(1, 99).Select(n => $"SH-{n:00}"), 1));

        [Theory]
        [InlineData("sh-01")]
        [InlineData(" SH-01 ")]
        public void OCodigoEscritoAMaoContaComoUsado(string emUso) =>
            Assert.Equal(new[] { "SH-02" }, CodigoDeShaft.Proximos(new[] { emUso }, 1));

        [Fact]
        public void OShaftSemCodigoNaoOcupaNumero() =>
            Assert.Equal(new[] { "SH-01" }, CodigoDeShaft.Proximos(new[] { null, "" }, 1));
    }
}
