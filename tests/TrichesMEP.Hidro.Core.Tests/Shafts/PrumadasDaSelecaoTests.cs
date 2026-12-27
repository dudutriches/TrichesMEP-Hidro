using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Tubos de esgoto DN 100, com 110 mm por fora, que vão até o nível de cima, quando nada é dito. Dois assim são a
    /// mesma prumada com os eixos a menos de 55 mm.</summary>
    public sealed class PrumadasDaSelecaoTests
    {
        private const double NivelDeCimaMm = 3000;

        /// <summary>Todas as ordens de escolha de três tubos.</summary>
        public static TheoryData<int, int, int> Ordens => new TheoryData<int, int, int>
        {
            { 0, 1, 2 }, { 0, 2, 1 }, { 1, 0, 2 }, { 1, 2, 0 }, { 2, 0, 1 }, { 2, 1, 0 },
        };

        private static TuboDaSelecao Tubo(int id, double x = 1000, double topoMm = NivelDeCimaMm, double dnMm = 100,
            double? externoMm = 110, RedeDaPrumada rede = RedeDaPrumada.Esgoto, double y = 2000) =>
            new TuboDaSelecao(id, rede, new Ponto(x, y, 0), dnMm, externoMm, topoMm);

        private static (IReadOnlyList<PrumadaDeEntrada> Prumadas, IReadOnlyList<string> Avisos) Juntar(params TuboDaSelecao[] tubos) =>
            PrumadasDaSelecao.Juntar(tubos, NivelDeCimaMm, null);

        /// <summary>Nome, eixo em x, DN e diâmetro externo.</summary>
        private static (string, double, double, double) Retrato(PrumadaDeEntrada prumada) =>
            (prumada.Nome, prumada.Ponto.X, prumada.DnMm, prumada.DiametroExternoDoDesvioMm);

        [Fact]
        public void DoisPedacosViramUmaPrumada()
        {
            // O de baixo tem o menor id; o de cima atravessa a laje e dá o ponto.
            var (prumadas, avisos) = Juntar(Tubo(20, x: 1010, topoMm: 3200), Tubo(10, topoMm: 1500));

            Assert.Equal(("Esgoto 10", 1010, 100, 110), Retrato(Assert.Single(prumadas)));
            Assert.Empty(avisos);
        }

        [Theory]
        [MemberData(nameof(Ordens))]
        public void TresPedacosEmQualquerOrdemDaoAMesmaPrumada(int primeiro, int segundo, int terceiro)
        {
            // Os três têm o mesmo DN: vale o maior externo lido.
            TuboDaSelecao[] pedacos =
            {
                Tubo(12, topoMm: 1000, externoMm: null), Tubo(11, topoMm: 2000, externoMm: 102), Tubo(13, x: 1010, externoMm: 101),
            };

            var (prumadas, avisos) = Juntar(pedacos[primeiro], pedacos[segundo], pedacos[terceiro]);

            Assert.Equal(("Esgoto 11", 1010, 100, 102), Retrato(Assert.Single(prumadas)));
            Assert.Empty(avisos);
        }

        [Theory]
        [MemberData(nameof(Ordens))]
        public void PedacoEntreOutrosDoisFazDosTresUmaPrumada(int primeiro, int segundo, int terceiro)
        {
            // O 2 fica a 50 mm de cada um dos outros, que ficam a 100 mm entre si. Os topos do 1 e do 3 empatam: vale o ponto
            // do menor id.
            TuboDaSelecao[] pedacos = { Tubo(1), Tubo(2, x: 1050, topoMm: 1500), Tubo(3, x: 1100) };

            Assert.Equal(2, Juntar(pedacos[0], pedacos[2]).Prumadas.Count);
            Assert.Equal(("Esgoto 1", 1000, 100, 110),
                Retrato(Assert.Single(Juntar(pedacos[primeiro], pedacos[segundo], pedacos[terceiro]).Prumadas)));
        }

        /// <summary>A escolha começa pela ponta, e o 1 só entra no terceiro salto.</summary>
        [Fact]
        public void QuatroPedacosEmFilaSaoUmaPrumada() =>
            Assert.Single(Juntar(Tubo(4, x: 1150), Tubo(1), Tubo(3, x: 1100), Tubo(2, x: 1050)).Prumadas);

        [Fact]
        public void RedesDiferentesNoMesmoEixoNaoSeJuntam() =>
            Assert.Equal(new[] { ("Esgoto 1", RedeDaPrumada.Esgoto), ("Ventilação 2", RedeDaPrumada.Ventilacao) },
                Juntar(Tubo(1), Tubo(2, rede: RedeDaPrumada.Ventilacao)).Prumadas.Select(p => (p.Nome, p.Rede)));

        [Fact]
        public void PrumadasVizinhasEncostadasContinuamDuas() =>
            Assert.Equal(2, Juntar(Tubo(1), Tubo(2, x: 1110)).Prumadas.Count);

        [Theory]
        [InlineData(55, 110, 2)]
        [InlineData(54.9, 110, 1)]
        [InlineData(37.5, 75, 2)] // o menor dos dois manda
        [InlineData(37.4, 75, 1)]
        public void JuntaAMenosDeMetadeDoMenorDiametroExterno(double distanciaMm, double outroExternoMm, int prumadas) =>
            Assert.Equal(prumadas, Juntar(Tubo(1), Tubo(2, x: 1000 + distanciaMm, externoMm: outroExternoMm)).Prumadas.Count);

        [Theory]
        [InlineData(33, 44, 2)] // na diagonal, 55 mm
        [InlineData(33, 43.9, 1)]
        public void ADistanciaQueJuntaEhAEmPlanta(double dxMm, double dyMm, int prumadas) =>
            Assert.Equal(prumadas, Juntar(Tubo(1), Tubo(2, x: 1000 + dxMm, y: 2000 + dyMm)).Prumadas.Count);

        [Theory]
        [InlineData(55, 2)]
        [InlineData(54.9, 1)]
        public void SemDiametroExternoLidoValeDnMais10(double distanciaMm, int prumadas) =>
            Assert.Equal(prumadas,
                Juntar(Tubo(1, externoMm: null), Tubo(2, x: 1000 + distanciaMm, externoMm: null)).Prumadas.Count);

        [Theory]
        [InlineData(150, 160)] // os dois maiores no pedaço de baixo
        [InlineData(125, 105)] // o externo do maior DN, mesmo menor que o do outro
        public void LevaOMaiorDnEOExternoDele(double dnMm, double externoMm) =>
            Assert.Equal(("Esgoto 1", 1010, dnMm, externoMm),
                Retrato(Assert.Single(Juntar(Tubo(2, x: 1010), Tubo(1, topoMm: 1500, dnMm: dnMm, externoMm: externoMm)).Prumadas)));

        [Theory]
        [InlineData(2900, false)]
        [InlineData(2899.9999999999995, false)] // 100 mm, com o ruído da conversão de pés
        [InlineData(2899.9, true)]
        public void TopoAMaisDe100mmDoNivelDeCimaAvisa(double topoMm, bool avisa)
        {
            // Vale o topo do pedaço mais alto, e a prumada avisa uma vez só.
            var esperados = avisa
                ? new[] { "A prumada Esgoto 1234 termina abaixo do nível de cima: confira se ela chega pela laje." } : new string[0];

            Assert.Equal(esperados, Juntar(Tubo(1234, topoMm: 1500), Tubo(1240, topoMm: topoMm)).Avisos);
        }

        [Theory]
        [InlineData(5900, 0)]
        [InlineData(5899.9, 1)]
        public void OAvisoMedeAPartirDoNivelDeCimaInformado(double topoMm, int avisos) =>
            Assert.Equal(avisos, PrumadasDaSelecao.Juntar(new[] { Tubo(1, topoMm: topoMm) }, 6000, null).Avisos.Count);

        [Fact]
        public void AOrdemDeSaidaEhADaPrimeiraEscolha() =>
            Assert.Equal(new[] { "Esgoto 20", "Esgoto 30", "Esgoto 10" },
                Juntar(Tubo(40, x: 5000), Tubo(30), Tubo(20, x: 5000), Tubo(10, x: 3000)).Prumadas.Select(p => p.Nome));

        [Theory]
        [InlineData(RedeDaPrumada.Esgoto, "Esgoto 7")]
        [InlineData(RedeDaPrumada.Gordura, "Gordura 7")]
        [InlineData(RedeDaPrumada.Servico, "Serviço 7")]
        [InlineData(RedeDaPrumada.Ventilacao, "Ventilação 7")]
        public void CadaRedeTemOSeuNome(RedeDaPrumada rede, string nome) =>
            Assert.Equal(nome, Assert.Single(Juntar(Tubo(7, rede: rede)).Prumadas).Nome);

        [Fact]
        public void DeclividadeInformadaValeParaTodas() =>
            Assert.Equal(new[] { 2.5, 2.5 }, PrumadasDaSelecao.Juntar(new[] { Tubo(1), Tubo(2, x: 5000) }, NivelDeCimaMm, 2.5)
                .Prumadas.Select(p => p.DeclividadePercentual));

        [Fact]
        public void SelecaoVaziaNaoDaPrumadaNemAviso()
        {
            var (prumadas, avisos) = Juntar();

            Assert.Empty(prumadas);
            Assert.Empty(avisos);
        }

        [Theory]
        [InlineData(double.NaN, 100, 110, 3000)]
        [InlineData(1000, 0, 110, 3000)]
        [InlineData(1000, 100, 0, 3000)]
        [InlineData(1000, 100, 110, double.NaN)]
        public void TuboRecusaMedidaInvalida(double x, double dnMm, double externoMm, double topoMm) =>
            Assert.Throws<ArgumentException>(() => Tubo(1, x, topoMm, dnMm, externoMm));

        [Fact]
        public void NivelDeCimaInvalidoEhRecusado() =>
            Assert.Throws<ArgumentException>(() => PrumadasDaSelecao.Juntar(new[] { Tubo(1) }, double.NaN, null));
    }
}
