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

        private static PrumadaDeEntrada Prumada(double x, double y, double dnMm = 100, double declividadePercentual = 1) =>
            new PrumadaDeEntrada($"TQ {x:0} {y:0}", RedeDaPrumada.Esgoto, Em(x, y), dnMm, null, declividadePercentual);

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
        public void OForroValeAteABordaDoShaft()
        {
            // Nenhum centro livre cai no shaft de 112 mm, de x = 3922 a 4034: a rota acaba em 3850. A 5%, dos 128 mm até o tubo só os
            // 72 de fora do shaft têm forro: 2865 − 100 − 3,6 − 2635.
            PavimentoLido pavimento = PredioFicticio.Com(
                PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 2000, 6006, 4034, 6150, 0, 3000),
                PredioFicticio.Bloco("ES", CategoriaDoPrisma.Escada, 4034, 4500, 6000, 8000, 0, 3000));
            LocalAnalisado local = Analisar(pavimento, Em(3978, 5950), new DimensoesDoShaft(112, 112),
                Prumada(1850, 5950, declividadePercentual: 5));
            Assert.Equal("3922 5894 4034 6006", GeradorDeCandidatosTests.Caixa(local.Local));
            Assert.Equal(2000, local.Trecho1[0].ComprimentoMm, 3);
            Assert.Equal(126.4, local.SobraMm.Value, 3);
        }

        [Fact]
        public void ForroAltoEntreACelulaEOShaftConta()
        {
            // Junto à parede estrutural, a célula livre fica 14 mm fora do shaft de 3 m. Até o tubo da direita, a 777,5 mm do centro, a
            // reta corre mais de 100 mm antes de entrar nele, e dali em diante o forro é 150 mm mais alto.
            PavimentoLido pavimento = PredioFicticio.Com(
                PredioFicticio.Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 4000, 6034, 10000, 6184, 0, 3000),
                PredioFicticio.Bloco("F2", CategoriaDoPrisma.Forro, 7040, 5500, 10000, 6034, 2650, 2700));
            RegiaoEmPlanta forroAlto = pavimento.Elementos.Single(e => e.Referencia == "F2").Regiao;
            LocalAnalisado local = Analisar(pavimento, Em(7000, 5949), new DimensoesDoShaft(3000, 170), Prumada(7000, 1050),
                Prumada(6500, 1050), Prumada(7500, 1050));
            Assert.Equal("5500 5864 8500 6034", GeradorDeCandidatosTests.Caixa(local.Local));
            Assert.True(local.Viavel, $"{local.Verificacao.Motivo} {local.Verificacao.Referencia}");
            Assert.All(local.Trecho1, rota =>
            {
                Ponto fim = rota.Pontos.Last();
                double fora = (5864 - fim.Y) / (5949 - fim.Y); // do centro da célula à borda do shaft
                Assert.InRange(fora, 0.1, 0.2);
                bool sobreOAlto = forroAlto.DistanciaMm(Em(fim.X, fim.Y), Em(fim.X + (7777.5 - fim.X) * fora, 5864)) < AlcanceMm;
                Assert.True(rota.SobraMm < fim.Z - (sobreOAlto ? 2785 : 2635),
                    $"de ({fim.X:0}; {fim.Y:0}), com o eixo em {fim.Z:0.0}, sobra {rota.SobraMm:0.0}");
            });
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
