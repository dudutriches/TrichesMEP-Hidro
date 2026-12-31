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
        // Em 207 a Pia 1 ganhava uma reserva sem curvas e tirava a única montagem viável, a do Chuveiro 1.
        // As demais cenas ganharam montagens com a busca e devem continuar ganhando.
        [Theory]
        [InlineData(207, "Chuveiro 1")]
        [InlineData(12, "Serviço 1")]
        [InlineData(36, "Chuveiro 1")]
        [InlineData(107, "Serviço 1")]
        [InlineData(166, "Serviço 1")]
        [InlineData(211, "Chuveiro 3")]
        [InlineData(239, "Pia 1")]
        public void DarPassagemPreservaAMontagemDaOrigem(int semente, string nome)
        {
            var cena = PredioAnalisado.Com(semente);
            void Conferir(ResultadoDaAnalise resultado, RefinamentoDeShafts estudo)
            {
                var opcao = Assert.Single(resultado.Plano.Escolhidas, o => o.Origens.Any(l => l.Lugar.Nome == nome));
                Assert.NotEmpty(opcao.Simulacao.Eixos);
                Assert.False(opcao.Simulacao.TemInterferenciaInterna);
                Assert.DoesNotContain(nome, estudo?.SemMontagem ?? "");
            }
            Conferir(cena.Refinado, cena.Estudo);
            if (cena.ComBusca != null) Conferir(cena.ComBusca, cena.Busca);
        }

        [Fact]
        public void ODesvioAvisaQuandoCruzaADescidaQueNaoCoubeNoShaft()
        {
            var cena = PredioAnalisado.Com(555);
            foreach (var resultado in new[] { cena.Plano, cena.Refinado })
            {
                var plano = resultado.Plano;
                var desvio = Assert.Single(plano.Escolhidas, o => o.Origens.Any(l => l.Lugar.Nome == "Chuveiro 4"));
                var aviso = plano.AvisoDaPendente(desvio);
                Assert.Contains("Chuveiro 2", aviso);
                Assert.Contains("Chuveiro 3", aviso);
                Assert.DoesNotContain("Chuveiro 1", aviso);
                Assert.Contains(plano.Impedimentos, a => a.Contains("tubo de fora do shaft"));
            }
        }

        private static readonly Ponto Perto = new Ponto(1000, 900, 0), Longe = new Ponto(3560, 6000, 0);

        // Só a face sul da parede é livre. O melhor lugar das duas origens é a ponta esquerda, e na outra cabe mais uma reserva.
        internal static PredioEmTorre UmaFace(CategoriaDoPrisma parede = CategoriaDoPrisma.ParedeLeve, double fimMm = 4150) =>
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

        // A parede estrutural vai até a fachada: o único caminho até a outra ponta cruza o desvio da primeira.
        private static PredioEmTorre UmCaminho =>
            UmaFace(CategoriaDoPrisma.ParedeEstrutural, 10000).ComAreaSemShaft(Tipo2, Regiao(4160, 0, 10000, 999));

        /// <summary>O tubo dá a volta por trás da prumada da primeira, com a queda do caminho novo.</summary>
        [Fact]
        public void OCaminhoDaPendenteDaAVoltaNoDesvioDaOutra()
        {
            var origens = Origens(UmCaminho, Perto, Longe);
            var eixo = SemMudarADaPrimeira(origens).Simulacao.Eixos.Single();
            Assert.Contains(eixo.Pontos, p => p.X < Perto.X);
            Assert.True(eixo.QuedaMm >= eixo.PercursoMm * eixo.Prumada.DeclividadePercentual / 100 - 1);
        }

        private static ShaftExistente[] NoModelo(OpcaoDeTransicao proposta, bool jaInserida) => !jaInserida ? Array.Empty<ShaftExistente>()
            : new[] { new ShaftExistente("SH-07", SituacaoDoShaft.Sugerido, proposta.Local.Local.Retangulo) };

        /// <summary>O estudo do andar não vê a outra origem: sozinho, o tubo voltaria ao caminho mais curto e passaria por ela.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LevarParaATransicaoRepeteAVoltaNoDesvioDaOutra(bool jaInserida)
        {
            var origens = Origens(UmCaminho, Perto, Longe);
            var plano = OrigemParada.Planejar(origens);
            var estudo = OrigemParada.Levar(plano, origens[1], null, NoModelo(plano.Para(origens[1]), jaInserida));
            Assert.Equal(jaInserida ? "SH-07" : null, estudo.Locais.First().Verificacao.JaInserido);
            Assert.Equal(plano.Para(origens[1]).Simulacao.Eixos.Single().Pontos, estudo.Locais.First().Simulacao.Eixos.Single().Pontos);
            Assert.StartsWith("Posição planejada na primeira linha.", estudo.Avisos.First());
        }

        /// <summary>Uma área sem tubo nova fecha a volta por trás. O que resta passa pelo desvio da outra, e a janela diz de quem ele é.</summary>
        [Theory]
        [InlineData(false, "Veja o que mudou no caminho ou estude outro lugar antes de inserir.")]
        [InlineData(true, "Esta reserva já está no modelo. Planeje as transições de novo para ver o conjunto com ela.")]
        public void QuandoALeituraNaoDeixaRepetirAJanelaDizEmQuemARotaBate(bool jaInserida, string oQueFazer)
        {
            var origens = Origens(UmCaminho, Perto, Longe);
            var plano = OrigemParada.Planejar(origens);
            var estudo = OrigemParada.Levar(plano, origens[1], UmCaminho.ComAreaSemTubo(Regiao(0, 0, 850, 9000)).Caminho(Tipo2),
                NoModelo(plano.Para(origens[1]), jaInserida));
            Assert.Equal(plano.Para(origens[1]).Local.Local.Centro, estudo.Locais.First().Local.Centro);
            Assert.Equal("O contorno planejado se repetiu, mas a montagem mudou. O traçado novo bate no que o plano propôs para Chuveiro 1. " +
                oQueFazer, estudo.Avisos.First());
        }

        /// <summary>No canto, o mesmo quadrado encosta em duas paredes, e a fila de tubos segue a face. Quando o plano foi feito, a do norte
        /// ainda não tinha sido lida como parede.</summary>
        [Fact]
        public void LevarParaATransicaoFicaNaFaceDoPlano()
        {
            PredioEmTorre Canto(CategoriaDoPrisma norte) => Padrao().So(Tipo2, Laje(), Elemento(norte, 22, 3000, 3000, 6150, 3150, 0, 2850),
                    Elemento(CategoriaDoPrisma.ParedeLeve, 23, 6000, 500, 6150, 3000, 0, 2850))
                .ComAreaSemShaft(Tipo2, Regiao(0, 0, 5798, 8000)).ComAreaSemShaft(Tipo2, Regiao(0, 0, 10000, 2798))
                .ComAreaSemShaft(Tipo2, Regiao(6010, 0, 10000, 8000)).ComAreaSemShaft(Tipo2, Regiao(0, 3010, 10000, 8000));
            var origem = Origens(Canto(CategoriaDoPrisma.NaoClassificado), Perto).Single();
            var plano = OrigemParada.Planejar(new[] { origem });
            var estudo = OrigemParada.Levar(plano, origem, Canto(CategoriaDoPrisma.ParedeLeve).Caminho(Tipo2));
            Assert.Equal(plano.Para(origem).Local.Local.Apoio, estudo.Locais.First().Local.Apoio);
            Assert.StartsWith("Posição planejada na primeira linha.", estudo.Avisos.First());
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
