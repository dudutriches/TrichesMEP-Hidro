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

        private static EixoDoDesvio Original(double percentual = 1, params Ponto[] pontos)
        {
            var rede = RedeDaPrumada.Esgoto;
            if (pontos.Length == 0) pontos = new[] { new Ponto(0, 0, Cota), new Ponto(1500, 0, Cota - 18 * percentual),
                new Ponto(2200, 700, Cota - 30 * percentual) };
            var entrada = new PrumadaDeEntrada("Tubo", rede, pontos[0], 100, 101.6, percentual);
            var rota = new Rota(pontos, pontos.Zip(pontos.Skip(1), Distancia).Sum(), 10, Array.Empty<string>(), Array.Empty<string>());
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
        public void ContornaObstaculoComMultiplasCurvasDeQuarentaECincoExatosNoEspaco()
        {
            var inicio = new Ponto(0, 0, Cota);
            var fim = new Ponto(4200, 0, Cota - 60);
            var eixo = Original(1, inicio, new Ponto(1000, 1000, Cota - 16), new Ponto(2700, 1000, Cota - 38),
                new Ponto(3700, 0, Cota - 54), fim);
            var pilar = PredioEmTorre.Regiao(1400, -300, 2300, 700);
            foreach (int recuo in new[] { 0, 500 })
            {
                var opcoes = Opcoes(eixo, inicio, fim, Face, Cota, recuo)
                    .Where(p => p.Count >= 5 && p.Zip(p.Skip(1), (a, b) => !pilar.Cobre(a, b, 60)).All(livre => livre)).ToList();
                Assert.NotEmpty(opcoes);
                Assert.Contains(opcoes, p => Math.Abs(p.Last().Z - fim.Z) < 1e-6);
                Assert.All(opcoes, p =>
                {
                    Conferir(p, 1);
                    Assert.Equal(inicio, p.First());
                    Assert.Equal(fim.X, p.Last().X, 7);
                    Assert.Equal(fim.Y, p.Last().Y, 7);
                    Assert.All(p.Zip(p.Skip(1), Distancia), d => Assert.True(d >= 120 - 1e-6));
                    if (recuo == 0) return;
                    Assert.Equal(fim.X - recuo, p[p.Count - 2].X, 7);
                    Assert.Equal(fim.Y, p[p.Count - 2].Y, 7);
                });
            }
        }

        [Fact]
        public void ContornaObstaculoComRecuoMesmoQuandoChegadaOriginalJaSegueANormal()
        {
            var face = new Ponto(1, 0, 0);
            var a = new Ponto(0, 1000, Cota);
            var b = new Ponto(2539, -600, Cota - 36);
            var eixo = Original(1, a, new Ponto(50, 1050, Cota - 1), new Ponto(1250, 1050, Cota - 13),
                new Ponto(2550, -250, Cota - 32), new Ponto(2550, -550, Cota - 35), b);
            var obstaculo = PredioEmTorre.Regiao(400, -700, 1400, 750);
            foreach (int recuo in new[] { 400, 300 })
            {
                var livres = Opcoes(eixo, a, b, face, Cota, recuo)
                    .Where(p => p.Zip(p.Skip(1), (u, v) => !obstaculo.Cobre(u, v, 60)).All(livre => livre)).ToList();
                Assert.Contains(livres, p => Math.Abs(p[p.Count - 2].Y - (b.Y + recuo)) < 1e-6);
                Assert.All(livres, p => ConferirChegada(p, a, b, recuo));
            }

            var inicio = new Ponto(0, 0, Cota);
            var fim = new Ponto(3600, 0, Cota - 60);
            var contorno = Original(1, inicio, new Ponto(0, 1200, Cota - 12), new Ponto(3600, 1200, Cota - 48), fim);
            var parede = PredioEmTorre.Regiao(300, -300, 3300, 950);
            var desvios = Opcoes(contorno, inicio, fim, face, Cota, 400)
                .Where(p => p.Count == 6 && p.Zip(p.Skip(1), (u, v) => !parede.Cobre(u, v, 60)).All(livre => livre)).ToList();
            Assert.NotEmpty(desvios);
            Assert.All(desvios, p => ConferirChegada(p, inicio, fim, 400));

            void ConferirChegada(IReadOnlyList<Ponto> p, Ponto origem, Ponto destino, int afastamento)
            {
                Conferir(p, 1);
                Assert.Equal(origem, p.First());
                Assert.Equal(destino.X, p.Last().X, 7);
                Assert.Equal(destino.Y, p.Last().Y, 7);
                var curva = p[p.Count - 2];
                Assert.Equal(destino.X, curva.X, 7);
                Assert.True(curva.Y > destino.Y);
                Assert.True(Distancia(curva, p.Last()) >= afastamento - 1e-6);
            }
        }

        [Fact]
        public void RecuoSegueOLadoDoContornoQuandoACordaEParalelaAFace()
        {
            var a = new Ponto(0, 0, Cota);
            var b = new Ponto(0, 4200, Cota - 65);
            foreach (int lado in new[] { -1, 1 })
            {
                var eixo = Original(1, a, new Ponto(lado * 1500, 1500, Cota - 23), new Ponto(lado * 1500, 3200, Cota - 42),
                    new Ponto(lado * 500, 4200, Cota - 58), b);
                var opcoes = Opcoes(eixo, a, b, Face, Cota, 500).ToList();
                Assert.NotEmpty(opcoes);
                Assert.All(opcoes, p =>
                {
                    Conferir(p, 1);
                    Assert.Equal(lado * 500, p[p.Count - 2].X, 7);
                    Assert.Equal(b.Y, p[p.Count - 2].Y, 7);
                });
            }
        }

        [Fact]
        public void FundePontasCurtasEChanfraAsDuasQuinasDoContorno()
        {
            var a = new Ponto(0, 0, Cota);
            var b = new Ponto(3600, 0, Cota - 76);
            var eixo = Original(1, a, new Ponto(40, -40, Cota - 1), new Ponto(0, 1200, Cota - 17),
                new Ponto(3600, 1200, Cota - 58), new Ponto(3600, 80, Cota - 74), b);
            var desvios = Opcoes(eixo, a, b, Face, Cota, 0).Where(p => p.Count == 6).ToList();
            Assert.NotEmpty(desvios);
            Assert.All(desvios, p => Conferir(p, 1));
            Assert.Empty(Opcoes(eixo, a, b, Face, Cota, 110));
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
