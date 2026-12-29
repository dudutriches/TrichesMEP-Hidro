using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class RecuosTests
    {
        private static PredioEmTorre Nicho(double fundo) => Padrao()
            .Com(Tipo3, Parede(51, 400, 1900, 550, 2550), Parede(52, 1350, 2550 - fundo, 1500, 2550))
            .Com(Tipo3, Chuveiro(780, 1850));

        [Theory]
        [InlineData(0, 340, "sem avanço")]
        [InlineData(37, 340, "sem avanço")]
        [InlineData(90, 140, "avança 61,6 mm")]
        [InlineData(37, 140, "avança 61,6 mm")]
        public void MedePeloRetornoMaisCurto(double graus, double fundo, string avanco)
        {
            var r = Analisar(Nicho(fundo), profundidadeMm: 201.6, graus: graus);
            var l = Assert.Single(r.Locais, l => !l.Lugar.SegundaLinha);
            Assert.Contains($"recuo de {fundo} mm, {avanco}", TextoDeShafts.DoLocal(l));
            var centro = Girado(l.Local.Centro, -graus, default);
            Assert.InRange(centro.X, 924.999, 975.001);
            Assert.Equal(2449.2, centro.Y, 3);
        }

        [Theory]
        [InlineData(TipoDePeca.Lavatorio)]
        [InlineData(TipoDePeca.Bancada)]
        public void RecorteOcupadoNaoRecebePreferencia(TipoDePeca tipo)
        {
            var torre = Nicho(340).Com(Tipo3, new PecaLida(tipo, Regiao(990, 2250, 1250, 2390), 650, 890, "Peça 53"));
            Assert.DoesNotContain(Analisar(torre).Locais, l => TextoDeShafts.DoLocal(l).Contains("recuo de"));
        }

        [Fact]
        public void ParedeQueFechaABocaNaoFormaRecuoAberto()
        {
            var torre = Nicho(340).Com(Tipo3, Parede(54, 550, 2110, 1350, 2210));
            Assert.DoesNotContain(Analisar(torre).Locais, l => TextoDeShafts.DoLocal(l).Contains("recuo de"));
        }

        [Fact]
        public void RecorteComJanelaNaoGanhaPreferencia()
        {
            var torre = Nicho(340).Com(Tipo3,
                Elemento(CategoriaDoPrisma.PortaOuJanela, 55, 590, 2440, 1220, 2650, 1000, 2000));
            Assert.DoesNotContain(Analisar(torre).Locais, l => TextoDeShafts.DoLocal(l).Contains("recuo de"));
        }

        // Com as quinas do banheiro fora da conta: o fundo do armário só recebe o shaft onde falta um canto de duas paredes.
        internal static PredioEmTorre ComArmario(Ponto? frente, double pe = 100, double fundo = 560) => Padrao().Com(Tipo3,
                Chuveiro(950, 1830), new PecaLida(TipoDePeca.Armario, Regiao(433, 2550 - fundo, 1320, 2550), pe, 2200,
                    "Armário 41", frente))
            .ComAreaSemShaft(Tipo3, Regiao(150, 150, 1750, 1000)).ComAreaSemShaft(Tipo3, Regiao(150, 1000, 433, 2550))
            .ComAreaSemShaft(Tipo3, Regiao(1320, 1000, 1750, 2550));

        [Theory]
        [InlineData(0)]
        [InlineData(27)]
        [InlineData(90)]
        public void ReservaNaTraseiraDoArmarioPedeConferencia(double graus)
        {
            var r = Analisar(ComArmario(new Ponto(0, -1, 0)), graus: graus);
            var l = Assert.Single(r.Locais, l => !l.Lugar.SegundaLinha);
            Assert.Contains("fundo de armário", TextoDeShafts.DoLocal(l.Local));
            Assert.Contains(l.Avisos, a => a.Contains("Armário 41") && a.Contains("marcenaria"));
            var centro = Girado(l.Local.Centro, -graus, default);
            Assert.InRange(centro.X, 807.999, 945.001);
            Assert.Equal(2490, centro.Y, 3);
        }

        [Fact]
        public void NaoPresumeFundoQuandoFaltaEspacoOuOrientacao()
        {
            var sul = new Ponto(0, -1, 0);
            foreach (var torre in new[] { ComArmario(null), ComArmario(new Ponto(0, 1, 0)), ComArmario(new Ponto(1, 0, 0)),
                ComArmario(sul, pe: 1200), ComArmario(sul, fundo: 200),
                ComArmario(sul).ComAreaSemShaft(Tipo3, Regiao(440, 2300, 1300, 2550)) })
                Assert.Empty(Analisar(torre).Locais);
        }
    }
}
