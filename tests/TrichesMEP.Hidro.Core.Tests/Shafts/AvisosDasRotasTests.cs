using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O que a análise diz da partida e do caminho dos tubos. Prumadas DN 100, a 1%, e o shaft num ponto do usuário.</summary>
    public sealed class AvisosDasRotasTests
    {
        private static PrumadaDeEntrada Prumada(string nome, double x, double y = 1050) =>
            new PrumadaDeEntrada(nome, RedeDaPrumada.Esgoto, new Ponto(x, y, 0), 100, 110, 1);

        private static ResultadoDaAnalise Analisar(PavimentoLido pavimento, double xDoShaftMm, params PrumadaDeEntrada[] prumadas)
        {
            var vazio = Array.Empty<RegiaoEmPlanta>();
            return AnaliseDeShafts.Executar(new PedidoDeAnalise(pavimento, null, null, null, prumadas,
                DimensoesDoShaft.Sugerir(prumadas), AnaliseDeShafts.DescidaPadraoMm, vazio, vazio, vazio, Array.Empty<ShaftExistente>(),
                new[] { new Ponto(xDoShaftMm, 1050, 0) }, Array.Empty<string>()), null, CancellationToken.None);
        }

        [Fact]
        public void PrumadaFechadaEntreParedesEhNomeada()
        {
            // De fachada a fachada, a 100 mm da prumada de cada lado: o tubo cabe onde está e não tem para onde sair.
            PavimentoLido pavimento = PredioFicticio.Com(
                PredioFicticio.Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 4550, 0, 4900, 8000, 0, 3000),
                PredioFicticio.Bloco("E2", CategoriaDoPrisma.ParedeEstrutural, 5100, 0, 5250, 8000, 0, 3000));
            var recusa = Assert.Throws<InvalidOperationException>(() => Analisar(pavimento, 7050, Prumada("TQ-1", 5000)));
            Assert.StartsWith("Prumada presa, sem espaço livre para o tubo por perto: TQ-1.", recusa.Message);
        }

        [Fact]
        public void DegrauDaLajeNaPartidaPedeRebaixoDoForro()
        {
            // A laje rebaixada, a 50 mm da prumada, já fica sobre o tubo. Ele parte de 2800 − 85 = 2715 e, a 1%, chega ao shaft, a
            // 8,8 m, em 2627: 8 mm abaixo do mínimo de 2635.
            PavimentoLido pavimento = PredioFicticio.Com(
                PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 9000, 8000, 3000, 3150),
                PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, 9000, 0, 10000, 8000, 2800, 3150));
            LocalAnalisado local = Analisar(pavimento, 150, Prumada("TQ-1", 8950)).Locais.Single(l => l.Local.DoUsuario);
            Assert.Contains("O forro teria de baixar 8 mm.", local.Avisos);
        }

        // O diâmetro de fora de cada prumada. A que começa com v é de ventilação, que não tem rota.
        private static ResultadoDaAnalise ComTubosDe(string externosMm) => Analisar(PredioFicticio.Padrao(), 7050, externosMm.Split(' ')
            .Select((externo, i) => new PrumadaDeEntrada($"P-{i + 1}",
                externo[0] == 'v' ? RedeDaPrumada.Ventilacao : RedeDaPrumada.Esgoto, new Ponto(1050 + 1000 * i, 2050, 0),
                externo == "160" ? 150 : 100, double.Parse(externo.TrimStart('v'), CultureInfo.InvariantCulture), 1)).ToArray());

        [Theory]
        [InlineData("110 110 110", 3, 450)] // 330 dos tubos e 30 entre eles e nas pontas
        [InlineData("110 160", 2, 360)]
        [InlineData("101.6 101.6", 2, 294)] // 293,2, para cima
        [InlineData("110 v110 110", 2, 310)]
        public void MaisDeUmaRotaDizQuantoOsTubosPedemLadoALado(string externosMm, int tubos, int livresMm) =>
            Assert.Contains("Cada prumada tem a rota calculada sozinha, e duas podem passar pelo mesmo lugar: confira onde elas se juntam. " +
                $"Lado a lado, os {tubos} tubos pedem {livresMm} mm livres no entreforro.", ComTubosDe(externosMm).Avisos);

        [Theory]
        [InlineData("110")]
        [InlineData("110 v110")]
        public void UmaSoRotaNaoPedeLugarLadoALado(string externosMm) =>
            Assert.DoesNotContain(ComTubosDe(externosMm).Avisos, a => a.Contains("ado a lado"));

        [Theory]
        [InlineData(100, 110, 27)] // 110 do tubo, 30 de cada lado e 100 da malha
        [InlineData(100, 101.6, 27)] // 26,2, para cima
        [InlineData(150, 160, 32)]
        public void SemRotaDizAPassagemQueABuscaPodeNaoVer(double dnMm, double externoMm, int passagemCm)
        {
            // A parede estrutural vai de fachada a fachada, entre a prumada e o shaft.
            LocalAnalisado local = Analisar(PredioFicticio.Com(
                PredioFicticio.Bloco("E1", CategoriaDoPrisma.ParedeEstrutural, 4000, 0, 4200, 8000, 0, 3000)), 7050,
                new PrumadaDeEntrada("TQ-1", RedeDaPrumada.Esgoto, new Ponto(1050, 1050, 0), dnMm, externoMm, 1))
                .Locais.Single(l => l.Local.DoUsuario);
            Assert.Equal("Nenhuma rota de TQ-1 até o shaft. Confira no caminho a laje, o forro, viga, pilar, parede estrutural, modelo " +
                $"genérico, escada, área sem tubo e shaft aprovado. A busca pode não ver passagem de menos de {passagemCm} cm.",
                TextoDeShafts.DoMotivo(local));
        }
    }
}
