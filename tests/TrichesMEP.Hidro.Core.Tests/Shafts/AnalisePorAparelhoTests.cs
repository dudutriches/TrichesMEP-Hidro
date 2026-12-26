using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class AnalisePorAparelhoTests
    {
        private static PredioEmTorre Torre => Padrao().Com(Tipo3, Chuveiro());

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void ChuveiroRecebeOCantoMaisPerto(double graus)
        {
            var linha = Analisar(Torre.Embaralhado((int)graus), graus: graus).Locais.First();
            Assert.Equal("Chuveiro 1", TextoDeShafts.DoLocal(linha));
            Assert.Equal(0, linha.Lugar.DistanciaMm.Value, 5);
            Assert.False(linha.Lugar.VaoFechado);
            Assert.True(linha.Descida.ChegaAoFim);
            Assert.Equal(new[] { RedeDaPrumada.Esgoto, RedeDaPrumada.Pluvial }, linha.Descida.Tubos.Select(t => t.Rede));
            Assert.Equal(750, linha.Local.Dimensoes.LarguraMm);
            Assert.Equal(120, linha.Local.Dimensoes.ProfundidadeMm);
            var centro = Girado(linha.Local.Centro, -graus, default);
            Assert.Equal(1375, centro.X, 3);
            Assert.Equal(2490, centro.Y, 3);
        }

        [Theory]
        [InlineData(false, 460)]
        [InlineData(true, 570)]
        public void ShaftCresceParaQuatroTubos(bool comBacia, double largura)
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Pia, 1300, 2350, 1500, 2550));
            if (comBacia) torre = torre.Com(Primeiro, Peca(TipoDePeca.Bacia, 600, 700, 900, 1100));
            var linha = Analisar(torre, esgoto: 3).Locais.First();
            Assert.Equal(largura, linha.Local.Dimensoes.LarguraMm);
            Assert.Equal(3, linha.Descida.Tubos.Count(t => t.Rede == RedeDaPrumada.Gordura));
            Assert.Equal(comBacia, linha.Descida.Tubos.Any(t => t.Rede == RedeDaPrumada.Ventilacao));
        }

        [Fact]
        public void DigitadoJustoDeixaAVentilacaoDeFora()
        {
            var linha = Analisar(Torre.Com(Primeiro, Peca(TipoDePeca.Bacia, 600, 700, 900, 1100)), 240, 120).Locais.First();
            Assert.Equal(RedeDaPrumada.Ventilacao, Assert.Single(linha.Descida.DeFora).Rede);
            Assert.Equal(2, linha.Descida.Tubos.Count);
        }

        [Fact]
        public void TamanhoDigitadoPequenoERecusado()
        {
            var erro = Assert.Throws<ArgumentException>(() => Analisar(Torre, 200, 120));
            Assert.Equal("Os tubos não cabem no shaft de 200 × 120 mm. O mínimo é 233,2 × 101,6 mm.", erro.Message);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void EmpateDaOCantoDaEsquerda(double graus)
        {
            var linha = Analisar(Padrao().Com(Tipo3, Chuveiro(950)), graus: graus).Locais.First();
            Assert.True(Girado(linha.Local.Centro, -graus, default).X < 950);
        }

        [Theory]
        [InlineData(2480, 0)]
        [InlineData(2500, 230)]
        public void LoucaRaspadaNaoConta(double fim, double distancia)
        {
            var linha = Analisar(Torre.Com(Tipo3, Peca(TipoDePeca.Lavatorio, 1100, 2100, 1500, fim))).Locais.First();
            Assert.Equal(distancia, linha.Lugar.DistanciaMm.Value, 4);
            Assert.DoesNotContain(linha.Avisos, a => a.Contains("lavatório"));
        }

        [Fact]
        public void BancadaSemReferenciaConservaOAviso()
        {
            var bancada = new PecaLida(TipoDePeca.Bancada, Regiao(1000, 1750, 1750, 2550), 0, 800, null);
            var linha = Analisar(Torre.Com(Tipo3, bancada)).Locais.First();
            Assert.Contains("em cima de bancada: confira", linha.Avisos);
        }

        [Fact]
        public void BancadaSoAvisa()
        {
            var linha = Analisar(Torre.Com(Tipo3, Peca(TipoDePeca.Bancada, 1000, 1750, 1750, 2550))).Locais.First();
            Assert.Equal(0, linha.Lugar.DistanciaMm.Value, 4);
            Assert.Contains("em cima de bancada 88: confira", linha.Avisos);
        }
    }
}
