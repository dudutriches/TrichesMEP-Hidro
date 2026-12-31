using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Com uma linha escolhida, cada planta do caminho mostra a prumada no shaft em que ela desce naquele andar.</summary>
    public sealed class PrumadaNaPlantaTests
    {
        private static IEnumerable<PrumadaNaPlanta> DeCima(LocalAnalisado linha, PlanoDeTransicoes plano) =>
            Enumerable.Range(0, linha.Descida.Caminho.Pavimentos.Count + 1).Select(i => PrumadaNaPlanta.De(linha, plano, i, comRota: i < 2));

        private static Ponto[] Centros(IEnumerable<TuboDaDescida> tubos) => tubos.Select(t => t.Centro).ToArray();

        [Theory]
        [InlineData("planejar")]
        [InlineData("refinar")]
        [InlineData("buscar")]
        public void ODesvioApareceNoAndarDeleEAPrumadaMudaDeLugarDaliParaBaixo(string fase)
        {
            var resultado = ComTudoInseridoTests.Fazer(fase, Pedido(fase == "buscar" ? ComTudoInseridoTests.SoPorAlternativa()
                : Torre(daViga: Primeiro)));
            Assert.NotEmpty(resultado.Plano.Escolhidas);
            foreach (var desvio in resultado.Plano.Escolhidas)
            foreach (var linha in desvio.Origens.Select(o => resultado.Locais.Single(l => l.Local == o.Local)))
            {
                var plantas = DeCima(linha, resultado.Plano).ToList();
                for (int i = 0; i < plantas.Count; i++)
                {
                    var planta = plantas[i];
                    int doDesvio = desvio.Indice + 1;
                    Assert.Equal(i <= doDesvio ? new[] { linha.Local } : new LocalDeShaft[0], planta.Shafts);
                    Assert.Same(i >= doDesvio ? desvio.Local.Local : null, planta.Proposta);
                    Assert.Equal(i == doDesvio ? desvio.Local.Trecho1 : new Rota[0], planta.Trecho1);
                    var doTipo = Centros(linha.Descida.Tubos);
                    var novos = Centros(desvio.Local.Descida.Tubos);
                    Assert.Equal(i < doDesvio ? doTipo : i > doDesvio ? novos : doTipo.Concat(novos), Centros(planta.Tubos));
                }
            }
        }

        [Fact]
        public void AReservaQueJaEstaNoModeloNaoSaiComoProposta()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido).Plano.Escolhidas[0];
            var depois = Planejar(pedido, NoModelo(antes, "SH-10"));
            var linha = Origem(depois, antes.Origens[0].Lugar.Aparelhos[0].Nome);
            var reserva = depois.Plano.Para(linha).Local.Local;
            var plantas = DeCima(linha, depois.Plano).ToList();
            Assert.All(plantas, p => Assert.Null(p.Proposta));
            Assert.Equal(new[] { linha.Local, reserva }, plantas[antes.Indice + 1].Shafts);
            Assert.Equal(new[] { reserva }, plantas.Last().Shafts);
        }

        /// <summary>No andar do desvio e no de baixo, que ainda tem louça. Abaixo deles, só o esgoto.</summary>
        [Fact]
        public void AVentilacaoDoShaftNovoSaiSoAteOUltimoAndarComLouca()
        {
            Prisma parede = Elemento(CategoriaDoPrisma.ParedeLeve, 22, 3300, 1000, 4800, 1150, 0, 2850);
            var caminho = Padrao().So(Tipo2, Laje(), parede).So(Primeiro, Laje(), parede).So(Terreo, Laje(), parede)
                .Com(Primeiro, Peca(TipoDePeca.Bacia, 3500, 1200, 3900, 1700)).Caminho();
            var linha = OrigemParada.De(caminho, 1, new Ponto(1375, 2490, 0), 1,
                new TuboDaDescida(RedeDaPrumada.Ventilacao, 75, 75, new Ponto(1263, 2490, 0)));
            var plano = OrigemParada.Planejar(new[] { linha });
            Assert.Equal(0, plano.Para(linha).Indice);
            Assert.Equal(new[] { 1, 2, 1, 0 }, DeCima(linha, plano).Select(p => p.Tubos.Count(t => t.Rede == RedeDaPrumada.Ventilacao)));
        }

        /// <summary>Na cor de aviso, e não no verde: o do vizinho aparece junto, porque o desvio passa por ele neste andar.</summary>
        [Fact]
        public void NoAndarDoDesvioSaemOsTubosPorOndeElePassa()
        {
            var ponto = new Ponto(1375, 2490, 0);
            var doProprio = OrigemParada.De(TuboNoCaminhoTests.Caminho(), 1, ponto, 1, TuboNoCaminhoTests.Pluvial(1487, 2490));
            Confere(doProprio, OrigemParada.Planejar(new[] { doProprio }), new Ponto(1487, 2490, 0));

            var caminho = TuboNoCaminhoTests.Caminho();
            LocalAnalisado linha = OrigemParada.De(caminho, 1, ponto),
                vizinha = OrigemParada.De(caminho, 2, new Ponto(2500, 700, 0), 1, TuboNoCaminhoTests.Pluvial(2742, 1900));
            Confere(linha, OrigemParada.Planejar(new[] { linha, vizinha }), new Ponto(2742, 1900, 0));

            void Confere(LocalAnalisado daLinha, PlanoDeTransicoes plano, Ponto atingido)
            {
                var planta = PrumadaNaPlanta.De(daLinha, plano, 1, comRota: true);
                Assert.Contains(atingido, Centros(planta.Atingidos));
                Assert.DoesNotContain(atingido, Centros(planta.Preenchidos));
                Assert.Empty(PrumadaNaPlanta.De(daLinha, plano, 0, comRota: true).Atingidos);
            }
        }
    }
}
