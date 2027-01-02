using System;
using System.Reflection;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class ChegadaNaPrumadaRamalTests
    {
        [Theory]
        [InlineData(2, 43.854237, true)]
        [InlineData(2, 45, true)]
        [InlineData(2, 46, false)]
        [InlineData(2, 42.9, false)]
        [InlineData(4, 45, false)]
        public void JoelhoDaDescidaConfereADobraRealEONominalDaPeca(double percentual, double graus, bool aceita)
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro").GetType(
                "TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.MontadorRamal+ChegadaNaPrumadaRamal", true);
            var metodo = tipo.GetMethod("DobraDaDescidaValida", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.Equal(aceita, (bool)metodo.Invoke(null, new object[] { graus * Math.PI / 180, percentual }));
        }
    }
}
