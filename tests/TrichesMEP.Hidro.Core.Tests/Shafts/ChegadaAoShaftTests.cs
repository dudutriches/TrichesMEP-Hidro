using System;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A rota até o lugar de cada tubo no shaft, pela análise inteira: a viga do teto sobre os tubos, a fila com mais de um
    /// diâmetro, o shaft justo e o largo.</summary>
    public sealed class ChegadaAoShaftTests
    {
        private const double AlcanceMm = 55 + 30;
        /// <summary>Encosta na face sul do pilar do prédio: o shaft de 210 mm vai de y = 3640 a 3850, e o tubo desce em y = 3745.</summary>
        private static readonly Ponto JuntoAoPilar = Em(5000, 3745);

        private static Ponto Em(double x, double y) => new Ponto(x, y, 0);

        private static PrumadaDeEntrada Prumada(double x, double y, double dnMm = 100) =>
            new PrumadaDeEntrada($"TQ {x:0} {y:0}", RedeDaPrumada.Esgoto, Em(x, y), dnMm, null, 1);

        /// <summary>O local do ponto do usuário, depois da análise.</summary>
        /// <param name="dimensoes">Nulas para o tamanho sugerido.</param>
        private static LocalAnalisado Analisar(PavimentoLido pavimento, Ponto clique, DimensoesDoShaft dimensoes,
            params PrumadaDeEntrada[] prumadas)
        {
            var vazio = Array.Empty<RegiaoEmPlanta>();
            return AnaliseDeShafts.Executar(new PedidoDeAnalise(pavimento, null, null, null, prumadas,
                dimensoes ?? DimensoesDoShaft.Sugerir(prumadas), AnaliseDeShafts.DescidaPadraoMm, vazio, vazio, vazio,
                Array.Empty<ShaftExistente>(), new[] { clique }, Array.Empty<string>()), null, CancellationToken.None)
                .Locais.Single(l => l.Local.DoUsuario);
        }

        [Theory]
        [InlineData(2750, 30)] // o eixo passa a 85 mm da viga, em 2665, e o mínimo é 2635
        [InlineData(2700, -20)] // só com o forro 20 mm mais baixo
        public void VigaDoTetoSobreOTuboLimitaAChegada(double fundoMm, double sobraMm)
        {
            // Viga de 480 mm sobre o pilar de 300: cobre 40 mm do tubo, e a célula em que a rota termina, em y = 3650, fica ao lado.
            // O tubo já chega a ela na altura da viga, 25 mm antes de precisar: a queda desse pedaço, de 0,25 mm, não entra na sobra.
            LocalAnalisado local = Analisar(PredioFicticio.Com(PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 0, 3760, 10000, 4240,
                fundoMm, 3150)), JuntoAoPilar, null, Prumada(5050, 1050));
            Assert.True(local.Viavel, $"{local.Verificacao.Motivo} {local.Verificacao.Referencia}");
            Assert.Equal(sobraMm, local.SobraMm.Value, 3);
            Assert.True(local.Trecho1[0].Pontos.Last().Z <= fundoMm - AlcanceMm + 0.001,
                $"o tubo chega ao shaft com o eixo em {local.Trecho1[0].Pontos.Last().Z:0}");
            Assert.Contains("V1", local.Vigas);
        }

        [Fact]
        public void VigaDoTetoAoLadoDoTuboNaoLimitaAChegada()
        {
            // Da largura do pilar: fica a 50 mm do tubo.
            LocalAnalisado local = Analisar(PredioFicticio.Com(PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 0, 3850, 10000, 4150,
                2750, 3150)), JuntoAoPilar, null, Prumada(5050, 1050));
            Assert.True(local.SobraMm > 100, $"sobra {local.SobraMm}");
        }

        [Fact]
        public void CadaTuboContaPelosLugaresDele()
        {
            // No canto de duas paredes estruturais, a fila de DN 100 e DN 150 tem 420 mm. O de 160 mm desce no máximo a 80 mm do centro,
            // a 130 da parede do lado, e pede 110; o de 110, a 105 do centro. Com o lugar do fino, o grosso ficaria a 105 da parede.
            PavimentoLido pavimento = PredioFicticio.Com(
                PredioFicticio.Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 2000, 6000, 6200, 6200, 0, 3000),
                PredioFicticio.Bloco("E2", CategoriaDoPrisma.ParedeEstrutural, 6000, 4000, 6200, 6000, 0, 3000));
            LocalAnalisado local = Analisar(pavimento, Em(5790, 5870), null, Prumada(1050, 1050), Prumada(1050, 2050, dnMm: 150));
            Assert.Equal("5580 5740 6000 6000", GeradorDeCandidatosTests.Caixa(local.Local));
            Assert.True(local.Viavel, $"{local.Verificacao.Motivo} {local.Verificacao.Referencia}");
        }

        [Fact]
        public void ShaftJustoEncostaNaEscada()
        {
            // A escada só não pode entrar no shaft. No de 130 mm, o tubo fica a 10 mm da borda e dela: a rota aceita o que o gerador
            // aceitou.
            PavimentoLido pavimento = PredioFicticio.Com(
                PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 2000, 6000, 8000, 6150, 0, 3000),
                PredioFicticio.Bloco("ES", CategoriaDoPrisma.Escada, 4000, 4500, 6000, 6000, 0, 3000));
            LocalAnalisado local = Analisar(pavimento, Em(3935, 5935), new DimensoesDoShaft(130, 130), Prumada(1050, 1050));
            Assert.Equal("3870 5870 4000 6000", GeradorDeCandidatosTests.Caixa(local.Local));
            Assert.True(local.Viavel, $"{local.Verificacao.Motivo} {local.Verificacao.Referencia}");
        }

        [Fact]
        public void OTuboDoMeioTambemChegaComFolga()
        {
            // Shaft de 3 × 1,5 m, com três tubos: a 777,5 mm do centro, de cada lado, e no meio. O pedaço de viga pendurado na frente do
            // tubo do meio fica fora das retas da célula mais próxima aos outros dois.
            RegiaoEmPlanta Viga(PavimentoLido lido) => lido.Elementos.Single(e => e.Referencia == "V1").Regiao;
            PavimentoLido pavimento = PredioFicticio.Com(
                PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 4000, 5750, 10000, 5900, 0, 3000),
                PredioFicticio.Bloco("V1", CategoriaDoPrisma.Viga, 6900, 4672, 7100, 4872, 2700, 3150));
            LocalAnalisado local = Analisar(pavimento, Em(7000, 5000), new DimensoesDoShaft(3000, 1500), Prumada(7000, 1050),
                Prumada(6500, 1050), Prumada(7500, 1050));
            Assert.Equal("5500 4250 8500 5750", GeradorDeCandidatosTests.Caixa(local.Local));
            Assert.True(local.Viavel, $"{local.Verificacao.Motivo} {local.Verificacao.Referencia}");
            Assert.All(local.Trecho1.Select(r => r.Pontos.Last()), fim => Assert.All(new[] { -777.5, 0, 777.5 }, doCentroMm =>
                Assert.True(Viga(pavimento).DistanciaMm(Em(fim.X, fim.Y), Em(7000 + doCentroMm, 5000)) >= AlcanceMm - 1,
                    $"de ({fim.X:0}; {fim.Y:0}) ao lugar a {doCentroMm} mm do centro")));
        }
    }
}
