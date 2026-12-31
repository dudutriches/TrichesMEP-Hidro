using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O tubo que já desce no centro da célula de chegada não anda na malha, e a rota dele tem um vértice só. O que falta até o
    /// shaft é o complemento do eixo. Levado para a transição, o plano dele se repete como os outros.</summary>
    public sealed class TuboSobreAReservaTests
    {
        // A folga da busca, escrita aqui para não depender da conta do produto.
        private const double FolgaMm = 30;

        private static PredioEmTorre Torre(double x) => x < 5000 ? BuscaDasPendentesTests.UmaFace()
            : Padrao().So(Tipo2, Laje(), Elemento(CategoriaDoPrisma.ParedeLeve, 23, 6000, 500, 6150, 3000, 0, 2850))
                .ComAreaSemShaft(Tipo2, Regiao(0, 0, 5798, 8000)).ComAreaSemShaft(Tipo2, Regiao(0, 0, 10000, 2798))
                .ComAreaSemShaft(Tipo2, Regiao(6010, 0, 10000, 8000)).ComAreaSemShaft(Tipo2, Regiao(0, 3010, 10000, 8000));

        // Sobre a parede, a viga fica a 90 mm do eixo da prumada, que continua com folga. A outra passa também por cima dela.
        private static Prisma Viga(double x, bool soNaParede, double fundoMm) => x < 5000
            ? Elemento(CategoriaDoPrisma.Viga, 91, 3000, soNaParede ? 940 : 700, 4500, 1150, fundoMm, 2850)
            : Elemento(CategoriaDoPrisma.Viga, 91, soNaParede ? 5940 : 5700, 500, 6150, 3200, fundoMm, 2850);

        private static (LocalAnalisado Origem, PlanoDeTransicoes Plano, EixoDoDesvio Eixo) Planejar(double x, double y)
        {
            var origem = OrigemParada.De(Torre(x).Caminho(Tipo2), 1, new Ponto(x, y, 0));
            var plano = OrigemParada.Planejar(new[] { origem });
            var proposta = Assert.Single(plano.Escolhidas);
            Assert.Single(proposta.Local.Trecho1.Single().Pontos);
            return (origem, plano, proposta.Simulacao.Eixos.Single());
        }

        private static double MenorDistanciaMm(EixoDoDesvio eixo, Prisma viga) =>
            MedidasPorAmostra.AoLongo(eixo.Pontos).Min(p => MedidasPorAmostra.AteOSolidoMm(p, viga));

        [Theory]
        [InlineData(3450, 850)]
        [InlineData(3650, 850)]
        [InlineData(5850, 2850)]
        public void SemVigaNovaOEstudoRepeteOTracado(double x, double y)
        {
            var (origem, plano, eixo) = Planejar(x, y);
            var estudo = OrigemParada.Levar(plano, origem);
            Assert.Equal(eixo.Pontos, estudo.Locais.First().Simulacao.Eixos.Single().Pontos);
            Assert.StartsWith("Posição planejada na primeira linha.", estudo.Avisos.First());
        }

        [Theory]
        [InlineData(3450, 850, true, 2720)]
        [InlineData(3450, 850, false, 2450)]
        [InlineData(3650, 850, true, 2600)]
        [InlineData(3650, 850, false, 2720)]
        [InlineData(5850, 2850, true, 2450)]
        [InlineData(5850, 2850, false, 2600)]
        public void ComVigaNovaOTuboDesceEPassaPorBaixoDela(double x, double y, bool soNaParede, double fundoMm)
        {
            var (origem, plano, antes) = Planejar(x, y);
            var agora = Torre(x).Com(Tipo2, Viga(x, soNaParede, fundoMm)).Caminho(Tipo2);
            var viga = agora.Pavimentos[0].Pavimento.Elementos.Single(e => e.Referencia.StartsWith("Viga 91"));
            double livreMm = antes.Prumada.DiametroExternoDoDesvioMm / 2 + FolgaMm;
            Assert.True(MenorDistanciaMm(antes, viga) < livreMm);

            var estudo = OrigemParada.Levar(plano, origem, agora);
            var local = estudo.Locais.First();
            var eixo = local.Simulacao.Eixos.Single();
            Assert.True(MenorDistanciaMm(eixo, viga) >= livreMm - 0.01);
            Assert.Equal(0, MedidasPorAmostra.Planta(new Ponto(x, y, 0), eixo.Pontos.First()), 3);
            Assert.Equal(0, MedidasPorAmostra.Planta(local.Descida.Tubos.Single().Centro, eixo.Pontos.Last()), 3);
            Assert.True(eixo.QuedaMm >= eixo.PercursoMm * eixo.Prumada.DeclividadePercentual / 100 - 0.01);
            Assert.Equal(plano.Para(origem).Local.Local.Centro, local.Local.Centro);
            Assert.StartsWith("O contorno planejado se repetiu, mas a montagem mudou.", estudo.Avisos.First());
        }

        [Fact]
        public void AVigaQueFechaOLugarERecusadaComOMotivo()
        {
            var (origem, plano, _) = Planejar(3450, 850);
            CaminhoDaDescida Com(Prisma viga) => Torre(3450).Com(Tipo2, viga).Caminho(Tipo2);
            var semLugar = OrigemParada.Levar(plano, origem, Com(Viga(3450, true, 2300)));
            Assert.Empty(semLugar.Locais);
            Assert.StartsWith("A posição planejada não se repetiu.", semLugar.Avisos.First());

            var presa = Assert.Throws<InvalidOperationException>(() => OrigemParada.Levar(plano, origem,
                Com(Elemento(CategoriaDoPrisma.Viga, 91, 1950, -650, 4950, 2350, 2300, 2850))));
            Assert.StartsWith("Prumada presa, sem espaço livre para o tubo por perto: Esgoto, ponto 1.", presa.Message);
        }

        /// <summary>Sem mudança nenhuma na leitura. Um tubo da origem já está sobre a reserva, e o outro dá a volta no desvio da primeira. O
        /// vértice só de um não pode fazer o outro perder a volta.</summary>
        [Fact]
        public void OOutroTuboDaMesmaOrigemRepeteAVolta()
        {
            var caminho = BuscaDasPendentesTests.UmaFace(CategoriaDoPrisma.ParedeEstrutural, 10000)
                .ComAreaSemShaft(Tipo2, Regiao(5160, 0, 10000, 999)).Caminho(Tipo2);
            var origens = new[] { OrigemParada.De(caminho, 1, new Ponto(1000, 900, 0)), OrigemParada.De(caminho, 2, new Ponto(3560, 6000, 0), 1,
                new TuboDaDescida(RedeDaPrumada.Servico, 100, 101.6, new Ponto(3850, 850, 0))) };
            var plano = OrigemParada.Planejar(origens);
            var proposta = plano.Para(origens[1]);
            Assert.Contains(proposta.Local.Trecho1, r => r.Pontos.Count == 1);
            var estudo = OrigemParada.Levar(plano, origens[1]);
            Assert.Equal(proposta.Simulacao.Eixos.Select(e => e.Pontos), estudo.Locais.First().Simulacao.Eixos.Select(e => e.Pontos));
            Assert.StartsWith("Posição planejada na primeira linha.", estudo.Avisos.First());
        }
    }
}
