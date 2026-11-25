using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class ToqueRamalTests
    {
        private static Ponto P(double x, double y) => new Ponto(x,y,0);
        private static TrechoPrincipalRamal Tubo(int id, double x) =>
            new TrechoPrincipalRamal(id, new Ponto(x,-500,1020), new Ponto(x,500,1000),75,1);

        [Fact]
        public void CruzaADiagonalAntesDoCursorEUsaACotaDaPrincipal()
        {
            var p = new[] { P(0,0), P(300,0), P(650,350) };
            var t = ToqueRamal.Encontrar(p,p[0],p[2],50,new[] {Tubo(1,10),Tubo(2,500)});
            Assert.Equal(2,t.TuboId); Assert.Equal(200,t.PontoMm.Y,5); Assert.Equal(1006,t.PontoMm.Z,5);
        }

        [Theory]
        [InlineData(938,true)]
        [InlineData(925,false)]
        public void EncostarDasBordasConsideraOsDoisDiametros(double x, bool toca)
        {
            var p = new[] { P(100,0), P(x,0) };
            Assert.Equal(toca, ToqueRamal.Encontrar(p,p[0],p[1],50,new[] {Tubo(4,1000)}) != null);
        }
    }
}
