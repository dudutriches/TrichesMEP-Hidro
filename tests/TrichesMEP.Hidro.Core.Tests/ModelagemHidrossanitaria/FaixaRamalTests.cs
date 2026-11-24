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

        [Fact]
        public void CurvaViraPecaPropriaEntreOsTubos()
        {
            var eixo = new[] { new Ponto(0, 0, 0), new Ponto(1000, 0, 0), new Ponto(2000, 1000, 0) };
            var pecas = FaixaRamal.Pecas(eixo, 100);
            Assert.Equal(new[] { false, true, false }, System.Linq.Enumerable.Select(pecas, p => p.Curva));
            // Alcance nominal da curva de 45°: meia largura mais o avanço da esquadria.
            double alcance = 50 * Math.Tan(Math.PI / 8) + 50;
            Igual(1000 - alcance, 50, pecas[0].Contorno[2]); // o tubo termina onde a curva começa
            Assert.Equal(6, pecas[1].Contorno.Length);
            Igual(1000 - alcance, 50, pecas[1].Contorno[0]);
            double diagonal = alcance * Math.Sqrt(0.5);
            Igual(1000 + diagonal - 50 * Math.Sqrt(0.5), diagonal + 50 * Math.Sqrt(0.5), pecas[2].Contorno[0]);

            // Com a perna medida da conexão real, o tubo termina exatamente nela.
            Igual(1000 - 30, 50, FaixaRamal.Pecas(eixo, 100, 30)[0].Contorno[2]);
        }

        [Fact]
        public void RetaTemUmTuboSoETrechoCurtoFicaTodoNasCurvas()
        {
            var reta = FaixaRamal.Pecas(new[] { new Ponto(0, 0, 0), new Ponto(500, 0, 0), new Ponto(1000, 0, 0) }, 100);
            Assert.Equal(new[] { false, false }, System.Linq.Enumerable.Select(reta, p => p.Curva));

            var curto = FaixaRamal.Pecas(new[] { new Ponto(0, 0, 0), new Ponto(1000, 0, 0),
                new Ponto(1070, 70, 0), new Ponto(2000, 70, 0) }, 100);
            // O trecho central (99 mm) é menor que os dois alcances: fica inteiro dividido entre as curvas.
            Assert.Equal(new[] { false, true, true, false }, System.Linq.Enumerable.Select(curto, p => p.Curva));
            Assert.Empty(FaixaRamal.Pecas(new[] { new Ponto(0, 0, 0) }, 100));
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
