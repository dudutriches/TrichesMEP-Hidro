using System;
using System.Collections.Generic;
using System.Linq;
using static TrichesMEP.Hidro.Core.Shafts.TracadoComercial;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class TracadoComercialTests
    {
        private static readonly Ponto Face = new Ponto(0, 1, 0);
        private const double Cota = 11700;

        private static EixoDoDesvio Original(double percentual = 1)
        {
            var rede = RedeDaPrumada.Esgoto;
            var pontos = new[] { new Ponto(0, 0, Cota), new Ponto(1500, 0, Cota - 18 * percentual),
                new Ponto(2200, 700, Cota - 30 * percentual) };
            var entrada = new PrumadaDeEntrada("Tubo", rede, pontos[0], 100, 101.6, percentual);
            var rota = new Rota(pontos, 1500 + 700 * Math.Sqrt(2), 10, Array.Empty<string>(), Array.Empty<string>());
            var shaft = new LocalDeShaft(pontos.Last(), Face, new DimensoesDoShaft(750, 120), "Parede", 0, false);
            var tubo = new TuboDaDescida(rede, 100, 101.6, shaft.Centro);
            var descida = new DescidaReta(PredioEmTorre.Padrao().Caminho(), SituacaoDaDescida.ChegaAoFim, 4,
                null, null, Array.Empty<ObstaculoDaDescida>(), new[] { tubo }, -1, Array.Empty<TuboPedido>(), 750);
            var local = new LocalAnalisado(shaft, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                new[] { rota }, null, Array.Empty<string>(), 1, descida);
            return Assert.Single(SimulacaoDoDesvio.De(local, new[] { entrada }).Eixos);
        }

        private static double Distancia(Ponto a, Ponto b) =>
            Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

        private static void Conferir(IReadOnlyList<Ponto> p, double minima)
        {
            for (int i = 1; i < p.Count; i++)
            {
                var a = p[i - 1];
                var b = p[i];
                double d = Distancia(a, b);
                Assert.True(d > 0 && a.Z - b.Z >= minima * d / 100 - 1e-8);
                if (i == p.Count - 1) continue;
                var c = p[i + 1];
                double produto = (b.X - a.X) * (c.X - b.X) + (b.Y - a.Y) * (c.Y - b.Y) + (b.Z - a.Z) * (c.Z - b.Z);
                double ab = Math.Sqrt(d * d + Math.Pow(b.Z - a.Z, 2));
                double bc = Math.Sqrt(Math.Pow(Distancia(b, c), 2) + Math.Pow(c.Z - b.Z, 2));
                Assert.InRange(Math.Acos(produto / (ab * bc)) * 180 / Math.PI, 44.99999, 45.00001);
            }
        }

        [Fact]
        public void OfereceRetaNaSaidaQuaseAlinhadaESemCurvaFalsaNaPonta()
        {
            var fim = new Ponto(1000, 100, 0);
            var p = Opcoes(Original(), default, fim, Face, Cota - 100, 0).First();
            Assert.Equal(2, p.Count);
            Assert.Equal(new Ponto(0, 0, Cota - 100), p.First());
            Assert.Equal(Cota - 100 - Distancia(default, fim) / 100, p.Last().Z, 7);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2.5)]
        public void GiraQuarentaECincoNoEspacoMesmoComDeclividade(double percentual)
        {
            var opcoes = Opcoes(Original(percentual), default, new Ponto(2100, 750, 0), Face, Cota, 0).ToArray();
            Assert.Equal(0, opcoes.First()[1].Y, 6);
            Assert.Contains(opcoes, p => Math.Abs(Math.Atan2(p[1].Y, p[1].X) * 180 / Math.PI - 3) < 1e-6);
            Assert.Contains(opcoes, p => Math.Abs(p[1].Y - p[1].X) < 1e-6);
            Assert.All(opcoes, p => Conferir(p, percentual));
        }

        [Theory]
        [InlineData(1, 350)]
        [InlineData(-1, 450)]
        public void DuasCurvasEmEsquadroRespeitamORecuoEACotaQuandoHaFolga(int lado, double recuo)
        {
            var eixo = Original();
            var inicio = new Ponto(10, -30, 0);
            var fim = new Ponto(inicio.X + lado * 2500, 770, 0);
            var opcoes = Opcoes(eixo, inicio, fim, Face, Cota, recuo).ToArray();
            Assert.Equal(2, opcoes.Length);
            Assert.Equal(eixo.Pontos.Last().Z, opcoes.Last().Last().Z, 6);
            Assert.All(opcoes, p =>
            {
                Assert.Equal(4, p.Count);
                Assert.Equal(inicio.Y, p[1].Y, 6);
                Assert.Equal(fim.Y, p[2].Y, 6);
                Assert.Equal(fim.X - lado * recuo, p[2].X, 6);
                Assert.Equal(fim.X, p[3].X, 6);
                Conferir(p, 1);
            });
        }

        [Fact]
        public void SegueANormalDaFaceInclinadaSemExigirVetorUnitario()
        {
            var p = Opcoes(Original(), default, new Ponto(1000, 3000, 0), new Ponto(-4, 3, 0), Cota, 400).First();
            Assert.Equal(760, p[2].X, 6);
            Assert.Equal(2680, p[2].Y, 6);
            Conferir(p, 1);
        }

        [Fact]
        public void RecusaTrechosNulosOuSemEspacoParaVoltarAoEsquadro()
        {
            var eixo = Original();
            Assert.Empty(Opcoes(eixo, default, default, Face, Cota, 0));
            Assert.Empty(Opcoes(eixo, default, new Ponto(1000, 900, 0), Face, Cota, 300));
            Assert.Empty(Opcoes(eixo, default, new Ponto(1000, 0, 0), Face, Cota, 300));
        }
    }
}
