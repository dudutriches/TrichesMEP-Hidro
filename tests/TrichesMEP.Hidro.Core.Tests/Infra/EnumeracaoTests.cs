using TrichesMEP.Hidro.Core.Infra;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Infra
{
    public sealed class EnumeracaoTests
    {
        [Theory]
        [InlineData(new string[0], "")]
        [InlineData(new[] { "12" }, "12")]
        [InlineData(new[] { "12", "15" }, "12 e 15")]
        [InlineData(new[] { "12", "15", "18", "20" }, "12, 15, 18 e 20")]
        public void VirgulaEntreOsItensEEAntesDoUltimo(string[] itens, string texto) =>
            Assert.Equal(texto, Enumeracao.Texto(itens));
    }
}
