using System;
using System.Reflection;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class DialogoDasOutrasPecasTests
    {
        [Theory]
        [InlineData(null, false, 1, "Há outra peça selecionada. Mover também essa peça?")]
        [InlineData(null, true, 3, "Há outras peças selecionadas. Girar e mover também essas peças?")]
        [InlineData("Girar 90°?", true, 3, "Girar 90°?")]
        public void DialogoMostraOAlcanceEAbreComCancelarComoPadrao(string giro, bool alinhar, int outras, string pergunta)
        {
            var criar = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.FerramentasMep.FluxoConectar", true)
                .GetMethod("CriarDialogo", BindingFlags.Static | BindingFlags.NonPublic);
            const string alcance = "Além do elemento fixo e do móvel, a seleção tem 2 tubos e 1 conexão.";
            using (var dialogo = (IDisposable)criar.Invoke(null, new object[] { giro, alcance, alinhar, outras }))
            {
                var tipo = dialogo.GetType();
                Assert.Equal(pergunta, tipo.GetProperty("MainInstruction").GetValue(dialogo));
                Assert.Equal(alcance, tipo.GetProperty("MainContent").GetValue(dialogo));
                // Enter e Esc não movem nada.
                Assert.Equal("Cancel", tipo.GetProperty("DefaultButton").GetValue(dialogo).ToString());
                Assert.Equal("Cancel", tipo.GetProperty("CommonButtons").GetValue(dialogo).ToString());
            }
        }
    }
}
