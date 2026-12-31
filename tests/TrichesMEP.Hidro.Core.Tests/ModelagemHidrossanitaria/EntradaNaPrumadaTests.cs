using System.Linq;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    // A prumada fica na origem, e a saída da bacia, a 1 m dela, é a cota zero. A 1%, o ramal DN 100 chega 10 mm abaixo. Com 2 DN para o corpo
    // da junção, o centro dela é pedido a -210 mm.
    public class EntradaNaPrumadaTests
    {
        private static readonly PecaSanitaria[] Bacia = { new PecaSanitaria(7, TipoPecaSanitaria.Bacia, new Ponto(1000, 0, 0), 100) };

        private static TrechoDaPrumada Tubo(double zBase, double zTopo, int id = 1, double zMinimo = -1400, double dn = 100, double clique = 0,
            bool livre = true) => new TrechoDaPrumada(id, new Ponto(0, 0, zBase), zTopo, dn, zMinimo, clique, livre);

        private static double? Altura(TrechoDaPrumada tubo, PecaSanitaria[] pecas = null, double dn = 100) =>
            EntradaNaPrumada.Alturas(new[] { tubo }, pecas ?? Bacia, dn, out _).Select(e => (double?)e.ZMm).SingleOrDefault();

        private static int[] Ordem(params TrechoDaPrumada[] tubos) =>
            EntradaNaPrumada.Alturas(tubos, Bacia, 100, out _).Select(e => e.Trecho.ElementoId).ToArray();

        private static string Motivo(params TrechoDaPrumada[] tubos) { EntradaNaPrumada.Alturas(tubos, Bacia, 100, out string motivo); return motivo; }

        [Theory]
        // 1% a 1 m. Até o DN 75, 2%.
        [InlineData(100, -10)]
        [InlineData(75, -20)]
        public void ORamalChegaComAQuedaMinimaDaDistanciaEmPlanta(double dn, double z) =>
            Assert.Equal(z, EntradaNaPrumada.ChegadaMm(Bacia[0], new Ponto(0, 0, -500), dn));

        [Theory]
        [InlineData(-2800, 2800)]
        // 1 mm além dos 2 DN em cada ponta.
        [InlineData(-2800, -9)]
        [InlineData(-411, 2800)]
        public void ComEspacoAJuncaoFicaNaAlturaPedida(double zBase, double zTopo) => Assert.Equal(-210, Altura(Tubo(zBase, zTopo)));

        [Theory]
        [InlineData(-50, -250)]
        [InlineData(-10, -210)]
        // A emenda está bem abaixo da altura pedida, com metros livres sob ela.
        [InlineData(-700, -900)]
        public void JuntoDaPontaDeCimaAJuncaoDesceAteCaber(double zTopo, double z) => Assert.Equal(z, Altura(Tubo(-2800, zTopo)));

        [Theory]
        // Acima da altura pedida falta queda: a junção não sobe para fugir da ponta de baixo.
        [InlineData(-410, 2800, null)]
        // Entre as pontas é preciso mais de 4 DN.
        [InlineData(-450, -50, null)]
        [InlineData(-451, -50, -250.0)]
        public void APontaDeBaixoTambemPrecisaDeDoisDn(double zBase, double zTopo, double? z) => Assert.Equal(z, Altura(Tubo(zBase, zTopo)));

        [Theory]
        [InlineData(-699, -899.0)]
        [InlineData(-699.5, null)]
        public void AJuncaoNaoDesceDoLimiteDoPavimento(double zTopo, double? z) => Assert.Equal(z, Altura(Tubo(-2800, zTopo, zMinimo: -900)));

        [Theory]
        // Um pavimento que limita acima da altura pedida sobe a junção, enquanto ainda há queda.
        [InlineData(-150, 2800, -149.0)]
        [InlineData(-11, 2800, -10.0)]
        [InlineData(-10, 2800, null)]
        // Aí ela não tem para onde descer.
        [InlineData(-150, 50, null)]
        public void OLimiteDoPavimentoPodePedirAJuncaoMaisAlta(double zMinimo, double zTopo, double? z) =>
            Assert.Equal(z, Altura(Tubo(-2800, zTopo, zMinimo: zMinimo)));

        [Fact]
        public void AFolgaSegueOMaiorDnEAQuedaSegueCadaPeca()
        {
            Assert.Equal(-310, Altura(Tubo(-2800, 2800, dn: 150)));
            Assert.Equal(-350, Altura(Tubo(-2800, -50, dn: 150)));
            Assert.Equal(-210, Altura(Tubo(-2800, 2800, dn: 75)));
            // A 2%, a 1 m, o ramal DN 50 chega 20 mm abaixo. A outra pia, a 3 m e 20 mm mais baixa, chega a -80 mm.
            var pia = new PecaSanitaria(8, TipoPecaSanitaria.PiaCozinha, new Ponto(0, 1000, 0), 50);
            var longe = new PecaSanitaria(9, TipoPecaSanitaria.PiaCozinha, new Ponto(0, -3000, -20), 50);
            Assert.Equal(-120, Altura(Tubo(-2800, 2800, dn: 50), new[] { pia }, 50));
            Assert.Equal(-180, Altura(Tubo(-2800, 2800, dn: 50), new[] { pia, longe }, 50));
        }

        [Fact]
        public void PrimeiroVemOTuboEmQueAAlturaPedidaCabe()
        {
            var debaixo = Tubo(-2800, -700, id: 1);
            var certo = Tubo(-650, 2800, id: 2);
            Assert.Equal(new[] { 2, 1 }, Ordem(debaixo, certo));
            // O clique no tubo de baixo não o põe na frente.
            Assert.Equal(new[] { 2, 1 }, Ordem(debaixo, Tubo(-650, 2800, id: 2, clique: 500)));
            // Nem quando o clique fica a 1500 mm do tubo certo, mais do que os 900 mm de profundidade da junção no outro.
            Assert.Equal(new[] { 2, 1 }, Ordem(debaixo, Tubo(-650, 2800, id: 2, clique: 1500)));
        }

        [Fact]
        public void EntreOsQueCabemValeOClique()
        {
            var tubos = new[] { Tubo(-2800, 2800, id: 1, clique: 900), Tubo(-2700, 2800, id: 2, clique: 300), Tubo(-2600, 2800, id: 3, clique: 600) };
            Assert.Equal(new[] { 2, 3, 1 }, Ordem(tubos));
            Assert.Equal(new[] { 3, 1, 2 }, Ordem(Tubo(-2600, 2800, id: 3), Tubo(-2800, 2800, id: 1), Tubo(-2700, 2800, id: 2)));
        }

        [Theory]
        [InlineData(0, 0, 0)]
        // O clique perto do tubo mais baixo não muda a ordem de quem desce.
        [InlineData(0, 400, 900)]
        public void OsOutrosVemDaJuncaoMaisAltaParaAMaisBaixa(double cliqueNoBaixo, double cliqueNoDoMeio, double cliqueNoDeCima)
        {
            var baixo = Tubo(-2800, -1100, id: 1, clique: cliqueNoBaixo);
            var meio = Tubo(-1050, -600, id: 2, clique: cliqueNoDoMeio);
            var cima = Tubo(-550, -40, id: 3, clique: cliqueNoDeCima);
            Assert.Equal(new[] { 3, 2, 1 }, Ordem(baixo, meio, cima));
        }

        [Fact]
        public void TuboPresoNaoRecebeAJuncao() => Assert.Equal(new[] { 1 }, Ordem(Tubo(-2800, -700, id: 1), Tubo(-650, 2800, id: 2, livre: false)));

        [Fact]
        public void SemEspacoARecusaDizOTuboQueFalta()
        {
            // O DN que vale é o do tubo mais perto da altura pedida, e não o dos tubos maiores, acima e abaixo. A altura pedida fica a 21 cm da
            // saída, e ali sobram 200 mm entre o centro e a chegada do ramal. A junção a 45° usa mais de 300: a boca sobe 95 mm, e a reserva do
            // traçado, 212 mm.
            Assert.Equal("Nenhum trecho livre da prumada tem 2 DN de cada lado na altura do ramal. Para a junção caber e o ramal chegar a ela, a " +
                "prumada precisa de um tubo sem emenda de 42 cm ou mais, com o meio entre 81 cm e 140 cm abaixo da saída da peça 7. Quanto mais " +
                "baixo, mais queda sobra para o ramal.",
                Motivo(Tubo(-1550, -1000, dn: 150), Tubo(2200, 2700, dn: 150), Tubo(-440, -60)));
        }

        [Theory]
        // O ramal DN 50 pede a junção a 22 cm da saída, numa prumada DN 100. A faixa começa 6 DN do ramal abaixo.
        [InlineData(-1400, "entre 52 cm e 140 cm")]
        // O limite do pavimento vem antes.
        [InlineData(-400, "40 cm")]
        public void AFaixaDoTuboPedidoDeixaAJuncaoDescer(double zMinimo, string faixa)
        {
            var pia = new PecaSanitaria(8, TipoPecaSanitaria.PiaCozinha, new Ponto(1000, 0, 0), 50);
            EntradaNaPrumada.Alturas(new[] { Tubo(-380, -90, zMinimo: zMinimo) }, new[] { pia }, 50, out string motivo);
            Assert.Contains($", com o meio {faixa} abaixo da saída da peça 8.", motivo);
        }

        [Theory]
        [InlineData(100, 100)]
        // O tubo mais fino que o ramal sai, e a medida do texto vale para o DN que entra.
        [InlineData(75, 100)]
        [InlineData(150, 150)]
        public void ComOTuboDaAlturaPresoARecusaTambemPedeTuboLivre(double dn, int pedido) =>
            Assert.EndsWith($" O comando também precisa poder cortar esse tubo: desafixado, fora de grupo e com DN {pedido}.",
                Motivo(Tubo(-440, -60, dn: dn, livre: false)));

        [Theory]
        [InlineData(100)]
        // O tubo mais fino que o ramal também tem o espaço, e a causa está no DN dele.
        [InlineData(75)]
        public void ARecusaDizQueOTuboComEspacoEstaPreso(double dn) =>
            Assert.Equal("O tubo 2 da prumada tem lugar para a junção, mas o comando não pode cortá-lo. Ele precisa estar desafixado, fora de " +
                "grupo e com DN 100 ou maior.", Motivo(Tubo(-440, -60, id: 1), Tubo(-2800, 2800, id: 2, dn: dn, livre: false)));

        [Fact]
        public void EntreOsPresosARecusaDizOPrimeiroQueReceberiaAJuncao() => Assert.StartsWith("O tubo 3 da prumada", Motivo(
            Tubo(-2800, -700, id: 1, livre: false), Tubo(-650, 2800, id: 2, clique: 900, livre: false), Tubo(-600, 2800, id: 3, livre: false)));

        [Fact]
        public void ComUmTuboLivreParaAJuncaoOPresoNaoEntraNaRecusa() =>
            Assert.Null(Motivo(Tubo(-2800, -700, id: 1), Tubo(-650, 2800, id: 2, livre: false)));

        [Fact]
        public void OTuboPresoLongeDaAlturaNaoEntraNaRecusa() =>
            Assert.DoesNotContain("desafixado", Motivo(Tubo(-440, -60), Tubo(-2800, -1500, id: 2, livre: false)));

        [Theory]
        [InlineData(1000, 0, 100, 100, -1400)]
        [InlineData(3370, -24, 100, 150, -1400)]
        [InlineData(1235, 0, 75, 100, -1400)]
        [InlineData(2210, -7, 50, 75, -1400)]
        // O limite do pavimento pede a junção mais alta.
        [InlineData(1000, 0, 100, 150, -204)]
        public void OTuboPedidoNaRecusaRecebeAJuncao(double distancia, double zSaida, double dnRamal, double dnPrumada, double zMinimo)
        {
            // A peça 3, ao lado da prumada, tem queda de sobra. A medida parte da peça 7, que limita a altura.
            var pecas = new[] { new PecaSanitaria(3, TipoPecaSanitaria.Bacia, new Ponto(-100, 0, 0), dnRamal),
                new PecaSanitaria(7, TipoPecaSanitaria.Bacia, new Ponto(distancia, 0, zSaida), dnRamal) };
            Assert.Empty(EntradaNaPrumada.Alturas(new[] { Tubo(-380, -90, zMinimo: zMinimo, dn: dnPrumada) }, pecas, dnRamal, out string motivo));
            Assert.Contains("abaixo da saída da peça 7.", motivo);
            var cm = Regex.Matches(motivo, @"(\d+) cm").Cast<Match>().Select(m => double.Parse(m.Groups[1].Value)).ToArray();
            double metade = 10 * cm[0] / 2;
            Assert.All(cm.Skip(1), abaixo => Assert.Single(EntradaNaPrumada.Alturas(new[] { Tubo(zSaida - 10 * abaixo - metade,
                zSaida - 10 * abaixo + metade, zMinimo: zMinimo, dn: dnPrumada) }, pecas, dnRamal, out _)));
        }

        [Fact]
        public void ComUmaAlturaSoARecusaNaoDizFaixa() =>
            Assert.EndsWith(", com o meio 20 cm abaixo da saída da peça 7.", Motivo(Tubo(-440, -60, dn: 150, zMinimo: -204)));

        [Fact]
        public void ARecusaSoFalaDoEspacoQuandoEleEACausa()
        {
            Assert.Null(Motivo(Tubo(-2800, 2800)));
            // O ramal chega abaixo do limite do pavimento: nenhum tubo resolve.
            Assert.Null(Motivo(Tubo(-2800, 2800, zMinimo: 0)));
            Assert.Null(Motivo());
        }
    }
}
