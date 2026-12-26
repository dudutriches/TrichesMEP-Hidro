using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class CantosDoTipoTests
    {
        private static Prisma Pilar() => Elemento(CategoriaDoPrisma.Pilar, 71, 300, 1270, 1050, 1470, 0, 2850);

        [Theory]
        [InlineData(0)]
        [InlineData(31)]
        [InlineData(90)]
        public void AceitaAFrenteDoPilarSemSegundaParede(double graus)
        {
            // Reserva a passagem à direita para que só a frente do pilar possa receber o shaft.
            var torre = Padrao().Com(Tipo3, Pilar()).Com(Tipo3, Chuveiro(700, 1700))
                .ComAreaSemShaft(Tipo3, Regiao(1051, 1200, 1740, 1500));
            var resultado = Analisar(torre, graus: graus);
            AssertCanto(resultado, graus, 675, 1530);
            var linha = Assert.Single(resultado.Locais, l => !l.Lugar.SegundaLinha);
            Assert.Contains("enchimento frontal", TextoDeShafts.DoLocal(linha));
            Assert.Contains(Pilar().Referencia, TextoDeShafts.DoLocal(linha));
        }

        [Fact]
        public void NaoConfundeParedeAfastadaComAcabamentoDoPilar()
        {
            var parede = Parede(77, 150, 1200, 1750, 1520);
            var torre = Padrao().Com(Tipo3, Pilar(), parede).Com(Tipo3, Chuveiro(700, 1700));
            var resultado = Analisar(torre);
            Assert.NotEmpty(resultado.Locais);
            Assert.DoesNotContain(resultado.Locais, l => TextoDeShafts.DoLocal(l).Contains("enchimento"));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(31)]
        [InlineData(90)]
        public void ProlongaALateralComAProfundidadeNaFaceCurta(double graus)
        {
            var torre = Padrao().Com(Tipo3, Pilar()).Com(Tipo3, Chuveiro(1440, 1290));
            var resultado = Analisar(torre, larguraMm: 500, graus: graus);
            AssertCanto(resultado, graus, 1300, 1330, 500);
            var linha = Assert.Single(resultado.Locais, l => !l.Lugar.SegundaLinha);
            Assert.Contains("enchimento lateral", TextoDeShafts.DoLocal(linha));
            Assert.True(linha.Descida.Vencidos > 0);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(31)]
        public void LeOAlinhamentoDoPilarAtrasDoAcabamentoSemEntrarNaParede(double graus)
        {
            var parede = Parede(77, 150, 1250, 1750, 1490);
            var torre = Padrao().Com(Tipo3, Pilar(), parede).Com(Tipo3, Chuveiro(700, 1700));
            var resultado = Analisar(torre, graus: graus);
            AssertCanto(resultado, graus, 675, 1550);
            var linha = Assert.Single(resultado.Locais, l => !l.Lugar.SegundaLinha);
            Assert.Equal(parede.Referencia, linha.Local.Apoio);
            Assert.Contains(Pilar().Referencia, TextoDeShafts.DoLocal(linha));
        }

        [Fact]
        public void AreaProibidaContinuaValendoNoEnchimento()
        {
            var torre = Padrao().Com(Tipo3, Pilar()).Com(Tipo3, Chuveiro(700, 1700))
                .ComAreaSemShaft(Tipo3, Regiao(160, 950, 1740, 1620));
            var resultado = Analisar(torre);
            Assert.NotEmpty(resultado.Locais);
            Assert.DoesNotContain(resultado.Locais, l => TextoDeShafts.DoLocal(l).Contains("enchimento"));
        }

        private static void AssertCanto(ResultadoDaAnalise resultado, double graus, double x, double y, double larguraMm = 750)
        {
            LocalAnalisado linha = Assert.Single(resultado.Locais, l => !l.Lugar.SegundaLinha);
            Assert.False(linha.Lugar.VaoFechado);
            Ponto centro = Girado(linha.Local.Centro, -graus, default);
            Assert.Equal(x, centro.X, 3);
            Assert.Equal(y, centro.Y, 3);
            Assert.Equal(larguraMm, linha.Local.Dimensoes.LarguraMm, 3);
            Assert.Equal(120, linha.Local.Dimensoes.ProfundidadeMm, 3);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void NaoFicaEmFrenteAPorta(double graus)
        {
            // A porta ocupa os dois lugares da quina sudoeste. O mais perto que sobra fica na mesma parede.
            PredioEmTorre torre = Padrao().Com(Tipo3, Chuveiro(300, 250));
            AssertCanto(Analisar(torre, graus: graus), graus, 1375, 210);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void JanelaQueAvancaUmCentimetroNaoTira(double graus)
        {
            PredioEmTorre ComJanela(double fimMm) => Padrao().Com(Tipo3, Chuveiro())
                .Com(Tipo3, Elemento(CategoriaDoPrisma.PortaOuJanela, 21, 400, 2550, fimMm, 2700, 900, 2100));

            AssertCanto(Analisar(ComJanela(1010), graus: graus), graus, 1375, 2490);
            AssertCanto(Analisar(ComJanela(1025).Embaralhado(12), graus: graus), graus, 1690, 2175);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void VidroDeBoxNaoTira(double graus)
        {
            PredioEmTorre torre = Padrao().Com(Tipo3, Chuveiro(), Peca(TipoDePeca.Box, 1050, 1950, 1060, 2550));
            AssertCanto(Analisar(torre, graus: graus), graus, 1375, 2490);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void ParedeEscondeOCanto(double graus)
        {
            // Os dois centros da quina nordeste estão atrás da divisória, mas no mesmo ambiente do chuveiro.
            ResultadoDaAnalise ComDivisoria(double espessuraMm) => Analisar(Padrao().Com(Tipo3,
                Elemento(CategoriaDoPrisma.ParedeLeve, 22, 1280, 1940, 1610, 1940 + espessuraMm, 0, 2850)),
                clicados: new[] { (TipoDeAparelho.Chuveiro, new Ponto(1400, 1800, 0)) }, graus: graus);

            AssertCanto(ComDivisoria(60), graus, 1690, 2175);
            AssertCanto(ComDivisoria(61), graus, 525, 2490);
        }

        // Só a face norte tem comprimento para receber o shaft. A parede curta só serve de encosto para a ponta.
        private static PredioEmTorre UmaQuina(double faceMm, double encostoMm = 250, double y = 2550) =>
            Padrao().So(Tipo3, Laje(),
                Elemento(CategoriaDoPrisma.ParedeEstrutural, 12, 1750 - faceMm, y, 1750, y + 150, 0, 2850),
                Elemento(CategoriaDoPrisma.ParedeLeve, 14, 1750, y - encostoMm, 1900, y, 0, 2850));

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void ShaftEncurtaAteCaber(double graus)
        {
            ResultadoDaAnalise NaFace(double mm, int esgoto = 1) =>
                Analisar(UmaQuina(mm).Com(Tipo3, Chuveiro()), esgoto: esgoto, graus: graus);

            AssertCanto(NaFace(620), graus, 1450, 2490, 600);
            AssertCanto(NaFace(400), graus, 1550, 2490, 400);
            Assert.Empty(NaFace(380).Locais);
            Assert.Empty(NaFace(440, esgoto: 3).Locais);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void AUltimaAmostraDaPontaPodeFicarAUmMilimetroDaParede(double graus)
        {
            // A última amostra fica a 108 mm da face norte, em y = 2442.
            ResultadoDaAnalise Encostado(double mm) => Analisar(UmaQuina(750, mm).Com(Tipo3, Chuveiro()), graus: graus);

            AssertCanto(Encostado(107), graus, 1375, 2490);
            Assert.Empty(Encostado(106).Locais);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void AlcanceVaiAteARetaDaFrenteDoShaft(double graus)
        {
            // O pilar mantém o clique dentro da malha e fica longe da linha de vista.
            PredioEmTorre torre = UmaQuina(750, y: 5000).Com(Tipo3,
                Elemento(CategoriaDoPrisma.Pilar, 33, 500, 1500, 700, 1700, 0, 2850));
            ResultadoDaAnalise DoClique(double y) => Analisar(torre,
                clicados: new[] { (TipoDeAparelho.Chuveiro, new Ponto(1400, y, 0)) }, graus: graus);

            AssertCanto(DoClique(1880), graus, 1375, 4940);
            Assert.Empty(DoClique(1879).Locais);
        }
    }
}
