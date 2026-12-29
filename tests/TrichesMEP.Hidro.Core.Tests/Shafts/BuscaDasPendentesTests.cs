using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Cada origem guarda poucos lugares, escolhidos sem saber quais as outras vão usar. Quem fica sem proposta procura de novo.
    /// Entre as origens há mais de 4 m, para nenhum par dividir a reserva.</summary>
    public sealed class BuscaDasPendentesTests
    {
        private static readonly Ponto Perto = new Ponto(1000, 900, 0), Longe = new Ponto(3560, 6000, 0);

        // Só a face sul da parede é livre. O melhor lugar das duas origens é a ponta esquerda, e na outra cabe mais uma reserva.
        private static PredioEmTorre UmaFace(CategoriaDoPrisma parede = CategoriaDoPrisma.ParedeLeve, double fimMm = 4150) =>
            Padrao().So(Tipo2, Laje(), Elemento(parede, 22, 3300, 1000, fimMm, 1150, 0, 2850))
                .ComAreaSemShaft(Tipo2, Regiao(2800, 1160, 10000, 1600));

        private static IReadOnlyList<LocalAnalisado> Origens(PredioEmTorre torre, params Ponto[] pontos)
        {
            var caminho = torre.Caminho(Tipo2);
            return pontos.Select((p, i) => OrigemParada.De(caminho, i + 1, p)).ToList();
        }

        /// <summary>A que já tinha proposta fica com a mesma, como se a outra não existisse.</summary>
        private static OpcaoDeTransicao SemMudarADaPrimeira(IReadOnlyList<LocalAnalisado> origens)
        {
            var sozinha = Assert.Single(OrigemParada.Planejar(origens.Take(1).ToList()).Escolhidas);
            var plano = OrigemParada.Planejar(origens);
            var primeira = plano.Para(origens[0]);
            Assert.Equal(sozinha.Local.Local.Centro, primeira.Local.Local.Centro);
            Assert.Equal(sozinha.Simulacao.Eixos.Single().Pontos, primeira.Simulacao.Eixos.Single().Pontos);
            var outra = plano.Para(origens[1]);
            Assert.NotNull(outra);
            Assert.False(outra.Simulacao.InterfereCom(primeira.Simulacao));
            return outra;
        }

        [Fact]
        public void QuemPerdeuOLugarGanhaOutroNaMesmaFace()
        {
            var origens = Origens(UmaFace(), Perto, Longe);
            var melhores = origens.Select(o => Assert.Single(OrigemParada.Planejar(new[] { o }).Escolhidas).Local.Local).ToList();
            Assert.InRange(melhores[1].Centro.X - melhores[0].Centro.X, 0, melhores[0].Dimensoes.LarguraMm - 1);
            Assert.True(SemMudarADaPrimeira(origens).Local.Local.Centro.X > melhores[1].Centro.X);
        }

        /// <summary>A parede estrutural vai até a fachada: o único caminho até a outra ponta cruza o desvio da primeira. O tubo dá a volta
        /// por trás da prumada dela, com a queda do caminho novo.</summary>
        [Fact]
        public void OCaminhoDaPendenteDaAVoltaNoDesvioDaOutra()
        {
            var origens = Origens(UmaFace(CategoriaDoPrisma.ParedeEstrutural, 10000).ComAreaSemShaft(Tipo2, Regiao(4160, 0, 10000, 999)),
                Perto, Longe);
            var eixo = SemMudarADaPrimeira(origens).Simulacao.Eixos.Single();
            Assert.Contains(eixo.Pontos, p => p.X < Perto.X);
            Assert.True(eixo.QuedaMm >= eixo.PercursoMm * eixo.Prumada.DeclividadePercentual / 100 - 1);
        }

        /// <summary>As duas que sobraram acham o mesmo lugar, e só uma fica com ele. A outra procura mais uma vez.</summary>
        [Fact]
        public void DuasPendentesQueDisputamOLugarNovoFicamAsDuasComProposta()
        {
            var torre = UmaFace(fimMm: 4170).ComAreaSemShaft(Tipo2, Regiao(3540, 900, 3610, 999))
                .ComAreaSemShaft(Tipo2, Regiao(3860, 900, 3930, 999));
            var origens = Origens(torre, new Ponto(3735, 300, 0), new Ponto(3735, 6000, 0), new Ponto(3735, 7600, 0));
            Assert.Equal(3, OrigemParada.Planejar(origens).Escolhidas.Count);
        }

        [Fact]
        public void ABarraAndaEOCancelamentoRespondeNaSegundaBusca()
        {
            var origens = Origens(UmaFace(), Perto, Longe);
            var valores = new List<double>();
            void Planejar(Action<double> relatar, CancellationToken cancelar) => AnaliseDasTransicoes.Planejar(origens,
                new[] { Array.Empty<ShaftExistente>() }, 2500, null, 80, new Relator(relatar), cancelar);
            Planejar(valores.Add, default);
            Assert.Equal(valores.OrderBy(v => v), valores);
            Assert.Equal(1, valores.Last());
            var naSegunda = valores.Where(v => v > 0.85 && v < 1).ToList();
            Assert.NotEmpty(naSegunda);

            using var fonte = new CancellationTokenSource();
            Assert.Throws<OperationCanceledException>(() => Planejar(v => { if (v == naSegunda[0]) fonte.Cancel(); }, fonte.Token));
        }

        private sealed class Relator : IProgress<double>
        {
            private readonly Action<double> _relatar;
            internal Relator(Action<double> relatar) => _relatar = relatar;
            public void Report(double valor) => _relatar(valor);
        }
    }
}
