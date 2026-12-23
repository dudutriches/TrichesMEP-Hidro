using System;
using System.Reflection;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class ConectoresRevitTests
    {
        [Theory]
        [InlineData(false, true, "O elemento móvel não tem conector livre para ligar.")]
        [InlineData(true, false, "O elemento fixo não tem conector livre para ligar.")]
        [InlineData(true, true, "Nenhum dos dois elementos tem conector livre para ligar.")]
        [InlineData(false, false, "Os conectores não estão alinhados. Use Conectar e alinhar.")]
        public void RecusaDizEmQualElementoFaltaConectorLivre(bool fixoLigado, bool movelLigado, string esperado)
        {
            ConectorMep[] Conectores(bool ligado) => new[]
                { new ConectorMep(1, new Ponto(0, 0, 0), new Ponto(1, 0, 0), 100, ligado, "DomainPiping", "Round") };
            var metodo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.FerramentasMep.ConectoresRevit", true)
                .GetMethod("EscolherPar", BindingFlags.Static | BindingFlags.NonPublic);
            var erro = Assert.Throws<TargetInvocationException>(() =>
                metodo.Invoke(null, new object[] { Conectores(fixoLigado), Conectores(movelLigado), true }));
            Assert.Equal(esperado, Assert.IsType<InvalidOperationException>(erro.InnerException).Message);
        }
    }
}
