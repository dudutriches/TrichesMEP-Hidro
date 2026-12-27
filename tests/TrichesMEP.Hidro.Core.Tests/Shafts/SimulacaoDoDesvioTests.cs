using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class SimulacaoDoDesvioTests
    {
        // O Tipo 3 vai de 9.000 a 12.000 mm. As rotas terminam na última célula, antes da prumada.
        private static SimulacaoDoDesvio Simular(double curva, params (Ponto[] Rota, Ponto Chegada)[] dados) =>
            SimularComAreas(curva, null, dados);

        private static SimulacaoDoDesvio SimularComAreas(double curva, RegiaoEmPlanta[] areas,
            params (Ponto[] Rota, Ponto Chegada)[] dados)
        {
            var shaft = new LocalDeShaft(dados[0].Chegada, new Ponto(1, 0, 0),
                new DimensoesDoShaft(750, 120), "Parede 1", 0, false);
            var entradas = dados.Select((d, i) => new PrumadaDeEntrada("Tubo " + (i + 1), RedeDaPrumada.Esgoto,
                d.Rota[0], 100, 101.6, 1)).ToList();
            var tubos = dados.Select(d => new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, d.Chegada)).ToList();
            entradas.Insert(0, new PrumadaDeEntrada("Chuva", RedeDaPrumada.Pluvial, default, 100, 101.6, null));
            tubos.Insert(0, new TuboDaDescida(RedeDaPrumada.Pluvial, 100, 101.6, default));
            var descida = new DescidaReta(PredioEmTorre.Padrao().Caminho(), SituacaoDaDescida.ChegaAoFim, 4,
                null, null, Array.Empty<ObstaculoDaDescida>(), tubos, -1, Array.Empty<TuboPedido>(), 750);
            var rotas = dados.Select(d => new Rota(d.Rota, 1000, 15, Array.Empty<string>(), Array.Empty<string>())).ToList();
            var local = new LocalAnalisado(shaft, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                rotas, null, Array.Empty<string>(), 1, descida);
            if (areas == null) return SimulacaoDoDesvio.De(local, entradas, curva);
            var alturas = new AlturasDoPavimento(descida.Caminho.Analisado.Pavimento, new AlturasInformadas(2500, null, false, false));
            return SimulacaoDoDesvio.De(local, entradas, curva, alturas, areas);
        }

        private static (Ponto[], Ponto) Horizontal(double y = 500, double distancia = 1000) =>
            (new[] { new Ponto(0, y, 11700), new Ponto(distancia, y, 11700 - distancia / 100) }, new Ponto(distancia, y, 0));

        private static (Ponto[], Ponto) Transversal(double z) =>
            (new[] { new Ponto(500, 0, z), new Ponto(500, 1000, z - 10) }, new Ponto(500, 1000, 0));

        [Fact]
        public void CompletaComQuedaAteOTuboEArredondaAsDuasCurvas()
        {
            var simulacao = Simular(80, (Horizontal().Item1, new Ponto(1250, 500, 0)));
            Assert.False(simulacao.ComConflito);
            var eixo = Assert.Single(simulacao.Eixos);
            Assert.Equal(250, eixo.ComplementoMm);
            Assert.Equal(12.5, eixo.QuedaMm, 5);
            Assert.Equal(11687.5, eixo.Pontos.Last().Z, 5);
            Assert.Equal(1250, eixo.Pontos.Last().X);
            Assert.Equal(2, eixo.Curvas);
            Assert.Equal(12000, eixo.Tracado3D.First().Z);
            Assert.Equal(9000, eixo.Tracado3D.Last().Z);
            Assert.True(eixo.Tracado3D.Count > eixo.Pontos.Count + 2);
            Assert.Contains("250 mm", simulacao.Resumo);
            Assert.DoesNotContain("Chuva", simulacao.Resumo);
        }

        [Theory]
        [InlineData(11700, true)]
        [InlineData(11699, true)]
        [InlineData(11500, false)]
        public void ComparaVolumesNoMesmoShaftEEntreShafts(double z, bool interfere)
        {
            var a = Simular(80, Horizontal());
            var b = Simular(80, Transversal(z));
            Assert.Equal(interfere, a.InterfereCom(b));
            Assert.Equal(interfere, b.InterfereCom(a));
            var juntos = Simular(80, Horizontal(), Transversal(z));
            Assert.Equal(interfere, juntos.ComConflito);
            Assert.Equal(interfere, juntos.TemInterferenciaInterna);
            Assert.Equal(2, juntos.Eixos.Count);
            if (interfere) Assert.Contains("Tubo 1 e Tubo 2", Assert.Single(juntos.Avisos));
        }

        [Fact]
        public void DiametroExternoContaEmParalelasMesmoComEixosDistintos()
        {
            Assert.True(Simular(80, Horizontal(), Horizontal(601)).ComConflito);
            Assert.False(Simular(80, Horizontal(), Horizontal(612)).ComConflito);
        }

        [Fact]
        public void OComplementoAteAPrumadaTambemPodeBater()
        {
            var curta = Horizontal(distancia: 300);
            Assert.False(Simular(80, curta).InterfereCom(Simular(80, Transversal(11700))));
            Assert.True(Simular(80, (curta.Item1, new Ponto(800, 500, 0))).InterfereCom(Simular(80, Transversal(11700))));
        }

        [Fact]
        public void VerificaAsDuasTangenciasNoMesmoTrecho()
        {
            var trecho = Horizontal(distancia: 210);
            Assert.False(Simular(80, trecho).ComConflito);
            var longa = Simular(145, trecho);
            Assert.True(longa.ComConflito);
            Assert.Contains("curva", Assert.Single(longa.Avisos));
            Assert.Equal(0, Assert.Single(longa.Eixos).Curvas);
        }

        [Fact]
        public void RetiraQuebraDaMalhaSomenteSeARetaInteiraTiverFolga()
        {
            var pontos = new[] { new Ponto(300, 1000, 11700), new Ponto(320, 1050, 11699), new Ponto(1300, 1000, 11685) };
            var dados = (pontos, new Ponto(1300, 1000, 0));
            var livre = SimularComAreas(80, Array.Empty<RegiaoEmPlanta>(), dados);
            Assert.False(livre.ComConflito, string.Join(" ", livre.Avisos));
            var eixo = Assert.Single(livre.Eixos);
            Assert.True(eixo.AjustouPontas);
            Assert.Equal(1000, eixo.PercursoMm);
            Assert.Equal(15, eixo.QuedaMm);
            // A área fica a 75 mm da reta proposta. O traçado original a contorna.
            var comArea = SimularComAreas(80, new[] { PredioEmTorre.Regiao(800, 900, 820, 925) }, dados);
            Assert.False(Assert.Single(comArea.Eixos).AjustouPontas);
            Assert.True(comArea.ComConflito);
            Assert.False(comArea.TemInterferenciaInterna);
        }

        [Fact]
        public void SinalizaCotaEQuedaIncompativeis()
        {
            var rota = new[] { new Ponto(0, 0, 11700), new Ponto(1000, 0, 12100) };
            var simulacao = Simular(80, (rota, new Ponto(1000, 0, 0)));
            Assert.True(simulacao.ComConflito);
            Assert.Contains(simulacao.Avisos, a => a.Contains("cota"));
            Assert.Contains(simulacao.Avisos, a => a.Contains("declividade"));
        }
    }
}
