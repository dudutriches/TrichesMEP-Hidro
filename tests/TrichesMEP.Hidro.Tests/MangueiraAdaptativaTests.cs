using System.Reflection;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class MangueiraAdaptativaTests
    {
        [Theory]
        [InlineData("Fêmea giratória", "DN20", 0)]
        [InlineData("Macho fixo", "DN20", 1)]
        [InlineData("Boca de gás Haenke", "Fêmea ¾″", 0)]
        [InlineData("Boca de gás Haenke", "Macho ¾″", 1)]
        [InlineData("Boca de gás Haenke", "DN20", -1)]
        [InlineData("", "Fêmea ¾″", -1)]
        public void DistingueAsPortasDosDoisDonosMesmoComMesmoIdDeConector(string descricao, string tipo, int esperado)
        {
            var classe = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.FerramentasMep.MangueiraAdaptativa", true);
            var metodo = classe.GetMethod("LadoDaPorta", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.Equal(esperado, (int)metodo.Invoke(null, new object[] { descricao, tipo }));
        }
    }
}
