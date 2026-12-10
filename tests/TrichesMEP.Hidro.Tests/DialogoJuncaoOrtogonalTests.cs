using System;
using System.Reflection;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class DialogoJuncaoOrtogonalTests
    {
        [Fact]
        public void DialogoMostraCentimetrosEAbreComManterCotaComoPadrao()
        {
            var comando = Repositorio.Produto("TrichesMEP.Hidro").GetType(
                "TrichesMEP.Hidro.Comandos.FerramentasMep.ComandoJuncaoOrtogonal45", true);
            var criar = comando.GetMethod("CriarDialogo", BindingFlags.Static | BindingFlags.NonPublic);
            const string alcance = "O tubo de chegada e o joelho conectado serão elevados.";
            using (var dialogo = (IDisposable)criar.Invoke(null, new object[] { 4.432853938530116, alcance }))
            {
                var tipo = dialogo.GetType();
                Assert.Equal("Subir o tubo de chegada em 0,4433 cm para encaixá-lo no subcoletor?",
                    tipo.GetProperty("MainInstruction").GetValue(dialogo));
                Assert.Equal(alcance, tipo.GetProperty("MainContent").GetValue(dialogo));
                Assert.Equal("CommandLink2", tipo.GetProperty("DefaultButton").GetValue(dialogo).ToString());
                Assert.Equal("Cancel", tipo.GetProperty("CommonButtons").GetValue(dialogo).ToString());
            }
        }
    }
}
