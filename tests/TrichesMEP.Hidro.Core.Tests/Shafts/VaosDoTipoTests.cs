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
    }
}
