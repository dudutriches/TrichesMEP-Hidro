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
        public void DesfazACurvaCurtaDaPrimeiraCelulaSemAtravessarAreaProibida()
        {
            var pontos = new[] { new Ponto(300, 800, 11700), new Ponto(300, 890, 11699), new Ponto(1500, 890, 11687) };
            var dados = (pontos, new Ponto(1500, 890, 0));
            var livre = SimularComAreas(80, Array.Empty<RegiaoEmPlanta>(), dados);
            Assert.Empty(livre.Avisos);
            var eixo = Assert.Single(livre.Eixos);
            Assert.True(eixo.AjustouPontas);
            Assert.Equal(2, eixo.Curvas);
            Assert.Equal(2, eixo.Pontos.Count);
            Assert.Equal(eixo.PercursoMm / 100, eixo.QuedaMm, 5);
            Assert.Equal(80, eixo.RaioDaCurvaMm);

            var bloqueada = SimularComAreas(80, new[] { PredioEmTorre.Regiao(550, 730, 610, 780) }, dados);
            Assert.Contains("curva", Assert.Single(bloqueada.Avisos));
            Assert.Equal(pontos, Assert.Single(bloqueada.Eixos).Pontos);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void DesencontraAsCurvasDeDoisTubosNaMesmaFace(int lado)
        {
            Ponto Em(double x, double y, double z = 0) => new Ponto(5000 + lado * x, 4000 + y, z);
            var um = new[] { Em(2700, 760, 11700), Em(680, 760, 11679), Em(-55, 70, 11668) };
            var dois = new[] { Em(2700, 560, 11700), Em(780, 560, 11680), Em(190, -50, 11671) };
            var resultado = SimularComAreas(80, Array.Empty<RegiaoEmPlanta>(), (um, Em(0, 0)), (dois, Em(112, 0)));
            Assert.Empty(resultado.Avisos);
            Assert.False(resultado.TemInterferenciaInterna);
            Assert.All(resultado.Eixos, eixo =>
            {
                Assert.True(eixo.AjustouPontas);
                Assert.Equal(4, eixo.Curvas);
                Assert.Equal(eixo.Pontos.Last().X, eixo.Pontos[2].X);
                Assert.True(eixo.Tracado3D.Zip(eixo.Tracado3D.Skip(1), (a, b) => a.Z >= b.Z).All(ok => ok));
            });
            Assert.True(resultado.Eixos[0].Pontos[2].Y > resultado.Eixos[1].Pontos[2].Y);
        }

        [Fact]
        public void AntecipaACurvaNoTrechoRetoParaEvitarAQuina()
        {
            var um = new[] { new Ponto(7700, 4760, 11700), new Ponto(5680, 4760, 11679), new Ponto(4945, 4070, 11668) };
            var dois = new[] { new Ponto(7700, 4560, 11700), new Ponto(5780, 4560, 11680), new Ponto(5190, 3950, 11671) };
            var quina = PredioEmTorre.Regiao(5490, 4410, 5510, 4430);
            var resultado = SimularComAreas(80, new[] { quina }, (um, new Ponto(5000, 4000, 0)), (dois, new Ponto(5112, 4000, 0)));
            Assert.Empty(resultado.Avisos);
            var e = resultado.Eixos[1];
            Assert.True(e.Pontos[1].X > dois[1].X);
            Assert.All(e.Tracado3D.Zip(e.Tracado3D.Skip(1), quina.DistanciaMm), d => Assert.True(d >= 80.8));
        }

        [Fact]
        public void OForroTerminaNaBordaMasAAreaSemTuboValeAteADescida()
        {
            // 9.000 de nível + 2.500 de pé-direito + 50 de forro + 80,8 de raio e folga.
            var pontos = new[] { new Ponto(4050, 4000, 11640), new Ponto(4930, 4000, 11630.9) };
            var dados = (pontos, new Ponto(5000, 4000, 0));
            var livre = SimularComAreas(80, Array.Empty<RegiaoEmPlanta>(), dados);
            Assert.Empty(livre.Avisos);
            Assert.Equal(2, Assert.Single(livre.Eixos).Curvas);
            var bloqueada = SimularComAreas(80, new[] { PredioEmTorre.Regiao(4990, 3990, 5010, 4010) }, dados);
            Assert.Contains("curva", Assert.Single(bloqueada.Avisos));
        }

        [Fact]
        public void NaoEntraDeFrenteSeHaUmaBarreiraNoTrechoNovo()
        {
            var pontos = new[] { new Ponto(7500, 4760, 11700), new Ponto(5680, 4760, 11681), new Ponto(4945, 4070, 11670) };
            var dados = (pontos, new Ponto(5000, 4000, 0));
            var barreira = PredioEmTorre.Regiao(4960, 4100, 5010, 4110);
            var bloqueada = SimularComAreas(80, new[] { barreira }, dados);
            Assert.Contains("curva", Assert.Single(bloqueada.Avisos));
            var eixo = Assert.Single(bloqueada.Eixos);
            Assert.Equal(0, eixo.Curvas);
            Assert.Equal(pontos[2], eixo.Pontos[2]);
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
