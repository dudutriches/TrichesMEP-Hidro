using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Geometria
{
    public sealed class CameraOrbitalTests
    {
        private static double Escalar(Ponto a, Ponto b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        [Theory]
        [InlineData(0, 0)]
        [InlineData(1.1, 0.4)]
        [InlineData(-2.7, -1.2)]
        [InlineData(5, 3)]
        public void MantemEixosUnitariosEPerpendicularesEmQualquerGiro(double azimute, double elevacao)
        {
            var camera = new CameraOrbital();
            camera.Girar(azimute, elevacao);
            foreach (var eixo in new[] { camera.Direcao, camera.Cima, camera.Direita })
                Assert.Equal(1, Escalar(eixo, eixo), 9);
            Assert.Equal(0, Escalar(camera.Direcao, camera.Cima), 9);
            Assert.Equal(0, Escalar(camera.Direcao, camera.Direita), 9);
            Assert.Equal(0, Escalar(camera.Cima, camera.Direita), 9);
            // Direita = Direção × Cima, a convenção da câmera do WPF.
            Assert.Equal(camera.Direita.X, camera.Direcao.Y * camera.Cima.Z - camera.Direcao.Z * camera.Cima.Y, 9);
            Assert.Equal(camera.Direita.Y, camera.Direcao.Z * camera.Cima.X - camera.Direcao.X * camera.Cima.Z, 9);
            Assert.True(camera.Cima.Z > 0, "Z do modelo deve continuar para cima na tela.");
        }

        [Fact]
        public void LimitaAElevacaoAntesDoPolo()
        {
            var camera = new CameraOrbital();
            camera.Girar(0, 100);
            Assert.InRange(camera.Elevacao, 1.4, Math.PI / 2 - 0.01);
            camera.Girar(0, -200);
            Assert.InRange(camera.Elevacao, -Math.PI / 2 + 0.01, -1.4);
        }

        [Fact]
        public void ProjetaOAlvoNoCentroEOZParaCimaDaTela()
        {
            var camera = new CameraOrbital();
            camera.Enquadrar(new[] { new Ponto(7000, -25000, 22000), new Ponto(7700, -24900, 22100) }, 400, 300);
            var centro = camera.Projetar(camera.Alvo, 400, 300);
            Assert.Equal(200, centro.X, 6);
            Assert.Equal(150, centro.Y, 6);
            Assert.Equal(0, centro.Z, 6);
            var acima = camera.Projetar(new Ponto(camera.Alvo.X, camera.Alvo.Y, camera.Alvo.Z + 50), 400, 300);
            Assert.Equal(200, acima.X, 6);
            Assert.True(acima.Y < 150);
        }

        // Dois pontos a 200 mm um do outro ao longo do eixo horizontal da tela, qualquer que seja o giro inicial.
        private static Ponto[] ParHorizontal(CameraOrbital camera) => new[]
        {
            new Ponto(-100 * camera.Direita.X, -100 * camera.Direita.Y, 0), new Ponto(100 * camera.Direita.X, 100 * camera.Direita.Y, 0)
        };

        [Fact]
        public void EnquadraJustoNaLarguraERespeitaAMargem()
        {
            var camera = new CameraOrbital();
            var par = ParHorizontal(camera);
            camera.Enquadrar(par, 500, 500);
            Assert.Equal(200, camera.LarguraMm, 6);
            Assert.Equal(0, camera.Projetar(par[0], 500, 500).X, 6);
            Assert.Equal(500, camera.Projetar(par[1], 500, 500).X, 6);
            camera.Enquadrar(par, 500, 500, 50);
            Assert.Equal(250, camera.LarguraMm, 6);
            Assert.Equal(50, camera.Projetar(par[0], 500, 500).X, 6);
            Assert.Equal(450, camera.Projetar(par[1], 500, 500).X, 6);
            Assert.Equal(250, camera.Projetar(par[1], 500, 500).Y, 6);
        }

        [Theory]
        [InlineData(400, 300)]
        [InlineData(300, 600)]
        [InlineData(900, 200)]
        public void MantemAPecaInteiraEOcupandoACenaACadaGiro(double largura, double altura)
        {
            var pontos = new[] { new Ponto(0, 0, 0), new Ponto(700, 0, 0), new Ponto(700, 80, -60), new Ponto(350, 40, -120) };
            var camera = new CameraOrbital();
            for (int i = 0; i < 40; i++)
            {
                camera.Girar(0.37, i % 2 == 0 ? 0.5 : -0.61);
                camera.Enquadrar(pontos, largura, altura, 20);
                var projetados = pontos.Select(q => camera.Projetar(q, largura, altura)).ToArray();
                foreach (var p in projetados)
                {
                    Assert.InRange(p.X, 20 - 1e-6, largura - 20 + 1e-6);
                    Assert.InRange(p.Y, 20 - 1e-6, altura - 20 + 1e-6);
                }
                // Justo: algum ponto encosta na margem em pelo menos um dos eixos.
                double folga = Math.Min(projetados.Min(p => Math.Min(p.X, largura - p.X)), projetados.Min(p => Math.Min(p.Y, altura - p.Y)));
                Assert.Equal(20, folga, 6);
            }
        }

        [Fact]
        public void AproximaEmTornoDoCentroEPreservaOZoomAoReenquadrar()
        {
            var camera = new CameraOrbital();
            var par = ParHorizontal(camera);
            camera.Enquadrar(par, 500, 500);
            camera.Aproximar(0.5);
            Assert.Equal(100, camera.LarguraMm, 6);
            Assert.Equal(750, camera.Projetar(par[1], 500, 500).X, 6);
            Assert.Equal(250, camera.Projetar(camera.Alvo, 500, 500).X, 6);
            camera.Aproximar(0);
            camera.Aproximar(double.NaN);
            camera.Aproximar(double.PositiveInfinity);
            Assert.Equal(0.5, camera.Zoom, 9);
            camera.Enquadrar(par, 500, 500);
            Assert.Equal(100, camera.LarguraMm, 6);
            camera.Aproximar(1e-9);
            Assert.Equal(0.02, camera.Zoom, 9);
            camera.Aproximar(1e9);
            Assert.Equal(4, camera.Zoom, 9);
        }

        [Fact]
        public void IgnoraEnquadramentoSemPontosOuSemArea()
        {
            var camera = new CameraOrbital();
            camera.Enquadrar(new Ponto[0], 400, 300);
            camera.Enquadrar(new[] { new Ponto(5, 5, 5) }, 0, 300);
            camera.Enquadrar(new[] { new Ponto(5, 5, 5) }, 400, 300, 150);
            Assert.Equal(1000, camera.LarguraMm);
            camera.Enquadrar(new[] { new Ponto(5, 5, 5) }, 400, 300);
            Assert.Equal(1, camera.LarguraMm);
            Assert.Equal(5, camera.Alvo.X);
        }
    }
}
