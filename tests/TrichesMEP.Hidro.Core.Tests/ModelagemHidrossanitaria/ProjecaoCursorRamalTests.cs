using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class ProjecaoCursorRamalTests
    {
        private static readonly Ponto Direita = new Ponto(.6, .8, 0);
        private static readonly Ponto Cima = new Ponto(-.8, .6, 0);
        private static readonly Ponto Canto1 = new Ponto(100, 200, 300);
        private static readonly Ponto Canto2 = new Ponto(180, 640, 300);

        [Theory]
        [InlineData(0,0,1,10,20)]
        [InlineData(2,1,-1,50,40)]
        [InlineData(-2,-1,1,50,40)]
        public void CliqueEmVistaOrtograficaInterceptaONivelDasPecas(double nx,double ny,double nz,double x,double y)
        {
            Assert.True(ProjecaoCursorRamal.TentarNoNivel(new Ponto(10,20,50),new Ponto(nx,ny,nz),new Ponto(0,0,30),out var hit));
            Assert.Equal(x,hit.X,8); Assert.Equal(y,hit.Y,8); Assert.Equal(30,hit.Z);
        }

        [Fact]
        public void VistaDeFrenteNaoInventaProfundidadeParaOCliqueVazio()
        {
            Assert.False(ProjecaoCursorRamal.TentarNoNivel(new Ponto(10,20,30),new Ponto(1,0,0),default,out _));
        }

        [Fact]
        public void SelecaoEmPlantaMantemACotaNoTrechoDePrumadaMesmoQuandoOutroAndarSeSobrepoe()
        {
            var click=new Ponto(101,198,0);
            Assert.Equal(7500,ProjecaoCursorRamal.PontoNoEixoEmPlanta(click,7500,new Ponto(100,200,6000),new Ponto(100,200,9000)).Z);
            Assert.Equal(3000,ProjecaoCursorRamal.PontoNoEixoEmPlanta(click,7500,new Ponto(100,200,0),new Ponto(100,200,3000)).Z);
        }

        [Fact]
        public void TuboInclinadoEmPlantaUsaACotaInterpoladaDoElementoSelecionado()
        {
            var p=ProjecaoCursorRamal.PontoNoEixoEmPlanta(new Ponto(300,80,0),9000,new Ponto(0,100,1200),new Ponto(1000,100,1180));
            Assert.Equal(new Ponto(300,100,1194),p);
        }

        [Theory]
        [InlineData(100, 50, -60, 320)]
        [InlineData(900, 450, 340, 520)]
        [InlineData(500, 250, 140, 420)]
        public void PlantaRotacionadaConvertePixelsComEixoVerticalInvertido(double x, double y, double esperadoX, double esperadoY)
        {
            Assert.True(ProjecaoCursorRamal.TentarProjetar(x, y, 100, 50, 900, 450, Canto1, Canto2, Direita, Cima, out var ponto));
            Assert.Equal(esperadoX, ponto.X, 8);
            Assert.Equal(esperadoY, ponto.Y, 8);
            Assert.Equal(300, ponto.Z, 8);
        }

        [Fact]
        public void OrdemDosCantosEVetoresNaoUnitariosNaoMudamAProjecao()
        {
            Assert.True(ProjecaoCursorRamal.TentarProjetar(500, 250, 100, 50, 900, 450, Canto2, Canto1,
                new Ponto(3, 4, 0), new Ponto(-4, 3, 0), out var ponto));
            Assert.Equal(140, ponto.X, 8);
            Assert.Equal(420, ponto.Y, 8);
            Assert.Equal(300, ponto.Z, 8);
        }

        [Fact]
        public void CoordenadasGrandesMantemDeslocamentosLocais()
        {
            const double deslocamento = 1e9;
            Assert.True(ProjecaoCursorRamal.TentarProjetar(25, 75, 0, 0, 100, 100,
                new Ponto(deslocamento, deslocamento, 400), new Ponto(deslocamento + 200, deslocamento + 100, 400),
                new Ponto(1, 0, 0), new Ponto(0, 1, 0), out var ponto));
            Assert.Equal(deslocamento + 50, ponto.X);
            Assert.Equal(deslocamento + 25, ponto.Y);
            Assert.Equal(400, ponto.Z);
        }

        [Theory]
        [InlineData(99, 250)]
        [InlineData(901, 250)]
        [InlineData(500, 49)]
        [InlineData(500, 451)]
        [InlineData(double.NaN, 250)]
        public void PixelForaOuInvalidoNaoProduzPonto(double x, double y)
        {
            Assert.False(ProjecaoCursorRamal.TentarProjetar(x, y, 100, 50, 900, 450, Canto1, Canto2, Direita, Cima, out _));
        }

        [Theory]
        [InlineData(100, 50)]
        [InlineData(90, 450)]
        [InlineData(900, 40)]
        [InlineData(double.PositiveInfinity, 450)]
        public void RetanguloInvalidoNaoProduzPonto(double right, double bottom)
        {
            Assert.False(ProjecaoCursorRamal.TentarProjetar(100, 50, 100, 50, right, bottom, Canto1, Canto2, Direita, Cima, out _));
        }

        [Fact]
        public void ExtensaoDePixelsComOverflowNaoProduzPonto()
        {
            Assert.False(ProjecaoCursorRamal.TentarProjetar(0, 250, -double.MaxValue, 50, double.MaxValue, 450,
                Canto1, Canto2, Direita, Cima, out _));
        }

        [Fact]
        public void BaseDegeneradaOuNaoOrtogonalECantosInvalidosSaoRejeitados()
        {
            Assert.False(ProjecaoCursorRamal.TentarProjetar(500, 250, 100, 50, 900, 450, Canto1, Canto2,
                new Ponto(), Cima, out _));
            Assert.False(ProjecaoCursorRamal.TentarProjetar(500, 250, 100, 50, 900, 450, Canto1, Canto2,
                Direita, Direita, out _));
            Assert.False(ProjecaoCursorRamal.TentarProjetar(500, 250, 100, 50, 900, 450, Canto1, Canto1,
                Direita, Cima, out _));
            Assert.False(ProjecaoCursorRamal.TentarProjetar(500, 250, 100, 50, 900, 450, Canto1,
                new Ponto(180, 640, 500), Direita, Cima, out _));
        }
    }
}
