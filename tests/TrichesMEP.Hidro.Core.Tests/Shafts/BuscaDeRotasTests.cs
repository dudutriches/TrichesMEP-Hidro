using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Tubo DN 100, com 110 mm por fora, descida de 80 mm na curva e 1% de declividade. No prédio fictício, o eixo
    /// parte de 2865 e não pode descer de 2635.</summary>
    [Collection(EstudoDeReferenciaTests.ForaDoTesteDeDesempenho)]
    public sealed class BuscaDeRotasTests
    {
        private const double ExternoMm = 110, DescidaDaCurvaMm = 80, Declividade = 1, LadoDoShaftMm = 210, LadoDaCelulaMm = 100;

        private static readonly Ponto A = Em(1000), B = Em(7000);

        private static Ponto Em(double x, double y = 1000) => new Ponto(x, y, 0);

        private static Ponto[] Shaft(Ponto centro, double ladoMm = LadoDoShaftMm) =>
            PredioFicticio.Retangulo(centro.X - ladoMm / 2, centro.Y - ladoMm / 2, centro.X + ladoMm / 2, centro.Y + ladoMm / 2);

        /// <summary>Retângulo de uma célula só, com o centro no centro dela.</summary>
        private static Ponto[] Celula(double x, double y = 1050) => Shaft(Em(x, y), LadoDaCelulaMm);

        private static Prisma Bloco(string referencia, CategoriaDoPrisma categoria, double x0, double y0, double x1, double y1,
            double fundoMm, double topoMm = 3000) => PredioFicticio.Bloco(referencia, categoria, x0, y0, x1, y1, fundoMm, topoMm);

        private static GradeDeRotas Grade(PavimentoLido pavimento, Ponto prumada, AlturasInformadas informadas = null) =>
            new GradeDeRotas(pavimento, new AlturasDoPavimento(pavimento, informadas ?? AlturasInformadas.Nenhuma),
                new RegiaoEmPlanta[0], new[] { prumada }, ExternoMm, DescidaDaCurvaMm);

        private static BuscaDeRotas Buscar(PavimentoLido pavimento, Ponto prumada, AlturasInformadas informadas = null) =>
            BuscaDeRotas.DaPrumada(Grade(pavimento, prumada, informadas), prumada, Declividade, CancellationToken.None);

        private static BuscaDeRotas BuscarDoDestino(PavimentoLido pavimento, IReadOnlyList<Ponto> destino) =>
            BuscaDeRotas.DoDestino(Grade(pavimento, A), new[] { new RegiaoEmPlanta(destino) }, Declividade, CancellationToken.None);

        private static ResultadoDaBusca Rotear(PavimentoLido pavimento, Ponto prumada, Ponto shaft) =>
            Buscar(pavimento, prumada).Ate(Shaft(shaft));

        private static Rota RotaDe(ResultadoDaBusca resultado)
        {
            Assert.Equal(SituacaoDaBusca.ComRota, resultado.Situacao);
            return resultado.Rota;
        }

        private static void AssertSemRota(SituacaoDaBusca situacao, ResultadoDaBusca resultado)
        {
            Assert.Equal(situacao, resultado.Situacao);
            Assert.Null(resultado.Rota);
        }

        private static RegiaoEmPlanta RegiaoDe(PavimentoLido pavimento, string referencia) =>
            pavimento.Elementos.Single(e => e.Referencia == referencia).Regiao;

        /// <summary>Os vértices da rota e um ponto a cada 10 mm entre eles.</summary>
        private static IEnumerable<Ponto> Linha(Rota rota)
        {
            for (int i = 1; i < rota.Pontos.Count; i++)
            {
                Ponto de = rota.Pontos[i - 1], ate = rota.Pontos[i];
                double trechoMm = Math.Sqrt(Math.Pow(ate.X - de.X, 2) + Math.Pow(ate.Y - de.Y, 2));
                for (double mm = 0; mm < trechoMm; mm += 10)
                    yield return new Ponto(de.X + (ate.X - de.X) * mm / trechoMm, de.Y + (ate.Y - de.Y) * mm / trechoMm, 0);
            }
            yield return rota.Pontos[rota.Pontos.Count - 1];
        }

        [Fact]
        public void RotaRetaMedeOComprimento()
        {
            Rota rota = RotaDe(Rotear(PredioFicticio.Padrao(), A, B));
            Assert.InRange(rota.ComprimentoMm, 5900, 6100);
            Assert.InRange(rota.SobraMm, 169, 171);
            Assert.Empty(rota.Vigas);
            Assert.Empty(rota.ParedesAtravessadas);
            Assert.Equal(A.X, rota.Pontos[0].X);
            Assert.Equal(A.Y, rota.Pontos[0].Y);
            Assert.Equal(2865, rota.Pontos[0].Z, 3);
            Assert.InRange(rota.Pontos.Count, 2, 3); // sem os pontos alinhados
        }

        [Fact]
        public void DiagonalUsaPassosDe45() =>
            Assert.InRange(RotaDe(Rotear(PredioFicticio.Padrao(), A, Em(3000, 3000))).ComprimentoMm, 2828 - 142, 2828 + 142);

        [Fact]
        public void ContornaOPilar()
        {
            PavimentoLido pavimento = PredioFicticio.Padrao();
            RegiaoEmPlanta pilar = RegiaoDe(pavimento, "P1");
            Rota rota = RotaDe(Rotear(pavimento, Em(3000, 4000), Em(7000, 4000)));
            Assert.All(rota.Pontos, p => Assert.True(pilar.DistanciaMm(new Ponto(p.X, p.Y, 0)) >= 85));
            Assert.All(Linha(rota), p => Assert.True(pilar.DistanciaMm(p) >= 85));
            Assert.True(rota.ComprimentoMm > 4000);
        }

        [Fact]
        public void VigaAltaEhContadaEAtravessada()
        {
            Rota rota = RotaDe(Rotear(PredioFicticio.ComVigas((2800, 3150)), A, B));
            Assert.Equal(new[] { "V1" }, rota.Vigas);
            Assert.InRange(rota.ComprimentoMm, 5900, 6100);
            Assert.All(rota.Pontos.Where(p => p.X > 3000), p => Assert.True(p.Z <= 2715.001));
        }

        [Fact]
        public void DesviaDaVigaQueNaoDeixaQueda()
        {
            PavimentoLido pavimento = PredioFicticio.Com(
                Bloco("V1", CategoriaDoPrisma.Viga, 3000, 0, 3200, 4000, 2725, 3150),
                Bloco("V2", CategoriaDoPrisma.Viga, 3000, 4000, 3200, 8000, 2900, 3150));
            Rota rota = RotaDe(Rotear(pavimento, A, B));
            Assert.Equal(new[] { "V2" }, rota.Vigas);
            Assert.True(rota.ComprimentoMm > 8000);
        }

        [Fact]
        public void VigaRenteAoForroBloqueia() =>
            AssertSemRota(SituacaoDaBusca.SemRota, Rotear(PredioFicticio.ComVigas((2600, 3150)), A, B));

        [Fact]
        public void SemQuedaEhDiferenteDeSemRota() =>
            AssertSemRota(SituacaoDaBusca.SemQueda, Rotear(PredioFicticio.ComVigas((2725, 3150)), A, Em(7200)));

        [Fact]
        public void PrimeirasCelulasSemQuedaNaoEscondemAChegadaNaOutraPonta()
        {
            Ponto origem = Em(9050, 1050);
            var busca = BuscaDeRotas.DaPrumada(Grade(PredioFicticio.Padrao(), origem), origem, 5, default);
            // Com 230 mm de altura a 5%, chega a x = 4450. A varredura começa em x = 4250.
            AssertSemRota(SituacaoDaBusca.SemQueda, busca.Ate(Celula(4250)));
            Rota rota = RotaDe(busca.Ate(PredioFicticio.Retangulo(4200, 1000, 4700, 1100)));
            Assert.Equal(4400, rota.ComprimentoMm, 3);
            Assert.Equal(10, rota.SobraMm, 3);
        }

        [Fact]
        public void NaMesmaGradeAPontaDependeDaDeclividadeEDaBorda()
        {
            Ponto origem = Em(1050, 1050), centro = Em(7090, 1050);
            var grade = Grade(PredioFicticio.Padrao(), origem);
            var usual = BuscaDeRotas.DaPrumada(grade, origem, Declividade, default);
            var inclinada = BuscaDeRotas.DaPrumada(grade, origem, 3.82, default);
            // A célula em x = 7050 fica a 30 mm da borda estreita. A 3,82%, os 0,8 mm restantes não cobrem essa ponta.
            Assert.Equal(169.7, RotaDe(usual.Ate(Shaft(centro, 20))).SobraMm, 3);
            AssertSemRota(SituacaoDaBusca.SemQueda, inclinada.Ate(Shaft(centro, 20)));
            Assert.Equal(0.8, RotaDe(inclinada.Ate(Shaft(centro, 100))).SobraMm, 3);
            AssertSemRota(SituacaoDaBusca.SemQueda, inclinada.Ate(Shaft(centro, 20)));
        }

        [Fact]
        public void PartidaQueNaoCabeEhSemQueda()
        {
            BuscaDeRotas busca = Buscar(PredioFicticio.Com(Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 2740, 2790)), A);
            Assert.True(busca.TemPartida);
            AssertSemRota(SituacaoDaBusca.SemQueda, busca.Ate(Shaft(A)));
            AssertSemRota(SituacaoDaBusca.SemQueda, busca.Ate(Shaft(B)));
        }

        [Theory]
        [InlineData(2780, 1050)] // zero já na partida, com o eixo em 2865
        [InlineData(2779, 1150)] // zero na célula seguinte, 1 mm abaixo
        public void SobraZeroEhRota(double topoDoForroMm, double xDoShaftMm)
        {
            BuscaDeRotas busca = Buscar(PredioFicticio.Com(
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, topoDoForroMm - 50, topoDoForroMm)), Em(1050, 1050));
            Assert.Equal(0, RotaDe(busca.Ate(Celula(xDoShaftMm))).SobraMm, 6);
            AssertSemRota(SituacaoDaBusca.SemQueda, busca.Ate(Celula(xDoShaftMm + LadoDaCelulaMm)));
        }

        [Fact]
        public void LajeRebaixadaLimitaOEixo()
        {
            PavimentoLido pavimento = PredioFicticio.Com(
                Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 4000, 8000, 3000, 3150),
                Bloco("L2", CategoriaDoPrisma.Laje, 4000, 0, 10000, 8000, 2800, 3150));
            Rota rota = RotaDe(Rotear(pavimento, A, B));
            Assert.Empty(rota.Vigas);
            Assert.Equal(2865, rota.Pontos[0].Z, 3);
            Assert.All(rota.Pontos.Where(p => p.X >= 4000), p => Assert.True(p.Z <= 2715.001));
            Assert.InRange(rota.SobraMm, 45, 55); // de 2715 em x = 3850, mais 3,1 m a 1%, até 2635
        }

        [Fact]
        public void LajeRebaixadaLimitaOTuboAntesDaBordaDela()
        {
            // O centro em x = 3950 fica a 50 mm da laje rebaixada, e o tubo entra em 2715 já no passo que chega a ele, em x = 3850. Daí
            // em diante são 3,2 m a 1%, até 2635.
            PavimentoLido pavimento = PredioFicticio.Com(
                Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 4000, 8000, 3000, 3150),
                Bloco("L2", CategoriaDoPrisma.Laje, 4000, 0, 10000, 8000, 2800, 3150));
            Assert.Equal(48, RotaDe(Buscar(pavimento, Em(1050, 1050)).Ate(Celula(7050))).SobraMm, 3);
        }

        [Fact]
        public void PilarQueNasceNaVigaDeixaPassarPorBaixo()
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("P2", CategoriaDoPrisma.Pilar, 3000, 0, 3200, 8000, 2800, 6000));
            Assert.Equal(new[] { "P2" }, RotaDe(Rotear(pavimento, A, B)).Vigas);
        }

        [Fact]
        public void ParedeLeveEhTravessia()
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("W1", CategoriaDoPrisma.ParedeLeve, 4000, 0, 4150, 8000, 0));
            Rota rota = RotaDe(Rotear(pavimento, A, B));
            Assert.Equal(new[] { "W1" }, rota.ParedesAtravessadas);
            Assert.Empty(rota.Vigas);
            Assert.InRange(rota.ComprimentoMm, 5900, 6100);
        }

        [Fact]
        public void ParedeFinaEntreCelulasEhContada()
        {
            // Os centros das células ficam em x = 3950 e 4050: a parede não cobre nenhum.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("W1", CategoriaDoPrisma.ParedeLeve, 3955, 0, 4045, 8000, 0));
            Assert.Equal(new[] { "W1" }, RotaDe(Rotear(pavimento, A, B)).ParedesAtravessadas);
        }

        [Fact]
        public void ParedesNoMesmoPassoSeguemAOrdemDaLeituraSemRepetirAsAnteriores()
        {
            // W3 ocupa várias células. Entre os centros 3950 e 4050, W1 e W2 passam do forro e W0 termina nele.
            PavimentoLido pavimento = PredioFicticio.Com(
                Bloco("W3", CategoriaDoPrisma.ParedeLeve, 2500, 0, 2800, 8000, 0),
                Bloco("W2", CategoriaDoPrisma.ParedeLeve, 3960, 0, 3980, 8000, 0),
                Bloco("W0", CategoriaDoPrisma.ParedeLeve, 3980, 0, 4010, 8000, 0, 2550),
                Bloco("W1", CategoriaDoPrisma.ParedeLeve, 4010, 0, 4040, 8000, 0));
            Assert.Equal(new[] { "W3", "W1", "W2" }, RotaDe(Rotear(pavimento, A, B)).ParedesAtravessadas);
        }

        [Fact]
        public void ParedeQueParaNoForroNaoEhTravessia()
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("W1", CategoriaDoPrisma.ParedeLeve, 4000, 0, 4150, 8000, 0, 2550));
            Assert.Empty(RotaDe(Rotear(pavimento, A, B)).ParedesAtravessadas);
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural)]
        [InlineData(CategoriaDoPrisma.Pilar)]
        [InlineData(CategoriaDoPrisma.NaoClassificado)]
        public void EstruturaAbaixoDoForroNaoBloqueia(CategoriaDoPrisma categoria)
        {
            // Mureta de 1,10 m de fachada a fachada, entre a prumada e o shaft.
            Rota rota = RotaDe(Rotear(PredioFicticio.Com(Bloco("M1", categoria, 3000, 0, 3200, 8000, 0, 1100)), A, B));
            Assert.Empty(rota.Vigas);
            Assert.Equal(RotaDe(Rotear(PredioFicticio.Padrao(), A, B)).ComprimentoMm, rota.ComprimentoMm);
        }

        [Fact]
        public void EscadaModeladaBloqueia()
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("E1", CategoriaDoPrisma.Escada, 3000, 0, 3500, 4000, 0));
            RegiaoEmPlanta escada = RegiaoDe(pavimento, "E1");
            Rota rota = RotaDe(Rotear(pavimento, A, B));
            Assert.All(Linha(rota), p => Assert.True(escada.DistanciaMm(p) >= 85));
            Assert.True(rota.ComprimentoMm > 8000);
        }

        [Fact]
        public void AreaSemTuboBloqueia()
        {
            PavimentoLido pavimento = PredioFicticio.Padrao();
            var semTubo = new RegiaoEmPlanta(PredioFicticio.Retangulo(3000, 0, 3500, 4000));
            var grade = new GradeDeRotas(pavimento, new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma), new[] { semTubo },
                new[] { A }, ExternoMm, DescidaDaCurvaMm);
            Rota rota = RotaDe(BuscaDeRotas.DaPrumada(grade, A, Declividade, CancellationToken.None).Ate(Shaft(B)));
            Assert.All(Linha(rota), p => Assert.True(semTubo.DistanciaMm(p) >= 85));
        }

        [Fact]
        public void PrumadaAoLadoDeVigaNaoPerdeAltura()
        {
            Rota rota = RotaDe(Rotear(PredioFicticio.ComVigas((2725, 3150)), Em(3270), Em(6270)));
            Assert.InRange(rota.SobraMm, 198, 202);
            Assert.Empty(rota.Vigas);
        }

        [Fact]
        public void VigaSobreAPrumadaRebaixaAPartida()
        {
            Rota rota = RotaDe(Rotear(PredioFicticio.ComVigas((2800, 3150)), Em(3100), B));
            Assert.Equal(2715, rota.Pontos[0].Z, 3);
            Assert.Equal(new[] { "V1" }, rota.Vigas);
        }

        [Fact]
        public void RotaParalelaSaiDebaixoDaViga()
        {
            ResultadoDaBusca resultado = Buscar(PredioFicticio.ComVigas((2800, 3150)), Em(3270))
                .Ate(PredioFicticio.Retangulo(3200, 6895, 3200 + LadoDoShaftMm, 6895 + LadoDoShaftMm));
            Rota rota = RotaDe(resultado);
            Assert.Empty(rota.Vigas);
            Assert.InRange(rota.SobraMm, 165, 175);
        }

        [Fact]
        public void PrumadaNoCentroDoShaftTemRotaCurta() =>
            Assert.InRange(RotaDe(Rotear(PredioFicticio.Padrao(), A, A)).ComprimentoMm, 0, 100);

        [Fact]
        public void RotaNaoSaiDoEdificio()
        {
            var laje = new Prisma("L1", CategoriaDoPrisma.Laje, RegiaoDe(PredioFicticio.EmLSemLaje(), "A1"), 3000, 3150);
            Ponto prumada = Em(9000), shaft = Em(1000, 7000);
            Rota rota = RotaDe(Rotear(PredioFicticio.Com(laje), prumada, shaft));
            Assert.All(Linha(rota), p => Assert.True(laje.Regiao.DistanciaMm(p) <= 0.001));
            Assert.True(rota.ComprimentoMm > 10000 + 100); // a reta tem 10 m
        }

        [Fact]
        public void NaSaidaDaPrumadaARotaNaoSaiDoEdificio()
        {
            // A quina de fora da laje em L fica em (4000, 3000). Da prumada ao centro em (4150, 2950), a reta tem 433 mm e correria 210
            // fora dela. Por dentro, são 57 mm até (3950, 3350), 400 até a outra ala e 4100 ao longo dela.
            var laje = new Prisma("L1", CategoriaDoPrisma.Laje, RegiaoDe(PredioFicticio.EmLSemLaje(), "A1"), 3000, 3150);
            BuscaDeRotas busca = Buscar(PredioFicticio.Com(laje), Em(3910, 3310));
            Assert.Equal(4556.57, RotaDe(busca.Ate(Celula(8050, 2950))).ComprimentoMm, 2);
        }

        [Fact]
        public void PrumadaForaDaLajeSoViraSobEla()
        {
            // Desce a 300 mm da fachada, entre duas paredes que acabam a 200 dela. O tubo segue reto até a laje e vira ali: 300 mm, mais
            // 71 até o centro em (50, 950) e 2 m dali ao shaft. Se virasse 50 mm antes, a rota teria 9 mm a menos.
            PavimentoLido pavimento = PredioFicticio.Com(
                Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, -600, 1060, -200, 1200, 0),
                Bloco("E2", CategoriaDoPrisma.ParedeEstrutural, -600, 800, -200, 940, 0));
            Rota rota = RotaDe(Buscar(pavimento, Em(-300)).Ate(Celula(2050, 950)));
            Assert.Equal(2370.71, rota.ComprimentoMm, 2);
        }

        [Fact]
        public void LajeEmPaineisNaoBloqueia() =>
            Assert.Equal(new[] { "V1" }, RotaDe(Rotear(PredioFicticio.LajeEmPaineis(), A, B)).Vigas);

        [Fact]
        public void SemLajeARotaFicaSobPisoOuForro()
        {
            PavimentoLido pavimento = PredioFicticio.EmLSemLaje();
            RegiaoEmPlanta piso = RegiaoDe(pavimento, "A1");
            var informadas = new AlturasInformadas(2500, 3000, peDireitoEmTodoOPavimento: false, lajeEmTodoOPavimento: false);
            Rota rota = RotaDe(Buscar(pavimento, Em(9000), informadas).Ate(Shaft(Em(1000, 7000))));
            Assert.All(Linha(rota), p => Assert.True(piso.DistanciaMm(p) <= 300.001));
        }

        [Fact]
        public void ElementoLongeNaoAumentaAGrade()
        {
            Rota perto = RotaDe(Rotear(PredioFicticio.Padrao(), A, B));
            var relogio = Stopwatch.StartNew();
            Rota comALonge = RotaDe(Rotear(PredioFicticio.Com(
                Bloco("L9", CategoriaDoPrisma.Laje, 5000000, 5000000, 5001000, 5001000, 3000, 3150)), A, B));
            Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(2), $"Levou {relogio.Elapsed.TotalSeconds:0.0} s.");
            Assert.Equal(perto.Pontos, comALonge.Pontos);
            Assert.Equal(perto.SobraMm, comALonge.SobraMm);
        }

        [Fact]
        public void PrumadaEncostadaNoPilarSaiDaCelulaLivre()
        {
            // O centro da célula da prumada, em x = 5250, fica a 50 mm da face do pilar.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("P1", CategoriaDoPrisma.Pilar, 4900, 3850, 5200, 4150, 0));
            BuscaDeRotas busca = Buscar(pavimento, Em(5260, 4050));
            Assert.True(busca.TemPartida);
            Assert.True(busca.PartidaDeslocada);
            Rota rota = RotaDe(busca.Ate(Shaft(Em(8000, 4050))));
            Assert.Equal(5260, rota.Pontos[0].X);
            Assert.InRange(rota.ComprimentoMm, 2600, 2800);
        }

        [Fact]
        public void ParedeEntreAPrumadaEAPartidaDeslocadaEhContada()
        {
            // A partida vai para o centro em x = 5350, do outro lado da parede.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("P1", CategoriaDoPrisma.Pilar, 4900, 3850, 5200, 4150, 0),
                Bloco("W1", CategoriaDoPrisma.ParedeLeve, 5290, 0, 5330, 8000, 0));
            BuscaDeRotas busca = Buscar(pavimento, Em(5260, 4050));
            Assert.True(busca.PartidaDeslocada);
            Assert.Equal(new[] { "W1" }, RotaDe(busca.Ate(Shaft(Em(8000, 4050)))).ParedesAtravessadas);
        }

        [Fact]
        public void PilarAoLadoDaPrumadaDeslocaAPartidaSemRebaixar()
        {
            // A prumada fica a 40 mm do pilar, mas o centro da célula dela, em x = 5250, fica a 90 mm: a célula é livre.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("P1", CategoriaDoPrisma.Pilar, 4900, 3850, 5160, 4150, 0));
            BuscaDeRotas busca = Buscar(pavimento, Em(5200, 4050));
            Assert.True(busca.PartidaDeslocada);
            Rota rota = RotaDe(busca.Ate(Shaft(Em(8000, 4050))));
            Assert.Equal(2865, rota.Pontos[0].Z, 3);
            Assert.Empty(rota.Vigas);
        }

        [Fact]
        public void PilarJuntoAPrumadaNaoApagaAVigaSobreEla()
        {
            // Canto entre o pilar e a viga que chega nele: a prumada fica a 40 mm do pilar e a 50 mm da viga.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("P1", CategoriaDoPrisma.Pilar, 4900, 3850, 5160, 4150, 0),
                Bloco("V1", CategoriaDoPrisma.Viga, 5160, 3850, 10000, 3990, 2800, 3150));
            BuscaDeRotas busca = Buscar(pavimento, Em(5200, 4040));
            Assert.True(busca.PartidaDeslocada);
            Rota rota = RotaDe(busca.Ate(Shaft(Em(8000, 4050))));
            Assert.Equal(2715, rota.Pontos[0].Z, 3);
            Assert.Equal(new[] { "V1" }, rota.Vigas);
        }

        // Viga a 40 mm da prumada, numa célula livre. O eixo sob ela seria o fundo menos 85, e o mínimo da célula é 2635.
        private static BuscaDeRotas BuscarJuntoAViga(double fundoDaVigaMm) => Buscar(
            PredioFicticio.Com(Bloco("V1", CategoriaDoPrisma.Viga, 3000, 0, 3160, 8000, fundoDaVigaMm, 3150)), Em(3200, 1050));

        [Fact]
        public void VigaJuntoAPrumadaQueDeixaAlturaLimitaOEixo()
        {
            BuscaDeRotas busca = BuscarJuntoAViga(2721);
            Assert.False(busca.PartidaDeslocada);
            AssertSemRota(SituacaoDaBusca.SemQueda, busca.Ate(Shaft(B)));
        }

        [Fact]
        public void VigaJuntoAPrumadaSemAlturaDeslocaAPartida()
        {
            BuscaDeRotas busca = BuscarJuntoAViga(2719);
            Assert.True(busca.PartidaDeslocada);
            Rota rota = RotaDe(busca.Ate(Shaft(B)));
            Assert.Equal(2865, rota.Pontos[0].Z, 3);
            Assert.Empty(rota.Vigas);
        }

        [Fact]
        public void PrumadaLivreNaoEhDeslocada()
        {
            BuscaDeRotas busca = Buscar(PredioFicticio.Padrao(), A);
            Assert.True(busca.TemPartida);
            Assert.False(busca.PartidaDeslocada);
        }

        [Fact]
        public void PrumadaPresaNaoTemPartida()
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("P1", CategoriaDoPrisma.Pilar, 4000, 3000, 6000, 5000, 0));
            BuscaDeRotas busca = Buscar(pavimento, Em(5000, 4000));
            Assert.False(busca.TemPartida);
            Assert.False(busca.PartidaDeslocada);
            AssertSemRota(SituacaoDaBusca.SemRota, busca.Ate(Shaft(B)));
        }

        [Theory]
        [InlineData(5300, true)] // o centro livre mais próximo fica a 450 mm da prumada, em x = 5450
        [InlineData(5400, false)] // a 550 mm
        public void PrumadaParteDeAte500mm(double faceLesteDoPilarMm, bool temPartida)
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("P1", CategoriaDoPrisma.Pilar, 4000, 3000, faceLesteDoPilarMm, 5000, 0));
            BuscaDeRotas busca = Buscar(pavimento, Em(5000, 4050));
            Assert.Equal(temPartida, busca.TemPartida);
            Assert.Equal(temPartida, busca.PartidaDeslocada);
            Assert.Equal(temPartida ? 450 : 0, busca.DaPrumadaAPartidaMm);
        }

        [Theory]
        [InlineData(100550, SituacaoDaBusca.SemQueda)] // a 99,5 m da prumada: a 1%, a queda não cabe no entreforro
        [InlineData(101550, SituacaoDaBusca.SemRota)] // a 100,5 m: fora da grade
        public void AGradeVaiAte100mDaPrumada(double xDoShaftMm, SituacaoDaBusca esperada)
        {
            var lajeEstreita = new PavimentoLido(0, 3150, new[]
            {
                Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 150000, 2000, 3000, 3150),
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 150000, 2000, 2500, 2550),
            });
            AssertSemRota(esperada, Buscar(lajeEstreita, Em(1050, 1050)).Ate(Celula(xDoShaftMm)));
        }

        [Fact]
        public void RotaDoDestinoParteDoShaft()
        {
            BuscaDeRotas busca = BuscarDoDestino(PredioFicticio.Padrao(), PredioFicticio.Retangulo(9000, 0, 10000, 8000));
            Assert.True(busca.TemPartida);
            Assert.False(busca.PartidaDeslocada);
            Rota rota = RotaDe(busca.Ate(Shaft(A)));
            Ponto primeiro = rota.Pontos[0], ultimo = rota.Pontos[rota.Pontos.Count - 1];
            Assert.InRange(primeiro.X, A.X - LadoDoShaftMm / 2, A.X + LadoDoShaftMm / 2);
            Assert.InRange(primeiro.Y, A.Y - LadoDoShaftMm / 2, A.Y + LadoDoShaftMm / 2);
            // O tubo sai da laje no centro do shaft, a 70,7 mm do centro da célula, e até ele cai 0,707 mm.
            Assert.Equal(2865 - 50 * Math.Sqrt(2) / 100, primeiro.Z, 3);
            Assert.True(ultimo.X > 9000);
            Assert.InRange(rota.ComprimentoMm, 7900, 8100);
            Assert.InRange(rota.SobraMm, 2865 - 2635 - 81, 2865 - 2635 - 79);
            for (int i = 1; i < rota.Pontos.Count; i++) Assert.True(rota.Pontos[i].Z <= rota.Pontos[i - 1].Z);
        }

        [Fact]
        public void IdaEVoltaDaoAMesmaMedida()
        {
            PavimentoLido pavimento = PredioFicticio.ComVigas((2800, 3150));
            Rota ida = RotaDe(Rotear(pavimento, A, B));
            Rota volta = RotaDe(BuscarDoDestino(pavimento, Shaft(B)).Ate(Shaft(A)));
            Assert.InRange(volta.ComprimentoMm, ida.ComprimentoMm - 300, ida.ComprimentoMm + 300);
            Assert.InRange(volta.SobraMm, ida.SobraMm - 5, ida.SobraMm + 5);
            Assert.Equal(ida.Vigas, volta.Vigas);
        }

        [Fact]
        public void IdaEVoltaRetasDaoAMesmaSobra()
        {
            // De centro a centro de célula, na mesma linha: só passos retos, sem o arredondamento da diagonal.
            PavimentoLido pavimento = PredioFicticio.ComVigas((2800, 3150));
            Rota ida = RotaDe(Buscar(pavimento, Em(1050, 1050)).Ate(Celula(7050)));
            Rota volta = RotaDe(BuscarDoDestino(pavimento, Celula(7050)).Ate(Celula(1050)));
            Assert.Equal(6000, ida.ComprimentoMm, 3);
            Assert.Equal(6000, volta.ComprimentoMm, 3);
            Assert.Equal(38, ida.SobraMm, 3); // de 2715 em x = 2850, mais 4,2 m a 1%, até 2635
            Assert.Equal(38, volta.SobraMm, 3);
        }

        // Viga 2800 até x = 5900, entre o shaft, em (1050, 2350), e o destino, em (8050, 6950). Passar sob ela é mais curto.
        private static Rota[] IdaEVoltaComViga(double inicioDaVigaMm)
        {
            PavimentoLido pavimento = PredioFicticio.Com(
                Bloco("V1", CategoriaDoPrisma.Viga, inicioDaVigaMm, 2900, 5900, 3100, 2800, 3150));
            return new[]
            {
                RotaDe(Buscar(pavimento, Em(1050, 2350)).Ate(Celula(8050, 6950))),
                RotaDe(BuscarDoDestino(pavimento, Celula(8050, 6950)).Ate(Celula(1050, 2350))),
            };
        }

        [Fact]
        public void VoltaPrefereODesvioFolgado() =>
            Assert.All(IdaEVoltaComViga(1800), rota =>
            {
                Assert.InRange(rota.ComprimentoMm, 9022 - 5, 9022 + 5);
                Assert.InRange(rota.SobraMm, 138, 142);
                Assert.Empty(rota.Vigas);
            });

        [Fact]
        public void DesvioDeMaisDe200NaoCompensa() =>
            Assert.All(IdaEVoltaComViga(1600), rota =>
            {
                Assert.InRange(rota.ComprimentoMm, 8905 - 5, 8905 + 5);
                Assert.InRange(rota.SobraMm, 14, 18);
                Assert.Equal(new[] { "V1" }, rota.Vigas);
            });

        /// <summary>Da prumada, em (1050, 1050), ao shaft, em (7050, 1050), o caminho reto passa sob a viga V1, que rebaixa o
        /// eixo, e o desvio contorna a ponta dela, em y = 5000, com 11,6 m. Os dois se juntam na única célula que a parede
        /// deixa livre, e depois dela há um forro alto de fachada a fachada.</summary>
        private static ResultadoDaBusca PelaVigaOuPeloDesvio(double fundoDaVigaMm, double topoDoForroNoDesvioMm,
            double topoDoForroAltoMm) => Buscar(PredioFicticio.Com(
                Bloco("V1", CategoriaDoPrisma.Viga, 3000, 0, 3200, 5000, fundoDaVigaMm, 3150),
                Bloco("F2", CategoriaDoPrisma.Forro, 3000, 5000, 3200, 8000, topoDoForroNoDesvioMm - 50, topoDoForroNoDesvioMm),
                Bloco("W1", CategoriaDoPrisma.ParedeEstrutural, 6000, 0, 6200, 915, 0),
                Bloco("W2", CategoriaDoPrisma.ParedeEstrutural, 6000, 1185, 6200, 8000, 0),
                Bloco("F3", CategoriaDoPrisma.Forro, 6500, 0, 6700, 8000, topoDoForroAltoMm - 50, topoDoForroAltoMm)),
                Em(1050, 1050)).Ate(Celula(7050));

        [Theory]
        [InlineData(2865, SituacaoDaBusca.ComRota)] // o desvio chega 11,9 mm mais alto
        [InlineData(2866.9468, SituacaoDaBusca.SemQueda)] // 10 mm exatos: a chegada mais longa não é guardada
        [InlineData(2867, SituacaoDaBusca.SemQueda)] // 9,9 mm
        public void ChegadaMaisLongaSoFicaComMaisDe10mmDeGanho(double fundoDaVigaMm, SituacaoDaBusca esperada)
        {
            // No shaft, o eixo do desvio estaria em 2749,9, e o do caminho reto, 127 mm abaixo do fundo da viga. Sobre o forro
            // alto, o eixo não pode descer de 2748: só o desvio cabe.
            Assert.Equal(esperada, PelaVigaOuPeloDesvio(fundoDaVigaMm, topoDoForroNoDesvioMm: 2550, topoDoForroAltoMm: 2663).Situacao);
        }

        [Fact]
        public void ChegadaMaisLongaFicaSoPelaAltura()
        {
            // O forro do desvio, com o topo em 2672, deixa 55 mm de sobra, pouco mais que os 50 a 46 mm do caminho reto junto
            // à passagem. O eixo do desvio é que chega 77 mm mais alto, e só ele cabe sobre o forro alto, que pede 2720.
            Rota rota = RotaDe(PelaVigaOuPeloDesvio(fundoDaVigaMm: 2800, topoDoForroNoDesvioMm: 2672, topoDoForroAltoMm: 2635));
            Assert.Empty(rota.Vigas);
            Assert.InRange(rota.ComprimentoMm, 11505, 11506); // 46 diagonais e 50 passos retos
            Assert.Equal(31.947, rota.SobraMm, 3); // em x = 6850, ao sair da folga do forro alto: 2751,947 − 2720
        }

        [Fact]
        public void DesviaDoForroAltoNoCaminho()
        {
            // No caminho reto, o tubo passaria a 2 mm do forro alto.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("F2", CategoriaDoPrisma.Forro, 3900, 1000, 4000, 1100, 2698, 2748));
            Rota rota = RotaDe(Buscar(pavimento, Em(1050, 1050)).Ate(Celula(7050)));
            Assert.InRange(rota.ComprimentoMm, 6166 - 5, 6166 + 5);
            Assert.InRange(rota.SobraMm, 166, 170);
        }

        [Theory]
        [InlineData(170, SituacaoDaBusca.ComRota)] // 110 do tubo e 30 de cada lado: o menor que encosta na estrutura
        [InlineData(120, SituacaoDaBusca.SemRota)] // o tubo desceria a 5 mm da parede
        public void ShaftEstreitoJuntoAEstruturaPrecisaDaFolgaDosDoisLados(double larguraMm, SituacaoDaBusca situacao)
        {
            const double espessuraMm = 200;
            for (double faceMm = 3000; faceMm < 3100; faceMm += 5)
            {
                // A parede não vai de fachada a fachada, para a prumada alcançar os dois lados dela.
                BuscaDeRotas busca = Buscar(PredioFicticio.Com(
                    Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, faceMm - espessuraMm, 2000, faceMm, 6000, 0)), A);
                Assert.Equal(situacao, busca.Ate(PredioFicticio.Retangulo(faceMm, 3800, faceMm + larguraMm, 4200)).Situacao);
                Assert.Equal(situacao, busca.Ate(PredioFicticio.Retangulo(
                    faceMm - espessuraMm - larguraMm, 3800, faceMm - espessuraMm, 4200)).Situacao);
            }
        }

        [Theory]
        [InlineData(8050)] // a borda esquerda do destino passa pelos centros das células
        [InlineData(1050)] // o espelho: a borda direita, em x = 2050
        public void CentroNaBordaDaRegiaoConta(double inicioDoDestinoMm)
        {
            BuscaDeRotas busca = BuscarDoDestino(PredioFicticio.Padrao(),
                PredioFicticio.Retangulo(inicioDoDestinoMm, 550, inicioDoDestinoMm + 1000, 1550));
            Assert.Equal(3000, RotaDe(busca.Ate(Celula(5050))).ComprimentoMm, 3);
        }

        [Fact]
        public void DestinoEstreitoTemPartida()
        {
            // Entre os centros de x = 8950 e 9050.
            BuscaDeRotas busca = BuscarDoDestino(PredioFicticio.Padrao(), PredioFicticio.Retangulo(8980, 0, 9020, 8000));
            Assert.True(busca.TemPartida);
            Assert.InRange(RotaDe(busca.Ate(Shaft(A))).ComprimentoMm, 7800, 8100);
        }

        [Fact]
        public void VigaQueRebaixaASaidaDoShaftConta()
        {
            // A viga fica atrás do shaft, a 60 mm do centro da célula dele: a rota só passa sob ela na saída.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("V1", CategoriaDoPrisma.Viga, 790, 0, 990, 8000, 2800, 3150));
            Rota rota = RotaDe(BuscarDoDestino(pavimento, Celula(7050)).Ate(Celula(1050)));
            Assert.Equal(2715, rota.Pontos[0].Z, 3);
            Assert.Equal(new[] { "V1" }, rota.Vigas);
        }

        [Fact]
        public void VoltaSemQuedaEhSemQueda() => AssertSemRota(SituacaoDaBusca.SemQueda,
            BuscarDoDestino(PredioFicticio.ComVigas((2725, 3150)), Shaft(Em(7200))).Ate(Shaft(A)));

        [Theory]
        [InlineData(850, 6450)] // sobras de 176, 175 e 174 mm, no mesmo degrau de 10 mm: vale a do centro
        [InlineData(350, 6350)] // 171, 170 e 169 mm: a do centro fica um degrau abaixo das outras
        public void NoEmpateValeACelulaMaisProximaDoCentro(double xDaPrumadaMm, double xDaChegadaMm)
        {
            // Cinco células, de x = 6250 a 6650. As três primeiras ficam a até 200 mm da mais curta.
            Rota rota = RotaDe(Buscar(PredioFicticio.Padrao(), Em(xDaPrumadaMm, 1050))
                .Ate(PredioFicticio.Retangulo(6200, 1000, 6700, 1100)));
            Assert.Equal(xDaChegadaMm, rota.Pontos[rota.Pontos.Count - 1].X);
            Assert.Equal(xDaChegadaMm - xDaPrumadaMm, rota.ComprimentoMm, 3);
        }

        [Fact]
        public void DescidaDaCurvaNegativaEhRecusada()
        {
            PavimentoLido pavimento = PredioFicticio.Padrao();
            Assert.Throws<ArgumentException>(() => new GradeDeRotas(pavimento,
                new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma), new RegiaoEmPlanta[0], new[] { A }, ExternoMm, -1));
        }

        [Theory]
        [InlineData(double.NaN, 1000)]
        [InlineData(1000, double.PositiveInfinity)]
        public void PrumadaSemCoordenadaFinitaEhRecusada(double x, double y)
        {
            GradeDeRotas grade = Grade(PredioFicticio.Padrao(), A);
            Assert.Throws<ArgumentException>(() => BuscaDeRotas.DaPrumada(grade, Em(x, y), Declividade, CancellationToken.None));
        }

        [Fact]
        public void RotaNaoMudaComAListaRecebida()
        {
            var pontos = new List<Ponto> { A, B };
            var vigas = new List<string> { "V1" };
            var paredes = new List<string> { "W1" };
            var rota = new Rota(pontos, 6000, 170, vigas, paredes);
            pontos.Clear(); vigas.Clear(); paredes.Clear();
            Assert.Equal(new[] { A, B }, rota.Pontos);
            Assert.Equal(new[] { "V1" }, rota.Vigas);
            Assert.Equal(new[] { "W1" }, rota.ParedesAtravessadas);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3150)]
        [InlineData(31500)]
        [InlineData(12345.678)]
        public void ACotaDoPavimentoNaoMudaARota(double nivelAcimaMm)
        {
            var pavimento = new PavimentoLido(nivelAcimaMm - 3150, nivelAcimaMm, new[]
            {
                Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 6000, 10500, nivelAcimaMm - 150, nivelAcimaMm),
                Bloco("V1", CategoriaDoPrisma.Viga, 0, 6300, 6000, 6500, nivelAcimaMm - 300, nivelAcimaMm),
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 6000, 10500, nivelAcimaMm - 700, nivelAcimaMm - 650),
            });
            var grade = new GradeDeRotas(pavimento, new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma),
                new RegiaoEmPlanta[0], new[] { Em(5000, 4000) }, 160, DescidaDaCurvaMm);
            var destino = new RegiaoEmPlanta(PredioFicticio.Retangulo(1500, 8000, 2000, 9000));

            Rota rota = RotaDe(BuscaDeRotas.DoDestino(grade, new[] { destino }, 2.5, CancellationToken.None)
                .Ate(PredioFicticio.Retangulo(2500, 4500, 3500, 4700)));

            Assert.Equal(3814.20, rota.ComprimentoMm, 2);
            // Abaixo da cota de cima: a viga deixa o eixo em −410, já no passo que chega a ela, em y = 6150. Até y = 8050 são 1,9 m a
            // 2,5%, e o forro pede −540.
            Assert.Equal(82.5, rota.SobraMm, 1);
        }

        [Fact]
        public void CancelamentoInterrompe()
        {
            GradeDeRotas grade = Grade(PredioFicticio.Padrao(), A);
            Assert.Throws<OperationCanceledException>(() => BuscaDeRotas.DaPrumada(grade, A, Declividade, new CancellationToken(true)));
        }
    }
}
