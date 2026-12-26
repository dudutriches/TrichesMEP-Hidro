using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A folga de 30 mm no tubo inteiro, e não só no centro das células. Tubo DN 100, com 110 mm por fora, a 1%: o eixo
    /// parte de 2865, não pode descer de 2635 e guarda 85 mm de cada obstáculo.</summary>
    public sealed class FolgaNaRotaTests
    {
        private const double ExternoMm = 110, DescidaDaCurvaMm = 80, Declividade = 1, AlcanceMm = ExternoMm / 2 + 30;

        private static Ponto Em(double x, double y = 1050) => new Ponto(x, y, 0);

        private static Prisma Bloco(string referencia, CategoriaDoPrisma categoria, double x0, double y0, double x1, double y1,
            double fundoMm = 0, double topoMm = 3000) => PredioFicticio.Bloco(referencia, categoria, x0, y0, x1, y1, fundoMm, topoMm);

        private static Ponto[] Shaft(double x, double y = 1050, double larguraMm = 100, double profundidadeMm = 100) =>
            PredioFicticio.Retangulo(x - larguraMm / 2, y - profundidadeMm / 2, x + larguraMm / 2, y + profundidadeMm / 2);

        private static GradeDeRotas Grade(PavimentoLido pavimento, Ponto prumada, params RegiaoEmPlanta[] semTubo) =>
            new GradeDeRotas(pavimento, new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma), semTubo, new[] { prumada },
                ExternoMm, DescidaDaCurvaMm);

        private static BuscaDeRotas Buscar(PavimentoLido pavimento, Ponto prumada, params RegiaoEmPlanta[] semTubo) =>
            BuscaDeRotas.DaPrumada(Grade(pavimento, prumada, semTubo), prumada, Declividade, CancellationToken.None);

        private static BuscaDeRotas BuscarDoDestino(PavimentoLido pavimento, Ponto[] destino, double declividade = Declividade) =>
            BuscaDeRotas.DoDestino(Grade(pavimento, Em(5050)), new[] { new RegiaoEmPlanta(destino) }, declividade, CancellationToken.None);

        private static Rota RotaDe(ResultadoDaBusca resultado)
        {
            Assert.Equal(SituacaoDaBusca.ComRota, resultado.Situacao);
            return resultado.Rota;
        }

        private static RegiaoEmPlanta RegiaoDe(PavimentoLido pavimento, string referencia) =>
            pavimento.Elementos.Single(e => e.Referencia == referencia).Regiao;

        private static double MenorDistanciaMm(Rota rota, RegiaoEmPlanta regiao) =>
            PredioFicticio.Eixo(rota.Pontos).Min(p => regiao.DistanciaMm(new Ponto(p.X, p.Y, 0)));

        /// <summary>A menos de 85 mm em planta do que limita a altura, o eixo fica 85 mm abaixo dele.</summary>
        private static void AssertPassaPorBaixo(Rota rota, RegiaoEmPlanta regiao, double fundoMm) =>
            Assert.All(PredioFicticio.Eixo(rota.Pontos).Where(p => regiao.DistanciaMm(new Ponto(p.X, p.Y, 0)) < AlcanceMm),
                p => Assert.True(p.Z <= fundoMm - AlcanceMm + Medida.Epsilon, $"eixo em {p.Z:0.000} mm, em ({p.X:0}; {p.Y:0})"));

        // ---- Da prumada ao primeiro centro ----

        /// <summary>A prumada desce em (5000, 1050), no meio de um corredor de 260 mm aberto em y = 1350: 130 mm do eixo a cada face,
        /// 75 do tubo. Os centros de dentro ficam a 80 mm de uma face e são bloqueados. O livre mais próximo, a 350 mm, fica do
        /// outro lado da parede leste; o da boca do corredor, em (4950, 1450), a 403 mm, com a reta a 92 mm da quina.</summary>
        private static Prisma[] Corredor(CategoriaDoPrisma categoria, double fundoMm) => new[]
        {
            Bloco("O", categoria, 4700, 0, 4870, 1350, fundoMm), Bloco("L", categoria, 5130, 0, 5230, 1350, fundoMm),
        };

        [Theory]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural, 0)]
        [InlineData(CategoriaDoPrisma.Pilar, 0)]
        [InlineData(CategoriaDoPrisma.NaoClassificado, 0)]
        [InlineData(CategoriaDoPrisma.Escada, 0)]
        [InlineData(CategoriaDoPrisma.Viga, 2700)] // sob ela, o eixo ficaria em 2615, abaixo do mínimo
        [InlineData(CategoriaDoPrisma.Laje, 2700)]
        public void PartidaNaoAtravessaOQueBloqueia(CategoriaDoPrisma categoria, double fundoMm)
        {
            PavimentoLido pavimento = PredioFicticio.Com(Corredor(categoria, fundoMm));
            Rota rota = RotaDe(Buscar(pavimento, Em(5000)).Ate(Shaft(7050)));
            Assert.True(MenorDistanciaMm(rota, RegiaoDe(pavimento, "L")) >= AlcanceMm - 0.1);
            Assert.True(MenorDistanciaMm(rota, RegiaoDe(pavimento, "O")) >= AlcanceMm - 0.1);
        }

        [Fact]
        public void PartidaNaoAtravessaAreaSemTubo()
        {
            RegiaoEmPlanta[] semTubo = Corredor(CategoriaDoPrisma.Pilar, 0).Select(p => p.Regiao).ToArray();
            Rota rota = RotaDe(Buscar(PredioFicticio.Padrao(), Em(5000), semTubo).Ate(Shaft(7050)));
            Assert.All(semTubo, area => Assert.True(MenorDistanciaMm(rota, area) >= AlcanceMm - 0.1));
        }

        [Fact]
        public void PrumadaEntreParedesDeFachadaAFachadaFicaPresa()
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("O", CategoriaDoPrisma.ParedeEstrutural, 4700, 0, 4870, 8000),
                Bloco("L", CategoriaDoPrisma.ParedeEstrutural, 5130, 0, 5230, 8000));
            BuscaDeRotas busca = Buscar(pavimento, Em(5000));
            Assert.False(busca.TemPartida);
            Assert.Equal(SituacaoDaBusca.SemRota, busca.Ate(Shaft(7050)).Situacao);
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Viga)]
        [InlineData(CategoriaDoPrisma.Laje)]
        [InlineData(CategoriaDoPrisma.Pilar)]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural)]
        [InlineData(CategoriaDoPrisma.NaoClassificado)]
        public void OQueEncostaNoTuboEDeixaAlturaRebaixaAPartida(CategoriaDoPrisma categoria)
        {
            // A 40 mm da prumada: o tubo, de 55 mm de raio, já fica sob ele.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("X1", categoria, 3000, 0, 3160, 8000, 2800, 3150));
            Rota rota = RotaDe(Buscar(pavimento, Em(3200)).Ate(Shaft(6050)));
            Assert.Equal(2800 - AlcanceMm, rota.Pontos[0].Z, 3);
            AssertPassaPorBaixo(rota, RegiaoDe(pavimento, "X1"), 2800);
        }

        [Fact]
        public void DegrauDaLajeQueEncostaNoTuboRebaixaAPartida()
        {
            // A laje rebaixada começa a 50 mm do eixo: ele parte de 2800 − 85 = 2715, e não de 2865. A 1%, chega em 2665 depois de
            // 5 m e ficaria em 2627 depois de 8,8 m, abaixo do mínimo.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 9000, 8000, 3000, 3150),
                Bloco("L2", CategoriaDoPrisma.Laje, 9000, 0, 10000, 8000, 2800, 3150));
            BuscaDeRotas busca = Buscar(pavimento, Em(8950));
            Rota rota = RotaDe(busca.Ate(Shaft(3950)));
            Assert.Equal(2715, rota.Pontos[0].Z, 3);
            Assert.Equal(2665, rota.Pontos[rota.Pontos.Count - 1].Z, 3);
            Assert.Equal(SituacaoDaBusca.SemQueda, busca.Ate(Shaft(150)).Situacao);
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Viga, 60, 2730)]
        [InlineData(CategoriaDoPrisma.Viga, 70, 2730)]
        [InlineData(CategoriaDoPrisma.Viga, 84, 2730)]
        [InlineData(CategoriaDoPrisma.Laje, 70, 2730)]
        [InlineData(CategoriaDoPrisma.Viga, 60, 2700)] // sem altura, ela bloqueia a célula da prumada
        [InlineData(CategoriaDoPrisma.Viga, 84, 2700)]
        public void PrumadaAoLadoDoQueLimitaAAlturaNaoChegaMaisPertoDele(CategoriaDoPrisma categoria, double doElementoMm, double fundoMm)
        {
            // O centro da célula da prumada, em x = 3250, fica a 50 mm dele: por ali, o tubo de 55 mm de raio entraria nele.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("X1", categoria, 3000, 0, 3200, 4000, fundoMm, 3150));
            Rota rota = RotaDe(Buscar(pavimento, Em(3200 + doElementoMm)).Ate(Shaft(6050)));
            Assert.True(MenorDistanciaMm(rota, RegiaoDe(pavimento, "X1")) >= doElementoMm - 0.2);
            Assert.Equal(2865, rota.Pontos[0].Z, 3);
        }

        [Fact]
        public void PrumadaDentroDoPilarSaiUmaVezSo()
        {
            // A 30 mm da face norte e a 100 mm das laterais: os centros livres mais próximos ficam ao norte, a 187 mm.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("P2", CategoriaDoPrisma.Pilar, 3000, 1000, 3200, 1400));
            RegiaoEmPlanta pilar = RegiaoDe(pavimento, "P2");
            Rota rota = RotaDe(Buscar(pavimento, Em(3100, 1370)).Ate(Shaft(6050)));
            List<bool> dentro = PredioFicticio.Eixo(rota.Pontos).Select(p => pilar.DistanciaMm(new Ponto(p.X, p.Y, 0)) == 0).ToList();
            Assert.Equal(1, Enumerable.Range(1, dentro.Count - 1).Count(i => dentro[i] != dentro[i - 1]));
        }

        [Fact]
        public void PrumadaDentroDaParedeSaiPelosDoisLados()
        {
            // Os centros livres mais próximos ficam a 175 mm, a leste, e a 225, a oeste. A passagem entre os dois lados só existe
            // depois de y = 6000: por ela, o shaft do outro lado ficaria a mais de 10 m.
            BuscaDeRotas busca = Buscar(PredioFicticio.Com(Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 3000, 0, 3150, 6000)), Em(3075));
            Assert.Equal(2975, RotaDe(busca.Ate(Shaft(6050))).ComprimentoMm, 3);
            Assert.Equal(2025, RotaDe(busca.Ate(Shaft(1050))).ComprimentoMm, 3);
        }

        [Theory]
        [InlineData(2550, 209.9)] // 2865 − 20,1 − 2635
        [InlineData(2755, 4.9)] // pela ponta, com 746 mm a mais, faltariam 2,6
        public void PrumadaPertoDaPontaDaParedeSaiPeloLadoDoShaft(double topoDoForroMm, double sobraMm)
        {
            // A parede acaba a 150 mm da prumada, e ali os dois lados se ligam. Os centros livres mais próximos ficam a 190 mm, a oeste, e
            // a 310, a leste. De um ao outro, pela ponta, são 983 mm.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 3000, 0, 3200, 1200),
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, topoDoForroMm - 50, topoDoForroMm));
            BuscaDeRotas busca = Buscar(pavimento, Em(3040));
            Assert.Equal(310, busca.DaPrumadaAPartidaMm, 3);
            Rota rota = RotaDe(busca.Ate(Shaft(5050)));
            Assert.Equal(2010, rota.ComprimentoMm, 3); // 310 até o centro em x = 3350 e 1,7 m dali ao shaft
            Assert.Equal(sobraMm, rota.SobraMm, 3);
        }

        [Fact]
        public void PrumadaNoFimDaParedeSaiPelaPonta()
        {
            // A 50 mm da ponta, os centros livres mais próximos ficam a 200 mm, dos dois lados e em frente. De um lado à frente, a malha
            // leva com 341 mm a mais. O shaft fica logo ali, no corredor entre a ponta e a outra parede.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 3000, 0, 3100, 1200),
                Bloco("E2", CategoriaDoPrisma.ParedeEstrutural, 2000, 1535, 4200, 1635));
            Assert.Equal(300, RotaDe(Buscar(pavimento, Em(3050, 1150)).Ate(Shaft(3050, 1450))).ComprimentoMm, 3);
        }

        /// <summary>Parede de fachada a fachada, de x = 3000 a 3150, com o eixo da prumada numa das faces, a menos ou mais o ruído
        /// da conta.</summary>
        [Theory]
        [InlineData(3149.95, 6050, 1050)]
        [InlineData(3150, 6050, 1050)]
        [InlineData(3150.05, 6050, 1050)]
        [InlineData(3000, 1050, 6050)]
        public void PrumadaComOEixoNaFaceSaiPeloLadoDela(double prumadaMm, double shaftMm, double alemDaParedeMm)
        {
            BuscaDeRotas busca = Buscar(PredioFicticio.Com(Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 3000, 0, 3150, 8000)),
                Em(prumadaMm));
            RotaDe(busca.Ate(Shaft(shaftMm)));
            Assert.Equal(SituacaoDaBusca.SemRota, busca.Ate(Shaft(alemDaParedeMm)).Situacao);
        }

        /// <summary>Entre duas faces paralelas, a reta da prumada ao centro de uma célula chegaria mais perto de uma delas: o tubo sai
        /// ao longo das faces e só vira depois da boca do nicho, a 250 mm da prumada.</summary>
        [Theory]
        [InlineData(130)] // 10 mm livres de cada lado do tubo
        [InlineData(150)]
        [InlineData(170)] // os 30 mm exatos
        [InlineData(200)] // faixa livre de 30 mm, sem nenhum centro de célula: eles ficam em y = 1050 e 1150
        [InlineData(260)]
        public void PrumadaEmNichoSaiReto(double larguraMm)
        {
            const double eixoDoNichoMm = 1100;
            double faceMm = larguraMm / 2;
            PavimentoLido pavimento = PredioFicticio.Com(
                Bloco("N", CategoriaDoPrisma.ParedeEstrutural, 2800, eixoDoNichoMm + faceMm, 3300, eixoDoNichoMm + faceMm + 300),
                Bloco("S", CategoriaDoPrisma.ParedeEstrutural, 2800, eixoDoNichoMm - faceMm - 300, 3300, eixoDoNichoMm - faceMm),
                Bloco("O", CategoriaDoPrisma.ParedeEstrutural, 2700, eixoDoNichoMm - faceMm - 300, 2900, eixoDoNichoMm + faceMm + 300));
            Rota rota = RotaDe(Buscar(pavimento, Em(3050, eixoDoNichoMm)).Ate(Shaft(6050)));
            foreach (string parede in new[] { "N", "S", "O" })
                Assert.True(MenorDistanciaMm(rota, RegiaoDe(pavimento, parede)) >= Math.Min(faceMm, AlcanceMm) - 0.2, parede);
        }

        [Fact]
        public void OForroAdianteNaoTiraOTuboDeBaixoDaViga()
        {
            // A viga encosta no tubo e deixa altura sobre o forro da prumada, mas não sobre o mais alto, que começa a 350 mm dela.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("V1", CategoriaDoPrisma.Viga, 3000, 0, 3160, 8000, 2750, 3150),
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 3550, 8000, 2500, 2550),
                Bloco("F2", CategoriaDoPrisma.Forro, 3550, 0, 10000, 8000, 2550, 2600));
            BuscaDeRotas busca = Buscar(pavimento, Em(3200));
            Rota perto = RotaDe(busca.Ate(Shaft(3350, 2050)));
            Assert.Equal(2665, perto.Pontos[0].Z, 3);
            AssertPassaPorBaixo(perto, RegiaoDe(pavimento, "V1"), 2750);
            // Sob o forro mais alto, o eixo mínimo é 2685: de 2665, o tubo não chega lá.
            Assert.Equal(SituacaoDaBusca.SemQueda, busca.Ate(Shaft(6050)).Situacao);
        }

        [Fact]
        public void PrumadaDentroDeParedeLeveSaiParaOForroMaisBaixo()
        {
            // Os forros param nas faces da parede, de 400 mm. O mais alto é o mais próximo da prumada e pede o eixo em 2885, acima
            // dos 2865 da saída. Quem vai para o outro lado não passa sobre ele.
            BuscaDeRotas busca = Buscar(PredioFicticio.Com(Bloco("W1", CategoriaDoPrisma.ParedeLeve, 3000, 0, 3400, 8000),
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 3000, 8000, 2500, 2550),
                Bloco("F2", CategoriaDoPrisma.Forro, 3400, 0, 10000, 8000, 2750, 2800)), Em(3250));
            Assert.Equal(new[] { "W1" }, RotaDe(busca.Ate(Shaft(1050))).ParedesAtravessadas);
            Assert.Equal(SituacaoDaBusca.SemQueda, busca.Ate(Shaft(6050)).Situacao);
        }

        [Fact]
        public void CelulaDaPrumadaSemQuedaNaoEscondeAoLadoAQueTem()
        {
            // O forro 8 mm mais alto começa a 95 mm da prumada e a 50 do centro da célula dela, onde pede o eixo em 2870. No centro
            // ao lado, a 55 mm, ele pode ficar em 2862: até o shaft, a 155 mm, sobra 2865 − 1,55 − 2862.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 3000, 8000, 2700, 2777),
                Bloco("F2", CategoriaDoPrisma.Forro, 3000, 0, 10000, 8000, 2700, 2785));
            Assert.Equal(1.45, RotaDe(Buscar(pavimento, Em(2905)).Ate(Shaft(2750))).SobraMm, 3);
        }

        [Fact]
        public void PartidaSemQuedaNaoTiraAChegadaQueVemPorOutraCelula()
        {
            // O ressalto do forro fica a 83,5 mm do meio da reta da prumada à célula dela, em x = 3050, e a mais de 85 mm das duas pontas.
            // Pela reta, faltam 4,45 mm para passar sobre ele. Longe dele, o tubo chega à mesma célula por 55 mm, uma diagonal e 100 mm.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 2700, 2775),
                Bloco("F2", CategoriaDoPrisma.Forro, 3026, 1133.5, 3029, 1143.5, 2700, 2784));
            Rota rota = RotaDe(Buscar(pavimento, Em(3005)).Ate(Shaft(3050)));
            Assert.Equal(296.42, rota.ComprimentoMm, 2);
            Assert.Equal(2.036, rota.SobraMm, 3); // 2865 − 2,964 − 2860
        }

        [Fact]
        public void CelulaDaPrumadaSobreOForroAltoNaoEscondeAoLadoAQueJaSaiuDele()
        {
            // O forro alto acaba em x = 1000 e segura em 2785 a célula mais próxima, de x = 1050. A viga começa em 1230 e só deixa 2675
            // na de 1150: de uma para a outra o tubo não passa, mas da prumada ele vai direto para a segunda.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 1000, 8000, 2650, 2700),
                Bloco("F2", CategoriaDoPrisma.Forro, 1000, 0, 10000, 8000, 2500, 2550),
                Bloco("V1", CategoriaDoPrisma.Viga, 1230, 0, 1430, 8000, 2760, 3150));
            Rota rota = RotaDe(Buscar(pavimento, Em(1095)).Ate(Shaft(3050)));
            Assert.Equal(1955, rota.ComprimentoMm, 2);
            Assert.Equal(20.45, rota.SobraMm, 3); // 2675 − 19,55 − 2635
        }

        [Fact]
        public void VigaInvertidaSobreAPrumadaNaoEntraNaRota()
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("V1", CategoriaDoPrisma.Viga, 900, 0, 1200, 8000, 3000, 3400));
            Rota rota = RotaDe(Buscar(pavimento, Em(1050)).Ate(Shaft(5050)));
            Assert.Equal(2865, rota.Pontos[0].Z, 3);
            Assert.Empty(rota.Vigas);
        }

        [Fact]
        public void OAvisoDePartidaSoSaiQuandoFaltaAFolgaAoTubo()
        {
            // Pilar com a face em x = 5200. A 90 mm dela, o tubo tem os 30 mm: só o centro da célula, a 50 mm, é bloqueado.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("P2", CategoriaDoPrisma.Pilar, 4900, 3850, 5200, 4150));
            Assert.False(Buscar(pavimento, Em(5290, 4050)).PartidaDeslocada);
            Assert.True(Buscar(pavimento, Em(5280, 4050)).PartidaDeslocada);
        }

        [Fact]
        public void OAvisoDePartidaMedeASaidaMaisDistante()
        {
            // De dentro da parede, o tubo sai pelos dois lados: 190 mm a oeste, até o centro em x = 2850, e 310 a leste, até 3350.
            BuscaDeRotas busca = Buscar(PredioFicticio.Com(Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 3000, 0, 3200, 8000)), Em(3040));
            RotaDe(busca.Ate(Shaft(1050)));
            RotaDe(busca.Ate(Shaft(5050)));
            Assert.True(busca.PartidaDeslocada);
            Assert.Equal(310, busca.DaPrumadaAPartidaMm, 3);
        }

        // ---- Entre os centros das células ----

        [Theory]
        [InlineData(CategoriaDoPrisma.Pilar, 0)]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural, 0)]
        [InlineData(CategoriaDoPrisma.Escada, 0)]
        [InlineData(CategoriaDoPrisma.NaoClassificado, 0)]
        [InlineData(CategoriaDoPrisma.Viga, 2700)]
        [InlineData(CategoriaDoPrisma.Forro, 2950)]
        public void AFolgaValeNoMeioDoPasso(CategoriaDoPrisma categoria, double fundoMm)
        {
            // Losango com a quina norte em (3000, 3981), a 85,2 mm dos centros em x = 2950 e 3050 da linha de y = 4050 e a 69 mm do
            // meio do passo entre eles.
            const double quinaMm = 3981;
            var losango = new Prisma("X1", categoria, new RegiaoEmPlanta(new[]
            {
                Em(3000, quinaMm - 600), Em(3300, quinaMm - 300), Em(3000, quinaMm), Em(2700, quinaMm - 300),
            }), fundoMm, 3150);
            Rota rota = RotaDe(Buscar(PredioFicticio.Com(losango, Bloco("P1", CategoriaDoPrisma.Pilar, 9000, 7000, 9300, 7300)),
                Em(1050, 4050)).Ate(Shaft(5050, 4050)));
            Assert.True(MenorDistanciaMm(rota, losango.Regiao) >= AlcanceMm - 0.1);
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Viga)]
        [InlineData(CategoriaDoPrisma.Laje)]
        [InlineData(CategoriaDoPrisma.Pilar)]
        public void DiagonalNaoCortaAQuinaDoQueLimitaAAltura(CategoriaDoPrisma categoria)
        {
            // A quina, em (2035, 1965), fica a 86,3 mm dos centros (1950, 1950) e (2050, 2050) e a 49,5 mm do meio do passo entre
            // eles: o tubo, de 55 mm de raio, entraria 5,5 mm nela.
            const double quinaMm = 2035;
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("X1", categoria, quinaMm, 1000, 2600, 4000 - quinaMm, 2730, 3150));
            Rota rota = RotaDe(Buscar(pavimento, Em(1050)).Ate(Shaft(3050, 3050)));
            AssertPassaPorBaixo(rota, RegiaoDe(pavimento, "X1"), 2730);
        }

        /// <summary>De (1050, 1050) a (3050, 3050), o tubo só passa entre as quinas de dois blocos, a 49,5 mm de cada uma, no meio do
        /// passo de (1950, 1950) a (2050, 2050). A quina vale nesse passo inteiro: a laje já rebaixa o tubo no começo dele, a onze passos
        /// do shaft, e o forro ainda o segura no fim, a dez passos da prumada. Cada um cai 1,414 mm.</summary>
        [Theory]
        [InlineData(CategoriaDoPrisma.Laje, 2800, 3150, 2612, 2.444)] // de 2715, chega em 2699,444 e não pode descer de 2697
        [InlineData(CategoriaDoPrisma.Laje, 2800, 3150, 2615, null)] // nem de 2700
        [InlineData(CategoriaDoPrisma.Forro, 2700, 2765, 2550, 0.858)] // de 2865, passa em 2850,858 sobre o que pede 2850
        [InlineData(CategoriaDoPrisma.Forro, 2700, 2766.5, 2550, null)]
        public void AQuinaLimitaOMesmoNaIdaENaVolta(CategoriaDoPrisma categoria, double fundoMm, double topoMm, double topoDoForroMm,
            double? sobraMm)
        {
            PavimentoLido pavimento = PredioFicticio.Com(
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, topoDoForroMm - 50, topoDoForroMm),
                Bloco("X1", categoria, 2035, 0, 10000, 1965, fundoMm, topoMm),
                Bloco("X2", categoria, 0, 2035, 1965, 8000, fundoMm, topoMm));
            foreach (ResultadoDaBusca resultado in new[]
            {
                Buscar(pavimento, Em(1050)).Ate(Shaft(3050, 3050)), BuscarDoDestino(pavimento, Shaft(3050, 3050)).Ate(Shaft(1050)),
            })
            {
                Assert.Equal(sobraMm == null ? SituacaoDaBusca.SemQueda : SituacaoDaBusca.ComRota, resultado.Situacao);
                if (sobraMm != null) Assert.Equal(sobraMm.Value, resultado.Rota.SobraMm, 3);
            }
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Viga, 3000)]
        [InlineData(CategoriaDoPrisma.Viga, 3030)]
        [InlineData(CategoriaDoPrisma.Viga, 3065)]
        [InlineData(CategoriaDoPrisma.Viga, 3090)]
        [InlineData(CategoriaDoPrisma.Laje, 3065)]
        [InlineData(CategoriaDoPrisma.Pilar, 3065)]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural, 3065)]
        [InlineData(CategoriaDoPrisma.NaoClassificado, 3065)]
        public void OTuboChegaRebaixadoAoQueLimitaAAltura(CategoriaDoPrisma categoria, double faceMm)
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("X1", categoria, faceMm, 0, faceMm + 200, 8000, 2760, 3150));
            foreach (Rota rota in new[]
            {
                RotaDe(Buscar(pavimento, Em(1050)).Ate(Shaft(5050))), RotaDe(BuscarDoDestino(pavimento, Shaft(5050)).Ate(Shaft(1050))),
            })
                AssertPassaPorBaixo(rota, RegiaoDe(pavimento, "X1"), 2760);
        }

        [Theory]
        [InlineData(2, 1050)]
        [InlineData(5, 1050)]
        [InlineData(2, 3550)] // em diagonal, com passos de 141 mm
        [InlineData(5, 3550)]
        public void OTuboEntraNaFolgaDaVigaJaRebaixado(double declividade, double yDoShaftMm)
        {
            // A viga não limita o centro em x = 2850, a 85 mm da face dela, mas dali em diante o tubo já está na folga: ele tem de
            // chegar a esse centro em 2760 − 85, sem deixar a queda do passo para depois.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("V1", CategoriaDoPrisma.Viga, 2935, 0, 3135, 8000, 2760, 3150),
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 2450, 2500));
            Ponto[] shaft = Shaft(3550, yDoShaftMm);
            BuscaDeRotas ida = BuscaDeRotas.DaPrumada(Grade(pavimento, Em(1050)), Em(1050), declividade, CancellationToken.None);
            foreach (Rota rota in new[]
            {
                RotaDe(ida.Ate(shaft)), RotaDe(BuscarDoDestino(pavimento, shaft, declividade).Ate(Shaft(1050))),
            })
            {
                Assert.Equal(2675, PredioFicticio.Eixo(rota.Pontos).Where(p => p.X >= 2850).Max(p => p.Z), 3);
                AssertPassaPorBaixo(rota, RegiaoDe(pavimento, "V1"), 2760);
            }
        }

        [Theory]
        [InlineData(2, 94)]
        [InlineData(5, 40)]
        public void OForroAltoContaAteOTuboSairDaFolgaDele(double declividade, double sobraMm)
        {
            // Ele pede 2735 e acaba em x = 2765. Já não limita o centro em x = 2850, a 85 mm dele, mas até ali o tubo está na folga, depois
            // de cair 1,8 m desde 2865.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("F2", CategoriaDoPrisma.Forro, 2000, 0, 2765, 8000, 2600, 2650));
            BuscaDeRotas ida = BuscaDeRotas.DaPrumada(Grade(pavimento, Em(1050)), Em(1050), declividade, CancellationToken.None);
            Assert.Equal(sobraMm, RotaDe(ida.Ate(Shaft(3550))).SobraMm, 3);
            Assert.Equal(sobraMm, RotaDe(BuscarDoDestino(pavimento, Shaft(3550), declividade).Ate(Shaft(1050))).SobraMm, 3);
        }

        /// <summary>De x = 2000 a <paramref name="fimDoForroMm"/>, um forro mais alto, que pede o eixo em 2785. Logo depois, até x = 3300,
        /// uma viga que só deixa 2675. Nenhum passo da reta fica fora da folga dos dois: para descer, o tubo tem de andar um passo ao
        /// longo deles. Ele chega a essa célula mais comprido, mais baixo e com menos sobra que a reta, mas já livre do forro
        /// alto.</summary>
        private static PavimentoLido ForroAltoAntesDaViga(double fimDoForroMm, double faceDaVigaMm, double topoDoForroMm = 2700,
            double fundoDaVigaMm = 2760) => PredioFicticio.Com(
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 2000, 8000, 2500, 2550),
                Bloco("F2", CategoriaDoPrisma.Forro, 2000, 0, fimDoForroMm, 8000, topoDoForroMm - 50, topoDoForroMm),
                Bloco("F3", CategoriaDoPrisma.Forro, fimDoForroMm, 0, 10000, 8000, 2500, 2550),
                Bloco("V1", CategoriaDoPrisma.Viga, faceDaVigaMm, 0, 3300, 8000, fundoDaVigaMm, 3150));

        [Fact]
        public void OTuboNaoDesceDoForroAltoNoPassoQueJaChegaAViga()
        {
            // Só o centro em x = 2850 fica fora da folga dos dois.
            PavimentoLido pavimento = ForroAltoAntesDaViga(fimDoForroMm: 2760, faceDaVigaMm: 3030);
            Rota ida = RotaDe(Buscar(pavimento, Em(1050)).Ate(Shaft(3550)));
            Assert.Equal(2641.42, ida.ComprimentoMm, 2); // 2,4 m, uma diagonal e o passo ao longo; a reta tem 2,5 m
            Assert.Equal(33, ida.SobraMm, 3); // de 2675 em (2850, 1050), 700 mm até 2668
            Rota volta = RotaDe(BuscarDoDestino(pavimento, Shaft(3550)).Ate(Shaft(1050)));
            Assert.Equal(2641.42, volta.ComprimentoMm, 2);
            Assert.Equal(32.586, volta.SobraMm, 3); // de 2675 em (2850, 950), uma diagonal e 600 mm até 2667,586
        }

        [Theory]
        [InlineData(2560.1, SituacaoDaBusca.ComRota)] // depois do passo ao longo da viga, o eixo pode baixar 10,1 mm a mais
        [InlineData(2560, SituacaoDaBusca.SemQueda)] // 10 mm exatos: a chegada mais longa não é guardada
        public void ChegadaMaisLongaFicaQuandoPodeBaixarMaisDe10mm(double topoDoForroMm, SituacaoDaBusca esperada)
        {
            // O forro alto pede 2645,1 ou 2645, e a viga só deixa 2644,95.
            PavimentoLido pavimento = ForroAltoAntesDaViga(fimDoForroMm: 2760, faceDaVigaMm: 3030, topoDoForroMm, fundoDaVigaMm: 2729.95);
            Assert.Equal(esperada, Buscar(pavimento, Em(1050)).Ate(Shaft(3550)).Situacao);
        }

        [Fact]
        public void NoShaftSobAVigaOForroAltoAindaContaNaChegada()
        {
            // O tubo desce no centro do shaft, em x = 3050, já sob a viga. A reta chega à célula de x = 2950 vinda de cima do forro alto, e
            // dali ao centro ele teria de descer 110 mm.
            Rota rota = RotaDe(Buscar(ForroAltoAntesDaViga(fimDoForroMm: 2860, faceDaVigaMm: 3060), Em(1050))
                .Ate(Shaft(3050, larguraMm: 300)));
            Assert.Equal(2041.42, rota.ComprimentoMm, 2); // 1,8 m, uma diagonal e o passo ao longo; a reta tem 1,9 m
            Assert.Equal(40, rota.SobraMm, 3); // 2675 − 2635, já no fim da rota
        }

        [Fact]
        public void NaSaidaDoShaftSobreOForroAltoAVigaContaNoPrimeiroPasso()
        {
            // O tubo desce em x = 1155, ainda sobre o forro alto, que o segura em 2785 até a célula de x = 1250. Dali, o passo para leste
            // já fica sob a viga, de fachada a fachada, que só deixa 2675. Antes, ele anda um passo ao longo dela.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 870, 0, 1070, 8000),
                Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 1160, 8000, 2650, 2700),
                Bloco("F2", CategoriaDoPrisma.Forro, 1160, 0, 10000, 8000, 2500, 2550),
                Bloco("V1", CategoriaDoPrisma.Viga, 1350, 0, 1550, 8000, 2760, 3150));
            Rota rota = RotaDe(BuscarDoDestino(pavimento, Shaft(5050)).Ate(Shaft(1155, larguraMm: 170)));
            Assert.Equal(3941.42, rota.ComprimentoMm, 2); // o passo ao longo, uma diagonal e 3,7 m; a reta tem 3,8 m
            Assert.Equal(1.586, rota.SobraMm, 3); // de 2675 em (1250, 950), uma diagonal e 3,7 m até 2636,586
        }

        [Theory]
        [InlineData(1050)]
        [InlineData(1010)]
        public void OTuboJaSaiDaPrumadaNaAlturaQueACelulaAoLadoPede(double prumadaMm)
        {
            // A viga, em x = 1175, não limita o centro da célula da prumada, em 1050, mas limita o seguinte, e o tubo entra nesse passo
            // já em 2715. Da prumada ao primeiro centro, ele cai o resto.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("V1", CategoriaDoPrisma.Viga, 1175, 0, 1375, 8000, 2800, 3150));
            Rota rota = RotaDe(Buscar(pavimento, Em(prumadaMm)).Ate(Shaft(5050)));
            Assert.Equal(2715 + (1050 - prumadaMm) / 100, rota.Pontos[0].Z, 3);
            AssertPassaPorBaixo(rota, RegiaoDe(pavimento, "V1"), 2800);
        }

        [Fact]
        public void DepoisDoForroAltoOTuboSoDesceForaDele()
        {
            // O forro alto acaba em x = 3900, e o tubo só pode descer 85 mm depois. A viga começa em x = 4060 e já o limita 85 mm
            // antes: não há onde descer entre os dois.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("F2", CategoriaDoPrisma.Forro, 3000, 0, 3900, 8000, 2700, 2750),
                Bloco("V1", CategoriaDoPrisma.Viga, 4060, 0, 4260, 8000, 2780, 3150));
            Assert.Equal(SituacaoDaBusca.SemQueda, Buscar(pavimento, Em(1050)).Ate(Shaft(6050)).Situacao);
            Assert.Equal(SituacaoDaBusca.SemQueda, BuscarDoDestino(pavimento, Shaft(6050)).Ate(Shaft(1050)).Situacao);
        }

        // ---- No shaft e no destino ----

        /// <summary>Shaft de 700 mm: o tubo desce no centro, em x = 7000, e a rota acaba em x = 6850.</summary>
        private static readonly Ponto[] ShaftLargo = Shaft(7000, larguraMm: 700);

        [Fact]
        public void VigaSobreOLugarDoTuboNoShaftConta()
        {
            // A viga cobre só o meio do shaft, a 100 mm da célula em que a rota acaba.
            PavimentoLido ComViga(double fundoMm) =>
                PredioFicticio.Com(Bloco("V1", CategoriaDoPrisma.Viga, 6950, 0, 7050, 8000, fundoMm, 3150));
            Rota ida = RotaDe(Buscar(ComViga(2800), Em(1050)).Ate(ShaftLargo));
            Assert.Equal(2715, ida.Pontos.Last().Z, 3);
            Assert.Equal(2715 - 2635, ida.SobraMm, 3);
            Assert.Equal(new[] { "V1" }, ida.Vigas);

            // Na volta, o tubo sai do shaft em 2715, cai 1,5 mm até a célula e 58 mm até o destino, a 5,8 m dela.
            Rota volta = RotaDe(BuscarDoDestino(ComViga(2800), Shaft(1050)).Ate(ShaftLargo));
            Assert.Equal(2713.5, volta.Pontos[0].Z, 3);
            Assert.Equal(2715 - 59.5 - 2635, volta.SobraMm, 3);
            Assert.Equal(new[] { "V1" }, volta.Vigas);

            // Com o fundo em 2700, o eixo iria a 2615, abaixo do mínimo de 2635: a viga fecha o caminho, como na malha.
            Assert.Equal(SituacaoDaBusca.SemRota, Buscar(ComViga(2700), Em(1050)).Ate(ShaftLargo).Situacao);
            Assert.Equal(SituacaoDaBusca.SemRota, BuscarDoDestino(ComViga(2700), Shaft(1050)).Ate(ShaftLargo).Situacao);
        }

        [Fact]
        public void LajeRebaixadaSobreOLugarDoTuboNoShaftConta()
        {
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 6950, 8000, 3000, 3150),
                Bloco("L2", CategoriaDoPrisma.Laje, 6950, 0, 10000, 8000, 2850, 3150));
            // Na chegada, a folga: 2850 − 85. Na saída, a curva desce 80 mm da laje que está sobre o tubo, 2850 − 135, e até a célula
            // ele cai 1,5 mm.
            Assert.Equal(2765, RotaDe(Buscar(pavimento, Em(1050)).Ate(ShaftLargo)).Pontos.Last().Z, 3);
            Assert.Equal(2713.5, RotaDe(BuscarDoDestino(pavimento, Shaft(1050)).Ate(ShaftLargo)).Pontos[0].Z, 3);
        }

        [Fact]
        public void SemLajeSobreOLugarDoTuboValeADaCelula()
        {
            // Num furo de 2,4 m, o tubo desce a 1050 mm da laje mais próxima, longe demais para valer. A célula, a 950, ainda a tem: dali
            // saem 2865, menos 3 mm do tubo até ela.
            PavimentoLido pavimento = PredioFicticio.Com(PredioFicticio.LajeComFuro(2400));
            Rota rota = RotaDe(BuscarDoDestino(pavimento, Shaft(6050, 6050)).Ate(Shaft(2150, 2050, larguraMm: 700)));
            Assert.Equal(2450, rota.Pontos[0].X, 3);
            Assert.Equal(2862, rota.Pontos[0].Z, 3);
        }

        [Theory]
        [InlineData(0, 172)] // 2865 − 58 − 2635: dentro do shaft não há forro, e o 1,5 mm que o tubo ainda cai não conta
        [InlineData(2548.5, 172)] // com a queda, o tubo passa 30 mm acima da mureta
        [InlineData(2550, 170.5)] // da altura do forro, ela conta até o fim do tubo
        public void MuretaSobOLugarDoTuboContaComAQuedaAteEle(double topoMm, double sobraMm)
        {
            PavimentoLido pavimento = topoMm == 0 ? PredioFicticio.Padrao()
                : PredioFicticio.Com(Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 6950, 0, 7050, 8000, 0, topoMm));
            Assert.Equal(sobraMm, RotaDe(Buscar(pavimento, Em(1050)).Ate(ShaftLargo)).SobraMm, 3);
        }

        [Fact]
        public void AreaSemTuboNoLugarDoTuboFechaOShaft()
        {
            var faixa = new RegiaoEmPlanta(PredioFicticio.Retangulo(6990, 0, 7010, 8000));
            Assert.Equal(SituacaoDaBusca.SemRota, Buscar(PredioFicticio.Padrao(), Em(1050), faixa).Ate(ShaftLargo).Situacao);
        }

        [Fact]
        public void TuboNoShaftComAFolgaExataTemRota()
        {
            // O gerador encosta o shaft na estrutura até o tubo guardar os 30 mm. Em prédio girado, a conta dá 85 mm com ruído.
            Ponto doShaft = Em(8050, 2050);
            Assert.All(Enumerable.Range(0, 18).Select(i => i * 5), graus =>
            {
                double c = Math.Cos(graus * Math.PI / 180), s = Math.Sin(graus * Math.PI / 180);
                Ponto Girado(double x, double y) => Em(doShaft.X + x * c - y * s, doShaft.Y + x * s + y * c);
                PavimentoLido pavimento = PredioFicticio.Com(new Prisma("E9", CategoriaDoPrisma.ParedeEstrutural, new RegiaoEmPlanta(
                    new[] { Girado(AlcanceMm, -600), Girado(285, -600), Girado(285, 600), Girado(AlcanceMm, 600) }), 0, 3000));
                RotaDe(Buscar(pavimento, Girado(-1500, 0))
                    .Ate(new[] { Girado(-105, -105), Girado(105, -105), Girado(105, 105), Girado(-105, 105) }));
            });
        }

        [Theory]
        [InlineData(90, true)]
        [InlineData(60, false)] // o tubo chegaria a 5 mm da parede
        public void ChegadaAoDestinoGuardaAFolgaDaParede(double faixaMm, bool chega)
        {
            // O destino é uma faixa ao longo da parede. O centro que cai nela é bloqueado: a rota acaba no de fora, em x = 7850.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 8000, 0, 8200, 8000));
            Assert.Equal(chega, BuscarDoDestino(pavimento, PredioFicticio.Retangulo(8000 - faixaMm, 0, 8000, 8000)).TemPartida);
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Viga, 2800, 3150, 79.6)] // de 2797, tem de baixar a 2715 e acaba em 2714,6
        [InlineData(CategoriaDoPrisma.Laje, 2800, 3150, 79.6)]
        [InlineData(CategoriaDoPrisma.Forro, 2650, 2700, 11.6)] // de 2797, acaba em 2796,6 e não pode descer de 2785
        public void OQueLimitaAAlturaNaBordaDoDestinoConta(CategoriaDoPrisma categoria, double fundoMm, double topoMm, double sobraMm)
        {
            // O destino, de 30 mm, fica entre dois centros. A rota acaba em x = 7850, a 6,8 m do shaft e a 90 mm do elemento, e o tubo
            // segue até x = 7890, a 50 mm dele. São mais 40 mm, 0,4 de queda, ainda sobre o forro.
            PavimentoLido pavimento = PredioFicticio.Com(Bloco("X1", categoria, 7940, 0, 10000, 8000, fundoMm, topoMm));
            Rota rota = RotaDe(BuscarDoDestino(pavimento, PredioFicticio.Retangulo(7890, 1000, 7920, 1100)).Ate(Shaft(1050)));
            Assert.Equal(6800, rota.ComprimentoMm, 3);
            Assert.Equal(sobraMm, rota.SobraMm, 3);
        }
    }
}
