using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Onde os tubos de um shaft ficam para descer mais. Sem outra medida, o shaft tem 750 × 120 mm, de 1000 a 1750 em X, e
    /// os tubos ficam no Y do meio dele, 2490. O aparelho fica em (1700, 2400), à direita, ou em (1000, 2400), à esquerda.</summary>
    public sealed class ArranjoDosTubosTests
    {
        private const double PontaEsquerdaX = 1000, ParedeDeTrasY = 2550;
        private static readonly PredioEmTorre Torre = Padrao();
        private static readonly Ponto CentroDoShaft = new Ponto(1375, 2490, 0);
        private static readonly Ponto ADireita = new Ponto(1700, 2400, 0), AEsquerda = new Ponto(1000, 2400, 0);

        private static readonly TuboPedido Esgoto = Tubo(RedeDaPrumada.Esgoto), Pluvial = Tubo(RedeDaPrumada.Pluvial),
            Ventilacao = Tubo(RedeDaPrumada.Ventilacao);
        private static readonly TuboPedido[] Dois = { Esgoto, Pluvial }, ComVentilacao = { Esgoto, Pluvial, Ventilacao };

        // GiradoDaOMesmo troca o ângulo e repete os outros testes.
        private double _graus;

        private static TuboPedido Tubo(RedeDaPrumada rede, bool soSeCouber = false) =>
            new TuboPedido(rede, 100, TuboPedido.ExternoDoDn100Mm, soSeCouber);

        private Ponto Mover(Ponto ponto) => Girado(ponto, _graus, CentroDoShaft);
        private Ponto DeVolta(Ponto ponto) => Girado(ponto, -_graus, CentroDoShaft);

        private LocalDeShaft Shaft(double larguraMm = 750, double profundidadeMm = 120)
        {
            Ponto centro = Mover(new Ponto(PontaEsquerdaX + larguraMm / 2, ParedeDeTrasY - profundidadeMm / 2, 0));
            Ponto umAoLado = Girado(new Ponto(1, 0, 0), _graus, new Ponto(0, 0, 0));
            return new LocalDeShaft(centro, umAoLado, new DimensoesDoShaft(larguraMm, profundidadeMm), null, -1, doUsuario: false);
        }

        private DescidaReta Arranjar(PredioEmTorre predio, TuboPedido[] tubos, Ponto? perto = null, LocalDeShaft shaft = null) =>
            DescidaReta.NaMelhorPosicao(shaft ?? Shaft(), tubos, Mover(perto ?? ADireita), predio.Movido(Mover).Caminho());

        /// <summary>O X de cada centro, na ordem dos tubos, com o prédio girado de volta.</summary>
        private void AssertCentros(DescidaReta descida, params double[] emX)
        {
            List<Ponto> centros = descida.Tubos.Select(t => DeVolta(t.Centro)).ToList();
            Assert.Equal(emX.Length, centros.Count);
            for (int i = 0; i < emX.Length; i++)
            {
                Assert.InRange(centros[i].X, emX[i] - 0.1, emX[i] + 0.1);
                Assert.InRange(centros[i].Y, CentroDoShaft.Y - 0.1, CentroDoShaft.Y + 0.1);
            }
        }

        private static void AssertRedes(IEnumerable<RedeDaPrumada> redes, params TuboPedido[] tubos) =>
            Assert.Equal(tubos.Select(t => t.Rede), redes);

        private static Prisma Janela(double x0, double x1) =>
            Elemento(CategoriaDoPrisma.PortaOuJanela, 31, x0, 2550, x1, 2700, 1000, 2100);

        /// <summary>Parede atravessada no shaft, até a de trás.</summary>
        private static Prisma Parede(double x0, double x1) =>
            Elemento(CategoriaDoPrisma.ParedeLeve, 40, x0, 1000, x1, 2550, 0, 2850);

        private static Prisma Pilar(double x0, double x1) => Elemento(CategoriaDoPrisma.Pilar, 3, x0, 2300, x1, 2700, 0, 2850);

        private static Prisma VigaDoPiso(int id, double x0, double x1) =>
            Elemento(CategoriaDoPrisma.Viga, id, x0, 2000, x1, 2700, -600, 0);

        /// <summary>Entre as duas passam dois tubos, e não três.</summary>
        private static readonly Prisma[] VigasComPassagemParaDois = { VigaDoPiso(7, 700, 1300), VigaDoPiso(8, 1550, 2000) };

        /// <summary>A leste do shaft, fora do caminho.</summary>
        private static readonly PecaLida Bacia = Peca(TipoDePeca.Bacia, 2000, 2400, 2600, 2800);

        [Fact]
        public void SemObstaculoFicaPertoDoAparelho()
        {
            DescidaReta descida = Arranjar(Torre, Dois);
            Assert.True(descida.ChegaAoFim);
            AssertRedes(descida.Tubos.Select(t => t.Rede), Dois);
            Assert.All(descida.Tubos, t => Assert.Equal((100, 101.6), (t.DnMm, t.ExternoMm)));
            AssertCentros(descida, 1689.2, 1577.6);
        }

        [Fact]
        public void DesviaDaJanelaDoLado()
        {
            DescidaReta descida = Arranjar(Torre.Com(Terreo, Janela(1000, 1350)), Dois, AEsquerda);
            Assert.True(descida.ChegaAoFim);
            AssertCentros(descida, 1360.8, 1472.4);
        }

        [Fact]
        public void ParaQuandoNenhumaPosicaoPassa()
        {
            DescidaReta descida = Arranjar(Torre.Com(Terreo, Janela(1000, 1750)), Dois);
            Assert.Equal((SituacaoDaDescida.Para, Terreo, 3), (descida.Situacao, descida.Pavimento, descida.Vencidos));
            Assert.Equal("janela 31 (ARQ)", descida.Obstaculo.Peca);
        }

        [Fact]
        public void NaoLidoComPilarDesviaDoPilar()
        {
            DescidaReta descida = Arranjar(Torre.So(Primeiro, Laje(), Pilar(1500, 1900)), Dois);
            Assert.Equal((SituacaoDaDescida.NaoConferida, Primeiro, 2), (descida.Situacao, descida.Pavimento, descida.Vencidos));
            AssertCentros(descida, 1447.4, 1335.8);
        }

        [Fact]
        public void DesceMaisVenceMenosAvisos()
        {
            // à esquerda da porta, todo lugar fica dentro da parede; à direita dela, só falta passar pelo Térreo
            Prisma porta = Elemento(CategoriaDoPrisma.PortaOuJanela, 30, 1400, 2550, 1800, 2700, 0, 2100);
            DescidaReta descida = Arranjar(Torre.Com(Terreo, porta, Parede(1000, 1400)), Dois);
            Assert.True(descida.ChegaAoFim);
            Assert.Equal(new[] { MotivoDaDescida.DentroDaParede, MotivoDaDescida.DentroDaParede }, descida.Avisos.Select(a => a.Motivo));
            AssertCentros(descida, 1397.4, 1285.8);
        }

        [Fact]
        public void MenosAvisosVencePertoDoAparelho()
        {
            // a ponta direita da fila fica em 1740
            DescidaReta descida = Arranjar(Torre.Com(Terreo, Parede(1700, 1800)), Dois);
            Assert.True(descida.ChegaAoFim);
            Assert.Empty(descida.Avisos);
            AssertCentros(descida, 1647.4, 1535.8);
        }

        [Fact]
        public void MesmoNumeroDeAvisosPrefereMaisFolgaAntesDaProximidade()
        {
            // Nos dois lugares o tubo passa com um aviso. Perto do aparelho sobram 0,2 mm, na outra ponta 25,2 mm.
            DescidaReta descida = Arranjar(Torre.Com(Primeiro, VigaDoPiso(7, 700, 1009.8)), new[] { Esgoto }, AEsquerda, Shaft(146.6));
            Assert.True(descida.ChegaAoFim);
            var aviso = Assert.Single(descida.Avisos);
            Assert.Equal(MotivoDaDescida.PoucaFolga, aviso.Motivo);
            Assert.Equal(25.2, aviso.MedidaMm.Value, 3);
            AssertCentros(descida, 1085.8);
        }

        [Fact]
        public void NoEmpateFicaMaisAEsquerda()
        {
            // com o aparelho entre os dois tubos, a soma é a distância entre eles em qualquer lugar da fila
            AssertCentros(Arranjar(Torre, Dois, CentroDoShaft), 1397.4, 1285.8);
        }

        [Fact]
        public void MenosDeUmDecimoDeMilimetroEEmpate()
        {
            // o lugar em 1385,8 fica a 12,48 mm, e o da esquerda, a 12,52
            AssertCentros(Arranjar(Torre, new[] { Esgoto }, new Ponto(1373.32, 2490, 0)), 1360.8);
            // com os dois lugares a 105,9 mm, o da esquerda é do primeiro tubo
            foreach (TuboPedido segundo in new[] { Pluvial, Ventilacao })
                AssertCentros(Arranjar(Torre.Com(Terreo, Bacia), new[] { Esgoto, segundo }, new Ponto(1341.62, 2400, 0)), 1285.8, 1397.4);
        }

        [Fact]
        public void VentilacaoSoContaAteOAparelho()
        {
            DescidaReta descida = Arranjar(Torre.Com(Primeiro, Bacia).Com(Terreo, VigasComPassagemParaDois), ComVentilacao);
            Assert.True(descida.ChegaAoFim);
            Assert.Equal(2, descida.VentilacaoAte);
            AssertRedes(descida.Tubos.Select(t => t.Rede), ComVentilacao);
        }

        [Fact]
        public void VentilacaoFicaMaisLongeQueOsOutros()
        {
            PredioEmTorre predio = Torre.Com(Primeiro, Bacia);
            AssertCentros(Arranjar(predio, ComVentilacao), 1689.2, 1577.6, 1466);
            AssertCentros(Arranjar(predio, ComVentilacao, AEsquerda), 1060.8, 1172.4, 1284);
        }

        [Fact]
        public void RuidoDaSomaDosExternosNaoEscolhe()
        {
            // a ventilação no meio dos sete põe o último em 647,85; no fim, em 647,8500000000001
            TuboPedido De80(RedeDaPrumada rede) => new TuboPedido(rede, 80, 88.9, soSeCouber: false);
            TuboPedido[] sete = Enumerable.Repeat(De80(RedeDaPrumada.Esgoto), 6).Append(De80(RedeDaPrumada.Ventilacao)).ToArray();
            AssertCentros(Arranjar(Torre.Com(Primeiro, Bacia), sete, AEsquerda),
                1054.45, 1153.35, 1252.25, 1351.15, 1450.05, 1548.95, 1647.85);
        }

        [Fact]
        public void VentilacaoFicaMaisPertoOndeSoElaPassa()
        {
            // embaixo do lugar mais perto há um pilar, num pavimento em que ela já acabou
            DescidaReta descida = Arranjar(Torre.Com(Primeiro, Bacia).Com(Terreo, Pilar(1665, 1900)), ComVentilacao);
            Assert.True(descida.ChegaAoFim);
            AssertCentros(descida, 1577.6, 1466, 1689.2);
        }

        [Fact]
        public void VentilacaoFicaMaisPertoOndeSoElaNaoAvisa()
        {
            DescidaReta descida = Arranjar(Torre.Com(Primeiro, Bacia).Com(Terreo, Parede(1700, 1800)), ComVentilacao);
            Assert.True(descida.ChegaAoFim);
            Assert.Empty(descida.Avisos);
            AssertCentros(descida, 1577.6, 1466, 1689.2);
        }

        [Fact]
        public void VentilacaoQueNaoPassaPara()
        {
            DescidaReta descida = Arranjar(Torre.Com(Primeiro, Bacia).Com(Primeiro, VigasComPassagemParaDois), ComVentilacao);
            Assert.Equal((SituacaoDaDescida.Para, Primeiro, 2), (descida.Situacao, descida.Pavimento, descida.Vencidos));
        }

        [Fact]
        public void TuboQueNaoCabeFicaDeFora()
        {
            TuboPedido[] tubos =
                { Esgoto, Tubo(RedeDaPrumada.Ventilacao, soSeCouber: true), Tubo(RedeDaPrumada.Pluvial, soSeCouber: true) };
            DescidaReta descida = Arranjar(Torre.Com(Terreo, Bacia), tubos, shaft: Shaft(160, 160));
            AssertRedes(descida.Tubos.Select(t => t.Rede), Esgoto);
            AssertRedes(descida.DeFora.Select(t => t.Rede), Ventilacao, Pluvial);
            Assert.Equal(344.8, descida.ComprimentoParaTodosMm, 6);
        }

        [Fact]
        public void OTuboMenorEntraDepoisDoQueNaoCoube()
        {
            TuboPedido[] tubos = { Esgoto, Tubo(RedeDaPrumada.Ventilacao, soSeCouber: true),
                new TuboPedido(RedeDaPrumada.Pluvial, 75, 75, soSeCouber: true) };
            DescidaReta descida = Arranjar(Torre.Com(Terreo, Bacia), tubos, shaft: Shaft(210));
            AssertRedes(descida.Tubos.Select(t => t.Rede), Dois);
            AssertRedes(descida.DeFora.Select(t => t.Rede), Ventilacao);
        }

        [Fact]
        public void OOpcionalQueEntrouOcupaOLugarDoSeguinte()
        {
            // o pluvial caberia com o esgoto, mas a ventilação entrou antes
            TuboPedido[] tubos =
                { Esgoto, Tubo(RedeDaPrumada.Ventilacao, soSeCouber: true), Tubo(RedeDaPrumada.Pluvial, soSeCouber: true) };
            DescidaReta descida = Arranjar(Torre.Com(Terreo, Bacia), tubos, shaft: Shaft(240));
            AssertRedes(descida.Tubos.Select(t => t.Rede), Esgoto, Ventilacao);
            AssertRedes(descida.DeFora.Select(t => t.Rede), Pluvial);
            Assert.Equal(344.8, descida.ComprimentoParaTodosMm, 6);
        }

        [Fact]
        public void OObrigatorioGuardaOLugarDele()
        {
            // a ventilação vem antes do pluvial e caberia com o esgoto
            TuboPedido[] tubos = { Esgoto, Tubo(RedeDaPrumada.Ventilacao, soSeCouber: true), Pluvial };
            DescidaReta descida = Arranjar(Torre.Com(Terreo, Bacia), tubos, shaft: Shaft(240));
            AssertRedes(descida.Tubos.Select(t => t.Rede), Dois);
            AssertRedes(descida.DeFora.Select(t => t.Rede), Ventilacao);
            Assert.Equal(344.8, descida.ComprimentoParaTodosMm, 6);
        }

        [Fact]
        public void CabeNoComprimentoExato()
        {
            TuboPedido[] tubos = { Esgoto, Tubo(RedeDaPrumada.Pluvial, soSeCouber: true) };
            Assert.Empty(Arranjar(Torre, tubos, shaft: Shaft(233.2)).DeFora);
            AssertRedes(Arranjar(Torre, tubos, shaft: Shaft(233.1)).DeFora.Select(t => t.Rede), Pluvial);
        }

        [Fact]
        public void ObrigatoriosQueNaoCabemNemEncostadosSaoRecusados()
        {
            Assert.Equal(2, Arranjar(Torre, Dois, shaft: Shaft(203.2)).Tubos.Count);
            Assert.Throws<ArgumentException>(() => Arranjar(Torre, Dois, shaft: Shaft(203.1)));
        }

        [Fact]
        public void SemTuboNaContaNadaFoiConferido()
        {
            // só a ventilação, sem aparelho embaixo; um opcional que não cabe; e a ventilação já com lugar
            DescidaReta[] semTubo =
            {
                Arranjar(Torre.So(Primeiro, Laje()), new[] { Ventilacao }),
                Arranjar(Torre, new[] { Tubo(RedeDaPrumada.Esgoto, soSeCouber: true) }, shaft: Shaft(110)),
                DescidaReta.Conferir(Shaft(), new[] { new TuboDaDescida(RedeDaPrumada.Ventilacao, 100, 101.6, Mover(CentroDoShaft)) },
                    Torre.Movido(Mover).Caminho()),
            };
            foreach (DescidaReta descida in semTubo)
            {
                Assert.Equal((SituacaoDaDescida.NaoConferida, 0), (descida.Situacao, descida.Vencidos));
                Assert.Null(descida.Pavimento);
                Assert.Null(descida.Obstaculo);
                Assert.Empty(descida.Tubos);
            }
        }

        [Fact]
        public void VentilacaoSemAparelhoNaoFicaDeFora()
        {
            // ela não entra na conta, e o texto diz outra coisa
            DescidaReta descida = Arranjar(Torre, new[] { Esgoto, Tubo(RedeDaPrumada.Ventilacao, soSeCouber: true) });
            AssertRedes(descida.Tubos.Select(t => t.Rede), Esgoto);
            Assert.Empty(descida.DeFora);
            Assert.Equal(121.6, descida.ComprimentoParaTodosMm, 6);
        }

        [Fact]
        public void EmConferirNenhumTuboFicaDeFora()
        {
            // sem aparelho embaixo, a ventilação sai da conta, e o comprimento é o dos três que vieram
            IReadOnlyList<TuboDaDescida> comLugar = Arranjar(Torre.Com(Terreo, Bacia), ComVentilacao).Tubos;
            DescidaReta descida = DescidaReta.Conferir(Shaft(), comLugar, Torre.Movido(Mover).Caminho());
            AssertRedes(descida.Tubos.Select(t => t.Rede), Dois);
            Assert.Empty(descida.DeFora);
            Assert.Equal(344.8, descida.ComprimentoParaTodosMm, 6);
        }

        [Fact]
        public void ShaftJustoUsaAFolgaQueHa()
        {
            DescidaReta descida = Arranjar(Torre, Dois, AEsquerda, Shaft(210));
            // 210 − 2 × 101,6 = 6,8 mm, em três folgas
            AssertCentros(descida, 1000 + 2.27 + 50.8, 1000 + 2.27 + 101.6 + 2.27 + 50.8);
            Assert.Equal(103.87, DistanciaMm(descida.Tubos[0].Centro, descida.Tubos[1].Centro), 2);
        }

        [Fact]
        public void NenhumaDesceMostraAMaisPerto()
        {
            DescidaReta descida = Arranjar(Torre.Com(Tipo3, VigaDoPiso(7, 700, 2000)), Dois);
            Assert.Equal(SituacaoDaDescida.NaoDesce, descida.Situacao);
            Assert.Equal("viga 7 (EST)", descida.Obstaculo.Peca);
            AssertCentros(descida, 1689.2, 1577.6);
        }

        private static double DistanciaMm(Ponto a, Ponto b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        /// <summary>O ruído sai antes: dois lugares a 83,15 mm não viram 83,1 e 83,2.</summary>
        private static double AUmDecimo(double mm) => Math.Round(Math.Round(mm, 6), 1);

        /// <summary>Um prédio, um shaft e os tubos dele.</summary>
        private sealed class Cena
        {
            internal PredioEmTorre Predio;
            internal double LarguraMm;
            internal TuboPedido[] Tubos;
            internal Ponto Perto;
        }

        private DescidaReta Arranjar(Cena cena) => Arranjar(cena.Predio, cena.Tubos, cena.Perto, Shaft(cena.LarguraMm));

        private static readonly Lazy<Cena[]> Sorteadas = new Lazy<Cena[]>(() =>
        {
            var sorteio = new Random(1226);
            return Enumerable.Range(0, 300).Select(_ => Sortear(sorteio)).ToArray();
        });

        private static Cena Sortear(Random sorteio)
        {
            double Entre(double minimo, double maximo) => minimo + sorteio.NextDouble() * (maximo - minimo);
            bool EmCada(int vezes) => sorteio.Next(vezes) == 0;

            RedeDaPrumada[] redes = { RedeDaPrumada.Esgoto, RedeDaPrumada.Pluvial, RedeDaPrumada.Ventilacao };
            // 101,6 e 51,6: a diferença dos raios é de 25 mm, e os centros dos dois caem nos mesmos lugares
            TuboPedido[] tubos = Enumerable.Range(0, sorteio.Next(1, 4))
                .Select(_ => new TuboPedido(redes[sorteio.Next(3)], 100, EmCada(3) ? 51.6 : 101.6, soSeCouber: false)).ToArray();
            double larguraMm = Math.Round(Entre(Math.Max(250, tubos.Sum(t => t.ExternoMm)), 450));
            PredioEmTorre predio = Torre;
            if (EmCada(4)) predio = predio.So(Primeiro, Laje());
            if (!EmCada(4)) predio = predio.Com(EmCada(2) ? Primeiro : Terreo, Bacia);
            string[] pavimentos = { Tipo3, Tipo2, Primeiro, Terreo };
            for (int id = 100, ultimo = id + sorteio.Next(9); id < ultimo; id++)
            {
                double x0 = Entre(PontaEsquerdaX - 100, PontaEsquerdaX + larguraMm), x1 = x0 + Entre(40, 200), y1 = Entre(2380, 2540);
                // o pavimento analisado aparece menos: o que para nele esconde o resto
                string pavimento = pavimentos[EmCada(8) ? 0 : sorteio.Next(1, 4)];
                predio = sorteio.Next(6) switch
                {
                    0 => predio.Com(pavimento, Elemento(CategoriaDoPrisma.Pilar, id, x0, 2000, x1, y1, 0, 2850)),
                    1 => predio.Com(pavimento, Elemento(CategoriaDoPrisma.Viga, id, x0, 2000, x1, y1, -600, 0)),
                    2 => predio.Com(pavimento, Elemento(CategoriaDoPrisma.ParedeLeve, id, x0, 1000, x1, 2550, 0, 2850)),
                    3 => predio.Com(pavimento, Elemento(CategoriaDoPrisma.PortaOuJanela, id, x0, 2550, x1, 2700, 0, 2100)),
                    4 => predio.Com(pavimento, Peca(TipoDePeca.Bancada, x0, 2000, x1, y1, id)),
                    _ => predio.ComVaga(pavimento, Regiao(x0, 2000, x1, y1)),
                };
            }
            // no eixo do shaft, muitas combinações empatam
            Ponto perto = EmCada(3) ? new Ponto(PontaEsquerdaX + larguraMm / 2, CentroDoShaft.Y, 0)
                : new Ponto(Entre(PontaEsquerdaX - 300, PontaEsquerdaX + larguraMm + 300), Entre(1800, 2400), 0);
            return new Cena { Predio = predio, LarguraMm = larguraMm, Tubos = tubos, Perto = perto };
        }

        /// <summary>A mesma resposta de quem passa por <see cref="DescidaReta.Conferir"/> todas as ordens e todas as posições.</summary>
        [Fact]
        public void IgualATodasAsCombinacoes()
        {
            var situacoes = new HashSet<SituacaoDaDescida>();
            foreach (Cena cena in Sorteadas.Value)
            {
                DescidaReta achada = Arranjar(cena);
                double Soma(DescidaReta descida) => AUmDecimo(descida.Tubos.Sum(t => DistanciaMm(t.Centro, cena.Perto)));
                double FaltaDeFolga(DescidaReta descida) => descida.Avisos.Where(a => a.Motivo == MotivoDaDescida.PoucaFolga)
                    .Sum(a => Math.Round(30 - a.MedidaMm.Value, 3));
                // cruzar mais, não parar na seguinte, menos avisos, menor falta de folga, menor soma e mais à esquerda
                IOrderedEnumerable<DescidaReta> emOrdem = TodasAsCombinacoes(cena, achada.Tubos)
                    .OrderByDescending(d => d.Vencidos).ThenBy(d => d.Obstaculo != null).ThenBy(d => d.Avisos.Count)
                    .ThenBy(d => Math.Round(FaltaDeFolga(d), 3)).ThenBy(Soma);
                for (int i = 0; i < achada.Tubos.Count; i++)
                {
                    int daEsquerda = i;
                    emOrdem = emOrdem.ThenBy(d => Math.Round(d.Tubos.Select(t => t.Centro.X).OrderBy(x => x).ElementAt(daEsquerda), 3));
                }
                // por fim, o lugar mais perto é do primeiro tubo da lista
                for (int i = 0; i < achada.Tubos.Count; i++)
                {
                    int naLista = i;
                    emOrdem = emOrdem.ThenBy(d => AUmDecimo(DistanciaMm(d.Tubos[naLista].Centro, cena.Perto)))
                        .ThenBy(d => d.Tubos[naLista].Centro.X);
                }
                DescidaReta melhor = emOrdem.First();
                Assert.Equal((melhor.Situacao, melhor.Vencidos, melhor.Avisos.Count, Soma(melhor)),
                    (achada.Situacao, achada.Vencidos, achada.Avisos.Count, Soma(achada)));
                AssertCentros(achada, melhor.Tubos.Select(t => t.Centro.X).ToArray());
                situacoes.Add(achada.Situacao);
            }
            Assert.Equal(4, situacoes.Count);
        }

        private IEnumerable<DescidaReta> TodasAsCombinacoes(Cena cena, IReadOnlyList<TuboDaDescida> tubos)
        {
            LocalDeShaft shaft = Shaft(cena.LarguraMm);
            CaminhoDaDescida caminho = cena.Predio.Caminho();
            double livreMm = cena.LarguraMm - tubos.Sum(t => t.ExternoMm), folgaMm = Math.Min(10, livreMm / (tubos.Count + 1));
            double sobraMm = livreMm - folgaMm * (tubos.Count + 1);
            List<double> avancosMm = Enumerable.Range(0, 1 + (int)(sobraMm / 25)).Select(i => i * 25.0).Append(sobraMm).ToList();

            // os que já entraram na fila, da esquerda para a direita, cada um com o índice na lista
            IEnumerable<(int Tubo, Ponto Centro)[]> Completar((int Tubo, Ponto Centro)[] fila, double daPontaMm, int desde)
            {
                if (fila.Length == tubos.Count) return new[] { fila };
                return Enumerable.Range(0, tubos.Count).Where(i => fila.All(f => f.Tubo != i)).SelectMany(i =>
                    Enumerable.Range(desde, avancosMm.Count - desde).SelectMany(avanco => Completar(
                        fila.Append((i, new Ponto(PontaEsquerdaX + daPontaMm + folgaMm + tubos[i].ExternoMm / 2 + avancosMm[avanco],
                            CentroDoShaft.Y, 0))).ToArray(),
                        daPontaMm + folgaMm + tubos[i].ExternoMm, avanco)));
            }
            return Completar(new (int, Ponto)[0], 0, 0).Select(fila => DescidaReta.Conferir(shaft,
                fila.OrderBy(f => f.Tubo).Select(f => (Tubo: tubos[f.Tubo], f.Centro))
                    .Select(f => new TuboDaDescida(f.Tubo.Rede, f.Tubo.DnMm, f.Tubo.ExternoMm, f.Centro)).ToList(), caminho));
        }

        /// <summary>O vão da arquitetura, de 700 × 450 mm, vai de Y = 2100 a 2550. A fila fica a 60,8 mm da face, com a folga de
        /// 10 mm.</summary>
        [Fact]
        public void NoVaoFundoAFilaEncostaNaFaceQueDesceMais()
        {
            LocalDeShaft vao = Shaft(700, 450);
            Prisma Viga(double deY, double ateY) => Elemento(CategoriaDoPrisma.Viga, 7, 500, deY, 1900, ateY, -500, 0);
            DescidaReta Com(params Prisma[] vigas) => Arranjar(Torre.Com(Tipo3, vigas), Dois, shaft: vao);
            void AssertY(double y, DescidaReta descida) =>
                Assert.All(descida.Tubos, t => Assert.Equal(y, DeVolta(t.Centro).Y, 3));

            AssertY(2325, Com());
            foreach (var (viga, y) in new[] { (Viga(1500, 2325), 2489.2), (Viga(1500, 2420), 2489.2), (Viga(2325, 2800), 2160.8) })
            {
                DescidaReta descida = Com(viga);
                Assert.True(descida.ChegaAoFim);
                AssertY(y, descida);
                Assert.True(DescidaReta.Conferir(vao, descida.Tubos, descida.Caminho).ChegaAoFim);
            }
            // Quando nenhuma das duas desce mais, a fila continua no meio.
            DescidaReta parada = Com(Viga(1500, 2800));
            Assert.Equal(SituacaoDaDescida.NaoDesce, parada.Situacao);
            AssertY(2325, parada);
        }

        [Fact]
        public void RecusaMedidaQueNaoExiste()
        {
            Assert.Throws<ArgumentException>(() => new TuboPedido(RedeDaPrumada.Esgoto, 0, 101.6, soSeCouber: false));
            Assert.Throws<ArgumentException>(() => new TuboPedido(RedeDaPrumada.Esgoto, 100, double.NaN, soSeCouber: false));
            Assert.Throws<ArgumentException>(() => Arranjar(Torre, Dois, new Ponto(double.NaN, 2400, 0)));
        }

        /// <summary>O prédio, o shaft e o aparelho giram juntos, em todos os testes de cima e nas cenas sorteadas.</summary>
        [Theory]
        [InlineData(30)]
        [InlineData(90)]
        public void GiradoDaOMesmo(double graus)
        {
            List<double[]> semGiro = Sorteadas.Value.Select(c => Arranjar(c).Tubos.Select(t => t.Centro.X).ToArray()).ToList();
            _graus = graus;
            // as cenas são conferidas aqui embaixo, sem repetir todas as combinações
            MethodInfo[] deCima = GetType().GetMethods().Where(m => m.IsDefined(typeof(FactAttribute)) && m.GetParameters().Length == 0 &&
                m.Name != nameof(IgualATodasAsCombinacoes)).ToArray();
            Assert.NotEmpty(deCima);
            foreach (MethodInfo teste in deCima) ((Action)teste.CreateDelegate(typeof(Action), this))();
            for (int i = 0; i < semGiro.Count; i++) AssertCentros(Arranjar(Sorteadas.Value[i]), semGiro[i]);
        }
    }
}
