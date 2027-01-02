using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class PrumadasDoRamalTests
    {
        [Theory]
        [InlineData(0, 0.02, true)]
        [InlineData(0, 0.5, true)]
        [InlineData(0.4, 0.51, false)]
        [InlineData(-0.3, 0.3, false)]
        public void TrechoSobALajeRespeitaOEixoVisivelEAPropriaDeriva(double inicio, double fim, bool pertence)
        {
            var a = new Ponto(800, -600 + inicio, -3000);
            var b = new Ponto(800, -600 + fim, -100);
            Assert.Equal(pertence, Colinear(a, b));
            Assert.Equal(pertence, Colinear(b, a));
        }

        [Fact]
        public void LuvaComPortasAxiaisCoincidentesMantemAColunaSemAceitarDesvioLateral()
        {
            var porta = new Ponto(800, -600, -100);
            Assert.True(Colinear(porta, porta));
            Assert.True(Colinear(porta, new Ponto(800, -600, -100.00000001)));
            Assert.False(Colinear(porta, new Ponto(800.2, -600, -100)));
            var fora = new Ponto(801, -600, -100);
            Assert.False(Colinear(fora, fora));
        }

        private static bool Colinear(Ponto a, Ponto b)
        {
            var colinear = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.PrumadasDoRamal", true)
                .GetMethod("Colinear", BindingFlags.Static | BindingFlags.NonPublic);
            return (bool)colinear.Invoke(null, new object[] { new Ponto(800, -600, 1500), a, b });
        }
    }
}
