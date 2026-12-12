using System;
using System.Reflection;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class DialogoJuncaoOrtogonalTests
    {
        [Theory]
        [InlineData("ComandoJuncaoOrtogonal45", "TrichesMEPHidro_JuncaoOrtogonal45_ElevarRamal", 4.432853938530116,
            "Subir o tubo de chegada em 0,4433 cm para encaixá-lo no subcoletor?")]
        [InlineData("CriarInspecaoHorizontal", "TrichesMEPHidro_InspecaoHorizontal_ElevarRamal", 7.93388099883191,
            "Subir o ramal em 0,7934 cm para criar a inspeção horizontal?")]
        public void DialogoMostraCentimetrosEAbreComManterCotaComoPadrao(string classe, string id, double subidaMm, string pergunta)
        {
            var comando = Repositorio.Produto("TrichesMEP.Hidro").GetType(
                "TrichesMEP.Hidro.Comandos.FerramentasMep." + classe, true);
            var criar = comando.GetMethod("CriarDialogo", BindingFlags.Static | BindingFlags.NonPublic);
            const string alcance = "O tubo de chegada e o joelho conectado serão elevados.";
            using (var dialogo = (IDisposable)criar.Invoke(null, new object[] { subidaMm, alcance }))
            {
                var tipo = dialogo.GetType();
                Assert.Equal(id, tipo.GetProperty("Id").GetValue(dialogo));
                Assert.Equal(pergunta, tipo.GetProperty("MainInstruction").GetValue(dialogo));
                Assert.Equal(alcance, tipo.GetProperty("MainContent").GetValue(dialogo));
                Assert.True((bool)tipo.GetProperty("AllowCancellation").GetValue(dialogo));
                Assert.Equal("CommandLink2", tipo.GetProperty("DefaultButton").GetValue(dialogo).ToString());
                Assert.Equal("Cancel", tipo.GetProperty("CommonButtons").GetValue(dialogo).ToString());
            }
        }
    }
}
