using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class AparelhosDoPavimentoTests
    {
        private static Aparelho[] Aparelhos(ResultadoDaAnalise resultado) => resultado.Locais
            .Where(l => !l.Lugar.SegundaLinha).SelectMany(l => l.Lugar.Aparelhos).ToArray();

        private static void AssertPonto(Ponto ponto, double x, double y)
        {
            Assert.InRange(Math.Abs(ponto.X - x), 0, Medida.Epsilon);
            Assert.InRange(Math.Abs(ponto.Y - y), 0, Medida.Epsilon);
            Assert.Equal(0, ponto.Z);
        }

        [Fact]
        public void AparelhoGuardaACopiaEmPlanta()
        {
            var pontos = new[] { new Ponto(10, 20, 3000) };
            var aparelho = new Aparelho(TipoDeAparelho.Servico, 4, pontos, 7, false);
            pontos[0] = default;
            AssertPonto(Assert.Single(aparelho.Pontos), 10, 20);
            Assert.Equal("Serviço 4", aparelho.Nome);
            Assert.Equal(7, aparelho.Ambiente);
            Assert.Throws<ArgumentNullException>(() => new Aparelho(TipoDeAparelho.Pia, 1, null, 7, true));
            Assert.Throws<ArgumentException>(() => new Aparelho(TipoDeAparelho.Pia, 1, Array.Empty<Ponto>(), 7, true));
        }

        [Fact]
        public void ChuveiroNaAlturaDoPisoEntra()
        {
            var chuveiro = new PecaLida(TipoDePeca.Chuveiro, Regiao(1300, 2350, 1500, 2550), -66, 65, "Chuveiro 9");
            var torre = Padrao().Com(Tipo3, chuveiro).Com(Tipo2, Chuveiro(450));
            Aparelho aparelho = Assert.Single(Aparelhos(Analisar(torre)));
            Assert.Equal("Chuveiro 1", aparelho.Nome);
            Assert.False(aparelho.Clicado);
            AssertPonto(Assert.Single(aparelho.Pontos), 1400, 2530);
        }

        [Fact]
        public void SoChuveiroPiaTanqueELavadoraGeramAparelhosLidos()
        {
            var outros = new[] { TipoDePeca.Bacia, TipoDePeca.Lavatorio, TipoDePeca.Banheira, TipoDePeca.Bancada, TipoDePeca.Box };
            var torre = Padrao().Com(Tipo3, outros.Select(tipo => Peca(tipo, 500, 1200, 800, 1500)).ToArray())
                .Com(Tipo3, Peca(TipoDePeca.Pia, 500, 2100, 800, 2500));
            Aparelho pia = Assert.Single(Aparelhos(Analisar(torre)));
            Assert.Equal("Pia 1", pia.Nome);
            AssertPonto(Assert.Single(pia.Pontos), 650, 2500);
        }

        [Theory]
        [InlineData(1350, 2150, 1400, 2200)] // as duas faces a 300 mm
        [InlineData(1351, 2150, 1401, 2200)] // empate por 1 mm
        [InlineData(1352, 2150, 1452, 2150)]
        [InlineData(1650, 2480, 1650, 2530)] // a de norte entra 30 mm na parede, a de leste só encosta
        public void PontoVemDaFaceMaisProximaComSinal(double x, double y, double esperadoX, double esperadoY)
        {
            Aparelho aparelho = Assert.Single(Aparelhos(Analisar(Padrao().Com(Tipo3, Chuveiro(x, y)))));
            AssertPonto(Assert.Single(aparelho.Pontos), esperadoX, esperadoY);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void RepetidoContaUmaVez(double graus)
        {
            Aparelho[] ComDistancia(double mm) => Aparelhos(Analisar(Padrao().Com(Tipo3, Chuveiro(600), Chuveiro(600 + mm, id: 10)),
                graus: graus));
            Assert.Single(ComDistancia(299));
            Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 2" }, ComDistancia(300).Select(a => a.Nome));
        }

        // A parede do meio separa dois banheiros de 1600 × 2400 mm, com uma peça de cada lado, encostada nela.
        private static PredioEmTorre DeCostas(double paredeMm, params PecaLida[] pecas) => Padrao().Com(Tipo3,
                Parede(12, 0, 2550, 1900, 2550 + paredeMm), Parede(40, 0, 2550 + paredeMm, 150, 5700),
                Parede(41, 1750, 2550 + paredeMm, 1900, 5700), Parede(42, 0, 5700, 1900, 5850))
            .Com(Tipo3, pecas);

        [Theory]
        [InlineData(TipoDePeca.Chuveiro, 90, 0)]
        [InlineData(TipoDePeca.Chuveiro, 150, 0)]
        [InlineData(TipoDePeca.Chuveiro, 150, 200)]
        [InlineData(TipoDePeca.Chuveiro, 260, 0)]
        [InlineData(TipoDePeca.Pia, 150, 0)]
        [InlineData(TipoDePeca.Tanque, 150, 0)]
        [InlineData(TipoDePeca.Lavadora, 150, 0)]
        public void DeCostasEmAmbientesDiferentesSaoDois(TipoDePeca tipo, double paredeMm, double desalinhoMm)
        {
            var torre = DeCostas(paredeMm, Peca(tipo, 1100, 2150, 1500, 2550, 1),
                Peca(tipo, 1100 - desalinhoMm, 2550 + paredeMm, 1500 - desalinhoMm, 2950 + paredeMm, 2));
            foreach (double graus in new[] { 0.0, 30, 90 })
            {
                var aparelhos = Aparelhos(Analisar(torre.Embaralhado((int)graus), graus: graus));
                Assert.Equal(2, aparelhos.Length);
                Assert.Equal(2, aparelhos.Select(a => a.Ambiente).Distinct().Count());
            }
        }

        [Fact]
        public void DeCostasNaParedeSoltaNoMeioDoAmbienteSaoDois()
        {
            // O vestiário é um ambiente só: a parede de 800 mm não chega aos lados.
            var torre = Padrao().Com(Tipo3, Parede(51, 550, 1300, 1350, 1400)).Com(Tipo3, Chuveiro(950, 1200), Chuveiro(950, 1500, 10));
            var chuveiros = Aparelhos(Analisar(torre));
            Assert.Equal(2, chuveiros.Length);
            Assert.Equal(chuveiros[0].Ambiente, chuveiros[1].Ambiente);
        }

        [Fact]
        public void DosDoisLadosDeUmCaixilhoSaoDois()
        {
            // O caixilho vai do piso ao teto entre dois banheiros. Sem parede no meio, quem separa as peças é o ambiente.
            var torre = DeCostas(150).Com(Tipo3, Parede(12, 0, 2550, 700, 2700), Parede(18, 1700, 2550, 1900, 2700),
                Elemento(CategoriaDoPrisma.PortaOuJanela, 21, 700, 2550, 1700, 2700, 0, 2850)).Com(Tipo3, Chuveiro(1200));
            Assert.Equal(2, Aparelhos(Analisar(torre.Com(Tipo3, Chuveiro(1200, 2740, 10)))).Length);
            var clicado = Analisar(torre, clicados: new[] { (TipoDeAparelho.Chuveiro, new Ponto(1200, 2740, 0)) });
            Assert.Equal(new[] { false, true }, Aparelhos(clicado).Select(a => a.Clicado).OrderBy(c => c));
        }

        [Fact]
        public void PecaRepetidaContaUmaVezComOutroBanheiroDeCostas()
        {
            PecaLida conjunto = Peca(TipoDePeca.Chuveiro, 700, 1650, 1600, 2550, 1), ducha = Chuveiro(1150);
            foreach (var pecas in new[] { new[] { ducha, Chuveiro(1150, id: 10) }, new[] { conjunto, ducha } })
            {
                Assert.Single(Aparelhos(Analisar(DeCostas(150, pecas))));
                var aberto = Padrao().So(Tipo3, Banheiro().Skip(1).Take(3).Append(Laje()).ToArray()).Com(Tipo3, pecas);
                Assert.Equal(AmbientesDoPavimento.Fora, Assert.Single(Aparelhos(Analisar(aberto))).Ambiente);
            }
        }

        [Fact]
        public void CliqueNaoTiraOAparelhoDeCostas()
        {
            var torre = DeCostas(150, Chuveiro());
            var resultado = Analisar(torre, clicados: new[] { (TipoDeAparelho.Chuveiro, new Ponto(1400, 2720, 0)) });
            Assert.Equal(new[] { false, true }, Aparelhos(resultado).OrderBy(a => a.Clicado).Select(a => a.Clicado));
            Assert.Equal("Lidos: 1 chuveiro. Clicados: 1 chuveiro. Sem lugar: 0.", resultado.Resumo);
        }

        [Fact]
        public void RepetidosEmCadeiaFicamNaMediaDosTres()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro(600), Chuveiro(1150, id: 10), Chuveiro(890, id: 11));
            foreach (var planta in new[] { torre, torre.Embaralhado(7) })
                AssertPonto(Assert.Single(Assert.Single(Aparelhos(Analisar(planta))).Pontos), 880, 2530);
        }

        private static PecaLida NaParedeOeste(TipoDePeca tipo, double y, int id) => Peca(tipo, 150, y - 100, 350, y + 100, id);

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void TanqueELavadoraLongeSaoDois(double graus)
        {
            Aparelho[] ComDistancia(double mm) => Aparelhos(Analisar(Padrao().Com(Tipo3, NaParedeOeste(TipoDePeca.Tanque, 650, 1),
                NaParedeOeste(TipoDePeca.Lavadora, 650 + mm, 2)), graus: graus));
            Assert.Equal("Serviço 1", Assert.Single(ComDistancia(1500)).Nome);
            Assert.Equal(new[] { "Serviço 1", "Serviço 2" }, ComDistancia(1501).Select(a => a.Nome));
        }

        [Theory]
        [InlineData(true, 1250, 2400, 1750)]
        [InlineData(false, 250, 2100, 150)]
        public void ServicoMedeDoTanque(bool comTanque, double x, double y, double quinaX)
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Lavadora, 250, 1850, 850, 2350));
            if (comTanque) torre = torre.Com(Tipo3, Peca(TipoDePeca.Tanque, 1050, 1900, 1450, 2400));
            var local = Analisar(torre).Locais.First();
            AssertPonto(Assert.Single(Assert.Single(local.Lugar.Aparelhos).Pontos), x, y);
            Assert.Contains(local.Local.Retangulo, p => Math.Abs(p.X - quinaX) < Medida.Epsilon && Math.Abs(p.Y - 2550) < Medida.Epsilon);
        }

        [Fact]
        public void LavadoraLigaDoisTanquesMasSoOsTanquesDaoOsPontos()
        {
            var torre = Padrao().Com(Tipo3, NaParedeOeste(TipoDePeca.Tanque, 2250, 1), NaParedeOeste(TipoDePeca.Lavadora, 1350, 2),
                NaParedeOeste(TipoDePeca.Tanque, 450, 3));
            Aparelho servico = Assert.Single(Aparelhos(Analisar(torre)));
            Assert.Collection(servico.Pontos, p => AssertPonto(p, 170, 450), p => AssertPonto(p, 170, 2250));
        }

        [Fact]
        public void ParedeSeparaDoisServicosProximos()
        {
            var torre = Padrao().Com(Tipo3, Elemento(CategoriaDoPrisma.ParedeLeve, 51, 150, 1300, 1750, 1400, 0, 2850))
                .Com(Tipo3, NaParedeOeste(TipoDePeca.Tanque, 1000, 1), NaParedeOeste(TipoDePeca.Lavadora, 1700, 2));
            var servicos = Aparelhos(Analisar(torre));
            Assert.Equal(2, servicos.Length);
            Assert.NotEqual(servicos[0].Ambiente, servicos[1].Ambiente);
        }

        [Fact]
        public void CliqueSoSubstituiOLidoDoMesmoTipoAMenosDe300Mm()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro(600));
            Aparelho[] ComClique(double mm) => Aparelhos(Analisar(torre, clicados: new[]
            {
                (TipoDeAparelho.Pia, new Ponto(600, 2530, 0)), (TipoDeAparelho.Chuveiro, new Ponto(600 + mm, 2530, 0))
            }));
            var perto = ComClique(299);
            Assert.Equal(new[] { "Chuveiro 1", "Pia 1" }, perto.Select(a => a.Nome));
            Assert.All(perto, a => Assert.True(a.Clicado));
            AssertPonto(Assert.Single(perto[0].Pontos), 899, 2530);
            Assert.Equal(new[] { false, true, true }, ComClique(300).Select(a => a.Clicado));
        }

        [Fact]
        public void CliquesEmParedeVoltamAoAmbienteSemSeFundir()
        {
            var cliques = new[] { (TipoDeAparelho.Servico, new Ponto(1200, 2580, 0)), (TipoDeAparelho.Servico, new Ponto(1300, 2580, 0)) };
            var servicos = Aparelhos(Analisar(Padrao(), clicados: cliques));
            Assert.Equal(2, servicos.Length);
            AssertPonto(Assert.Single(servicos[0].Pontos), 1200, 2530);
            AssertPonto(Assert.Single(servicos[1].Pontos), 1300, 2530);
            Assert.NotEqual(AmbientesDoPavimento.Nenhum, servicos[0].Ambiente);
        }

        [Fact]
        public void NumeroPorTipoPorXDepoisYEmMilimetros()
        {
            var cliques = new[]
            {
                (TipoDeAparelho.Lavabo, new Ponto(1100, 500, 0)), (TipoDeAparelho.Lavabo, new Ponto(900.2, 2200, 0)),
                (TipoDeAparelho.Pia, new Ponto(1400, 2300, 0)), (TipoDeAparelho.Lavabo, new Ponto(900.4, 600, 0))
            };
            foreach (var lista in new[] { cliques, cliques.Reverse().ToArray() })
            {
                var resultado = Analisar(Padrao(), clicados: lista);
                // Os lavabos 1 e 3 dividem o shaft. A numeração continua sendo a dos pontos, antes da junção.
                Assert.Equal(new[] { "Pia 1", "Lavabo 1 e Lavabo 3", "Lavabo 2" },
                    resultado.Locais.Where(l => !l.Lugar.SegundaLinha).Select(l => l.Lugar.Nome));
                var aparelhos = Aparelhos(resultado).OrderBy(a => a.Tipo).ThenBy(a => a.Numero).ToList();
                Assert.Equal(new[] { "Pia 1", "Lavabo 1", "Lavabo 2", "Lavabo 3" }, aparelhos.Select(a => a.Nome));
                Assert.Equal(new[] { 2300.0, 600, 2200, 500 }, aparelhos.Select(a => a.Pontos[0].Y));
            }
        }
    }
}
