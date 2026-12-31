using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Os textos que a inserção grava na família.</summary>
    public sealed class TextoDaFamiliaTests
    {
        private static readonly string[] Nenhum = new string[0];

        private static LocalAnalisado Local(string[] vigas, params string[] avisos) => new LocalAnalisado(
            new LocalDeShaft(new Ponto(0, 0, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(530, 210), "Pilar 1", 0, doUsuario: false),
            new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Nenhum),
            new[] { new Rota(new Ponto[0], 8000, 150, vigas, Nenhum) }, null, avisos, redes: 1);

        private static ResultadoDaAnalise Resultado(LocalAnalisado local, string[] pendencias, string[] avisos) =>
            new ResultadoDaAnalise(new[] { local }, new LocalAnalisado[0], pendencias, avisos, null, null);

        [Fact]
        public void ACadaPrumadaONomeEODnDelaENaoODoDesvio() => Assert.Equal("Esgoto 1001, DN 100; Serviço 1002, DN 75",
            TextoDeShafts.DasPrumadas(new[]
            {
                new PrumadaDeEntrada("Esgoto 1001", RedeDaPrumada.Esgoto, new Ponto(0, 0, 0), 100, null, null),
                new PrumadaDeEntrada("Serviço 1002", RedeDaPrumada.Servico, new Ponto(0, 0, 0), 75, null, null),
            }));

        [Theory]
        [InlineData("0")]
        [InlineData("1: Viga 11", "Viga 11")]
        [InlineData("2: Viga 11; Viga 12", "Viga 11", "Viga 12")]
        public void AsVigasTrazemAQuantidadeEAsReferencias(string esperado, params string[] vigas) =>
            Assert.Equal(esperado, TextoDeShafts.DasVigas(Local(vigas)));

        [Fact]
        public void AsObservacoesTrazemUmTextoPorLinhaSemRepetir()
        {
            LocalAnalisado local = Local(Nenhum, "Sobre parede leve.", "Nenhuma viga lida.");
            Assert.Equal("Não conferido: Nenhuma laje do piso lida.\r\nSobre parede leve.\r\nNenhuma viga lida.\r\nRedes diferentes.",
                TextoDeShafts.DasObservacoes(local,
                    Resultado(local, new[] { "Nenhuma laje do piso lida." }, new[] { "Nenhuma viga lida.", "Redes diferentes." })));
        }

        /// <summary>No plano do pavimento, quem abre a família vê o que falta sem voltar à análise.</summary>
        [Fact]
        public void AsObservacoesTrazemAClasseEOPiorFatoDepoisDoLugar()
        {
            var plano = ReservasProntasTests.Planejar(ReservasProntasTests.Pedido(ReservasProntasTests.Torre()));
            var local = ReservasProntasTests.Origem(plano, "Chuveiro 1");
            string[] linhas = TextoDeShafts.DasObservacoes(local, plano).Split(new[] { "\r\n" }, System.StringSplitOptions.None);
            Assert.StartsWith("Sem rota: lugar de Chuveiro 1.", linhas[0]);
            Assert.Equal("Falta conferir: Forro não lido no ponto crítico do desvio em Tipo 2. E mais 2.", linhas[1]);
            Assert.Single(linhas, l => l.StartsWith("Falta conferir"));
        }

        /// <summary>A leitura que falta quase nunca é o pior fato, e "E mais 2" não diz que é ela.</summary>
        [Fact]
        public void AsObservacoesDizemOndeALeituraFicouIncompleta()
        {
            string[] Linhas(ResultadoDaAnalise r) => TextoDeShafts.DasObservacoes(ReservasProntasTests.Origem(r, "Chuveiro 1"), r)
                .Split(new[] { "\r\n" }, System.StringSplitOptions.None);
            Assert.Contains("Não conferido: leitura incompleta em Tipo 2.", Linhas(QuadroDeShaftsTests.SemVigasSoNoDesvio()));

            var retas = QuadroDeShaftsTests.Retas();
            ResultadoDaAnalise SemPrimeiro(PredioEmTorre torre) =>
                ReservasProntasTests.Planejar(ReservasProntasTests.Pedido(QuadroDeShaftsTests.SemEstruturaNoPrimeiro(torre)));
            Assert.Contains("Não conferido: leitura incompleta em Primeiro.", Linhas(SemPrimeiro(retas)));
            // Quando ela é o pior fato, a classe já diz.
            Assert.Single(Linhas(SemPrimeiro(QuadroDeShaftsTests.ComAberturas(retas))), l => l.ToLowerInvariant().Contains("leitura incompleta"));
        }

        [Fact]
        public void SemPendenciaNemAvisoAsObservacoesFicamVazias()
        {
            LocalAnalisado local = Local(Nenhum);
            Assert.Equal("", TextoDeShafts.DasObservacoes(local, Resultado(local, Nenhum, Nenhum)));
        }
    }
}
