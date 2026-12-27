using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class RecuoDasCurvasTests
    {
        private static readonly Ponto Face = new Ponto(0, 1, 0);
        private static readonly CaminhoDaDescida Torre = PredioEmTorre.Padrao().Caminho();

        private static OpcaoDeTransicao Simular(params IReadOnlyList<Ponto>[] percursos)
        {
            var redes = new[] { RedeDaPrumada.Gordura, RedeDaPrumada.Servico };
            var entradas = percursos.Select((p, i) => new PrumadaDeEntrada(redes[i].ToString(), redes[i], p.First(), 100, 101.6, 1)).ToArray();
            var tubos = percursos.Select((p, i) => new TuboDaDescida(redes[i], 100, 101.6, p.Last())).ToArray();
            var shaft = new LocalDeShaft(tubos[0].Centro, Face, new DimensoesDoShaft(450, 120), "Parede", 0, false);
            var abaixo = new CaminhoDaDescida(Torre.Pavimentos[0], Torre.Pavimentos.Skip(1).ToArray(), Torre.Saida, Torre.AreasSemTubo);
            var descida = new DescidaReta(abaixo, SituacaoDaDescida.ChegaAoFim, 2,
                null, null, Array.Empty<ObstaculoDaDescida>(), tubos, -1, Array.Empty<TuboPedido>(), 450);
            const double eixoMinimoMm = 8650;
            var rotas = percursos.Select(p => new Rota(p, p.Zip(p.Skip(1), PredioFicticio.DistanciaMm).Sum(),
                p.Last().Z - eixoMinimoMm, Array.Empty<string>(), Array.Empty<string>())).ToArray();
            var local = new LocalAnalisado(shaft, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                rotas, null, Array.Empty<string>(), 1, descida);

            var inicio = entradas[0].Ponto;
            var origem = new LocalDeShaft(inicio, Face, shaft.Dimensoes, "Parede", 0, false);
            var ponto = new Aparelho(TipoDeAparelho.Pia, entradas.Length, new[] { inicio }, 1, false);
            var lugar = new LugarNoTipo(ponto.Nome, new[] { ponto }, 0, false, false, null);
            var fila = entradas.Select(e => new TuboDaDescida(e.Rede, 100, 101.6, e.Ponto)).ToArray();
            var parada = new DescidaReta(Torre, SituacaoDaDescida.Para, 1, PredioEmTorre.Tipo2,
                new ObstaculoDaDescida(MotivoDaDescida.Estrutura, "Viga", null, PredioEmTorre.Tipo2),
                Array.Empty<ObstaculoDaDescida>(), fila, -1, Array.Empty<TuboPedido>(), 450);
            var linha = new LocalAnalisado(origem, local.Verificacao, Array.Empty<Rota>(), null, Array.Empty<string>(), 0, parada, lugar);
            return new OpcaoDeTransicao(new[] { linha }, 0, local, entradas, 80);
        }

        [Fact]
        public void RecuarOsDoisParesDeCurvasLiberaAVizinhaSemMoverAsPontasNemPerderQueda()
        {
            var baseDaDupla = Simular(
                new[] { new Ponto(8000, 2500, 8700), new Ponto(2000, 4500, 8630) },
                new[] { new Ponto(8000, 2370, 8700), new Ponto(2000, 4370, 8630) });
            var vizinha = Simular(new[] { new Ponto(4170, 2500, 8700), new Ponto(4170, 1500, 8690) });
            OpcaoDeTransicao ComRecuo(int primeiro, int segundo) => Simular(baseDaDupla.Simulacao.Eixos.Select((e, i) =>
                TracadoComercial.Opcoes(e, e.Pontos.First(), e.Pontos.Last(), Face, e.Pontos.First().Z,
                    i == 0 ? primeiro : segundo).First()).ToArray());

            var antes = ComRecuo(400, 300);
            var depois = ComRecuo(1000, 900);
            Assert.False(vizinha.Simulacao.ComConflito);
            Assert.False(antes.Simulacao.ComConflito);
            Assert.True(antes.Simulacao.InterfereCom(vizinha.Simulacao));
            Assert.False(depois.Simulacao.ComConflito);
            Assert.False(depois.Simulacao.InterfereCom(vizinha.Simulacao));

            PlanoDeTransicoes Plano(OpcaoDeTransicao dupla) => PlanejamentoDeShafts.Escolher(
                dupla.Origens.Concat(vizinha.Origens).ToArray(), new[] { dupla, vizinha }, default);
            Assert.Single(Plano(antes).Escolhidas);
            Assert.Equal(2, Plano(depois).Escolhidas.Count);
            Assert.True(antes.RebaixoMm > 0);
            Assert.Equal(antes.RebaixoMm, depois.RebaixoMm);

            for (int i = 0; i < 2; i++)
            {
                var a = antes.Simulacao.Eixos[i];
                var b = depois.Simulacao.Eixos[i];
                Assert.Equal(4, b.Pontos.Count);
                Assert.Equal(600, b.Pontos[1].X - a.Pontos[1].X, 6);
                Assert.Equal(600, b.Pontos[2].X - a.Pontos[2].X, 6);
                Assert.Equal(a.Pontos.First(), b.Pontos.First());
                Assert.Equal(a.Pontos.Last(), b.Pontos.Last());
                Assert.Equal(a.PercursoMm, b.PercursoMm, 6);
                Assert.Equal(a.QuedaMm, b.QuedaMm, 6);
            }
        }
    }
}
