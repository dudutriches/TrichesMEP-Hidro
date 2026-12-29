using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class IdentidadeDoShaftTests
    {
        private const string Gravada = "1|2|9000|-150.25|Chuveiro;1400;2450.125@0;0;450.5;0;450.5;200;0;200|Servico;-30.5;0;800;0.5";

        [Theory]
        [InlineData("pt-BR")]
        [InlineData("en-US")]
        public void OTextoGravadoVoltaIgualEmQualquerIdioma(string cultura)
        {
            var antes = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo(cultura);
            try
            {
                var lida = IdentidadeDoShaft.Ler(Gravada);
                Assert.Equal((2, 9000.0, -150.25), (lida.Transicao, lida.TipoMm, lida.NivelMm));
                Assert.Equal(new[] { TipoDeAparelho.Chuveiro, TipoDeAparelho.Servico }, lida.Atende.Select(a => a.Tipo));
                Assert.Equal(new Ponto(1400, 2450.125, 0), Assert.Single(lida.Atende[0].Pecas));
                Assert.Equal(new[] { new Ponto(-30.5, 0, 0), new Ponto(800, 0.5, 0) }, lida.Atende[1].Pecas);
                Assert.Equal(Gravada, lida.ToString());
            }
            finally { Thread.CurrentThread.CurrentCulture = antes; }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("2|0|9000|9000|Chuveiro;1400;2450")]
        [InlineData("1|0|9000|9000")]
        [InlineData("1|-1|9000|9000|Chuveiro;1400;2450")]
        [InlineData("1|0|9000|NaN|Chuveiro;1400;2450")]
        [InlineData("1|0|9000|9000|Chuveiro;1400")]
        [InlineData("1|0|9000|9000|Chuveiro")]
        [InlineData("1|0|9000|9000|Chuveiro;1400;2450;700")]
        [InlineData("1|0|9000|9000|Chuveiro;1400;2450,5")]
        [InlineData("1|0|9000|9000|Banheira;1400;2450")]
        [InlineData("1|0|9000|9000|0;1400;2450")]
        [InlineData("1|0|9000|9000|Chuveiro;1400;2450|")]
        [InlineData("1|1|9000|6000|Chuveiro;1400;2450@")]
        [InlineData("1|1|9000|6000|Chuveiro;1400;2450@0;0;450;0;450;200")]
        [InlineData("1|1|9000|6000|Chuveiro;1400;2450@0;0;450;0;900;0;0;0")]
        [InlineData("1|1|9000|6000|Chuveiro;1400;2450@0;0;450;0;450;200;0;200@")]
        public void OutraVersaoOuTextoEstragadoFicaSemODado(string texto) => Assert.Null(IdentidadeDoShaft.Ler(texto));

        [Fact]
        public void OTipoGravaOsAparelhosDaLinhaEOPavimentoDeles()
        {
            var cliques = new[] { (TipoDeAparelho.Pia, new Ponto(1300, 2400, 0)), (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0)) };
            var r = Analisar(Padrao(), clicados: cliques);
            var identidade = Preparar(r, r.Locais[0]).Identidade;
            Assert.Equal((0, 9000.0, 9000.0), (identidade.Transicao, identidade.TipoMm, identidade.NivelMm));
            Assert.Equal(cliques, identidade.Atende.Select(a => (a.Tipo, Assert.Single(a.Pecas))));
        }

        [Fact]
        public void RecusaOSegundoShaftDoMesmoAparelhoEmOutroLugar()
        {
            var clique = new[] { (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0)) };
            var r = Analisar(Padrao(), clicados: clique);
            var primeiro = Preparar(r, r.Locais[0]);
            ShaftAInserir Segundo(SituacaoDoShaft situacao, double nivelMm = 9000) =>
                Preparar(r, r.Locais[1], ShaftsInseridosTests.NoModelo(primeiro, situacao, nivelMm: nivelMm));

            var recusa = Assert.Throws<InvalidOperationException>(() => Segundo(SituacaoDoShaft.Aprovado));
            Assert.Equal("outro canto de Serviço 1: o aparelho já tem o shaft SH-01. Para trocar de lugar, marque SH-01 como Descartado " +
                "e analise de novo. Para um shaft a mais, use Meu ponto.", recusa.Message);
            Assert.NotNull(Segundo(SituacaoDoShaft.Descartado));
            Assert.NotNull(Segundo(SituacaoDoShaft.Sugerido, nivelMm: 12000));

            recusa = Assert.Throws<InvalidOperationException>(() => ShaftAInserir.Preparar(r.Locais, Array.Empty<string>(),
                Array.Empty<ShaftExistente>(), r.AlturasDoAnalisado));
            Assert.Equal("Serviço 1 e outro canto de Serviço 1 atendem o mesmo aparelho. Desmarque um dos dois.", recusa.Message);
        }

        private static ShaftAInserir Preparar(ResultadoDaAnalise r, LocalAnalisado linha, params ShaftExistente[] doModelo) =>
            ShaftAInserir.Preparar(new[] { linha }, Array.Empty<string>(), Array.Empty<ShaftExistente>(), r.AlturasDoAnalisado,
                null, doModelo).Single();
    }
}
