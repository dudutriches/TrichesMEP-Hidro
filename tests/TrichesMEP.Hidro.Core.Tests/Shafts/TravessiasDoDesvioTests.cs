using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class TravessiasDoDesvioTests
    {
        private static TravessiasDoDesvio Conferir(double sobra, params Prisma[] paredes)
        {
            var torre = PredioEmTorre.Padrao().So(PredioEmTorre.Tipo2, paredes).Caminho();
            var abaixo = new CaminhoDaDescida(torre.Pavimentos[0], torre.Pavimentos.Skip(1).ToArray(), torre.Saida, torre.AreasSemTubo);
            var pontos = new[] { new Ponto(0, 0, 8700), new Ponto(1000, 0, 8690) };
            var rota = new Rota(pontos, 1000, sobra, Array.Empty<string>(), Array.Empty<string>());
            var entrada = new PrumadaDeEntrada("Esgoto", RedeDaPrumada.Esgoto, pontos[0], 100, 100, 1);
            var peca = new Aparelho(TipoDeAparelho.Pia, 1, new[] { pontos[0] }, 1, false);
            var lugar = new LugarNoTipo(peca.Nome, new[] { peca }, 0, false, false, null);
            var verificacao = new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>());
            LocalDeShaft Shaft(int i) => new LocalDeShaft(pontos[i], new Ponto(0, 1, 0),
                new DimensoesDoShaft(450, 120), "Parede", 0, false);
            TuboDaDescida[] Fila(int i) => new[] { new TuboDaDescida(entrada.Rede, 100, 100, pontos[i]) };
            var parada = new DescidaReta(torre, SituacaoDaDescida.Para, 1, PredioEmTorre.Tipo2,
                new ObstaculoDaDescida(MotivoDaDescida.Estrutura, "Viga", null, PredioEmTorre.Tipo2),
                Array.Empty<ObstaculoDaDescida>(), Fila(0), -1, Array.Empty<TuboPedido>(), 450);
            var descida = new DescidaReta(abaixo, SituacaoDaDescida.ChegaAoFim, 2,
                null, null, Array.Empty<ObstaculoDaDescida>(), Fila(1), -1, Array.Empty<TuboPedido>(), 450);
            var linha = new LocalAnalisado(Shaft(0), verificacao, Array.Empty<Rota>(), null, Array.Empty<string>(), 0, parada, lugar);
            var local = new LocalAnalisado(Shaft(1), verificacao, new[] { rota }, null, Array.Empty<string>(), 1, descida);
            return TravessiasDoDesvio.Conferir(new OpcaoDeTransicao(new[] { linha }, 0, local, new[] { entrada }, 80));
        }

        private static Prisma Parede(string nome, double x, double z0 = 0, double z1 = 3000, double y = -100) =>
            new Prisma(nome, CategoriaDoPrisma.ParedeLeve, PredioEmTorre.Regiao(x, y, x + 80, 100), z0, z1);

        [Fact]
        public void ContaCadaParedeUmaVezEDistingueABolsaQueEncostaSemOTubo()
        {
            var estudo = Conferir(20, Parede("A", 400), Parede("A", 480), Parede("B", 0, y: 55),
                Parede("B", 80, y: 55), Parede("C", 300, y: 55));
            Assert.Equal(2, estudo.Travessias);
            Assert.Equal(1, estudo.CurvasEmParede);
            Assert.Contains("bolsas em B", estudo.Resumo);
            Assert.Contains("tubo em A", estudo.Resumo);
        }

        [Fact]
        public void ContaAsDuasVerticaisMasNaoOAndarVizinho()
        {
            var estudo = Conferir(20, Parede("teto", -40, 2950), Parede("piso", 960, 0, 150),
                Parede("acima", 0, 2999.9999999, 5000), Parede("abaixo", 950, -3000, 0.0000001));
            Assert.Equal(2, estudo.Travessias);
            Assert.Equal(0, estudo.CurvasEmParede);
            Assert.Contains("teto", estudo.Resumo);
            Assert.Contains("piso", estudo.Resumo);
        }

        [Fact]
        public void ReuneAsPartesDaMesmaParedeSemMisturarVinculos()
        {
            var estudo = Conferir(20, Parede("Parede 7, parte 2 (A)", 300),
                Parede("Parede 7, parte 3 (A)", 0), Parede("Parede 7 (B)", 500));
            Assert.Equal(2, estudo.Travessias);
            Assert.Equal(1, estudo.CurvasEmParede);
            Assert.Contains("bolsas em Parede 7 (A)", estudo.Resumo);
            Assert.Contains("tubo em Parede 7 (B)", estudo.Resumo);
        }

        [Fact]
        public void AvaliaAAlturaOndeOTuboPassaEPreservaOsVazios()
        {
            var furo = new RegiaoEmPlanta(PredioFicticio.Retangulo(-200, -500, 1200, 500),
                new[] { PredioFicticio.Retangulo(-100, -150, 1100, 150) });
            var estudo = Conferir(20, Parede("antes", 200, 0, 2644), Parede("depois", 750, 0, 2644),
                new Prisma("vazio", CategoriaDoPrisma.ParedeLeve, furo, 0, 3000),
                new Prisma("estrutura", CategoriaDoPrisma.ParedeEstrutural, PredioEmTorre.Regiao(450, -50, 550, 50), 0, 3000));
            Assert.Equal(1, estudo.Travessias);
            Assert.Contains("depois", estudo.Resumo);
        }

        [Theory]
        [InlineData(20, 0)]
        [InlineData(15, 5)]
        [InlineData(-47, 20)]
        [InlineData(-10.5, 19.5)]
        public void EstimaAFolgaSobOTuboComORebaixoDaProposta(double sobra, double falta)
        {
            var estudo = Conferir(sobra);
            Assert.Equal(falta, estudo.DeficitMm);
            Assert.Equal(falta > 0 ? 1 : 0, estudo.SemFolga);
            if (falta > 0) Assert.Contains($"até {Math.Ceiling(falta)} mm", estudo.Resumo);
            else Assert.Empty(estudo.Resumo);
        }
    }
}
