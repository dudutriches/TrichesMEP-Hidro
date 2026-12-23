using System;
using System.Reflection;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class DialogoJuncaoOrtogonalTests
    {
        [Theory]
        [InlineData(4.432853938530116, "Subir")]
        [InlineData(-4.432853938530116, "Descer")]
        public void DialogoMostraCentimetrosEAbreComManterCotaComoPadrao(double ajusteMm, string verbo)
        {
            var comando = Repositorio.Produto("TrichesMEP.Hidro").GetType(
                "TrichesMEP.Hidro.Comandos.FerramentasMep.ComandoJuncaoOrtogonal45", true);
            var criar = comando.GetMethod("CriarDialogo", BindingFlags.Static | BindingFlags.NonPublic);
            const string alcance = "O trecho contém 1 tubo e 1 conexão.";
            using (var dialogo = (IDisposable)criar.Invoke(null, new object[] { ajusteMm, alcance }))
            {
                var tipo = dialogo.GetType();
                Assert.Equal(verbo + " o tubo de chegada em 0,4433 cm para encaixá-lo no subcoletor?",
                    tipo.GetProperty("MainInstruction").GetValue(dialogo));
                Assert.Equal(alcance, tipo.GetProperty("MainContent").GetValue(dialogo));
                Assert.Equal("CommandLink2", tipo.GetProperty("DefaultButton").GetValue(dialogo).ToString());
                Assert.Equal("Cancel", tipo.GetProperty("CommonButtons").GetValue(dialogo).ToString());
            }
        }
    }
}
