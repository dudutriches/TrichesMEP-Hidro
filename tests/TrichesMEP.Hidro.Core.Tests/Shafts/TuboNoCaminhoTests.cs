using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O estudo não traça o pluvial nem a ventilação. O desvio que passa no lugar deles sai com o nome do tubo e o dono.</summary>
    public sealed class TuboNoCaminhoTests
    {
        private const string OQueFazer = " Troque a ordem dos tubos no shaft ou confira em corte.";

        internal static TuboDaDescida Pluvial(double x, double y) =>
            new TuboDaDescida(RedeDaPrumada.Pluvial, 100, 101.6, new Ponto(x, y, 0));

        // No Tipo 2, a prumada fica a oeste, e a única parede, a leste.
        internal static CaminhoDaDescida Caminho() => Padrao().So(Tipo2, Laje(),
            Elemento(CategoriaDoPrisma.ParedeLeve, 22, 3300, 1000, 4800, 1150, 0, 2850)).Caminho(Tipo2);

        private static void Confere(OpcaoDeTransicao opcao, TuboNoCaminho tubo) => Assert.Contains(opcao.Simulacao.Eixos, e =>
            Enumerable.Range(1, e.Pontos.Count - 1).Any(i => Regiao(tubo.Tubo.Centro.X - 1, tubo.Tubo.Centro.Y - 1, tubo.Tubo.Centro.X + 1,
                tubo.Tubo.Centro.Y + 1).Cobre(e.Pontos[i - 1], e.Pontos[i], (tubo.Tubo.ExternoMm + e.Prumada.DiametroExternoDoDesvioMm) / 2 + 10)));

        [Fact]
        public void PluvialDoProprioShaftSaiComONomeESemMudarOPlano()
        {
            var caminho = Caminho();
            var ponto = new Ponto(1375, 2490, 0);
            LocalAnalisado antes = OrigemParada.De(caminho, 1, ponto, 1, Pluvial(1263, 2490)),
                noCaminho = OrigemParada.De(caminho, 1, ponto, 1, Pluvial(1487, 2490));

            var livre = OrigemParada.Planejar(new[] { antes });
            Assert.DoesNotContain(livre.NoCaminho(livre.Para(antes)), t => !t.NaChegada);

            var plano = OrigemParada.Planejar(new[] { noCaminho });
            var opcao = plano.Para(noCaminho);
            var tubo = Assert.Single(plano.NoCaminho(opcao), t => !t.NaChegada);
            Confere(opcao, tubo);
            Assert.Null(tubo.Vizinho);
            Assert.Equal("pluvial do próprio shaft, na partida", tubo.Nome);
            Assert.StartsWith("O desvio passa pelo lugar do pluvial do próprio shaft, na partida", plano.AvisoDoCaminho(opcao));
            Assert.EndsWith(OQueFazer, plano.AvisoDoCaminho(opcao));
            Assert.Equal(plano.AvisoDoCaminho(opcao), opcao.Simulacao.AvisoDoCaminho);
            Assert.Contains("1 desvio passa pelo lugar do pluvial ou da ventilação. Veja quais tubos em cada sugestão.", plano.Pendencias);
            // Só avisa: a escolha e a montagem não veem o encontro.
            Assert.DoesNotContain(opcao.Simulacao.Avisos.Concat(opcao.Local.Avisos), a => a.Contains("passa pelo lugar"));
        }

        [Fact]
        public void PluvialDoShaftVizinhoDizDeQuemE()
        {
            var caminho = Caminho();
            LocalAnalisado perto = OrigemParada.De(caminho, 1, new Ponto(1375, 2490, 0)),
                vizinha = OrigemParada.De(caminho, 2, new Ponto(2500, 700, 0), 1, Pluvial(2742, 1900));
            var plano = OrigemParada.Planejar(new[] { perto, vizinha });
            Assert.Equal(2, plano.Escolhidas.Count);
            var opcao = plano.Para(perto);
            var tubo = Assert.Single(plano.NoCaminho(opcao));
            Confere(opcao, tubo);
            Assert.Equal("Chuveiro 2", tubo.Vizinho);
            Assert.Equal("O desvio passa pelo lugar do pluvial do shaft de Chuveiro 2, na partida." + OQueFazer, plano.AvisoDoCaminho(opcao));
            Assert.Empty(opcao.Simulacao.NoCaminho);
        }

        /// <summary>No plano inicial, só a conta. Depois de refinar, o nome, também no desvio que manteve a proposta inicial.</summary>
        [Fact]
        public void OPlanoInicialSoContaEORefinadoDaONome()
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0));
            var pedido = new PedidoPorAparelho(torre.Caminho(), Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 2, 1,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            var inicial = new SessaoDeTransicoes().Planejar(pedido, pedido.Caminho.Pavimentos
                .Select(_ => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray(), null, 80, null, default);
            var opcao = Assert.Single(inicial.Plano.Escolhidas);
            Assert.NotEmpty(inicial.Plano.NoCaminho(opcao));
            Assert.Null(inicial.Plano.AvisoDoCaminho(opcao));
            Assert.Contains("1 desvio passa pelo lugar do pluvial ou da ventilação. Use Refinar soluções para ver quais tubos.",
                inicial.Plano.Pendencias);

            var estudo = inicial.Refinar(null, default);
            string doInicial = TextoDoTubo(estudo.Classificacoes(inicial));
            Assert.Contains(OQueFazer.Trim(), doInicial);
            Assert.NotEmpty(estudo.Alteracoes);
            var refinado = estudo.Aplicar(estudo.Alteracoes);
            Assert.Equal(refinado.Plano.AvisoDoCaminho(refinado.Plano.Escolhidas[0]), TextoDoTubo(estudo.Classificacoes(refinado)));
            Assert.DoesNotContain(refinado.Plano.Pendencias, p => p.Contains("para ver quais tubos"));

            static string TextoDoTubo(IEnumerable<ClassificacaoDeShaft> classes) => classes.SelectMany(c =>
                c.Detalhes.Split(new[] { Environment.NewLine }, StringSplitOptions.None)).SingleOrDefault(t => t.Contains("passa pelo lugar"));
        }
    }
}
