using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O lugar do shaft Aprovado fica ocupado também para o tubo horizontal. No Tipo 2, a única parede que aceita a reserva
    /// fica a 2 m da prumada, e um shaft já aprovado está no meio do caminho.</summary>
    public sealed class ShaftAprovadoNoCaminhoTests
    {
        private static readonly Ponto Partida = new Ponto(1375, 2490, 0), NoAprovado = new Ponto(2400, 1900, 0);
        private static readonly RegiaoEmPlanta NoCaminho = Regiao(2250, 1700, 2550, 2100);

        private readonly CaminhoDaDescida _torre = Padrao().So(Tipo2, Laje(),
            Elemento(CategoriaDoPrisma.Viga, 89, 0, 1300, 2700, 2700, -500, 0),
            Elemento(CategoriaDoPrisma.ParedeLeve, 22, 3300, 1000, 4800, 1150, 0, 2850)).Caminho(Tipo2);

        private static ShaftExistente Aprovado(RegiaoEmPlanta regiao) =>
            new ShaftExistente("SH-01", SituacaoDoShaft.Aprovado, regiao.Contorno);

        private LocalAnalisado Origem(int n, Ponto ponto) => OrigemParada.De(_torre, n, ponto);

        private static readonly AlturasInformadas Alturas = new AlturasInformadas(2500, null, false, false);

        private PlanoDeTransicoes Planejar(LocalAnalisado[] origens, params ShaftExistente[] aprovados) =>
            AnaliseDasTransicoes.Planejar(origens, new[] { aprovados }, 2500, null, 80, null, default);

        private PedidoDeAnalise NoAndar(params ShaftExistente[] aprovados)
        {
            var caminho = new CaminhoDaDescida(_torre.Pavimentos[0], Array.Empty<PavimentoDaDescida>(), _torre.Saida, _torre.AreasSemTubo);
            var prumadas = new[] { new PrumadaDeEntrada("Esgoto", RedeDaPrumada.Esgoto, Partida, 100, 101.6, null) };
            return new PedidoDeAnalise(caminho.Analisado.Pavimento, null, Alturas, null, prumadas, DimensoesDoShaft.Sugerir(prumadas), 80,
                Array.Empty<RegiaoEmPlanta>(), caminho.AreasSemTubo, Array.Empty<RegiaoEmPlanta>(), aprovados, Array.Empty<Ponto>(),
                Array.Empty<string>(), descida: caminho);
        }

        internal static bool Entra(IReadOnlyList<Ponto> tubo, RegiaoEmPlanta shaft) =>
            Enumerable.Range(1, tubo.Count - 1).Any(i => shaft.Cobre(tubo[i - 1], tubo[i], 101.6 / 2));

        private static IReadOnlyList<Ponto> Tubo(PlanoDeTransicoes plano, LocalAnalisado origem) =>
            Assert.Single(plano.Para(origem).Simulacao.Eixos).Pontos;

        /// <summary>O segundo shaft fica só na rota que a montagem prefere, e não na da grade: ela também tem de vê-lo.</summary>
        [Theory]
        [InlineData(2250, 1700, 2550, 2100)]
        [InlineData(2100, 2400, 2200, 2500)]
        public void OPlanoMontadoContornaOAprovado(double x0, double y0, double x1, double y1)
        {
            var origem = Origem(1, Partida);
            var shaft = Regiao(x0, y0, x1, y1);
            Assert.True(Entra(Tubo(Planejar(new[] { origem }), origem), shaft));

            var opcao = Planejar(new[] { origem }, Aprovado(shaft)).Para(origem);
            Assert.False(opcao.Simulacao.ComConflito);
            Assert.False(Entra(Assert.Single(opcao.Simulacao.Eixos).Pontos, shaft));
            Assert.False(Entra(Assert.Single(opcao.Local.Trecho1).Pontos, shaft));
        }

        [Fact]
        public void SugeridoEDescartadoNaoFechamOCaminho()
        {
            var origem = Origem(1, Partida);
            var livre = Tubo(Planejar(new[] { origem }), origem);
            foreach (var situacao in new[] { SituacaoDoShaft.Sugerido, SituacaoDoShaft.Descartado })
                Assert.Equal(livre, Tubo(Planejar(new[] { origem }, new ShaftExistente("SH-01", situacao, NoCaminho.Contorno)), origem));
        }

        [Fact]
        public void AAnaliseDoAndarEASugestaoReabertaContornamOAprovado()
        {
            var origem = Origem(1, Partida);
            Assert.True(Entra(AnaliseDeShafts.Executar(NoAndar(), null, default).Locais.First().Trecho1[0].Pontos, NoCaminho));

            var andar = AnaliseDeShafts.Executar(NoAndar(Aprovado(NoCaminho)), null, default);
            Assert.Contains(andar.Locais, l => l.Viavel);
            Assert.All(andar.Locais.Where(l => l.Viavel), l => Assert.False(Entra(l.Trecho1[0].Pontos, NoCaminho)));
            // A sugestão foi feita antes de o shaft do caminho ser aprovado.
            var antiga = TubosDaTransicao.DoPlano(Planejar(new[] { origem }).Para(origem));
            var reaberta = antiga.Analisar(NoAndar(Aprovado(NoCaminho)), null, default);
            Assert.Contains(reaberta.Locais, l => l.Viavel);
            Assert.All(reaberta.Locais.Where(l => l.Viavel), l => Assert.All(l.Simulacao.Eixos, e => Assert.False(Entra(e.Pontos, NoCaminho))));
        }

        /// <summary>O shaft aprovado por onde a própria prumada desce não a prende, nem quando ela sai longe da borda dele.</summary>
        [Theory]
        [InlineData(1200, 2380, 1550, 2550)]
        [InlineData(600, 1700, 2200, 3300)]
        public void OAprovadoDaPropriaPrumadaNaoAPrende(double x0, double y0, double x1, double y1)
        {
            var origem = Origem(1, Partida);
            var daOrigem = Aprovado(Regiao(x0, y0, x1, y1));
            Assert.Equal(Tubo(Planejar(new[] { origem }), origem), Tubo(Planejar(new[] { origem }, daOrigem), origem));
            Assert.Equal(AnaliseDeShafts.Executar(NoAndar(), null, default).Locais.First().Trecho1[0].Pontos,
                AnaliseDeShafts.Executar(NoAndar(daOrigem), null, default).Locais.First().Trecho1[0].Pontos);
        }

        /// <summary>A isenção é só de quem desce por ele: as outras origens continuam contornando.</summary>
        [Fact]
        public void OAprovadoDeUmaOrigemFechaOCaminhoDaOutra()
        {
            var origem = Origem(1, Partida);
            var vizinha = Origem(2, NoAprovado);
            var plano = Planejar(new[] { origem, vizinha }, Aprovado(NoCaminho));
            Assert.All(plano.Escolhidas.Where(o => o.Origens.Count == 1 && o.Origens[0] == origem),
                o => Assert.All(o.Simulacao.Eixos, e => Assert.False(Entra(e.Pontos, NoCaminho))));
            Assert.NotNull(plano.Para(vizinha));
            Assert.NotNull(plano.Para(origem));
        }

        /// <summary>A reserva inserida e aprovada não prende a prumada que chega a ela, e o caminho até ela respeita os outros aprovados.</summary>
        [Theory]
        [InlineData(SituacaoDoShaft.Sugerido)]
        [InlineData(SituacaoDoShaft.Aprovado)]
        public void OCaminhoAteAReservaInseridaContornaOutroAprovado(SituacaoDoShaft situacao)
        {
            var origem = Origem(1, Partida);
            var reserva = ReservasProntasTests.NoModelo(Planejar(new[] { origem }).Para(origem), "SH-10", situacao).Shaft;
            Assert.True(Entra(Tubo(Planejar(new[] { origem }, reserva), origem), NoCaminho));

            var opcao = Planejar(new[] { origem }, reserva, Aprovado(NoCaminho)).Para(origem);
            Assert.Equal("SH-10", opcao.Local.Verificacao.JaInserido);
            Assert.False(opcao.Simulacao.ComConflito);
            Assert.False(Entra(Assert.Single(opcao.Simulacao.Eixos).Pontos, NoCaminho));
            Assert.False(Entra(Assert.Single(opcao.Local.Trecho1).Pontos, NoCaminho));
        }

        /// <summary>No plano inicial, com a reserva da vizinha já no andar: as grades do andar são as mesmas para as duas.</summary>
        [Fact]
        public void ComAVizinhaInseridaNoAndarAOutraContinuaContornandoOAprovado()
        {
            var pedido = ReservasProntasTests.Pedido(ReservasProntasTests.Torre()
                .ComAreaSemShaft(Tipo2, Regiao(0, 0, 2900, 8000)));
            var livre = ReservasProntasTests.Planejar(pedido);
            OpcaoDeTransicao De(ResultadoDaAnalise r, string nome) => r.Plano.Para(ReservasProntasTests.Origem(r, nome));
            var reserva = ReservasProntasTests.NoModelo(De(livre, "Chuveiro 3"), "SH-10");
            var tubo = Assert.Single(De(livre, "Chuveiro 1").Simulacao.Eixos).Pontos;
            var noMeio = NoMeio(tubo);

            var opcao = De(ReservasProntasTests.Planejar(pedido, reserva, (reserva.Nivel, Aprovado(noMeio))), "Chuveiro 1");
            Assert.False(Entra(Assert.Single(opcao.Simulacao.Eixos).Pontos, noMeio));
            var sozinho = De(ReservasProntasTests.Planejar(pedido, (reserva.Nivel, Aprovado(noMeio))), "Chuveiro 1");
            Assert.Equal(Assert.Single(sozinho.Simulacao.Eixos).Pontos, Assert.Single(opcao.Simulacao.Eixos).Pontos);
        }

        internal static RegiaoEmPlanta NoMeio(IReadOnlyList<Ponto> tubo)
        {
            var (a, b) = tubo.Zip(tubo.Skip(1), (x, y) => (x, y)).OrderByDescending(t => Math.Abs(t.x.X - t.y.X) + Math.Abs(t.x.Y - t.y.Y)).First();
            double x = (a.X + b.X) / 2, y = (a.Y + b.Y) / 2;
            return Regiao(x - 200, y - 200, x + 200, y + 200);
        }
    }
}
