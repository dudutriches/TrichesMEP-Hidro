using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Uma cena por regra da busca de alternativas. A sala do Tipo 3 tem 9600 × 2400 mm, com uma viga sobre o aparelho. Só o
    /// trecho sem viga recebe a reserva.</summary>
    public sealed class RegrasDaBuscaTests
    {
        private static readonly Prisma[] Sala =
        {
            Laje(), Parede(11, 0, 0, 9900, 150), Parede(12, 0, 2550, 9900, 2700), Parede(13, 0, 150, 150, 2550),
            Parede(14, 9750, 150, 9900, 2550), Elemento(CategoriaDoPrisma.PortaOuJanela, 20, 8900, 0, 9600, 150, 0, 2100)
        };

        private static Prisma Parede(int id, double x0, double y0, double x1, double y1, bool estrutural = false) =>
            Elemento(estrutural ? CategoriaDoPrisma.ParedeEstrutural : CategoriaDoPrisma.ParedeLeve, id, x0, y0, x1, y1, 0, 2850);

        private static Prisma Viga(int id, double x0, double y0, double x1, double y1) =>
            Elemento(CategoriaDoPrisma.Viga, id, x0, y0, x1, y1, -500, 0);

        private static List<LocalAnalisado> Buscar(PredioEmTorre torre)
        {
            // A busca que repete precisa acabar sozinha.
            using var limite = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            var busca = RegrasDoDesvioTests.Planejar(torre).BuscarAlternativas(null, limite.Token);
            return ConferenteDoTipo.Principais(busca.Aplicar(busca.Alteracoes)).ToList();
        }

        // O apartamento do outro lado da parede norte tem um chuveiro longe. A viga dele vai até o fim dado.
        [Theory]
        [InlineData(3000, true)]
        [InlineData(3500, false)]
        public void AOutraFaceDaParedeTambemRespeitaOAlcanceDoRamal(double fimDaViga, bool alcanca)
        {
            var torre = Padrao().So(Tipo3, Sala.Concat(new[] { Parede(31, 0, 5250, 9900, 5400), Parede(32, 0, 2700, 150, 5250),
                    Parede(33, 9750, 2700, 9900, 5250), Viga(96, 0, 0, 9900, 2550), Viga(97, 0, 2550, fimDaViga, 5400) }).ToArray())
                .Com(Tipo3, Peca(TipoDePeca.Tanque, 400, 2300, 600, 2500), Peca(TipoDePeca.Chuveiro, 8700, 4900, 8900, 5100, 90));
            var tanque = Buscar(torre).Single(l => l.Lugar.Nome == "Serviço 1");
            Assert.Equal(alcanca, tanque.Descida.Vencidos > 0);
            if (alcanca) Assert.True(tanque.Local.Centro.Y > 2700);
        }

        [Fact]
        public void DoisAparelhosPresosNaoRecebemOMesmoLugar()
        {
            var torre = Padrao().So(Tipo3, Sala.Concat(new[] { Viga(96, 0, 0, 2000, 2700), Viga(97, 2600, 0, 9900, 2700),
                    Viga(98, 2000, 600, 2600, 2700) }).ToArray())
                .Com(Tipo3, Peca(TipoDePeca.Tanque, 1200, 200, 1400, 400), Peca(TipoDePeca.Chuveiro, 1700, 2300, 1900, 2500, 90));
            Assert.Single(Buscar(torre), l => l.Descida.Vencidos > 0);
        }

        // As vigas do Tipo 2 deixam 1100 mm da parede sul sem nada embaixo, e fora dali nenhum tubo passa. A busca do primeiro aparelho
        // não conhece esse limite: ele fica no meio do trecho, e o segundo só cabe encostado na reserva dele.
        [Fact]
        public void OSegundoAparelhoPresoFicaNoQueSobraDoTrechoLivre()
        {
            const double de = 2000, ate = de + 1100;
            var torre = new[] { Tipo3, Tipo2, Primeiro, Terreo }.Aggregate(Padrao(), (t, andar) => t.So(andar, Sala))
                .Com(Tipo2, Viga(96, 0, 0, de, 2700), Viga(97, ate, 0, 9900, 2700), Viga(98, 0, 600, 9900, 2700))
                .Com(Tipo3, Peca(TipoDePeca.Tanque, 1200, 1200, 1400, 1400), Peca(TipoDePeca.Chuveiro, 2800, 2300, 3000, 2500, 90));
            torre = new[] { Regiao(-900, -900, de, 9000), Regiao(ate, -900, 12000, 9000), Regiao(de, 600, ate, 9000), Regiao(de, -900, ate, 0) }
                .Aggregate(torre, (t, fora) => t.ComAreaSemTubo(fora));
            var retas = Buscar(torre).Where(l => l.Descida.ChegaAoFim).ToList();
            Assert.Equal(2, retas.Count);
            Assert.Equal(retas[0].Local.Dimensoes.LarguraMm, Math.Abs(retas[0].Local.Centro.X - retas[1].Local.Centro.X), 3);
        }

        // A viga encostada na parede sul para as duas prumadas no andar dado, e o tubo só pode andar na largura dada, a partir de x = 2000.
        private static PredioEmTorre DoisDesvios(double larguraMm, string andarDaViga)
        {
            double de = 2000, ate = de + larguraMm;
            var torre = new[] { Tipo3, Tipo2, Primeiro, Terreo }.Aggregate(Padrao(), (t, andar) => t.So(andar, Sala))
                .Com(Tipo3, Elemento(CategoriaDoPrisma.Viga, 95, 0, 600, 9900, 2700, -200, 0)).Com(andarDaViga, Viga(89, 0, 0, 9900, 1000))
                .Com(Tipo3, Peca(TipoDePeca.Tanque, 1200, 1200, 1400, 1400), Peca(TipoDePeca.Chuveiro, 2800, 2300, 3000, 2500, 90));
            return new[] { Regiao(-900, -900, de, 9000), Regiao(ate, -900, 12000, 9000), Regiao(de, -900, ate, 0) }
                .Aggregate(torre, (t, fora) => t.ComAreaSemTubo(fora));
        }

        // No Tipo 2, a viga encostada na parede sul para as duas prumadas, e o tubo só pode andar em 1100 mm de largura. A busca dá um desvio
        // por vez: o do segundo só cabe ao lado da reserva que o primeiro acabou de receber.
        [Fact]
        public void OSegundoDesvioFicaAoLadoDaReservaDoPrimeiro()
        {
            var linhas = Buscar(DoisDesvios(1100, Tipo2));
            Assert.Equal(2, linhas.Count);
            Assert.All(linhas, l => Assert.True(!l.Descida.ChegaAoFim && l.Local.Centro.X > 2000));
            Assert.Equal(linhas[0].Local.Dimensoes.LarguraMm, Math.Abs(linhas[0].Local.Centro.X - linhas[1].Local.Centro.X), 3);
        }

        // O segundo aparelho perde o lugar para o primeiro e procura de novo: a busca dá mais de uma volta nos desvios.
        [Theory]
        [InlineData(1100, Primeiro)]
        [InlineData(1350, Primeiro)]
        [InlineData(1500, Tipo2)]
        public void ABarraNaoVoltaQuandoABuscaDaOutraVolta(double larguraMm, string andarDaViga)
        {
            var plano = RegrasDoDesvioTests.Planejar(DoisDesvios(larguraMm, andarDaViga));
            var valores = new List<double>();
            plano.BuscarAlternativas(new Relator(valores.Add), default);
            Assert.Equal(valores.OrderBy(v => v), valores);
            Assert.Equal(1, valores.Last());
            double naSegunda = valores.First(v => v > 0.9);
            Assert.True(naSegunda < 1);
            // A segunda volta para na metade do que falta e deixa barra para uma terceira.
            Assert.InRange(valores.Last(v => v < 1), naSegunda, 0.95);

            // Só a exceção não prova que a volta parou: quem chama a busca confere o cancelamento de novo, com tudo já calculado.
            double ultimo = 0;
            using var fonte = new CancellationTokenSource();
            Assert.ThrowsAny<OperationCanceledException>(() =>
                plano.BuscarAlternativas(new Relator(v => { ultimo = v; if (v == naSegunda) fonte.Cancel(); }), fonte.Token));
            Assert.InRange(ultimo, naSegunda, 0.95);
        }

        private sealed class Relator : IProgress<double>
        {
            private readonly Action<double> _relatar;
            internal Relator(Action<double> relatar) => _relatar = relatar;
            public void Report(double valor) => _relatar(valor);
        }

        // A reserva do primeiro encosta de quina, por perto de 1 mm, num lugar do segundo na parede a 45°, e nenhum desvio serve ao segundo.
        [Fact]
        public void AReservaQueTocaDeQuinaNumaParedeInclinadaNaoPrendeABusca()
        {
            const double de = 2000, ate = 2800, toqueMm = 1.2;
            var quina = new Ponto(2470, 150 + 120 - toqueMm, 0);
            Ponto NaParede(double aoLongo, double paraDentro) => Girado(new Ponto(quina.X + aoLongo, quina.Y + 120 + paraDentro, 0), 45, quina);
            var inclinada = new Prisma("Parede 50 (ARQ)", CategoriaDoPrisma.ParedeLeve,
                new RegiaoEmPlanta(new[] { NaParede(0, 0), NaParede(455, 0), NaParede(455, 100), NaParede(0, 100) }), 0, 2850);
            var torre = new[] { Tipo3, Tipo2, Primeiro, Terreo }.Aggregate(Padrao(), (t, andar) => t.So(andar, Sala)).Com(Tipo3, inclinada)
                .Com(Tipo2, Viga(96, 0, 0, de, 2700), Viga(97, ate, 0, 9900, 2700), Viga(98, 0, 310, 9900, 2700))
                .Com(Tipo3, Peca(TipoDePeca.Chuveiro, 1200, 2100, 1400, 2300), Peca(TipoDePeca.Tanque, 3200, 1000, 3400, 1200, 90))
                .ComAreaSemShaft(Tipo2, Regiao(de, 600, ate, 900));
            torre = new[] { Regiao(-900, -900, de, 9000), Regiao(ate, -900, 12000, 9000), Regiao(de, 900, ate, 9000), Regiao(de, -900, ate, 0) }
                .Aggregate(torre, (t, fora) => t.ComAreaSemTubo(fora));
            Assert.Single(Buscar(torre), l => l.Descida.ChegaAoFim);
        }

        // O trecho livre fica no meio da parede sul.
        [Fact]
        public void APropostaDizQuandoAReservaNaoFicaNoCanto()
        {
            var torre = Padrao().So(Tipo3, Sala.Concat(new[] { Viga(96, 0, 0, 2000, 2700), Viga(97, 2600, 0, 9900, 2700),
                    Viga(98, 2000, 600, 2600, 2700) }).ToArray())
                .Com(Tipo3, Peca(TipoDePeca.Tanque, 1200, 200, 1400, 400));
            var busca = RegrasDoDesvioTests.Planejar(torre).BuscarAlternativas(null, default);
            Assert.Contains("A reserva de Serviço 1 encosta em uma parede só, fora do canto.", Assert.Single(busca.Alteracoes).Motivo);
        }

        // No Tipo 2, quatro paredes estruturais fecham o lugar da parede sul. A outra face livre é a da parede norte.
        [Fact]
        public void TentaASegundaFaceQuandoAPrimeiraNaoTemSaida()
        {
            var torre = Padrao().So(Tipo3, Sala.Concat(new[] { Viga(96, 0, 0, 2000, 2700), Viga(97, 2600, 0, 9900, 2700),
                    Viga(98, 2000, 600, 2600, 2000) }).ToArray())
                .Com(Tipo3, Peca(TipoDePeca.Tanque, 1200, 200, 1400, 400))
                .Com(Tipo2, Viga(89, 1900, 0, 2700, 2700), Parede(61, 1900, -100, 2000, 800, true), Parede(62, 2600, -100, 2700, 800, true),
                    Parede(63, 2000, 700, 2600, 800, true), Parede(64, 2000, -100, 2600, 0, true));
            var tanque = Assert.Single(Buscar(torre));
            Assert.True(tanque.Descida.Vencidos > 0 && tanque.Local.Centro.Y > 2000);
        }
    }
}
