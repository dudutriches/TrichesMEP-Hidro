using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class QuadroCursorRamalTests
    {
        private static readonly Ponto Direita = new Ponto(1, 0, 0);
        private static readonly Ponto Cima = new Ponto(0, 1, 0);

        private static QuadroCursorRamal Criar(double deslocamento = 0) => new QuadroCursorRamal(
            100, 50, 900, 450, new Ponto(deslocamento, 0, 300), new Ponto(deslocamento + 400, 200, 300), Direita, Cima);

        [Fact]
        public void PixelMedeALarguraDoModeloDivididaPelaDaVista()
        {
            // 400 unidades de modelo em 800 pixels.
            Assert.Equal(0.5, Criar().UnidadesPorPixel, 12);
            Assert.Equal(0, new QuadroCursorRamal(100, 50, 100, 450, new Ponto(0, 0, 0), new Ponto(400, 200, 0), Direita, Cima).UnidadesPorPixel);
        }

        [Fact]
        public void CliqueMantemPontoDoSnapshotMesmoAposPan()
        {
            var capturado = Criar();
            Assert.True(capturado.TentarProjetar(300, 350, out var clique));
            var depoisDoPan = Criar(80);

            Assert.False(capturado.MesmoEnquadramento(depoisDoPan));
            Assert.True(capturado.TentarProjetar(300, 350, out var preservado));
            Assert.Equal(100, clique.X);
            Assert.Equal(50, clique.Y);
            Assert.Equal(300, clique.Z);
            Assert.Equal(clique, preservado);
            Assert.True(depoisDoPan.TentarProjetar(300, 350, out var deslocado));
            Assert.Equal(180, deslocado.X);
        }

        [Theory]
        [InlineData("pan")]
        [InlineData("zoom")]
        [InlineData("resize")]
        [InlineData("janela")]
        [InlineData("rotacao")]
        public void MudancaDeEnquadramentoRecusaFixacaoDoCliqueAntigo(string mudanca)
        {
            var antes = Criar();
            QuadroCursorRamal depois;
            switch (mudanca)
            {
                case "pan": depois = Criar(1); break;
                case "zoom": depois = new QuadroCursorRamal(100, 50, 900, 450,
                    new Ponto(0, 0, 300), new Ponto(800, 400, 300), Direita, Cima); break;
                case "resize": depois = new QuadroCursorRamal(100, 50, 901, 450,
                    new Ponto(0, 0, 300), new Ponto(400, 200, 300), Direita, Cima); break;
                case "janela": depois = new QuadroCursorRamal(101, 51, 901, 451,
                    new Ponto(0, 0, 300), new Ponto(400, 200, 300), Direita, Cima); break;
                default: depois = new QuadroCursorRamal(100, 50, 900, 450,
                    new Ponto(0, 0, 300), new Ponto(400, 200, 300),
                    new Ponto(.6, .8, 0), new Ponto(-.8, .6, 0)); break;
            }
            Assert.True(depois.TentarProjetar(500, 250, out _));
            Assert.False(antes.MesmoEnquadramento(depois));
            Assert.False(depois.MesmoEnquadramento(antes));
        }

        [Fact]
        public void QuadrosIguaisPermitemFixacaoSemDependerDaIdentidade()
        {
            var quadro = Criar();
            Assert.True(quadro.MesmoEnquadramento(quadro));
            Assert.True(quadro.MesmoEnquadramento(Criar()));
            Assert.False(quadro.MesmoEnquadramento(null));
        }

        [Fact]
        public void ToleranciaDeCantosEAbsolutaENaoMascaraPanEmModeloGeorreferenciado()
        {
            Assert.True(Criar().MesmoEnquadramento(Criar(0.0000005)));
            Assert.False(Criar().MesmoEnquadramento(Criar(0.000002)));
            Assert.False(Criar(1e9).MesmoEnquadramento(Criar(1e9 + .01)));
        }

        [Fact]
        public void PlantaRotacionadaGeorreferenciadaPreservaCoordenadasDoClique()
        {
            const double baseMm = 1e9;
            var quadro = new QuadroCursorRamal(100, 50, 900, 450,
                new Ponto(baseMm + 100, baseMm + 200, 300), new Ponto(baseMm + 180, baseMm + 640, 300),
                new Ponto(.6, .8, 0), new Ponto(-.8, .6, 0));
            Assert.True(quadro.TentarProjetar(500, 250, out var ponto));
            Assert.Equal(baseMm + 140, ponto.X);
            Assert.Equal(baseMm + 420, ponto.Y);
            Assert.Equal(300, ponto.Z);
        }

        [Fact]
        public void PixelForaDaVistaNaoProduzDestino()
        {
            var quadro = Criar();
            Assert.False(quadro.TentarProjetar(99, 250, out var ponto));
            Assert.Equal(default, ponto);
        }

        [Fact]
        public void QuadrosInvalidosNuncaAutorizamCliqueNemMesmoComparadosConsigo()
        {
            var invalidos = new[]
            {
                new QuadroCursorRamal(100, 50, 100, 450, new Ponto(0, 0, 300), new Ponto(400, 200, 300), Direita, Cima),
                new QuadroCursorRamal(100, 50, 900, 450, new Ponto(double.NaN, 0, 300), new Ponto(400, 200, 300), Direita, Cima),
                new QuadroCursorRamal(100, 50, 900, 450, new Ponto(0, 0, 300), new Ponto(400, 200, 300), Direita, Direita)
            };
            foreach (var quadro in invalidos)
            {
                Assert.False(quadro.TentarProjetar(500, 250, out _));
                Assert.False(quadro.MesmoEnquadramento(quadro));
                Assert.False(quadro.MesmoEnquadramento(Criar()));
            }
        }
    }
}
