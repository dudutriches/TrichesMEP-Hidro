using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class AntecipacaoDoTipoTests
    {
        // O canto de cima ocupa x de 1350 a 1750. No primeiro andar só há apoio no meio da parede de cima.
        private static PredioEmTorre Torre => Padrao().Com(Tipo3, Chuveiro())
            .So(Primeiro, Laje(), Parede(71, 700, 2100, 850, 2700));

        private static void AssertNaoEvita(ResultadoDaAnalise resultado, string para = Primeiro)
        {
            Assert.Equal(para, resultado.Locais.First().Descida.Pavimento);
            Assert.DoesNotContain(resultado.Locais, l => l.Lugar.Nome.Contains("evita desvio"));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(31)]
        [InlineData(90)]
        public void MostraEmbaixoOLugarSoltoQueAlinhaAPontaComAParedeDeBaixo(double graus)
        {
            var linhas = Analisar(Torre.Embaralhado((int)graus), larguraMm: 400, graus: graus).Locais;
            Assert.Equal(new[] { false, true }, linhas.Select(l => l.Lugar.SegundaLinha));
            // Solto no meio da parede, ele não toma a vez do canto de duas paredes.
            Assert.Equal("Chuveiro 1", linhas[0].Lugar.Nome);
            Assert.Equal(Primeiro, linhas[0].Descida.Pavimento);
            Assert.Equal(MotivoDaDescida.LongeDaParede, linhas[0].Descida.Obstaculo.Motivo);
            var solto = linhas[1];
            Assert.True(solto.Descida.ChegaAoFim);
            Assert.Empty(solto.Descida.DeFora);
            Assert.Equal("Chuveiro 1 na mesma parede · evita desvio em " + Primeiro, TextoDeShafts.DoLocal(solto));
            Assert.Equal(1050, Girado(solto.Local.Centro, -graus, default).X, 3);
            Assert.Equal(150, solto.Lugar.DistanciaMm.Value, 3);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void OCantoAteUmMetroQueChegaASaidaVemNoLugarDoSolto(double graus)
        {
            // A porta fica embaixo da quina NE. O canto NO, de x = 150 a 550, está a 1 m do chuveiro e chega à saída.
            var torre = Padrao().Com(Tipo3, Chuveiro(1550))
                .Com(Terreo, Elemento(CategoriaDoPrisma.PortaOuJanela, 21, 1100, 2550, 1850, 2700, 0, 2100));
            var linhas = Analisar(torre.Embaralhado((int)graus), larguraMm: 400, graus: graus).Locais;
            Assert.Equal(new[] { "Chuveiro 1", "outro canto de Chuveiro 1" }, linhas.Select(TextoDeShafts.DoLocal));
            Assert.Equal(Terreo, linhas[0].Descida.Pavimento);
            Assert.True(linhas[1].Descida.ChegaAoFim);
            Assert.Equal(1000, linhas[1].Lugar.DistanciaMm.Value, 3);
        }

        [Fact]
        public void ATrocaDeCantoNaoEscondeOutroCantoMelhor()
        {
            // Banheiro de 1000 × 1200 mm. A viga do Primeiro toma a quina NE, a 50 mm. A SE, a 350 mm, evita o desvio e passa sobre a mesma
            // bancada. A NO, longe demais para a troca, chega à saída sem ela.
            var torre = Padrao().Com(Tipo3, Parede(51, 650, 150, 750, 2550), Parede(52, 750, 1250, 1750, 1350))
                .Com(Tipo2, Peca(TipoDePeca.Bancada, 1200, 1300, 1750, 2550))
                .Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 81, 1200, 2100, 1900, 2700, -500, 0));
            var linhas = Analisar(torre, larguraMm: 400, clicados: new[] { (TipoDeAparelho.Lavabo, new Ponto(1700, 2100, 0)) }).Locais;
            Assert.Equal(new[] { "Lavabo 1 · evita desvio em " + Primeiro, "outro canto de Lavabo 1", "outro canto de Lavabo 1" },
                linhas.Select(TextoDeShafts.DoLocal));
            Assert.Equal(new[] { true, false, true }, linhas.Select(l => l.Descida.ChegaAoFim));
            Assert.Empty(linhas[2].Descida.Avisos);
        }

        [Fact]
        public void OCantoSemVentilacaoNaoTomaAVezDoVentilado()
        {
            // O mesmo banheiro e a mesma viga. Com uma bacia no Térreo, só a quina NE recebe o tubo de ventilação.
            var torre = Padrao().Com(Tipo3, Parede(51, 650, 150, 750, 2550), Parede(52, 750, 1250, 1750, 1350))
                .Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 81, 1200, 2100, 1900, 2700, -500, 0))
                .Com(Terreo, Peca(TipoDePeca.Bacia, 1300, 5300, 1700, 5700));
            var linhas = Analisar(torre, larguraMm: 400, clicados: new[] { (TipoDeAparelho.Lavabo, new Ponto(1700, 2100, 0)) }).Locais;
            Assert.Equal(new[] { "Lavabo 1", "outro canto de Lavabo 1" }, linhas.Select(TextoDeShafts.DoLocal));
            Assert.Equal(new[] { false, true }, linhas.Select(l => l.Descida.ChegaAoFim));
            Assert.Equal(new[] { true, false }, linhas.Select(l => l.Descida.Tubos.Any(t => t.Rede == RedeDaPrumada.Ventilacao)));
        }

        [Fact]
        public void OCantoQueAvancaMaisNoBanheiroNaoTomaAVez()
        {
            // Banheiro de 800 × 1200 mm. O canto do lado do lavabo entra 100 mm na parede e só avança 20 mm. O outro chega à saída, mas avança
            // o shaft inteiro.
            var torre = Padrao().Com(Tipo3, Parede(51, 850, 150, 950, 2550), Parede(52, 950, 1250, 1750, 1350),
                Elemento(CategoriaDoPrisma.Pilar, 60, 950, 2300, 1050, 2550, 0, 2850));
            var linhas = Analisar(torre, larguraMm: 400, clicados: new[] { (TipoDeAparelho.Lavabo, new Ponto(1200, 1600, 0)) }).Locais;
            Assert.Equal(new[] { "Lavabo 1 · Parede 51 (ARQ), face leste · recuo de 100 mm, avança 20 mm", "outro canto de Lavabo 1" },
                linhas.Select(TextoDeShafts.DoLocal));
            Assert.Equal(new[] { false, true }, linhas.Select(l => l.Descida.ChegaAoFim));
        }

        /// <summary>Banheiro de 1000 × 1200 mm, com a viga do Primeiro sob as duas quinas da direita. Cada lavabo passa para a quina da
        /// esquerda do seu lado, e quem já tem o shaft não guarda a outra para si.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void QuemJaTemOShaftNaoTiraOCantoDoVizinho(int inserido)
        {
            var torre = new[] { Tipo3, Tipo2, Primeiro, Terreo }.Aggregate(Padrao(), (t, nivel) =>
                    t.Com(nivel, Parede(51, 650, 150, 750, 2550), Parede(52, 750, 1250, 1750, 1350)))
                .Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 81, 1200, 1250, 1900, 2700, -500, 0));
            var cliques = new[] { (TipoDeAparelho.Lavabo, new Ponto(1300, 2110, 0)), (TipoDeAparelho.Lavabo, new Ponto(1300, 1790, 0)) };
            ResultadoDaAnalise Resultado(params ShaftExistente[] shafts) =>
                Analisar(torre, larguraMm: 400, clicados: cliques, existentes: shafts);
            LocalAnalisado[] Linhas(ResultadoDaAnalise r) => r.Locais.Where(l => !l.Lugar.SegundaLinha).OrderBy(l => l.Lugar.Aparelhos[0].Nome).ToArray();
            var original = Resultado();
            var antes = Linhas(original);
            Assert.Equal(2, antes.Length);
            Assert.All(antes, l => Assert.EndsWith("evita desvio em " + Primeiro, TextoDeShafts.DoLocal(l)));

            var depois = Linhas(Resultado(ShaftsInseridosTests.NoModelo(ShaftsInseridosTests.Inserir(original, antes[inserido]).Single())));
            Assert.Equal("SH-01", depois[inserido].Verificacao.JaInserido);
            ShaftsInseridosTests.MesmoRetangulo(antes[1 - inserido].Local.Retangulo, depois[1 - inserido].Local.Retangulo);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void EvitaAPortaNoTerreoSemInvadirABordaDoVao(double graus)
        {
            // O canto NO fica a mais de 1 m.
            var torre = Padrao().Com(Tipo3, Chuveiro(1551))
                .Com(Terreo, Elemento(CategoriaDoPrisma.PortaOuJanela, 21, 1100, 2550, 1850, 2700, 0, 2100));
            var linhas = Analisar(torre.Embaralhado((int)graus), larguraMm: 400, graus: graus).Locais;
            Assert.True(linhas[1].Descida.ChegaAoFim);
            Assert.Equal(1100, linhas[1].Local.Retangulo.Max(p => Girado(p, -graus, default).X), 3);
            Assert.Equal(Terreo, linhas[0].Descida.Pavimento);
            Assert.Equal(MotivoDaDescida.Porta, linhas[0].Descida.Obstaculo.Motivo);
        }

        [Fact]
        public void DoisTubosPassamMasOFechamentoNaoCabeEntreAsPortas()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro(1550)).Com(Terreo,
                Elemento(CategoriaDoPrisma.PortaOuJanela, 21, 1100, 2550, 1850, 2700, 0, 2100),
                Elemento(CategoriaDoPrisma.PortaOuJanela, 22, 150, 2550, 800, 2700, 0, 2100));
            AssertNaoEvita(Analisar(torre, larguraMm: 400), Terreo);
        }

        [Fact]
        public void PrefereOutroCantoQueEvitaAVigaSemAumentarMuitoORamal()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro(1100))
                .Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 81, 1000, 2100, 1900, 2700, -500, 0));
            var linhas = Analisar(torre, larguraMm: 400).Locais;
            Assert.True(linhas[0].Descida.ChegaAoFim);
            Assert.Equal(350, linhas[0].Local.Centro.X, 3);
            Assert.Equal(MotivoDaDescida.Estrutura, linhas[1].Descida.Obstaculo.Motivo);
        }

        [Fact]
        public void ResolverUmaParadaNaoBastaQuandoHaOutraAbaixo()
        {
            var torre = Torre.Com(Terreo, Elemento(CategoriaDoPrisma.Viga, 80, 830, 2100, 1290, 2700, -500, 0));
            AssertNaoEvita(Analisar(torre, larguraMm: 400));
        }

        [Fact]
        public void RespeitaAreaProibidaLocalJaInseridoEPontoManual()
        {
            var area = Regiao(900, 2410, 1100, 2550);
            var existente = new ShaftExistente("SH-01", SituacaoDoShaft.Aprovado, area.Contorno);
            foreach (var resultado in new[]
            {
                Analisar(Torre.ComAreaSemShaft(Tipo3, area), larguraMm: 400),
                Analisar(Torre.ComAreaSemTubo(area), larguraMm: 400),
                Analisar(Torre, larguraMm: 400, existentes: new[] { existente }),
                Analisar(Torre, larguraMm: 400, meus: new[] { new Ponto(1020, 2490, 0) })
            })
                AssertNaoEvita(resultado);
        }

        [Fact]
        public void NaoSeparaDoisAparelhosQueDividemOCanto()
        {
            var cliques = new[] { (TipoDeAparelho.Pia, new Ponto(1470, 2460, 0)) };
            var resultado = Analisar(Torre, larguraMm: 400, clicados: cliques);
            Assert.Equal(2, resultado.Locais.First().Lugar.Aparelhos.Count);
            AssertNaoEvita(resultado);
        }

        [Fact]
        public void NaoTrocaPorUmaDescidaEmCimaDeBancada()
        {
            var torre = Torre.Com(Tipo2, Peca(TipoDePeca.Bancada, 850, 2100, 1250, 2550));
            AssertNaoEvita(Analisar(torre, larguraMm: 400));
        }

        [Fact]
        public void DistingueAMesmaBancadaDeOutraPecaNoMesmoAndar()
        {
            var mesma = Torre.Com(Tipo2, Peca(TipoDePeca.Bancada, 840, 2100, 1750, 2550, 91));
            var duas = Torre.Com(Tipo2, Peca(TipoDePeca.Bancada, 840, 2100, 1290, 2550, 92),
                Peca(TipoDePeca.Bancada, 1300, 2100, 1750, 2550, 91));
            var direta = Analisar(mesma, larguraMm: 400).Locais.Last().Descida;
            Assert.True(direta.ChegaAoFim);
            Assert.Contains(direta.Avisos, a => a.Motivo == MotivoDaDescida.Bancada);
            AssertNaoEvita(Analisar(duas, larguraMm: 400));
        }

        [Fact]
        public void NaoPromoveQuandoFaltaArquiteturaOuEstruturaDepoisDaParada()
        {
            var suposta = new Prisma(Laje().Referencia, CategoriaDoPrisma.LajeSuposta, Laje().Regiao, -150, 0);
            foreach (var torre in new[] { Torre.So(Terreo, Laje()), Torre.Com(Terreo, suposta) })
                AssertNaoEvita(Analisar(torre, larguraMm: 400));
        }
    }
}
