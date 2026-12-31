using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class PosicoesNaLajeTests
    {
        private static TuboDaDescida Tubo(RedeDaPrumada rede, double x, double y) =>
            new TuboDaDescida(rede, 100, TuboPedido.ExternoDoDn100Mm, new Ponto(x, y, 0));

        private static Prisma Laje(double altura, params Ponto[][] furos) => new Prisma("Painel", CategoriaDoPrisma.Laje,
            new RegiaoEmPlanta(PredioFicticio.Retangulo(-900, -900, 900, 900), furos), altura - 150, altura);

        [Theory]
        [InlineData(40, 40, 24)]
        [InlineData(50, 50, 30)]
        [InlineData(75, 75, 44)]
        [InlineData(100, 100, 60)]
        [InlineData(100, 101.6, 60)]
        [InlineData(100, 110, 60)]
        [InlineData(100, 120, 65)]
        [InlineData(150, 150, 83)]
        [InlineData(150, 160, 88)]
        [InlineData(200, 200, 109)]
        [InlineData(125, 125, 70)]
        [InlineData(50.5, 50, 30)]
        [InlineData(25, 25, 16.5)]
        [InlineData(300, 300, 162)]
        public void RaioDaBolsaIncluiSalienciaComercialEmTodosOsDiametros(double dn, double externo, double raio)
        {
            var tubo = new TuboDaDescida(RedeDaPrumada.Esgoto, dn, externo, default);
            Assert.Equal(raio, PosicoesNaLaje.RaioDaBolsaMm(tubo));
        }

        [Fact]
        public void DetectaInterferenciaDaBolsaNaNervuraEmDn150EDn75()
        {
            var local = new LocalDeShaft(default, new Ponto(1, 0, 0), new DimensoesDoShaft(600, 200), "A", 0, false);
            var piso = new PavimentoLido(0, 3150, new[] { Laje(3150, PredioFicticio.Retangulo(-150, -100, 150, 100)) });
            foreach (double dn in new[] { 150, 75 })
            {
                var centro = new Ponto(-150 + dn / 2 + 2, 0, 0);
                var fila = new[] { new TuboDaDescida(RedeDaPrumada.Esgoto, dn, dn, centro) };
                Assert.False(piso.LajesDoTeto.Single().Regiao.Cobre(centro, dn / 2));
                Assert.Equal(1, PosicoesNaLaje.Interferencias(fila, piso, true));
                var ajuste = PosicoesNaLaje.Opcoes(local, fila, piso, true).First();
                Assert.Equal(0, PosicoesNaLaje.Interferencias(ajuste, piso, true));
            }
        }

        [Fact]
        public void DeslizaAFilaAteOVazioDoTetoMesmoComCapaMacica()
        {
            var local = new LocalDeShaft(default, new Ponto(0, 1, 0), new DimensoesDoShaft(800, 120), "A", 0, false);
            var piso = new PavimentoLido(0, 3150, new[] { Laje(3150), Laje(3000, PredioFicticio.Retangulo(-180, -182, 180, 355)) });
            var atuais = new[] { Tubo(RedeDaPrumada.Gordura, 0, -171), Tubo(RedeDaPrumada.Servico, 0, -59.4),
                Tubo(RedeDaPrumada.Pluvial, 0, 52.2) };

            Assert.Equal(1, PosicoesNaLaje.Interferencias(atuais, piso, true));
            var fila = PosicoesNaLaje.Opcoes(local, atuais, piso, true).First();
            Assert.Equal(0, PosicoesNaLaje.Interferencias(fila, piso, true));
            Assert.Equal(atuais.Select(t => t.Rede), fila.Select(t => t.Rede));
            Assert.Equal(-111, fila[0].Centro.Y, 4);
            Assert.Equal(130, fila[1].Centro.Y - fila[0].Centro.Y, 4);
            Assert.Equal(130, fila[2].Centro.Y - fila[1].Centro.Y, 4);
            Assert.Equal(-171, atuais[0].Centro.Y);
        }

        [Fact]
        public void AFaceDaBolsaPodeTocarANervuraComOTuboInteiroNoVazio()
        {
            var furo = PredioFicticio.Retangulo(-180, -100, 180, 100);
            var piso = new PavimentoLido(0, 3150, new[] { Laje(0, furo) });
            var fila = new[] { Tubo(RedeDaPrumada.Esgoto, -124, 0) };
            Assert.False(piso.LajesDoPiso.Single().Regiao.Cobre(fila[0].Centro, fila[0].ExternoMm / 2));
            Assert.Equal(1, PosicoesNaLaje.Interferencias(fila, piso, false));
            Assert.Equal(0, PosicoesNaLaje.Interferencias(fila, piso, true));
        }

        [Fact]
        public void InverteOPluvialEAproximaAFilaDoApoioSemUltrapassarAReserva()
        {
            var local = new LocalDeShaft(default, new Ponto(-1, 0, 0), new DimensoesDoShaft(360, 201.6), "B", 0, false);
            var atuais = new[] { Tubo(RedeDaPrumada.Gordura, -15, 0), Tubo(RedeDaPrumada.Pluvial, 96.6, 0) };
            var opcoes = PosicoesNaLaje.Opcoes(local, atuais, PredioFicticio.Padrao(), false).ToList();
            Assert.Contains(opcoes, fila => fila[0].Centro.X > fila[1].Centro.X &&
                Math.Abs(fila[0].Centro.Y + 20) < .001 && Math.Abs(fila[0].Centro.X - fila[1].Centro.X - 130) < .001);
            Assert.All(opcoes, fila =>
            {
                Assert.Equal(RedeDaPrumada.Gordura, fila[0].Rede);
                Assert.Equal(RedeDaPrumada.Pluvial, fila[1].Rede);
                Assert.All(fila, t => Assert.True(Math.Abs(t.Centro.X) + PosicoesNaLaje.RaioDaBolsaMm(t) <= 180.001));
            });
        }

        [Theory]
        [InlineData(201.6, true)]
        [InlineData(160, false)]
        public void UltimaTentativaDeChegadaAfastaAsBolsasSemMudarDeRede(double profundidade, bool cabe)
        {
            var local = new LocalDeShaft(default, new Ponto(0, 1, 0), new DimensoesDoShaft(360, profundidade), "B", 0, false);
            var piso = new PavimentoLido(0, 3150, new[] { Laje(0, PredioFicticio.Retangulo(-25, -160, 110, 160)) });
            var atuais = new[] { Tubo(RedeDaPrumada.Gordura, 0, -65), Tubo(RedeDaPrumada.Pluvial, 0, 65) };
            var normais = PosicoesNaLaje.Opcoes(local, atuais, piso, false).ToList();
            Assert.All(normais, fila => Assert.Equal(2, PosicoesNaLaje.Interferencias(fila, piso, false)));

            var naFace = typeof(PosicoesNaLaje).GetMethod("NaFace", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(naFace);
            var novas = ((IEnumerable<IReadOnlyList<TuboDaDescida>>)naFace.Invoke(null, new object[] { local, normais, piso })).ToList();
            Assert.NotEmpty(novas);
            Assert.Equal(novas.Count, novas.Select(f => (f[0].Centro.Y, f[1].Centro.Y)).Distinct().Count());
            Assert.Equal(cabe, novas.Any(f => PosicoesNaLaje.Interferencias(f, piso, false) == 0));
            Assert.All(novas, fila =>
            {
                Assert.Equal(RedeDaPrumada.Gordura, fila[0].Rede);
                Assert.Equal(RedeDaPrumada.Pluvial, fila[1].Rede);
                Assert.All(fila, t =>
                {
                    Assert.Equal(profundidade / 2 - 60.8, t.Centro.X, 3);
                    Assert.True(Math.Abs(t.Centro.X) + PosicoesNaLaje.RaioDaBolsaMm(t) <= profundidade / 2);
                    Assert.True(Math.Abs(t.Centro.Y) + PosicoesNaLaje.RaioDaBolsaMm(t) <= 180);
                });
            });
        }

        [Fact]
        public void SemMontagemDeslizaAFilaInteiraComOPluvialAteAsDuasPontasDaReserva()
        {
            var local = new LocalDeShaft(default, new Ponto(0, 1, 0), new DimensoesDoShaft(800, 300), "B", 0, false);
            var tubos = new[] { Tubo(RedeDaPrumada.Esgoto, 0, 0), Tubo(RedeDaPrumada.Pluvial, 0, 111.6) };
            var piso = new PavimentoLido(0, 3150, new[] { Laje(3150, PredioFicticio.Retangulo(-100, -150, 100, 180)) });
            var comuns = PosicoesNaLaje.Opcoes(local, tubos, piso, true);
            var metodo = typeof(PosicoesNaLaje).GetMethod("Opcoes", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(metodo);
            var pontas = ((IEnumerable<IReadOnlyList<TuboDaDescida>>)metodo.Invoke(null,
                new object[] { local, tubos, piso, true, true })).ToList();
            Assert.DoesNotContain(comuns, f => Math.Abs(f[0].Centro.Y) >= 340 && Math.Abs(f[1].Centro.Y) == 210);
            Assert.Contains(pontas, f => f[0].Centro.Y == 340 && f[1].Centro.Y == 210);
            Assert.Contains(pontas, f => f[0].Centro.Y == -340 && f[1].Centro.Y == -210);
            Assert.All(pontas, f =>
            {
                Assert.Equal(tubos.Select(t => t.Rede), f.Select(t => t.Rede));
                Assert.Equal(130, Math.Abs(f[0].Centro.Y - f[1].Centro.Y), 4);
                Assert.All(f, t => Assert.True(Math.Abs(t.Centro.Y) + PosicoesNaLaje.RaioDaBolsaMm(t) <= 400));
            });
        }

        [Fact]
        public void UmVazioApertadoAindaEPreferivelAoConcreto()
        {
            var local = new LocalDeShaft(default, new Ponto(1, 0, 0), new DimensoesDoShaft(600, 140), "C", 0, false);
            var piso = new PavimentoLido(0, 3150, new[] { Laje(3150, PredioFicticio.Retangulo(85, -65, 215, 65)) });
            var atuais = new[] { Tubo(RedeDaPrumada.Esgoto, 0, 0) };
            var fila = PosicoesNaLaje.Opcoes(local, atuais, piso, true).First();
            Assert.Equal(0, PosicoesNaLaje.Interferencias(fila, piso, true));
            Assert.InRange(fila[0].Centro.X, 145, 155);
        }

        [Fact]
        public void SeparaAsRedesEmDoisVaziosSemTrocarOsIndicesDosTubos()
        {
            var local = new LocalDeShaft(default, new Ponto(-1, 0, 0), new DimensoesDoShaft(450, 120), "D", 0, false);
            var piso = new PavimentoLido(0, 3150, new[] { Laje(3150,
                PredioFicticio.Retangulo(-290, -100, -90, 100), PredioFicticio.Retangulo(90, -100, 290, 100)) });
            var atuais = new[] { Tubo(RedeDaPrumada.Gordura, -160, 0), Tubo(RedeDaPrumada.Pluvial, -45, 0),
                Tubo(RedeDaPrumada.Ventilacao, 70, 0) };
            var fila = PosicoesNaLaje.Opcoes(local, atuais, piso, true).First(f =>
                PosicoesNaLaje.Interferencias(f.Take(2).ToArray(), piso, true) == 0);
            Assert.Equal(atuais.Select(t => t.Rede), fila.Select(t => t.Rede));
            Assert.Equal(1, PosicoesNaLaje.Interferencias(fila, piso, true));
            Assert.Equal(0, fila[2].Centro.X, 4);
        }

        // Vazios de 520 mm entre nervuras de 130 mm. A reserva de 450 × 120 anda ao longo de um módulo da laje.
        [Theory]
        [InlineData(RedeDaPrumada.Pluvial)]
        [InlineData(RedeDaPrumada.Ventilacao)]
        public void DoisTubosUsamAsPontasDaReservaQuandoANervuraPassaNoMeio(RedeDaPrumada segunda)
        {
            var furos = Enumerable.Range(-3, 6).Select(i => PredioFicticio.Retangulo(i * 650 + 65, -200, i * 650 + 585, 200)).ToArray();
            var nervurada = new Prisma("Painel", CategoriaDoPrisma.Laje,
                new RegiaoEmPlanta(PredioFicticio.Retangulo(-2500, -900, 2500, 900), furos), 3000, 3150);
            var piso = new PavimentoLido(0, 3150, new[] { nervurada });
            for (double x = 0; x < 650; x += 10)
            {
                var local = new LocalDeShaft(new Ponto(x, 0, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(450, 120), "D", 0, false);
                var atuais = new[] { Tubo(RedeDaPrumada.Esgoto, x - 55.8, 0), Tubo(segunda, x + 55.8, 0) };
                var pontas = new[] { Tubo(RedeDaPrumada.Esgoto, x - 165, 0), Tubo(segunda, x + 165, 0) };
                var opcoes = PosicoesNaLaje.Opcoes(local, atuais, piso, true).ToList();
                if (PosicoesNaLaje.Interferencias(pontas, piso, true) == 0)
                    Assert.Contains(opcoes, f => PosicoesNaLaje.Interferencias(f, piso, true) == 0);
                Assert.All(opcoes.Where(f => f != atuais), f =>
                {
                    Assert.Equal(atuais.Select(t => t.Rede), f.Select(t => t.Rede));
                    Assert.All(f, t => Assert.True(Math.Abs(t.Centro.X - x) + PosicoesNaLaje.RaioDaBolsaMm(t) <= 225.001));
                    Assert.True(Math.Abs(f[0].Centro.X - f[1].Centro.X) >= 129.999);
                });
            }
        }

        [Fact]
        public void AReordenacaoDaPartidaTambemTentaAFaceEmQueAFilaDesce()
        {
            var local = new LocalDeShaft(default, new Ponto(1, 0, 0), new DimensoesDoShaft(700, 450), "D", 0, false);
            var piso = new PavimentoLido(0, 3150, new[] { Laje(3150, PredioFicticio.Retangulo(50, 90, 340, 230)) });
            var atuais = new[] { Tubo(RedeDaPrumada.Esgoto, -200, 164.2), Tubo(RedeDaPrumada.Pluvial, -80, 164.2) };
            var opcoes = PosicoesNaLaje.Opcoes(local, atuais, piso, true).ToList();
            Assert.Equal(0, opcoes[0][0].Centro.Y, 3);
            Assert.Contains(opcoes, fila => PosicoesNaLaje.Interferencias(fila, piso, true) == 0 &&
                fila.All(t => Math.Abs(t.Centro.Y - 164.2) < .001));
        }

        [Theory]
        [InlineData(2, true)]
        [InlineData(3, true)]
        [InlineData(2, false)]
        [InlineData(3, false)]
        public void AChegadaTambemTentaAFaceEmQueAFilaDesce(int tubos, bool vigaNoFundo)
        {
            // Shaft de 750 × 450 junto da parede do norte. No andar de baixo, uma viga toma uma das faces dele e o meio.
            const double sulMm = 2100, norteMm = 2550;
            var torre = PredioEmTorre.Padrao().Com(PredioEmTorre.Primeiro, PredioEmTorre.Elemento(CategoriaDoPrisma.Viga, 81,
                500, vigaNoFundo ? 2302.5 : sulMm, 1900, vigaNoFundo ? norteMm : 2347.5, -500, 0));
            var shaft = new LocalDeShaft(new Ponto(1375, 2325, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(750, 450), null, -1, false);
            var redes = new[] { RedeDaPrumada.Esgoto, RedeDaPrumada.Pluvial, RedeDaPrumada.Ventilacao };
            var descida = DescidaReta.NaMelhorPosicao(shaft, redes.Take(tubos).Select(r => new TuboPedido(r, 100, 101.6, false)).ToArray(),
                shaft.Centro, torre.Caminho());
            Assert.Equal(vigaNoFundo, descida.Tubos[0].Centro.Y < shaft.Centro.Y); // desceu junto da face livre
            // A própria fila que desceu volta sempre, sem o espaço das bolsas entre os tubos.
            var filas = PosicoesNaLaje.Opcoes(shaft, descida.Tubos, descida.Caminho.Analisado.Pavimento, false)
                .Where(f => f != descida.Tubos).ToList();
            Assert.Contains(filas, fila => DescidaReta.Conferir(shaft, fila, descida.Caminho).Vencidos == descida.Vencidos);
            Assert.All(filas.SelectMany(f => f), t => Assert.InRange(t.Centro.Y, sulMm + 50.8, norteMm - 50.8));
        }

        [Fact]
        public void MantemAUnicaOpcaoSeNaoHaEspacoParaAsBolsas()
        {
            var local = new LocalDeShaft(default, new Ponto(1, 0, 0), new DimensoesDoShaft(230, 120), "D", 0, false);
            var atuais = new[] { Tubo(RedeDaPrumada.Esgoto, -55.8, 0), Tubo(RedeDaPrumada.Pluvial, 55.8, 0) };
            Assert.Same(atuais, Assert.Single(PosicoesNaLaje.Opcoes(local, atuais, PredioFicticio.Padrao(), true)));
        }
    }
}
