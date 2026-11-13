using System;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class FaixaRamalTests
    {
        [Fact]
        public void TrechoRetoTemMeiaLarguraDeCadaLado()
        {
            var c = FaixaRamal.Contorno(new[] { new Ponto(0, 0, 5), new Ponto(1000, 0, 5) }, 100);
            Assert.Equal(4, c.Length);
            Igual(0, 50, c[0]); Igual(0, -50, c[1]);
            Igual(1000, 50, c[2]); Igual(1000, -50, c[3]);
            Assert.Equal(5, c[0].Z);
        }

        [Fact]
        public void CurvaDe45GrausUsaEsquadriaSemPerderLargura()
        {
            var eixo = new[] { new Ponto(0, 0, 0), new Ponto(1000, 0, 0), new Ponto(2000, 1000, 0) };
            var c = FaixaRamal.Contorno(eixo, 100);
            Assert.Equal(6, c.Length);
            // No vértice, esquerda e direita ficam na bissetriz, a 50/cos(22,5°) do eixo.
            double alcance = 50 / Math.Cos(Math.PI / 8);
            Assert.Equal(alcance, Distancia(c[2], eixo[1]), 6);
            Assert.Equal(alcance, Distancia(c[3], eixo[1]), 6);
            // A borda do primeiro trecho continua a 50 do eixo até a junta.
            Assert.Equal(50, c[2].Y, 6);
            Assert.Equal(-50, c[3].Y, 6);
            // No fim, a normal é a do último trecho (45°).
            Igual(2000 - 50 * Math.Sqrt(0.5), 1000 + 50 * Math.Sqrt(0.5), c[4]);
        }

        [Fact]
        public void RotaInvalidaNaoTemContorno()
        {
            Assert.Empty(FaixaRamal.Contorno(null, 100));
            Assert.Empty(FaixaRamal.Contorno(new[] { new Ponto(0, 0, 0) }, 100));
            Assert.Empty(FaixaRamal.Contorno(new[] { new Ponto(0, 0, 0), new Ponto(0, 0, 0) }, 100));
            Assert.Empty(FaixaRamal.Contorno(new[] { new Ponto(0, 0, 0), new Ponto(1000, 0, 0) }, 0));
            // Volta sobre si mesma: sem esquadria possível.
            Assert.Empty(FaixaRamal.Contorno(new[] { new Ponto(0, 0, 0), new Ponto(1000, 0, 0), new Ponto(0, 1, 0) }, 100));
        }

        private static void Igual(double x, double y, Ponto p)
        {
            Assert.Equal(x, p.X, 6);
            Assert.Equal(y, p.Y, 6);
        }

        private static double Distancia(Ponto a, Ponto b) =>
            Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }
}
