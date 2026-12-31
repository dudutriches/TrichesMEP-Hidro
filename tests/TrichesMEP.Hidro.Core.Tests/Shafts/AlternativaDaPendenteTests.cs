using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A origem que o plano deixou sem desvio. Outro canto resolve, mas traz um aviso que o dela não tinha: a troca é proposta ao
    /// projetista, com o aviso, e nunca é feita sozinha.</summary>
    public sealed class AlternativaDaPendenteTests
    {
        // No Tipo 2, paredes estruturais fecham a parte norte do banheiro, onde fica o tanque, e nenhum desvio sai dali. A sul fica livre.
        private static PredioEmTorre Fechado(double vigaAoSulMm)
        {
            Prisma Estrutural(int id, double x0, double y0, double x1, double y1) =>
                Elemento(CategoriaDoPrisma.ParedeEstrutural, id, x0, y0, x1, y1, 0, 2850);
            var apoio = Elemento(CategoriaDoPrisma.ParedeLeve, 41, 3500, 900, 3650, 2500, 0, 2850);
            return Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .So(Tipo2, Laje(), Estrutural(31, 0, 2550, 1900, 2700), Estrutural(32, 0, 1000, 150, 2550),
                    Estrutural(33, 1750, 1000, 1900, 2550), Estrutural(34, 0, 850, 1900, 1000), apoio,
                    Elemento(CategoriaDoPrisma.ParedeLeve, 35, 1750, 0, 1900, 850, 0, 2850),
                    Elemento(CategoriaDoPrisma.Viga, 89, 0, vigaAoSulMm, 1900, 2700, -500, 0))
                .Com(Primeiro, apoio).Com(Terreo, apoio);
        }

        // No canto sudeste, os tubos ficam junto da parede leste, com a borda em x = 1639. Uma folga de menos de 30 mm vira aviso.
        private static Prisma VigaAte(double x) => Elemento(CategoriaDoPrisma.Viga, 90, 900, 0, x, 1000, -500, 0);

        // O tubo não desce reto de nenhum canto: no Tipo 2, a área do banheiro não recebe shaft. No sudeste, há um armário.
        private static PredioEmTorre SoODesvio() => Fechado(0).ComAreaSemShaft(Tipo2, Regiao(-1000, -1000, 2100, 3000))
            .Com(Tipo3, Peca(TipoDePeca.Armario, 1200, 150, 1750, 840, 30));

        private static ResultadoDaAnalise Planejar(PredioEmTorre torre)
        {
            var pedido = new PedidoPorAparelho(torre.Caminho(), Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, 1,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            return new SessaoDeTransicoes().Planejar(pedido, pedido.Caminho.Pavimentos
                .Select(_ => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray(), null, 80, null, default);
        }

        private static (string Motivo, LocalAnalisado Aceita, PlanoDeTransicoes Depois) Buscar(PredioEmTorre torre)
        {
            var plano = Planejar(torre);
            Assert.Empty(plano.Plano.Escolhidas);
            Assert.True(plano.PodeBuscarAlternativas);
            var busca = plano.BuscarAlternativas(null, default);
            var proposta = Assert.Single(busca.Alteracoes);
            Assert.True(proposta.RecuperaDescida);
            Assert.Same(plano, busca.Aplicar(Array.Empty<AlteracaoDeShafts>()));
            var depois = busca.Aplicar(busca.Alteracoes);
            Assert.DoesNotContain(depois.Plano.Pendencias, p => p.StartsWith("Sem combinação"));
            return (proposta.Motivo, depois.Locais.First(), depois.Plano);
        }

        [Fact]
        public void OfereceOCantoQuePermiteODesvioEDizOAvisoNovo()
        {
            var (motivo, aceita, depois) = Buscar(SoODesvio());
            Assert.Contains("Aviso novo · Sobreposição com Armário 30 (ARQ). Confira a marcenaria.", motivo);
            Assert.DoesNotContain("fora do canto", motivo);
            Assert.Equal(SituacaoDaDescida.Para, aceita.Descida.Situacao);
            var opcao = Assert.Single(depois.Escolhidas);
            Assert.Same(opcao, depois.Para(aceita));
            Assert.True(opcao.Local.Descida.ChegaAoFim);
            Assert.False(opcao.Simulacao.ComConflito);
        }

        /// <summary>A outra prumada do pavimento já usa o melhor lugar da parede. A alternativa vai para o seguinte, sem tirar a outra.</summary>
        [Fact]
        public void OLugarNovoRespeitaAReservaQueAOutraJaTem()
        {
            Prisma Leve(int id, double x0, double y0, double x1, double y1) =>
                Elemento(CategoriaDoPrisma.ParedeLeve, id, x0, y0, x1, y1, 0, 2850);
            var so = SoODesvio();
            var comVizinha = so.Com(Tipo3, Leve(51, 5000, 2550, 6900, 2700), Leve(52, 5000, 0, 5150, 2700), Leve(53, 6750, 0, 6900, 2700),
                    Leve(54, 5000, 0, 6900, 150)).Com(Tipo3, Peca(TipoDePeca.Tanque, 5300, 390, 5500, 590))
                .ComAreaSemShaft(Tipo2, Regiao(3660, -1000, 12000, 9000));
            var melhor = Assert.Single(Buscar(so).Depois.Escolhidas).Local.Local;
            var plano = Planejar(comVizinha);
            var vizinha = Assert.Single(plano.Plano.Escolhidas);
            var ocupado = new RegiaoEmPlanta(vizinha.Local.Local.Retangulo);
            Assert.True(ocupado.Sobrepoe(melhor.Retangulo));
            var busca = plano.BuscarAlternativas(null, default);
            var depois = busca.Aplicar(busca.Alteracoes.Where(a => a.RecuperaDescida).ToList()).Plano;
            Assert.Contains(vizinha, depois.Escolhidas);
            var nova = Assert.Single(depois.Escolhidas, o => o != vizinha);
            Assert.Equal("Serviço 1", Assert.Single(nova.Origens).Lugar.Nome);
            Assert.False(ocupado.Sobrepoe(nova.Local.Local.Retangulo));
            Assert.False(nova.Simulacao.InterfereCom(vizinha.Simulacao));
        }

        [Fact]
        public void OfereceADescidaRetaEDizOAvisoNovo()
        {
            var (motivo, aceita, _) = Buscar(Fechado(1100).Com(Tipo3, VigaAte(1615)));
            Assert.Contains("Aviso novo · folga de 2,4 cm até viga 90 (EST) (Tipo 3).", motivo);
            Assert.True(aceita.Descida.ChegaAoFim);
        }

        // No Primeiro, uma parede leve embaixo do único canto que desce reto.
        private static PredioEmTorre ComParedeNaReta() => Fechado(1100).Com(Tipo3, VigaAte(1580))
            .Com(Primeiro, Elemento(CategoriaDoPrisma.ParedeLeve, 42, 900, 150, 1660, 1100, 0, 2850));

        /// <summary>A parede leve de um andar de baixo é aviso no estudo do tipo, e aqui também. Entra só quando nada mais serve.</summary>
        [Fact]
        public void SemOutraSaidaOfereceARetaQueEntraNaParedeLeveDeBaixo()
        {
            var (motivo, aceita, _) = Buscar(ComParedeNaReta()
                .ComAreaSemShaft(Tipo2, Regiao(-1000, -1000, 1600, 9000)).ComAreaSemShaft(Tipo2, Regiao(1900, -1000, 11000, 9000)));
            Assert.Contains("Aviso novo · 2,1 cm em parede 42 (ARQ) (Primeiro).", motivo);
            Assert.True(aceita.Descida.ChegaAoFim);
        }

        /// <summary>Com um desvio que não encosta em nada, a reta que entra na parede de baixo não é oferecida.</summary>
        [Fact]
        public void ODesvioSemContatoVemAntesDaRetaQueEntraNaParedeLeveDeBaixo()
        {
            var (motivo, aceita, depois) = Buscar(ComParedeNaReta());
            Assert.DoesNotContain("parede 42", motivo);
            Assert.False(aceita.Descida.ChegaAoFim);
            Assert.NotNull(depois.Para(aceita));
        }

        /// <summary>A mesma viga passa rente aos dois lugares. O aviso que a posição de antes já tinha não sai como novo.</summary>
        [Fact]
        public void OAvisoQueAPosicaoDeAntesJaTinhaNaoSaiComoNovo()
        {
            Prisma Trecho(double y0, double x1, double y1) => Elemento(CategoriaDoPrisma.Viga, 90, 900, y0, x1, y1, -500, 0);
            var torre = SoODesvio().Com(Tipo3, Trecho(2000, 1615, 2500), Trecho(285, 1550, 600));
            var (motivo, aceita, _) = Buscar(torre);
            Assert.All(new[] { Planejar(torre).Locais.First(), aceita }, l => Assert.Contains(l.Descida.Avisos, a => a.Peca == "viga 90 (EST)"));
            Assert.Contains("Aviso novo · Sobreposição com Armário 30 (ARQ). Confira a marcenaria.", motivo);
            Assert.DoesNotContain("viga 90", motivo);
        }

        [Fact]
        public void OCantoProibidoNaoEOferecido()
        {
            var plano = Planejar(Fechado(1100).Com(Tipo3, VigaAte(1615)).ComAreaSemTubo(Regiao(1600, 0, 1900, 840)));
            var busca = plano.BuscarAlternativas(null, default);
            Assert.Empty(busca.Alteracoes);
            Assert.Contains(busca.AvisosDaBusca, a => a.StartsWith("Serviço 1 · "));
        }
    }
}
