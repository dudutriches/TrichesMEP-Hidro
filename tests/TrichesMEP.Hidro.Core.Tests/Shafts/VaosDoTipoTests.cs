using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class VaosDoTipoTests
    {
        [Theory]
        [InlineData(115, true, true, 0, 150)]
        [InlineData(115, true, true, 30, 150)]
        [InlineData(120, true, true, 0, 120)]
        [InlineData(115, false, true, 0, 115)]
        [InlineData(115, true, false, 0, 115)]
        public void VaoComEspacoParaABolsaQuandoADescidaPara(int fundo, bool para, bool temOutro, int graus, int esperado)
        {
            var torre = NoCanto(600, fundo);
            if (temOutro)
                torre = torre.Com(Tipo3, Parede(33, 150, 2350, 750, 2400), Parede(34, 750, 2350, 800, 2550));
            if (para) torre = torre.ComAreaSemShaft(Primeiro, Regiao(950, 2200, 1900, 2650));
            var linha = Analisar(torre, graus: graus).Locais.First();
            Assert.True(linha.Lugar.VaoFechado);
            Assert.Equal(esperado, linha.Local.Dimensoes.ProfundidadeMm, 3);
            Assert.Equal(!para || esperado == 150, linha.Descida.ChegaAoFim);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void VaoFechadoVemAntesDoCanto(double graus)
        {
            var linha = Analisar(NoCanto().Embaralhado(14), graus: graus).Locais.First();
            Assert.True(linha.Lugar.VaoFechado);
            Assert.Contains("vão fechado na arquitetura: confira se é shaft", linha.Avisos);
            Assert.Equal(750, linha.Local.Dimensoes.LarguraMm, 3);
        }

        [Fact]
        public void VaoComLugarParaUmTuboDesceComEle()
        {
            var linha = Analisar(NoCanto(160, 160)).Locais.First();
            Assert.True(linha.Lugar.VaoFechado);
            Assert.Equal(RedeDaPrumada.Esgoto, Assert.Single(linha.Descida.Tubos).Rede);
            Assert.Equal(RedeDaPrumada.Pluvial, Assert.Single(linha.Descida.DeFora).Rede);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void VaoFundoComVigaNaFrenteDesceJuntoDaParede(double graus)
        {
            var torre = NoCanto(700, 450).Com(Tipo3, Elemento(CategoriaDoPrisma.Viga, 71, 500, 1500, 1900, 2325, -500, 0));
            var linha = Analisar(torre, graus: graus).Locais.First();
            Assert.True(linha.Lugar.VaoFechado);
            Assert.Equal(450, linha.Local.Dimensoes.ProfundidadeMm, 3);
            Assert.True(linha.Descida.ChegaAoFim);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void BlocoDeParedeValeComoVao(double graus)
        {
            var torre = Padrao().Com(Tipo3, Chuveiro(y: 2330)).Com(Tipo3, Parede(40, 950, 2430, 1750, 2550));
            var linha = Analisar(torre, graus: graus).Locais.First();
            Assert.True(linha.Lugar.VaoFechado);
            Assert.Equal(20, linha.Lugar.DistanciaMm.Value, 2);
            Assert.Equal(800, linha.Local.Dimensoes.LarguraMm, 3);
            Assert.Contains("bloco de parede na arquitetura: confira se é shaft", linha.Avisos);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void VaoDoAmbienteAoLadoServe(double graus)
        {
            var linha = Analisar(AoNorte(false), graus: graus).Locais.First();
            Assert.True(linha.Lugar.VaoFechado);
            Assert.Contains("vão do ambiente ao lado: confira", linha.Avisos);
            Assert.Equal(170, linha.Lugar.DistanciaMm.Value, 2);
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(380, true)]
        [InlineData(2000, true)]
        [InlineData(2001, false)]
        public void BlocoVizinhoExigeAparelhoNoAmbienteDono(double distancia, bool serve)
        {
            var torre = AoNorte(true);
            if (distancia > 0) torre = torre.Com(Tipo3, Peca(TipoDePeca.Lavatorio, 1200, 2720 + distancia, 1400, 2920 + distancia));
            var linha = Analisar(torre).Locais.First();
            Assert.Equal(serve, linha.Lugar.VaoFechado);
            if (serve) Assert.Contains("bloco do ambiente ao lado: confira", linha.Avisos);
        }

        [Fact]
        public void CliqueNoDonoHabilitaOBlocoVizinho()
        {
            var linha = Analisar(AoNorte(true), clicados: new[] { (TipoDeAparelho.Pia, new Ponto(1300, 3200, 0)) }).Locais.First();
            Assert.True(linha.Lugar.VaoFechado);
        }

        [Fact]
        public void VaoEmAreaMarcadaNaoConta()
        {
            var area = Regiao(1000, 2430, 1750, 2550);
            foreach (var torre in new[] { NoCanto().ComAreaSemShaft(Tipo3, area), NoCanto().ComAreaSemTubo(area), NoCanto().ComVaga(Tipo3, area) })
                Assert.False(Analisar(torre).Locais.First().Lugar.VaoFechado);
        }

        [Fact]
        public void AparelhoEmAmbienteAbertoUsaOVao()
        {
            var torre = Padrao().So(Tipo3, Banheiro().Skip(1).Take(3).Append(Laje()).ToArray())
                .Com(Tipo3, Parede(31, 1000, 2380, 1750, 2430), Parede(32, 950, 2380, 1000, 2550)).Com(Tipo3, Chuveiro(y: 2280));
            var linha = Analisar(torre).Locais.First();
            Assert.True(linha.Lugar.VaoFechado);
            Assert.DoesNotContain(linha.Avisos, a => a.Contains("ambiente ao lado"));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void VaoSemDonoNaoPassaAFrenteDoMaisPerto(double graus)
        {
            // Cozinha aberta para o norte e o leste. O vão da parede sul é do banheiro que o vê por trás; o da parede oeste só é visto
            // de fora do prédio e não tem dono.
            Prisma[] semDono = { Parede(61, -500, 900, -400, 1700), Parede(62, -400, 900, -100, 1000), Parede(63, -400, 1600, -100, 1700) };
            var perto = Padrao().So(Tipo3, Laje(), Parede(51, -100, -100, 3000, 0), Parede(52, -100, 0, 0, 3000),
                    Parede(53, 900, -350, 1700, -300), Parede(54, 900, -300, 1000, -100), Parede(55, 1600, -300, 1700, -100),
                    Parede(56, -100, -2500, 0, -100), Parede(57, 2900, -2500, 3000, -100), Parede(58, -100, -2600, 3000, -2500),
                    Elemento(CategoriaDoPrisma.PortaOuJanela, 59, 1500, -2600, 2200, -2500, 0, 2100))
                .Com(Tipo3, Peca(TipoDePeca.Pia, 1000, 0, 1600, 500));

            var linha = Analisar(perto.Com(Tipo3, semDono).Embaralhado((int)graus), graus: graus).Locais.First();
            Assert.True(linha.Lugar.VaoFechado);
            Assert.Equal(120, linha.Lugar.DistanciaMm.Value, 2);
            Assert.Contains("vão do ambiente ao lado: confira", linha.Avisos);

            var sozinho = Analisar(perto.So(Tipo3, Laje(), Parede(51, -100, -100, 3000, 0), Parede(52, -100, 0, 0, 3000))
                .Com(Tipo3, semDono), graus: graus).Locais.First();
            Assert.True(sozinho.Lugar.VaoFechado);
            Assert.DoesNotContain(sozinho.Avisos, a => a.Contains("ambiente ao lado"));
        }
    }
}
