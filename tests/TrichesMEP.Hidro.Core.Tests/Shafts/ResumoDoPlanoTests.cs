using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O resumo diz o que a contagem cobre, quem ficou fora dela e cada fato uma vez só.</summary>
    public sealed class ResumoDoPlanoTests
    {
        private static TuboDaDescida Tubo(RedeDaPrumada rede, double x, double y) => new TuboDaDescida(rede, 100, 101.6, new Ponto(x, y, 0));

        // No Tipo 2, a única parede fica a leste.
        private static CaminhoDaDescida Caminho() => Padrao().So(Tipo2, Laje(),
            Elemento(CategoriaDoPrisma.ParedeLeve, 22, 3300, 1000, 4800, 1150, 0, 2850)).Caminho(Tipo2);

        [Theory]
        [InlineData("até a saída. 1 reserva")]
        [InlineData("até a saída para esgoto, gordura e serviço. O pluvial ainda precisa de rota até o shaft novo. 1 reserva",
            RedeDaPrumada.Pluvial)]
        [InlineData("até a saída para esgoto, gordura e serviço. O pluvial e a ventilação ainda precisam de rota até o shaft novo. 1 reserva",
            RedeDaPrumada.Pluvial, RedeDaPrumada.Ventilacao)]
        public void AContagemDizOQueAindaPrecisaDeRota(string esperado, params RedeDaPrumada[] semRota)
        {
            var origem = OrigemParada.De(Caminho(), 1, new Ponto(1375, 2490, 0), 1,
                semRota.Select((rede, i) => Tubo(rede, 1263 - 112 * i, 2490)).ToArray());
            var plano = OrigemParada.Planejar(new[] { origem });
            Assert.StartsWith("1 de 1 origens com proposta " + esperado, plano.Resumo);
            Assert.DoesNotContain(plano.Pendencias, p => p.Contains("não foram traçados"));
        }

        /// <summary>Com o shaft digitado justo, a ventilação não cabe, e o plano não atende a origem.</summary>
        [Fact]
        public void OrigemComTuboDeForaEntraNoResumo()
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .Com(Tipo2, Peca(TipoDePeca.Bacia, 600, 700, 900, 1100))
                .Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 5000, 2700, -500, 0));
            var resultado = Estudar(torre, 130);
            var linha = resultado.Locais.First();
            Assert.NotEmpty(linha.Descida.DeFora);
            Assert.Equal(SituacaoDaDescida.Para, linha.Descida.Situacao);
            Assert.Contains($"1 origem ficou fora do plano por ter tubo de fora do shaft: {linha.Lugar.Nome}. " +
                "Aumente o shaft no tipo e analise de novo.", resultado.Plano.Pendencias);
            Assert.DoesNotContain(Estudar(torre, 450).Plano.Pendencias, p => p.Contains("fora do plano"));
        }

        private static ResultadoDaAnalise Estudar(PredioEmTorre torre, double largura)
        {
            var pedido = new PedidoPorAparelho(torre.Caminho(), Array.Empty<(TipoDeAparelho, Ponto)>(), largura, 120, 1, 0,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            return new SessaoDeTransicoes().Planejar(pedido, pedido.Caminho.Pavimentos
                .Select(_ => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray(), null, 80, null, default);
        }

        /// <summary>A pendente não cabe na única parede e fica no caminho do desvio da outra.</summary>
        [Fact]
        public void APropostaAvisaQuandoPassaPelaPrumadaDaPendente()
        {
            var caminho = Caminho();
            var longe = Enumerable.Range(0, 14).Select(_ => Tubo(RedeDaPrumada.Pluvial, 300, 3800)).ToArray();
            LocalAnalisado atendida = OrigemParada.De(caminho, 1, new Ponto(1375, 2490, 0)),
                noCaminho = OrigemParada.De(caminho, 2, new Ponto(2742, 1900, 0), 1, longe),
                fora = OrigemParada.De(caminho, 3, new Ponto(500, 700, 0), 1, longe);
            var plano = OrigemParada.Planejar(new[] { atendida, noCaminho, fora });
            Assert.Null(plano.Para(noCaminho));
            Assert.Equal("A proposta ocupa o lugar da prumada de Chuveiro 2, que ficou sem proposta. Resolva essa origem antes de inserir.",
                plano.AvisoDaPendente(plano.Para(atendida)));
            var o = plano.Para(atendida);
            var noModelo = new LocalAnalisado(o.Local.Local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, "SH-10", Array.Empty<string>()),
                o.Local.Trecho1, null, Array.Empty<string>(), 1, o.Local.Descida);
            Assert.Equal("SH-10 ocupa o lugar da prumada de Chuveiro 2, que ficou sem proposta. Resolva essa origem ou mude SH-10 de lugar.",
                plano.AvisoDaPendente(new OpcaoDeTransicao(o.Origens, o.Indice, noModelo, o.Prumadas, 80)));

            var livre = OrigemParada.Planejar(new[] { atendida, fora });
            Assert.Null(livre.AvisoDaPendente(livre.Para(atendida)));
        }

        /// <summary>A pendente que para no Tipo 2 não desce até o Primeiro, onde o desvio da outra passa.</summary>
        [Theory]
        [InlineData(1, false)]
        [InlineData(2, true)]
        public void OAvisoDaPendenteValeAteOndeElaDesce(int vencidos, bool avisa)
        {
            var caminho = Padrao().So(Tipo2, Laje()).So(Primeiro, Laje(),
                Elemento(CategoriaDoPrisma.ParedeLeve, 22, 3300, 1000, 4800, 1150, 0, 2850)).Caminho(Primeiro);
            LocalAnalisado atendida = OrigemParada.De(caminho, 1, new Ponto(1375, 2490, 0), 2),
                pendente = OrigemParada.De(caminho, 2, new Ponto(2742, 1900, 0), vencidos,
                    Enumerable.Range(0, 14).Select(_ => Tubo(RedeDaPrumada.Pluvial, 300, 3800)).ToArray());
            var plano = OrigemParada.Planejar(new[] { atendida, pendente });
            Assert.Null(plano.Para(pendente));
            Assert.Equal(1, plano.Para(atendida).Indice);
            Assert.Equal(avisa, plano.AvisoDaPendente(plano.Para(atendida)) != null);
        }

        [Fact]
        public void OMesmoAvisoEmDoisAndaresSaiEmUmaLinha()
        {
            var caminho = Padrao().So(Tipo2, Laje()).So(Primeiro, Laje()).Caminho();
            var plano = OrigemParada.Planejar(new[] { OrigemParada.De(caminho, 1, new Ponto(1375, 2490, 0), 2) });
            var textos = plano.Pendencias.Select(p => p.Substring(p.IndexOf('·') + 1)).ToList();
            Assert.Contains(plano.Pendencias, p => p.StartsWith("Tipo 2 e Primeiro · Nenhuma viga do teto lida"));
            Assert.Equal(textos.Distinct(), textos);
        }

        [Fact]
        public void OsTracadosIniciaisMantidosSaemEmUmaFrase()
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310), Peca(TipoDePeca.Pia, 300, 300, 800, 700),
                    Peca(TipoDePeca.Chuveiro, 300, 1300, 500, 1500))
                .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0),
                    Elemento(CategoriaDoPrisma.Viga, 90, 0, 0, 1900, 900, -500, 0),
                    Elemento(CategoriaDoPrisma.Viga, 91, 0, 900, 700, 1800, -500, 0));
            var inicial = Estudar(torre, 450);
            var estudo = inicial.Refinar(null, default);
            Assert.Equal(3, estudo.Alteracoes.Count);
            var parte = estudo.Aplicar(estudo.Alteracoes.Take(1).ToList());
            string frase = Assert.Single(parte.Plano.Pendencias, p => p.StartsWith("Conferir bolsas e ângulos no traçado inicial de "));
            Assert.All(estudo.Alteracoes.Skip(1), a => Assert.Contains(a.Nome, frase));
        }
    }
}
