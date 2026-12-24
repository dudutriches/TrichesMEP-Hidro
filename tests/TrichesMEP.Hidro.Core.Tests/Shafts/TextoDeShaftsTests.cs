using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class TextoDeShaftsTests
    {
        [Theory]
        [InlineData("Aprovado", SituacaoDoShaft.Aprovado)]
        [InlineData(" descartado ", SituacaoDoShaft.Descartado)]
        public void LeASituacaoPeloNome(string texto, SituacaoDoShaft esperada) =>
            Assert.Equal(esperada, TextoDeShafts.SituacaoDe(texto));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("1")] // o número de Aprovado
        [InlineData("Em obra")]
        public void SituacaoVaziaOuDesconhecidaContaComoSugerido(string texto) =>
            Assert.Equal(SituacaoDoShaft.Sugerido, TextoDeShafts.SituacaoDe(texto));
    }
}
