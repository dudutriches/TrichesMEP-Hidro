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

        [Theory]
        [InlineData(0)]
        [InlineData(31)]
        [InlineData(90)]
        public void AntecipaAParadaAlinhandoAPontaComAParedeDeBaixo(double graus)
        {
            var linhas = Analisar(Torre.Embaralhado((int)graus), larguraMm: 400, graus: graus).Locais;
            Assert.Equal(new[] { false, true }, linhas.Select(l => l.Lugar.SegundaLinha));
            var nova = linhas[0];
            Assert.True(nova.Descida.ChegaAoFim);
            Assert.Empty(nova.Descida.DeFora);
            Assert.Contains("evita desvio em " + Primeiro, nova.Lugar.Nome);
            Assert.Equal(1050, Girado(nova.Local.Centro, -graus, default).X, 3);
            Assert.Equal(150, nova.Lugar.DistanciaMm.Value, 3);
            Assert.Equal(Primeiro, linhas[1].Descida.Pavimento);
            Assert.Equal(MotivoDaDescida.LongeDaParede, linhas[1].Descida.Obstaculo.Motivo);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void EvitaAPortaNoTerreoSemInvadirABordaDoVao(double graus)
        {
            var torre = Padrao().Com(Tipo3, Chuveiro(1550))
                .Com(Terreo, Elemento(CategoriaDoPrisma.PortaOuJanela, 21, 1100, 2550, 1850, 2700, 0, 2100));
            var linhas = Analisar(torre.Embaralhado((int)graus), larguraMm: 400, graus: graus).Locais;
            Assert.True(linhas[0].Descida.ChegaAoFim);
            Assert.Equal(1100, linhas[0].Local.Retangulo.Max(p => Girado(p, -graus, default).X), 3);
            Assert.Equal(Terreo, linhas[1].Descida.Pavimento);
            Assert.Equal(MotivoDaDescida.Porta, linhas[1].Descida.Obstaculo.Motivo);
        }

        [Fact]
        public void DoisTubosPassamMasOFechamentoNaoCabeEntreAsPortas()
        {
            var torre = Padrao().Com(Tipo3, Chuveiro(1550)).Com(Terreo,
                Elemento(CategoriaDoPrisma.PortaOuJanela, 21, 1100, 2550, 1850, 2700, 0, 2100),
                Elemento(CategoriaDoPrisma.PortaOuJanela, 22, 150, 2550, 800, 2700, 0, 2100));
            var linha = Analisar(torre, larguraMm: 400).Locais.First();
            Assert.Equal(Terreo, linha.Descida.Pavimento);
            Assert.Equal(MotivoDaDescida.Porta, linha.Descida.Obstaculo.Motivo);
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
            Assert.Equal(Primeiro, Analisar(torre, larguraMm: 400).Locais.First().Descida.Pavimento);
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
                Assert.Equal(Primeiro, resultado.Locais.First().Descida.Pavimento);
        }

        [Fact]
        public void NaoSeparaDoisAparelhosQueDividemOCanto()
        {
            var cliques = new[] { (TipoDeAparelho.Pia, new Ponto(1470, 2460, 0)) };
            var linha = Analisar(Torre, larguraMm: 400, clicados: cliques).Locais.First();
            Assert.Equal(2, linha.Lugar.Aparelhos.Count);
            Assert.Equal(Primeiro, linha.Descida.Pavimento);
        }

        [Fact]
        public void NaoTrocaPorUmaDescidaEmCimaDeBancada()
        {
            var torre = Torre.Com(Tipo2, Peca(TipoDePeca.Bancada, 850, 2100, 1250, 2550));
            Assert.Equal(Primeiro, Analisar(torre, larguraMm: 400).Locais.First().Descida.Pavimento);
        }

        [Fact]
        public void DistingueAMesmaBancadaDeOutraPecaNoMesmoAndar()
        {
            var mesma = Torre.Com(Tipo2, Peca(TipoDePeca.Bancada, 840, 2100, 1750, 2550, 91));
            var duas = Torre.Com(Tipo2, Peca(TipoDePeca.Bancada, 840, 2100, 1290, 2550, 92),
                Peca(TipoDePeca.Bancada, 1300, 2100, 1750, 2550, 91));
            var direta = Analisar(mesma, larguraMm: 400).Locais.First().Descida;
            Assert.True(direta.ChegaAoFim);
            Assert.Contains(direta.Avisos, a => a.Motivo == MotivoDaDescida.Bancada);
            Assert.Equal(Primeiro, Analisar(duas, larguraMm: 400).Locais.First().Descida.Pavimento);
        }

        [Fact]
        public void NaoPromoveQuandoFaltaArquiteturaOuEstruturaDepoisDaParada()
        {
            var suposta = new Prisma(Laje().Referencia, CategoriaDoPrisma.LajeSuposta, Laje().Regiao, -150, 0);
            foreach (var torre in new[] { Torre.So(Terreo, Laje()), Torre.Com(Terreo, suposta) })
                Assert.Equal(Primeiro, Analisar(torre, larguraMm: 400).Locais.First().Descida.Pavimento);
        }
    }
}
