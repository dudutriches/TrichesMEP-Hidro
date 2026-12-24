using System.Reflection;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class LeituraDeVinculosTests
    {
        /// <summary>O elemento do teste é nulo: uma pergunta a ele, que só responde dentro do Revit, derruba o teste.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SemFaseIdentificadaTodoElementoConta(bool faseInvalida)
        {
            object invalida = Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.ElementId", true)
                .GetProperty("InvalidElementId").GetValue(null);
            MethodInfo naFase = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.LeituraDeVinculos", true)
                .GetMethod("NaFase", BindingFlags.Static | BindingFlags.NonPublic);

            Assert.Equal(true, naFase.Invoke(null, new[] { null, faseInvalida ? invalida : null }));
        }
    }
}
