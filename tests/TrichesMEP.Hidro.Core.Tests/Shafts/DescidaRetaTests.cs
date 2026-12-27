using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O que para a prumada em cada pavimento e o que só avisa. O shaft tem 750 × 120 mm e fica no canto nordeste do
    /// banheiro da torre, de 1000 a 1750 em X e de 2430 a 2550 em Y. O tubo tem 101,6 mm por fora.</summary>
    public sealed class DescidaRetaTests
    {
        private static readonly PredioEmTorre Torre = Padrao();
        private static readonly Ponto CentroDoShaft = new Ponto(1375, 2490, 0);

        // GiradoDaOMesmo e OrdemDaLeituraNaoMuda trocam os dois e repetem os outros testes.
        private Func<Ponto, Ponto> _mover = ponto => ponto;
        private Func<PredioEmTorre, PredioEmTorre> _ler = predio => predio;

        private static TuboDaDescida Tubo(RedeDaPrumada rede, double x) => new TuboDaDescida(rede, 100, 101.6, new Ponto(x, 2490, 0));

        private static readonly TuboDaDescida[] ComVentilacao = { Tubo(RedeDaPrumada.Esgoto, 1100), Tubo(RedeDaPrumada.Ventilacao, 1400) };

        /// <summary>Um tubo de esgoto com o centro neste X.</summary>
        private DescidaReta Conferir(PredioEmTorre predio, double x = 1100, string ate = Terreo, bool noSolo = false) =>
            Conferir(predio, new[] { Tubo(RedeDaPrumada.Esgoto, x) }, ate, noSolo);

        private DescidaReta Conferir(PredioEmTorre predio, TuboDaDescida[] tubos, string ate = Terreo, bool noSolo = false)
        {
            Ponto centro = _mover(CentroDoShaft), aoLado = _mover(new Ponto(CentroDoShaft.X + 1000, CentroDoShaft.Y, 0));
            var shaft = new LocalDeShaft(centro, new Ponto(aoLado.X - centro.X, aoLado.Y - centro.Y, 0), new DimensoesDoShaft(750, 120),
                null, -1, doUsuario: false);
            return DescidaReta.Conferir(shaft,
                tubos.Select(t => new TuboDaDescida(t.Rede, t.DnMm, t.ExternoMm, _mover(t.Centro))).ToList(),
                _ler(predio.Movido(_mover)).Caminho(ate, noSolo));
        }

        // Tudo aqui é posto sob o tubo de X = 1100 ou a uma distância dele, com as cotas a partir do nível do pavimento.
        private static Prisma Estrutura(CategoriaDoPrisma categoria, double ateX, double fundoMm, double topoMm, int id = 7) =>
            Elemento(categoria, id, 700, 2000, ateX, 2700, fundoMm, topoMm);

        private static Prisma VigaDoPiso(double ateX) => Estrutura(CategoriaDoPrisma.Viga, ateX, -600, 0);

        /// <summary>Parede atravessada no shaft, até a de trás.</summary>
        private static Prisma Parede(double x0, double x1, int id = 40) =>
            Elemento(CategoriaDoPrisma.ParedeLeve, id, x0, 1000, x1, 2550, 0, 2850);

        /// <summary>Vão na parede de trás do shaft.</summary>
        private static Prisma Vao(double x0, double x1, double fundoMm = 0) =>
            Elemento(CategoriaDoPrisma.PortaOuJanela, 30, x0, 2550, x1, 2700, fundoMm, 2100);

        private static PecaLida SobOTubo(TipoDePeca tipo) => Peca(tipo, 1000, 2100, 1300, 2540);
        private static readonly RegiaoEmPlanta AreaSobOTubo = Regiao(1000, 2100, 1300, 2540);

        /// <summary>O piso que pode não ser laje, no lugar da laje.</summary>
        private static Prisma Suposta() => Elemento(CategoriaDoPrisma.LajeSuposta, 1, 0, 0, 10000, 8000, -150, 0);

        private static void AssertPara(DescidaReta descida, string pavimento, int vencidos, MotivoDaDescida motivo, string peca)
        {
            Assert.Equal(SituacaoDaDescida.Para, descida.Situacao);
            Assert.False(descida.ChegaAoFim);
            Assert.Equal((pavimento, vencidos), (descida.Pavimento, descida.Vencidos));
            AssertObstaculo(descida, motivo, peca, pavimento);
        }

        private static void AssertNaoDesce(DescidaReta descida, string peca)
        {
            Assert.Equal(SituacaoDaDescida.NaoDesce, descida.Situacao);
            Assert.False(descida.ChegaAoFim);
            Assert.Equal(0, descida.Vencidos);
            Assert.Null(descida.Pavimento);
            Assert.Empty(descida.Avisos);
            AssertObstaculo(descida, MotivoDaDescida.Estrutura, peca, Tipo3);
        }

        private static void AssertObstaculo(DescidaReta descida, MotivoDaDescida motivo, string peca, string pavimento)
        {
            ObstaculoDaDescida obstaculo = descida.Obstaculo;
            Assert.Equal((motivo, peca, pavimento), (obstaculo.Motivo, obstaculo.Peca, obstaculo.Pavimento));
            Assert.Null(obstaculo.MedidaMm);
        }

        private static void AssertNaoConferida(DescidaReta descida, string pavimento, int vencidos)
        {
            Assert.Equal(SituacaoDaDescida.NaoConferida, descida.Situacao);
            Assert.False(descida.ChegaAoFim);
            Assert.Equal((pavimento, vencidos), (descida.Pavimento, descida.Vencidos));
            Assert.Null(descida.Obstaculo);
        }

        private static void AssertChega(DescidaReta descida, params string[] avisos)
        {
            Assert.Equal(SituacaoDaDescida.ChegaAoFim, descida.Situacao);
            Assert.True(descida.ChegaAoFim);
            Assert.Equal(descida.Caminho.Pavimentos.Count + 1, descida.Vencidos);
            Assert.Null(descida.Pavimento);
            Assert.Null(descida.Obstaculo);
            AssertAvisos(descida, avisos);
        }

        /// <param name="avisos">Cada um com o motivo, a peça, a medida e o pavimento: "PoucaFolga, viga 7 (EST), 28.2, Térreo".</param>
        private static void AssertAvisos(DescidaReta descida, params string[] avisos) =>
            Assert.Equal(avisos, descida.Avisos.Select(a => string.Join(", ", new[]
            {
                a.Motivo.ToString(), a.Peca, a.MedidaMm?.ToString("0.0", CultureInfo.InvariantCulture), a.Pavimento,
            }.Where(parte => parte != null))));

        [Fact]
        public void SemNadaNoCaminhoChegaAoFim()
        {
            DescidaReta descida = Conferir(Torre);
            AssertChega(descida);
            Assert.Equal(4, descida.Vencidos);
        }

        [Fact]
        public void PortaNaFrentePara()
        {
            AssertPara(Conferir(Torre.Com(Terreo, Vao(1140, 1740)), 1150), Terreo, 3, MotivoDaDescida.Porta, "porta 30 (ARQ)");
        }

        [Fact]
        public void DaPontaDoVaoSaemSeisCentimetros()
        {
            AssertChega(Conferir(Torre.Com(Terreo, Vao(1140, 1740)), 1130));
        }

        [Fact]
        public void VaoEstreitoRecuaUmTerco()
        {
            PredioEmTorre predio = Torre.Com(Terreo, Vao(1140, 1300));
            AssertPara(Conferir(predio, 1136), Terreo, 3, MotivoDaDescida.Porta, "porta 30 (ARQ)");
            AssertChega(Conferir(predio, 1132));
        }

        [Fact]
        public void VaoComFundoADezCentimetrosEJanela()
        {
            AssertPara(Conferir(Torre.Com(Terreo, Vao(1000, 1740, fundoMm: 100))), Terreo, 3, MotivoDaDescida.Janela, "janela 30 (ARQ)");
            AssertPara(Conferir(Torre.Com(Terreo, Vao(1000, 1740, fundoMm: 99))), Terreo, 3, MotivoDaDescida.Porta, "porta 30 (ARQ)");
        }

        [Fact]
        public void VaoQuadradoNaoTrocaDeFrente()
        {
            // 150 mm de largura na parede de 150: com os lados iguais, a frente é a do primeiro, e o ruído do giro não o troca
            PredioEmTorre predio = Torre.Com(Terreo, Vao(1250, 1400));
            AssertChega(Conferir(predio));
            AssertPara(Conferir(predio, 1300), Terreo, 3, MotivoDaDescida.Porta, "porta 30 (ARQ)");
        }

        [Fact]
        public void VagaEscadaEAreaParam()
        {
            AssertPara(Conferir(Torre.ComVaga(Terreo, AreaSobOTubo)), Terreo, 3, MotivoDaDescida.Vaga, null);
            AssertPara(Conferir(Torre.Com(Terreo, Elemento(CategoriaDoPrisma.Escada, 5, 1000, 2100, 1300, 2540, 0, 2000))),
                Terreo, 3, MotivoDaDescida.Escada, "escada 5 (ARQ)");
            AssertPara(Conferir(Torre.ComAreaSemShaft(Terreo, AreaSobOTubo)), Terreo, 3, MotivoDaDescida.AreaMarcada, null);
            // a área sem tubo vale em todos os pavimentos do caminho
            AssertPara(Conferir(Torre.ComAreaSemTubo(AreaSobOTubo)), Tipo2, 1, MotivoDaDescida.AreaMarcada, null);
        }

        [Fact]
        public void OTuboEntraComNoveMilimetrosDeMargem()
        {
            // do centro à borda, 50,8 + 9 = 59,8 mm
            AssertPara(Conferir(Torre.ComVaga(Terreo, Regiao(700, 2000, 1041, 2540))), Terreo, 3, MotivoDaDescida.Vaga, null);
            AssertChega(Conferir(Torre.ComVaga(Terreo, Regiao(700, 2000, 1040, 2540))));
        }

        [Fact]
        public void OCantoDoQuadradoTambemConta()
        {
            // a vaga só pega 0,8 mm do canto do quadrado do tubo, que vai até (1040,2; 2430,2)
            AssertPara(Conferir(Torre.ComVaga(Terreo, Regiao(1000, 2400, 1041, 2431))), Terreo, 3, MotivoDaDescida.Vaga, null);
        }

        [Fact]
        public void LoucaPara()
        {
            foreach (var (tipo, peca) in new[]
            {
                (TipoDePeca.Bacia, "bacia 88 (ARQ)"), (TipoDePeca.Pia, "pia 88 (ARQ)"), (TipoDePeca.Tanque, "tanque 88 (ARQ)"),
                (TipoDePeca.Lavatorio, "lavatório 88 (ARQ)"), (TipoDePeca.Banheira, "banheira 88 (ARQ)"),
            })
                AssertPara(Conferir(Torre.Com(Terreo, SobOTubo(tipo))), Terreo, 3, MotivoDaDescida.Louca, peca);
        }

        [Fact]
        public void LavadoraEChuveiroNaoParam()
        {
            AssertChega(Conferir(Torre.Com(Terreo, SobOTubo(TipoDePeca.Lavadora))));
            AssertChega(Conferir(Torre.Com(Terreo, SobOTubo(TipoDePeca.Chuveiro))));
        }

        [Fact]
        public void BancadaEVidroSoAvisam()
        {
            // o vidro de 10 mm, ao longo do shaft, com a face a esta distância do centro do tubo
            PecaLida Vidro(double daFaceMm, double x0 = 1000) => Peca(TipoDePeca.Box, x0, 2480 - daFaceMm, 1700, 2490 - daFaceMm);
            AssertChega(Conferir(Torre.Com(Terreo, SobOTubo(TipoDePeca.Bancada))), "Bancada, bancada 88 (ARQ), Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, Vidro(659))), "VidroDeBox, vidro de box 88 (ARQ), Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, Vidro(661))));
            // no corpo dele também, e a frente vai até as pontas, sem o recuo do vão
            AssertChega(Conferir(Torre.Com(Terreo, Vidro(-5))), "VidroDeBox, vidro de box 88 (ARQ), Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, Vidro(400, x0: 1155))), "VidroDeBox, vidro de box 88 (ARQ), Térreo");
        }

        [Fact]
        public void EstruturaPara()
        {
            const double face = 1051;
            foreach (var (elemento, peca) in new[]
            {
                (Estrutura(CategoriaDoPrisma.Pilar, face, 0, 2850), "pilar 7 (EST)"),
                (Estrutura(CategoriaDoPrisma.ParedeEstrutural, face, 0, 2850), "parede estrutural 7 (EST)"),
                (Estrutura(CategoriaDoPrisma.NaoClassificado, face, 0, 2850), "elemento 7 (EST)"),
                (VigaDoPiso(face), "viga 7 (EST)"),
                (Estrutura(CategoriaDoPrisma.Viga, face, 1000, 1300), "viga 7 (EST)"),
                // junto ao teto: o capitel e a viga baixa
                (Estrutura(CategoriaDoPrisma.NaoClassificado, face, 2510, 2850), "elemento 7 (EST)"),
                (Estrutura(CategoriaDoPrisma.Viga, face, 2000, 2400), "viga 7 (EST)"),
            })
                AssertPara(Conferir(Torre.Com(Terreo, elemento)), Terreo, 3, MotivoDaDescida.Estrutura, peca);
        }

        [Fact]
        public void ElementoSemReferenciaSaiSemNome()
        {
            foreach (string referencia in new[] { null, "" })
            {
                var parede = new Prisma(referencia, CategoriaDoPrisma.ParedeEstrutural, Regiao(700, 2000, 1300, 2700), 0, 2850);
                AssertPara(Conferir(Torre.Com(Terreo, parede)), Terreo, 3, MotivoDaDescida.Estrutura, referencia);
                var bacia = new PecaLida(TipoDePeca.Bacia, Regiao(1000, 2100, 1300, 2540), 0, 800, referencia);
                AssertPara(Conferir(Torre.Com(Terreo, bacia)), Terreo, 3, MotivoDaDescida.Louca, referencia);
            }
        }

        [Fact]
        public void VigaDaLajeDeCimaAvisaUmaVez()
        {
            // para o Térreo, ela é do teto
            AssertChega(Conferir(Torre.Com(Primeiro, VigaDoPiso(1040))), "PoucaFolga, viga 7 (EST), 9.2, Primeiro");
        }

        [Fact]
        public void EncostarNaoEChoque()
        {
            AssertChega(Conferir(Torre.Com(Terreo, VigaDoPiso(1050))), "PoucaFolga, viga 7 (EST), 0.0, Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, VigaDoPiso(1021))), "PoucaFolga, viga 7 (EST), 28.2, Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, VigaDoPiso(1019))));
        }

        [Fact]
        public void NoLimiteExatoOTuboPassa()
        {
            // 1 mm dentro da viga, 30 mm de folga até ela e 20 mm dentro da parede
            AssertChega(Conferir(Torre.Com(Terreo, VigaDoPiso(1050.2))), "PoucaFolga, viga 7 (EST), 0.0, Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, VigaDoPiso(1019.2))));
            AssertChega(Conferir(Torre.Com(Terreo, Parede(969.2, 1069.2))));
            AssertChega(Conferir(Torre.Com(Terreo, Parede(969.4, 1069.4))), "DentroDaParede, parede 40 (ARQ), 20.2, Térreo");
            // 60 mm da ponta do vão: a frente começa em 1200, e a borda do quadrado fica 0,2 mm depois e 0,2 mm antes
            AssertPara(Conferir(Torre.Com(Terreo, Vao(1140, 1740)), 1140.4), Terreo, 3, MotivoDaDescida.Porta, "porta 30 (ARQ)");
            AssertChega(Conferir(Torre.Com(Terreo, Vao(1140, 1740)), 1140));
        }

        [Fact]
        public void DentroDoFuroAMedidaVaiAteABordaDele()
        {
            // o tubo no meio de um furo de 160 × 160
            Prisma ComFuro(double deslocadoMm) => new Prisma("Elemento 7 (EST)", CategoriaDoPrisma.NaoClassificado, new RegiaoEmPlanta(
                PredioFicticio.Retangulo(700, 2000, 1500, 2900),
                new[] { PredioFicticio.Retangulo(1020 + deslocadoMm, 2410, 1180 + deslocadoMm, 2570) }), 0, 2850);
            AssertChega(Conferir(Torre.Com(Terreo, ComFuro(0))), "PoucaFolga, elemento 7 (EST), 29.2, Térreo");
            AssertPara(Conferir(Torre.Com(Terreo, ComFuro(40))), Terreo, 3, MotivoDaDescida.Estrutura, "elemento 7 (EST)");
        }

        [Fact]
        public void VigaDaLajeDoAnalisado()
        {
            AssertNaoDesce(Conferir(Torre.Com(Tipo3, VigaDoPiso(1300))), "viga 7 (EST)");
        }

        [Fact]
        public void DoAnalisadoSoAEstruturaConta()
        {
            foreach (var (elemento, peca) in new[]
            {
                (Estrutura(CategoriaDoPrisma.Pilar, 1300, 0, 2850), "pilar 7 (EST)"),
                (Estrutura(CategoriaDoPrisma.ParedeEstrutural, 1300, 0, 2850), "parede estrutural 7 (EST)"),
                (Estrutura(CategoriaDoPrisma.NaoClassificado, 1300, 0, 2850), "elemento 7 (EST)"),
                (Estrutura(CategoriaDoPrisma.Viga, 1300, 1000, 1300), "viga 7 (EST)"),
            })
                AssertNaoDesce(Conferir(Torre.Com(Tipo3, elemento)), peca);
            // o resto é de quem escolhe o lugar, e a viga do teto não está no caminho
            AssertChega(Conferir(Torre.So(Tipo3, Vao(1000, 1740), Estrutura(CategoriaDoPrisma.Viga, 1300, 2300, 2850),
                    Elemento(CategoriaDoPrisma.Escada, 5, 1000, 2100, 1300, 2540, 0, 2000))
                .Com(Tipo3, SobOTubo(TipoDePeca.Bacia)).ComVaga(Tipo3, AreaSobOTubo).ComAreaSemShaft(Tipo3, AreaSobOTubo)));
        }

        [Fact]
        public void VigaDaLajeDePisoParaNoTetoDoMesmoPavimento()
        {
            AssertPara(Conferir(Torre.Com(Primeiro, VigaDoPiso(1300))), Primeiro, 2, MotivoDaDescida.Estrutura, "viga 7 (EST)");
        }

        [Fact]
        public void ParedeComumSoAvisa()
        {
            AssertChega(Conferir(Torre.Com(Terreo, Parede(969, 1069))));
            AssertChega(Conferir(Torre.Com(Terreo, Parede(971, 1071))), "DentroDaParede, parede 40 (ARQ), 21.8, Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, Parede(1000, 1200))), "DentroDaParede, parede 40 (ARQ), 101.6, Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, Parede(1070, 1130)))); // a de 60 mm é fechamento de shaft
        }

        [Fact]
        public void OBlocoDoProprioShaftNaoAvisa()
        {
            // o retângulo do shaft, crescido 50 mm, vai de 950 a 1800 em X
            Prisma Bloco(double x0) => Elemento(CategoriaDoPrisma.ParedeLeve, 40, x0, 2380, 1800, 2600, 0, 2850);
            AssertChega(Conferir(Torre.Com(Terreo, Bloco(950))));
            AssertChega(Conferir(Torre.Com(Terreo, Bloco(949))), "DentroDaParede, parede 40 (ARQ), 101.6, Térreo");
        }

        [Fact]
        public void LongeDaParedePara()
        {
            Prisma AoLongo(double y0, double espessuraMm, double topoMm = 2850,
                CategoriaDoPrisma categoria = CategoriaDoPrisma.ParedeLeve) =>
                Elemento(categoria, 12, 0, y0, 1900, y0 + espessuraMm, 0, topoMm);
            AssertChega(Conferir(Torre.So(Terreo, Laje(), AoLongo(2650, 150))));
            AssertPara(Conferir(Torre.So(Terreo, Laje(), AoLongo(2651, 150))), Terreo, 3, MotivoDaDescida.LongeDaParede, null);
            AssertPara(Conferir(Torre.So(Terreo, Laje(), AoLongo(2550, 150, topoMm: 1100))), Terreo, 3,
                MotivoDaDescida.LongeDaParede, null);
            AssertPara(Conferir(Torre.So(Terreo, Laje(), AoLongo(2550, 60))), Terreo, 3, MotivoDaDescida.LongeDaParede, null);
            // o pilar também segura a prumada
            AssertChega(Conferir(Torre.So(Terreo, Laje(), AoLongo(2650, 150, categoria: CategoriaDoPrisma.Pilar),
                Elemento(CategoriaDoPrisma.ParedeLeve, 13, 0, 0, 150, 1000, 0, 2850))));
        }

        [Fact]
        public void ForaDaLajeSoAvisa()
        {
            Prisma LajeDe(double x0, double y0, double x1, double y1) => Elemento(CategoriaDoPrisma.Laje, 1, x0, y0, x1, y1, -150, 0);
            AssertChega(Conferir(Torre.Com(Terreo, LajeDe(0, 0, 10000, 2400))), "ForaDaLaje, Térreo");
            // a faixa de menos de 50 mm junto à borda conta como laje, de qualquer lado do shaft, medido 1 mm para dentro
            Prisma[] AcabandoA(double mm) => new[]
            {
                LajeDe(1000 + mm, 0, 10000, 8000), LajeDe(0, 2430 + mm, 10000, 8000), LajeDe(0, 0, 1750 - mm, 8000),
                LajeDe(0, 0, 10000, 2550 - mm),
            };
            foreach (Prisma laje in AcabandoA(50)) AssertChega(Conferir(Torre.Com(Terreo, laje)));
            foreach (Prisma laje in AcabandoA(51)) AssertChega(Conferir(Torre.Com(Terreo, laje)), "ForaDaLaje, Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, Laje(PredioFicticio.Retangulo(900, 2300, 1800, 2700)))));
            // sem laje lida não há borda, mesmo com o piso acabado longe do shaft
            Prisma pisoAcabado = Elemento(CategoriaDoPrisma.Piso, 3, 5000, 5000, 6000, 6000, -50, 0);
            AssertChega(Conferir(Torre.So(Terreo, Banheiro()).Com(Terreo, pisoAcabado)), "EstruturaNaoLida, Térreo");
        }

        [Fact]
        public void PavimentoNaoLidoAntesDaParada()
        {
            AssertNaoConferida(Conferir(Torre.So(Primeiro, Laje()).Com(Terreo, Vao(1140, 1740)), 1150), Primeiro, 2);
            AssertNaoConferida(Conferir(Torre.So(Tipo2, Laje())), Tipo2, 1);
        }

        [Fact]
        public void PavimentoNaoLidoDepoisDaParada()
        {
            AssertPara(Conferir(Torre.Com(Primeiro, Vao(1140, 1740)).So(Terreo, Laje()), 1150), Primeiro, 2, MotivoDaDescida.Porta,
                "porta 30 (ARQ)");
        }

        [Fact]
        public void EstruturaParaNoPavimentoNaoLido()
        {
            AssertPara(Conferir(Torre.So(Primeiro, Laje(), VigaDoPiso(1300))), Primeiro, 2, MotivoDaDescida.Estrutura, "viga 7 (EST)");
        }

        [Fact]
        public void NoPavimentoNaoLidoValeOQueFoiLido()
        {
            PredioEmTorre soComLaje = Torre.So(Primeiro, Laje());
            AssertPara(Conferir(soComLaje.ComVaga(Primeiro, AreaSobOTubo)), Primeiro, 2, MotivoDaDescida.Vaga, null);
            AssertPara(Conferir(soComLaje.ComAreaSemShaft(Primeiro, AreaSobOTubo)), Primeiro, 2, MotivoDaDescida.AreaMarcada, null);
            AssertPara(Conferir(soComLaje.Com(Primeiro, Elemento(CategoriaDoPrisma.Escada, 5, 1000, 2100, 1300, 2540, 0, 2000))),
                Primeiro, 2, MotivoDaDescida.Escada, "escada 5 (ARQ)");
            // a louça é da arquitetura, e o que ele avisaria não conta: a prumada não o venceu
            DescidaReta descida = Conferir(soComLaje.Com(Primeiro, SobOTubo(TipoDePeca.Bacia)).Com(Primeiro, VigaDoPiso(1040))
                .Com(Tipo2, SobOTubo(TipoDePeca.Bancada)));
            AssertNaoConferida(descida, Primeiro, 2);
            AssertAvisos(descida, "Bancada, bancada 88 (ARQ), Tipo 2");
        }

        [Fact]
        public void EstruturaNaoLidaAvisaQuemChega()
        {
            AssertChega(Conferir(Torre.Com(Primeiro, Suposta()).Com(Terreo, Suposta())),
                "EstruturaNaoLida, Primeiro", "EstruturaNaoLida, Térreo");
            PredioEmTorre semEstrutura = Torre.Com(Tipo3, Suposta()).Com(Tipo2, Suposta()).Com(Primeiro, Suposta()).Com(Terreo, Suposta());
            AssertChega(Conferir(semEstrutura), "EstruturaNaoLida, Tipo 2", "EstruturaNaoLida, Primeiro", "EstruturaNaoLida, Térreo");
            DescidaReta quePara = Conferir(semEstrutura.Com(Terreo, Vao(1000, 1740)));
            AssertPara(quePara, Terreo, 3, MotivoDaDescida.Porta, "porta 30 (ARQ)");
            Assert.Empty(quePara.Avisos);
        }

        [Fact]
        public void BastaUmaPecaDaEstruturaParaElaContarComoLida()
        {
            Prisma Longe(CategoriaDoPrisma categoria, double fundoMm, double topoMm) =>
                Elemento(categoria, 7, 5000, 5000, 6000, 5200, fundoMm, topoMm);
            PredioEmTorre Com(Prisma longe) => Torre.Com(Terreo, Suposta(), longe);
            AssertChega(Conferir(Com(Longe(CategoriaDoPrisma.Viga, -600, 0))));
            AssertChega(Conferir(Com(Longe(CategoriaDoPrisma.Viga, 1000, 1300))));
            AssertChega(Conferir(Com(Longe(CategoriaDoPrisma.ParedeEstrutural, 0, 2850))));
            // o pilar a arquitetura também traz, e a viga do teto é do pavimento de cima
            AssertChega(Conferir(Com(Longe(CategoriaDoPrisma.Pilar, 0, 2850))), "EstruturaNaoLida, Térreo");
            AssertChega(Conferir(Com(Longe(CategoriaDoPrisma.Viga, 2400, 3000))), "EstruturaNaoLida, Térreo");
        }

        [Fact]
        public void SaidaNoSoloSoAvisaDaBaldrame()
        {
            DescidaReta Ate(Prisma viga) => Conferir(Torre.Com(Subsolo, viga), ate: Subsolo, noSolo: true);
            AssertChega(Ate(VigaDoPiso(1080)), "VigaNoSolo, viga 7 (EST), 30.8, Subsolo");
            AssertChega(Ate(VigaDoPiso(1040)), "PoucaFolga, viga 7 (EST), 9.2, Subsolo");
            AssertPara(Ate(Estrutura(CategoriaDoPrisma.Viga, 1300, 1000, 1300)), Subsolo, 4, MotivoDaDescida.Estrutura, "viga 7 (EST)");
            // a do pavimento de cima não é baldrame
            AssertPara(Conferir(Torre.Com(Terreo, VigaDoPiso(1080)), ate: Subsolo, noSolo: true), Terreo, 3, MotivoDaDescida.Estrutura,
                "viga 7 (EST)");
        }

        [Fact]
        public void CasaTerreaSoAvisaDaBaldrame()
        {
            DescidaReta descida = Conferir(Torre.Com(Tipo3, VigaDoPiso(1300)), ate: Tipo3, noSolo: true);
            AssertChega(descida, "VigaNoSolo, viga 7 (EST), 101.6, Tipo 3");
            Assert.Equal(1, descida.Vencidos);
            AssertNaoDesce(Conferir(Torre.Com(Tipo3, Estrutura(CategoriaDoPrisma.Pilar, 1300, 0, 2850)), ate: Tipo3, noSolo: true),
                "pilar 7 (EST)");
        }

        [Fact]
        public void SaidaLogoAbaixoSoConfereALaje()
        {
            DescidaReta descida = Conferir(Torre.Com(Terreo, Vao(1000, 1740)), ate: Tipo3);
            AssertChega(descida);
            Assert.Equal(1, descida.Vencidos);
        }

        /// <summary>Peça a leste do shaft, a esta distância dele.</summary>
        private static PecaLida ALeste(TipoDePeca tipo, double doShaftMm) => Peca(tipo, 1750 + doShaftMm, 2400, 2350 + doShaftMm, 2800);

        /// <summary>Pilar sob o tubo de ventilação, a 149 mm do de esgoto.</summary>
        private static Prisma PilarSobAVentilacao() => Elemento(CategoriaDoPrisma.Pilar, 7, 1300, 2300, 1500, 2540, 0, 2850);

        [Fact]
        public void VentilacaoVaiAteOAparelhoMaisBaixo()
        {
            PredioEmTorre predio = Torre.Com(Tipo2, ALeste(TipoDePeca.Bacia, 3000)).Com(Primeiro, ALeste(TipoDePeca.Bacia, 3000));
            DescidaReta descida = Conferir(predio.Com(Terreo, PilarSobAVentilacao()), ComVentilacao);
            AssertChega(descida);
            Assert.Equal(2, descida.VentilacaoAte);
            Assert.Equal(new[] { RedeDaPrumada.Esgoto, RedeDaPrumada.Ventilacao }, descida.Tubos.Select(t => t.Rede));
            // no pavimento do aparelho, com a laje dele, ela ainda conta
            AssertPara(Conferir(predio.Com(Primeiro, PilarSobAVentilacao()), ComVentilacao), Primeiro, 2, MotivoDaDescida.Estrutura,
                "pilar 7 (EST)");
        }

        [Fact]
        public void VentilacaoSemAparelhoFicaForaDaConta()
        {
            DescidaReta descida = Conferir(Torre.Com(Primeiro, ALeste(TipoDePeca.Bacia, 3001)).Com(Tipo3, PilarSobAVentilacao()),
                ComVentilacao);
            AssertChega(descida);
            Assert.Equal(0, descida.VentilacaoAte);
            Assert.Equal(RedeDaPrumada.Esgoto, Assert.Single(descida.Tubos).Rede);
        }

        [Fact]
        public void TodoAparelhoPuxaAVentilacao()
        {
            foreach (TipoDePeca tipo in Enum.GetValues(typeof(TipoDePeca)).Cast<TipoDePeca>().Where(t => t != TipoDePeca.Nenhuma))
            {
                bool puxa = tipo != TipoDePeca.Bancada && tipo != TipoDePeca.Box && tipo != TipoDePeca.Armario;
                Assert.Equal(puxa ? 3 : 0, Conferir(Torre.Com(Terreo, ALeste(tipo, 1000)), ComVentilacao).VentilacaoAte);
            }
        }

        [Fact]
        public void ValeOPrimeiroMotivoEDepoisOPrimeiroTubo()
        {
            TuboDaDescida[] tubos = { Tubo(RedeDaPrumada.Esgoto, 1100), Tubo(RedeDaPrumada.Pluvial, 1600) };
            PecaLida bacia = Peca(TipoDePeca.Bacia, 1500, 2100, 1700, 2540);
            Prisma pilar = Estrutura(CategoriaDoPrisma.Pilar, 1200, 0, 2850, id: 8);
            Prisma outroPilar = Elemento(CategoriaDoPrisma.Pilar, 7, 1500, 2100, 1700, 2540, 0, 2850);
            AssertPara(Conferir(Torre.Com(Terreo, pilar).Com(Terreo, bacia), tubos), Terreo, 3, MotivoDaDescida.Louca, "bacia 88 (ARQ)");
            AssertPara(Conferir(Torre.Com(Terreo, pilar, outroPilar), tubos), Terreo, 3, MotivoDaDescida.Estrutura, "pilar 8 (EST)");
        }

        [Fact]
        public void NoMesmoTuboValeOPrimeiroMotivoEDepoisAPrimeiraPeca()
        {
            Prisma pilar = Estrutura(CategoriaDoPrisma.Pilar, 1200, 0, 2850);
            AssertPara(Conferir(Torre.Com(Terreo, pilar, Vao(1000, 1740))), Terreo, 3, MotivoDaDescida.Porta, "porta 30 (ARQ)");
            PecaLida[] bacias = { Peca(TipoDePeca.Bacia, 1000, 2100, 1300, 2540, id: 89), SobOTubo(TipoDePeca.Bacia) };
            AssertPara(Conferir(Torre.Com(Terreo, bacias)), Terreo, 3, MotivoDaDescida.Louca, "bacia 88 (ARQ)");
        }

        [Fact]
        public void UmAvisoPorTuboMotivoEPavimento()
        {
            // de duas vigas, a que deixa menos folga; de duas paredes, a em que o tubo entra mais
            AssertChega(Conferir(Torre.Com(Terreo, VigaDoPiso(1040), Elemento(CategoriaDoPrisma.Viga, 8, 1156, 2000, 1300, 2540, -600, 0))),
                "PoucaFolga, viga 8 (EST), 5.2, Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, Parede(971, 1071), Parede(1125, 1225, id: 41))),
                "DentroDaParede, parede 41 (ARQ), 25.8, Térreo");
            AssertChega(Conferir(Torre.Com(Terreo, SobOTubo(TipoDePeca.Bancada)), new[] { Tubo(RedeDaPrumada.Esgoto, 1100),
                Tubo(RedeDaPrumada.Pluvial, 1250) }), "Bancada, bancada 88 (ARQ), Térreo", "Bancada, bancada 88 (ARQ), Térreo");
        }

        [Fact]
        public void CadaTuboOlhaAteOndeODiametroDeleAlcanca()
        {
            TuboDaDescida De(double externoMm, double x) =>
                new TuboDaDescida(RedeDaPrumada.Esgoto, 100, externoMm, new Ponto(x, 2490, 0));
            // a 35 mm do menor e a 20 mm do maior
            AssertChega(Conferir(Torre.Com(Terreo, VigaDoPiso(1040)), new[] { De(50, 1100), De(110, 1115) }),
                "PoucaFolga, viga 7 (EST), 20.0, Térreo");
            // a 54 mm do centro, além do quadrado do tubo
            AssertChega(Conferir(Torre.Com(Terreo, VigaDoPiso(1046)), new[] { De(50, 1100) }), "PoucaFolga, viga 7 (EST), 29.0, Térreo");
        }

        [Fact]
        public void AvisosNaOrdemDoMotivoEDeCimaParaBaixo()
        {
            PredioEmTorre predio = Torre.Com(Tipo2, SobOTubo(TipoDePeca.Bancada)).Com(Terreo, VigaDoPiso(1040))
                .Com(Primeiro, VigaDoPiso(1030));
            AssertChega(Conferir(predio), "PoucaFolga, viga 7 (EST), 19.2, Primeiro", "PoucaFolga, viga 7 (EST), 9.2, Térreo",
                "Bancada, bancada 88 (ARQ), Tipo 2");
        }

        [Fact]
        public void QuemParaSoAvisaDoQueCruzou()
        {
            // a viga fica perto do primeiro tubo nos dois pavimentos, e a porta para o segundo no Térreo
            DescidaReta descida = Conferir(Torre.Com(Primeiro, VigaDoPiso(1040)).Com(Terreo, VigaDoPiso(1040), Vao(1500, 1740)),
                new[] { Tubo(RedeDaPrumada.Esgoto, 1100), Tubo(RedeDaPrumada.Pluvial, 1600) });
            AssertPara(descida, Terreo, 3, MotivoDaDescida.Porta, "porta 30 (ARQ)");
            AssertAvisos(descida, "PoucaFolga, viga 7 (EST), 9.2, Primeiro");
        }

        [Fact]
        public void RecusaMedidaQueNaoExiste()
        {
            Assert.Throws<ArgumentException>(() => new TuboDaDescida(RedeDaPrumada.Esgoto, 0, 101.6, CentroDoShaft));
            Assert.Throws<ArgumentException>(() => new TuboDaDescida(RedeDaPrumada.Esgoto, 100, double.NaN, CentroDoShaft));
            Assert.Throws<ArgumentException>(() => new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, new Ponto(double.NaN, 0, 0)));
            Assert.Throws<ArgumentException>(() => new SaidaDoEsgoto(Terreo, double.NaN, noSolo: false));
        }

        /// <summary>O prédio, o shaft e os tubos mudam juntos de lugar, em todos os testes de cima.</summary>
        [Theory]
        [InlineData(30, 0, 0)]
        [InlineData(90, 0, 0)]
        [InlineData(0, 1e8, 1e8)] // 100 km
        [InlineData(17, 1e8, -1e8)]
        [InlineData(0, -100, -490)] // o tubo de X = 1100 no canto de quatro células do índice
        [InlineData(45, 0, -295.046)] // o canto do quadrado do tubo 84,6 mm ao sul dele, do outro lado da borda da célula
        public void GiradoDaOMesmo(double graus, double paraLesteMm, double paraNorteMm)
        {
            _mover = ponto =>
            {
                Ponto girado = Girado(ponto, graus, CentroDoShaft);
                return new Ponto(girado.X + paraLesteMm, girado.Y + paraNorteMm, 0);
            };
            RepetirOsDeCima();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void OrdemDaLeituraNaoMuda(int semente)
        {
            _ler = predio => predio.Embaralhado(semente);
            RepetirOsDeCima();
        }

        // Os que não têm parâmetro.
        private void RepetirOsDeCima()
        {
            MethodInfo[] testes = GetType().GetMethods()
                .Where(m => m.IsDefined(typeof(FactAttribute)) && m.GetParameters().Length == 0).ToArray();
            Assert.NotEmpty(testes);
            foreach (MethodInfo teste in testes) ((Action)teste.CreateDelegate(typeof(Action), this))();
        }
    }
}
