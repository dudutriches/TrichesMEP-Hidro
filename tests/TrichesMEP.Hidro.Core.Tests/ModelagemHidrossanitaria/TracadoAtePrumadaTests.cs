using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class TracadoAtePrumadaTests
    {
        private const double Tol = 1e-6, Recuo = 81, DnPrumada = 100, DnVent = 50;
        private static readonly Ponto P = new Ponto(0, 0, 0), Direcao = new Ponto(1, 0, 0.01);

        private static Ponto Eixo(double x, double y) => new Ponto(x, y, 0);
        private static void Igual(Ponto esperado, Ponto real)
        {
            Assert.Equal(esperado.X, real.X, 6); Assert.Equal(esperado.Y, real.Y, 6); Assert.Equal(esperado.Z, real.Z, 6);
        }

        private static IReadOnlyList<RotaAtePrumada> Rotas(Ponto direcao, Ponto eixo)
        {
            var rotas = TracadoAtePrumada.Rotas(P, direcao, eixo, Recuo, DnPrumada, DnVent);
            foreach (var rota in rotas) RegrasDaRota(direcao, rota);
            return rotas;
        }

        /// <summary>Cada trecho depois do 1º sobe 1% e é paralelo a u ou a v.</summary>
        private static void RegrasDaRota(Ponto direcao, RotaAtePrumada rota)
        {
            double h = Math.Sqrt(direcao.X*direcao.X + direcao.Y*direcao.Y), ux = direcao.X/h, uy = direcao.Y/h;
            Igual(rota.VerticesMm[rota.VerticesMm.Count - 1], rota.PeMm);
            for (int i = 2; i < rota.VerticesMm.Count; i++)
            {
                Ponto de = rota.VerticesMm[i - 1], ate = rota.VerticesMm[i];
                double dx = ate.X - de.X, dy = ate.Y - de.Y, comprimento = Math.Sqrt(dx*dx + dy*dy);
                Assert.Equal(0.01, (ate.Z - de.Z)/comprimento, 9);
                double aoLongo = Math.Abs(dx*ux + dy*uy), aoLado = Math.Abs(dy*ux - dx*uy);
                Assert.True(aoLongo < Tol || aoLado < Tol, "trecho paralelo a u ou a v");
            }
        }

        private static void Vertices(RotaAtePrumada rota, params Ponto[] esperados)
        {
            Assert.Equal(esperados.Length, rota.VerticesMm.Count);
            for (int i = 0; i < esperados.Length; i++) Igual(esperados[i], rota.VerticesMm[i]);
        }

        [Fact]
        public void SegueEViraEsticaOTuboEViraParaAPrumada()
        {
            var rota = Rotas(Direcao, Eixo(1000, 500))[0];
            Assert.Equal(FormaRota.SegueEVira, rota.Forma);
            Assert.True(rota.EsticaOTubo);
            Assert.False(rota.ComLuva);
            Vertices(rota, new Ponto(0, 0, 0), new Ponto(1000, 0, 10), new Ponto(1000, 419, 14.19));
            Igual(new Ponto(0, -1, 0), rota.Lado);
        }

        [Fact]
        public void ViraESegueViraNaPontaEAlinhaComAPrumada()
        {
            var rotas = Rotas(Direcao, Eixo(1000, 500));
            Assert.Equal(2, rotas.Count);
            var rota = rotas[1];
            Assert.Equal(FormaRota.ViraESegue, rota.Forma);
            Assert.False(rota.EsticaOTubo);
            Assert.False(rota.ComLuva);
            Vertices(rota, new Ponto(0, 0, 0), new Ponto(0, 500, 5), new Ponto(919, 500, 14.19));
            Igual(new Ponto(-1, 0, 0), rota.Lado);
        }

        [Fact]
        public void PrumadaADireitaEspelhaOsDoisL()
        {
            var rotas = Rotas(Direcao, Eixo(1000, -500));
            Assert.Equal(2, rotas.Count);
            Assert.Equal(FormaRota.SegueEVira, rotas[0].Forma);
            Assert.True(rotas[0].EsticaOTubo);
            Assert.False(rotas[0].ComLuva);
            Vertices(rotas[0], new Ponto(0, 0, 0), new Ponto(1000, 0, 10), new Ponto(1000, -419, 14.19));
            Igual(new Ponto(0, 1, 0), rotas[0].Lado);
            Assert.Equal(FormaRota.ViraESegue, rotas[1].Forma);
            Vertices(rotas[1], new Ponto(0, 0, 0), new Ponto(0, -500, 5), new Ponto(919, -500, 14.19));
            Igual(new Ponto(-1, 0, 0), rotas[1].Lado);
        }

        [Fact]
        public void TuboA1PorCentoComRuidoEsticaSemLuva()
        {
            var rota = Rotas(new Ponto(1, 0, 0.01 - 1e-8), Eixo(1000, 500))[0];
            Assert.Equal(FormaRota.SegueEVira, rota.Forma);
            Assert.True(rota.EsticaOTubo);
            Assert.False(rota.ComLuva);
        }

        [Fact]
        public void PontaNiveladaComRuidoNaoEhRecusada() =>
            Assert.True(Rotas(new Ponto(1, 0, -1e-8), Eixo(1000, 500))[0].ComLuva);

        [Fact]
        public void RetoQuandoODesvioCabeNoRecuo()
        {
            var rota = Assert.Single(Rotas(Direcao, Eixo(1000, 30)));
            Assert.Equal(FormaRota.Reto, rota.Forma);
            double x = 1000 - Math.Sqrt(5661);
            Vertices(rota, new Ponto(0, 0, 0), new Ponto(x, 0, 0.01*x));
            Igual(new Ponto((x - 1000)/81, -30.0/81, 0), rota.Lado);
            Assert.True(rota.EsticaOTubo);
        }

        [Fact]
        public void TuboNiveladoGanhaLuvaE1PorCento()
        {
            var rota = Rotas(new Ponto(1, 0, 0), Eixo(1000, 500))[0];
            Assert.Equal(FormaRota.SegueEVira, rota.Forma);
            Assert.True(rota.ComLuva);
            Assert.False(rota.EsticaOTubo);
            Assert.Equal(10, rota.VerticesMm[1].Z, 6);
        }

        [Fact]
        public void TuboMaisInclinadoQue1PorCentoMantemAPropriaInclinacao()
        {
            var rota = Rotas(new Ponto(1, 0, 0.02), Eixo(1000, 500))[0];
            Assert.Equal(FormaRota.SegueEVira, rota.Forma);
            Assert.True(rota.EsticaOTubo);
            Assert.Equal(20, rota.VerticesMm[1].Z, 6);
            Assert.Equal(24.19, rota.PeMm.Z, 6);
        }

        [Fact]
        public void PrumadaAtrasDaPontaFazU()
        {
            var rota = Assert.Single(Rotas(Direcao, Eixo(-600, 400)));
            Assert.Equal(FormaRota.ViraESegue, rota.Forma);
            Vertices(rota, new Ponto(0, 0, 0), new Ponto(0, 400, 4), new Ponto(-519, 400, 9.19));
            Igual(new Ponto(1, 0, 0), rota.Lado);
        }

        [Fact]
        public void DesvioCurtoDeixaSoOViraESegue() =>
            Assert.Equal(FormaRota.ViraESegue, Assert.Single(Rotas(Direcao, Eixo(1000, 200))).Forma);

        [Fact]
        public void NadaCabeDevolveListaVazia() => Assert.Empty(Rotas(Direcao, Eixo(1000, 100)));

        // Prumada ao lado da ponta (|a| menor que o vão livre de 75 mm): nenhuma forma cabe, qualquer que seja o recuo da subida.
        [Theory]
        [InlineData(81)]
        [InlineData(110)]
        [InlineData(300)]
        [InlineData(700)]
        public void PrumadaAoLadoDaPontaNaoTemRota(double recuo) =>
            Assert.Empty(TracadoAtePrumada.Rotas(P, Direcao, Eixo(-30, 600), recuo, DnPrumada, DnVent));

        [Fact]
        public void PontaDescendoEhRecusada()
        {
            var erro = Assert.Throws<ArgumentException>(() => Rotas(new Ponto(1, 0, -0.01), Eixo(1000, 500)));
            Assert.Contains("desceria", erro.Message);
        }

        [Fact]
        public void TuboVerticalEhRecusado() =>
            Assert.Throws<ArgumentException>(() => Rotas(new Ponto(0, 0, 1), Eixo(1000, 500)));

        [Fact]
        public void RotasAteOPeDescartaOLQuePassaPelaPrumada()
        {
            var rota = Assert.Single(TracadoAtePrumada.RotasAteOPe(P, Direcao, Eixo(1000, 500), new Ponto(1081, 500, 0),
                DnPrumada, DnVent));
            RegrasDaRota(Direcao, rota);
            Assert.Equal(FormaRota.SegueEVira, rota.Forma);
            Vertices(rota, new Ponto(0, 0, 0), new Ponto(1081, 0, 10.81), new Ponto(1081, 500, 15.81));
            Igual(new Ponto(1, 0, 0), rota.Lado);
        }
    }
}
