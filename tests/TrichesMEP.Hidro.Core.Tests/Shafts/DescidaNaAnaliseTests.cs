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
    /// <summary>A análise com prumadas e com a saída do esgoto informada, no Tipo 3 da torre. A prumada chega no meio do banheiro, e o
    /// Meu ponto encosta na parede do fundo dele: o shaft sugerido para um tubo, de 210 mm, vai de 795 a 1005 em X e de 2340 a 2550
    /// em Y.</summary>
    public sealed class DescidaNaAnaliseTests
    {
        private const string FundacaoNaoLida = "Esgoto no solo: a fundação não é lida. Confira blocos e baldrames.";
        private const string SemAparelho =
            "Ventilação fora da conta: nenhum aparelho foi lido abaixo de Tipo 3. Reserve o lugar dela no shaft.";
        private const string SemAreaMarcada = "Nenhuma área sem tubo foi marcada: a rota e a descida podem passar por elevador, " +
            "antecâmara e o duto dela. Só a escada modelada bloqueia sozinha: marque os outros em Sem shaft e sem tubo.";
        private const string SemAreaMarcadaNaRota = "Nenhuma área sem tubo foi marcada: a rota pode passar por elevador, antecâmara e " +
            "o duto dela. Só a escada modelada bloqueia sozinha: marque os outros em Sem shaft e sem tubo.";
        private const string ComDestino = "Com Destino marcado, a descida até a saída não foi calculada.";
        private const string PluvialAteOShaft = "A ventilação e o pluvial não foram traçados até o shaft: Pluvial.";
        private const string PluvialSoOcupa = "A ventilação e o pluvial não foram traçados e só ocupam espaço no shaft: Pluvial.";

        private static readonly PredioEmTorre Torre = Padrao();
        private static readonly Ponto NoFundoDoBanheiro = new Ponto(900, 2400, 0);
        private static readonly RegiaoEmPlanta LongeDoBanheiro = Regiao(5000, 3000, 6000, 4000);

        /// <summary>A menos de 3 m do shaft e fora do caminho do tubo.</summary>
        private static readonly PecaLida Bacia = Peca(TipoDePeca.Bacia, 300, 1200, 700, 1800);

        /// <summary>Embaixo de toda a parede do fundo.</summary>
        private static readonly Prisma Pilar = Elemento(CategoriaDoPrisma.Pilar, 3, 0, 2200, 1900, 2700, 0, 2850);

        private static PrumadaDeEntrada Prumada(RedeDaPrumada rede, double dnMm = 100, double? externoMm = null) =>
            new PrumadaDeEntrada(TextoDeShafts.DaRede(rede), rede, new Ponto(1000, 1300, 0), dnMm, externoMm, null);

        /// <summary>Uma prumada de esgoto DN 100, com 110 mm por fora, e o shaft sugerido, quando nada é dito.</summary>
        private static PedidoDeAnalise Pedido(CaminhoDaDescida caminho, bool comSaida = true, PrumadaDeEntrada[] prumadas = null,
            DimensoesDoShaft dimensoes = null, RegiaoEmPlanta semTubo = null, RegiaoEmPlanta destino = null, params Ponto[] outrosPontos)
        {
            RegiaoEmPlanta[] Uma(RegiaoEmPlanta regiao) => regiao == null ? new RegiaoEmPlanta[0] : new[] { regiao };
            var alturas = new AlturasInformadas(2500, null, false, false); // a torre não tem forro
            prumadas = prumadas ?? new[] { Prumada(RedeDaPrumada.Esgoto) };
            return new PedidoDeAnalise(caminho.Analisado.Pavimento, caminho.Pavimentos.FirstOrDefault()?.Pavimento, alturas, alturas,
                prumadas, dimensoes ?? DimensoesDoShaft.Sugerir(prumadas), AnaliseDeShafts.DescidaPadraoMm, new RegiaoEmPlanta[0],
                Uma(semTubo), Uma(destino), new ShaftExistente[0], outrosPontos.Prepend(NoFundoDoBanheiro).ToArray(), new string[0],
                descida: comSaida ? caminho : null);
        }

        private static ResultadoDaAnalise Analisar(PedidoDeAnalise pedido) => AnaliseDeShafts.Executar(pedido, null, CancellationToken.None);

        private static LocalAnalisado NoFundo(ResultadoDaAnalise resultado) => resultado.Locais.First(l => l.Local.DoUsuario);

        [Fact]
        public void RecuoDesempataMasNaoImpoeRebaixoEIndicaOCustoDaAlternativa()
        {
            var apoio = CenarioDoTipo.Parede(41, 600, 2200, 1800, 2400);
            var torre = Torre.Com(Tipo2, apoio).Com(Primeiro, apoio).Com(Terreo, apoio).So(Tipo3, Laje(), apoio,
                CenarioDoTipo.Parede(42, 600, 1900, 740, 2200), CenarioDoTipo.Parede(43, 1350, 1850, 1500, 2200));
            var locais = Analisar(Pedido(torre.Caminho(), dimensoes: new DimensoesDoShaft(504.8, 201.6))).Locais;
            var recuo = Assert.Single(locais, l => TextoDeShafts.DoLocal(l).Contains("recuo de 300 mm"));
            var parede = locais.First(l => !l.Local.DoUsuario && !TextoDeShafts.DoLocal(l).Contains("recuo"));
            Assert.True(recuo.Descida.ChegaAoFim, TextoDaDescida.Motivo(recuo.Descida));
            LocalAnalisado Rota(LocalDeShaft local, double mm, double sobra) =>
                new LocalAnalisado(local, recuo.Verificacao,
                    new[] { new Rota(new Ponto[0], mm, sobra, new string[0], new string[0]) }, null, new string[0], 1, recuo.Descida);
            var comum = Rota(parede.Local, 1080, 45);
            var embutido = Rota(recuo.Local, 1140, 42);
            var comRebaixo = Rota(recuo.Local, 1580, -14.18);
            var preferidos = AnaliseDeShafts.Ordenar(new[] { comum, embutido });
            Assert.Same(embutido, preferidos[0]);
            Assert.Null(TextoDeShafts.AlternativaDaTransicao(preferidos));
            var opcoes = AnaliseDeShafts.Ordenar(new[] { comRebaixo, comum });
            Assert.Same(comum, opcoes[0]);
            Assert.Contains("Rota de 1,58 m, rebaixo de 15 mm.", TextoDeShafts.AlternativaDaTransicao(opcoes));
            Assert.Null(TextoDeShafts.AlternativaDaTransicao(new[] { comum, Rota(recuo.Local, 1140, -20.01) }));
        }

        [Fact]
        public void TransicaoConsideraAPontaDoPilarSemGirarAFilaDeTubosParaDentroDele()
        {
            var pilar = Elemento(CategoriaDoPrisma.Pilar, 91, 2000, 1150, 2900, 1400, 0, 2850);
            var torre = Torre.So(Tipo3, Laje(), pilar);
            var resultado = Analisar(Pedido(torre.Caminho(), dimensoes: new DimensoesDoShaft(500, 200)));
            var oeste = Assert.Single(resultado.Locais, l => !l.Local.DoUsuario && l.Local.Centro.X < 2000);
            Assert.Equal(1750, oeste.Local.Centro.X, 3);
            Assert.Equal(1, Math.Abs(oeste.Local.Direcao.X), 6);
            Assert.Contains("face oeste", TextoDeShafts.DoLocal(oeste));
            Assert.Contains("enchimento lateral", TextoDeShafts.DoLocal(oeste));
            Assert.True(oeste.Descida.Vencidos > 0);
            Assert.All(oeste.Local.Retangulo, p => Assert.True(p.X <= 2000));
        }

        [Fact]
        public void EnchimentoDesempataSemExigirRebaixoNemAcrescentarOutraTransicao()
        {
            var pilar = Elemento(CategoriaDoPrisma.Pilar, 91, 2000, 1150, 2900, 1400, 0, 2850);
            var locais = Analisar(Pedido(Torre.Com(Tipo3, pilar).Caminho())).Locais;
            var junto = locais.First(l => l.Local.Apoio == pilar.Referencia && l.Descida.ChegaAoFim);
            var parede = locais.First(l => !l.Local.DoUsuario && l.Local.Apoio != pilar.Referencia && l.Descida.ChegaAoFim);
            LocalAnalisado Rota(LocalDeShaft onde, double mm, double sobra, DescidaReta descida) =>
                new LocalAnalisado(onde, junto.Verificacao,
                    new[] { new Rota(new Ponto[0], mm, sobra, new string[0], new string[0]) }, null, new string[0], 1, descida);
            var reto = Rota(parede.Local, 1050, 50, junto.Descida);
            var encaixado = Rota(junto.Local, 1150, 45, junto.Descida);
            var rebaixado = Rota(junto.Local, 1100, -1, junto.Descida);
            var outraParada = Rota(junto.Local, 1020, 60, new DescidaReta(null, SituacaoDaDescida.Para, 1, Tipo2, null,
                new ObstaculoDaDescida[0], new TuboDaDescida[0], 0, new TuboPedido[0], 0));
            Assert.Equal(new[] { encaixado, reto, outraParada, rebaixado },
                AnaliseDeShafts.Ordenar(new[] { reto, rebaixado, outraParada, encaixado }));
        }

        private static void AssertDescartado(MotivoDeDescarte motivo, string referencia, LocalAnalisado local)
        {
            Assert.Equal((motivo, referencia), (local.Verificacao.Motivo, local.Verificacao.Referencia));
            Assert.Null(local.Descida);
        }

        private static void AssertTubos(DescidaReta descida, params (RedeDaPrumada, double DnMm, double ExternoMm)[] esperados) =>
            Assert.Equal(esperados, descida.Tubos.Select(t => (t.Rede, t.DnMm, t.ExternoMm)));

        [Fact]
        public void CadaLocalViavelTemADescida()
        {
            CaminhoDaDescida caminho = Torre.Caminho();
            var aLeste = new Ponto(9000, 4000, 0);
            ResultadoDaAnalise resultado = Analisar(Pedido(caminho, semTubo: Regiao(7000, 0, 7500, 8000), outrosPontos: aLeste));
            List<LocalAnalisado> viaveis = resultado.Locais.Where(l => l.Viavel).ToList();
            Assert.Equal(resultado.Locais.Count - 1, viaveis.Count);
            Assert.All(viaveis, l => Assert.Same(caminho, l.Descida.Caminho));
            AssertDescartado(MotivoDeDescarte.SemRota, "Esgoto", resultado.Locais.Single(l => !l.Viavel));
            Assert.NotEmpty(resultado.Descartados);
            Assert.All(resultado.Descartados, l => Assert.Null(l.Descida));
        }

        [Fact]
        public void AlinhaODesvioComAPrumadaQuandoSoPassaEntreDoisPassosDaFace()
        {
            // O vão de 140 mm no andar inferior só deixa passar o DN 100 junto ao eixo de chegada.
            var torre = Torre.ComAreaSemShaft(Tipo2, Regiao(0, 2200, 930, 2700))
                .ComAreaSemShaft(Tipo2, Regiao(1070, 2200, 1900, 2700));
            var resultado = Analisar(Pedido(torre.Caminho(), dimensoes: new DimensoesDoShaft(230, 210)));
            var marcado = NoFundo(resultado);
            Assert.Equal(SituacaoDaDescida.Para, marcado.Descida.Situacao);
            var sugestao = Assert.Single(resultado.Locais, l => !l.Local.DoUsuario &&
                (l.Local.Apoio, l.Local.Face) == (marcado.Local.Apoio, marcado.Local.Face));
            Assert.True(sugestao.Descida.ChegaAoFim);
            Assert.Equal(1000, sugestao.Local.Centro.X, 3);
            Assert.Single(sugestao.Trecho1);
        }

        [Fact]
        public void ReservaUmaAlternativaCompletaMesmoComMaisDeVinteFacesAntesDela()
        {
            // À esquerda, os pilares acabam na transição. À direita, um único pilar continua sob o forro mais alto.
            var pilares = Enumerable.Range(0, 8).Select(i =>
            {
                int x = 1000 + 1500 * (i % 4), y = 3900 + 1800 * (i / 4);
                return Elemento(CategoriaDoPrisma.Pilar, 30 + i, x, y, x + 350, y + 350, 0, 2850);
            }).ToArray();
            var continuo = Elemento(CategoriaDoPrisma.Pilar, 40, 8400, 4000, 8800, 4400, 0, 2850);
            var forro = Elemento(CategoriaDoPrisma.Forro, 50, 7500, 0, 10000, 8000, 2650, 2700);
            var torre = Torre.Com(Tipo3, pilares).Com(Tipo3, continuo, forro).Com(Tipo2, continuo)
                .ComAreaSemShaft(Tipo2, Regiao(0, 0, 7000, 8000));
            var locais = Analisar(Pedido(torre.Caminho(Tipo2))).Locais;
            Assert.Equal(20, locais.Count(l => !l.Local.DoUsuario));
            Assert.Equal(SituacaoDaDescida.Para, locais[0].Descida.Situacao);
            var direta = Assert.Single(locais, l => l.Descida.ChegaAoFim);
            Assert.Equal(continuo.Referencia, direta.Local.Apoio);
            Assert.True(direta.SobraMm < 0);
            Assert.Contains(continuo.Referencia, TextoDeShafts.AlternativaDaTransicao(locais));
        }

        [Fact]
        public void EstruturaDeBaixoParaEmVezDeDescartar()
        {
            PredioEmTorre predio = Torre.Com(Tipo2, Pilar);
            ResultadoDaAnalise com = Analisar(Pedido(predio.Caminho()));
            LocalAnalisado doUsuario = NoFundo(com), sugerido = com.Locais.Single(l => !l.Local.DoUsuario &&
                (l.Local.Apoio, l.Local.Face) == (doUsuario.Local.Apoio, doUsuario.Local.Face));
            foreach (LocalAnalisado local in new[] { doUsuario, sugerido })
            {
                Assert.True(local.Viavel);
                Assert.Equal((SituacaoDaDescida.Para, Tipo2, "pilar 3 (EST)"),
                    (local.Descida.Situacao, local.Descida.Pavimento, local.Descida.Obstaculo.Peca));
            }
            AssertDescartado(MotivoDeDescarte.EstruturaAbaixo, "Pilar 3 (EST)",
                NoFundo(Analisar(Pedido(predio.Caminho(), comSaida: false))));
            // com o esgoto no teto do Tipo 2, nada de lá conta
            Assert.True(NoFundo(Analisar(Pedido(predio.Caminho(Tipo3)))).Descida.ChegaAoFim);
        }

        [Theory]
        [InlineData(Terreo, false)]
        [InlineData(Tipo3, true)] // a baldrame: a análise procura outro lugar
        public void VigaDoPisoDoAnalisadoContinuaDescartando(string ate, bool noSolo)
        {
            PredioEmTorre predio = Torre.Com(Tipo3, Elemento(CategoriaDoPrisma.Viga, 7, 0, 2200, 1900, 2700, -600, 0));
            AssertDescartado(MotivoDeDescarte.VigaDoPiso, "Viga 7 (EST)", NoFundo(Analisar(Pedido(predio.Caminho(ate, noSolo)))));
        }

        [Fact]
        public void SaidaNoSoloSemPavimentoDeBaixo()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(Torre.Caminho(Tipo3, noSolo: true)));
            Assert.DoesNotContain(resultado.Avisos, a => a.StartsWith("Nenhum pavimento de baixo"));
            Assert.Contains(FundacaoNaoLida, resultado.Avisos);
            Assert.True(NoFundo(resultado).Descida.ChegaAoFim);
        }

        [Fact]
        public void VentilacaoQueNaoCabeFicaDeFora()
        {
            DescidaReta descida = NoFundo(Analisar(Pedido(Torre.Com(Terreo, Bacia).Caminho()))).Descida;
            Assert.True(descida.ChegaAoFim);
            AssertTubos(descida, (RedeDaPrumada.Esgoto, 100, 110));
            TuboPedido deFora = Assert.Single(descida.DeFora);
            Assert.Equal((RedeDaPrumada.Ventilacao, 100, 101.6), (deFora.Rede, deFora.DnMm, deFora.ExternoMm));
        }

        [Fact]
        public void VentilacaoQueCabeDesceDepoisDasEscolhidas()
        {
            // 110 + 101,6 + 3 × 10
            DescidaReta descida = NoFundo(Analisar(Pedido(Torre.Com(Terreo, Bacia).Caminho(), dimensoes: new DimensoesDoShaft(241.6, 210))))
                .Descida;
            AssertTubos(descida, (RedeDaPrumada.Esgoto, 100, 110), (RedeDaPrumada.Ventilacao, 100, 101.6));
            Assert.Empty(descida.DeFora);
        }

        [Fact]
        public void VentilacaoEscolhidaNaoGanhaOutra()
        {
            // a de serviço desce em DN 100, que é o do desvio
            PrumadaDeEntrada[] prumadas = { Prumada(RedeDaPrumada.Servico, 75), Prumada(RedeDaPrumada.Ventilacao, 75, 75.5) };
            DescidaReta descida = NoFundo(Analisar(Pedido(Torre.Com(Terreo, Bacia).Caminho(), prumadas: prumadas,
                dimensoes: new DimensoesDoShaft(750, 210)))).Descida;
            AssertTubos(descida, (RedeDaPrumada.Servico, 100, 110), (RedeDaPrumada.Ventilacao, 75, 75.5));
            Assert.Empty(descida.DeFora);
        }

        [Fact]
        public void NoShaftCompridoOTuboFicaNoMeio()
        {
            LocalAnalisado local = NoFundo(Analisar(Pedido(Torre.Caminho(), dimensoes: new DimensoesDoShaft(750, 210))));
            // de 25 em 25 mm, há um lugar a até 12,5 do meio
            Assert.InRange(PredioFicticio.DistanciaMm(local.Local.Centro, local.Descida.Tubos.Single().Centro), 0, 12.5);
        }

        [Fact]
        public void TubosEncostadosDescem()
        {
            // o menor shaft: 101,6 + 160 + 101,6 dá 363,20000000000005
            PrumadaDeEntrada[] prumadas = { Prumada(RedeDaPrumada.Esgoto, externoMm: 101.6),
                Prumada(RedeDaPrumada.Gordura, 150, 160), Prumada(RedeDaPrumada.Servico, externoMm: 101.6) };
            PedidoDeAnalise ComLargura(double larguraMm) =>
                Pedido(Torre.Caminho(), prumadas: prumadas, dimensoes: new DimensoesDoShaft(larguraMm, 160));
            DescidaReta descida = NoFundo(Analisar(ComLargura(363.2))).Descida;
            Assert.True(descida.ChegaAoFim);
            Assert.Equal(prumadas.Select(p => p.Rede), descida.Tubos.Select(t => t.Rede));
            Assert.StartsWith("Os tubos não cabem no shaft",
                Assert.Throws<InvalidOperationException>(() => Analisar(ComLargura(363.1))).Message);
        }

        [Theory]
        [InlineData(211.597)] // 0,001 mm a menos em cada uma das três folgas: a análise ainda aceita
        [InlineData(211.6)]
        public void AMedidaQueAAnaliseAceitaTemDescida(double larguraMm)
        {
            PrumadaDeEntrada[] prumadas = { Prumada(RedeDaPrumada.Esgoto), Prumada(RedeDaPrumada.Servico, externoMm: 101.6) };
            Assert.True(NoFundo(Analisar(Pedido(Torre.Caminho(), prumadas: prumadas, dimensoes: new DimensoesDoShaft(larguraMm, 110))))
                .Descida.ChegaAoFim);
        }

        [Fact]
        public void DestinoDispensaADescida()
        {
            // o pavimento de baixo continua na verificação do local, como hoje
            ResultadoDaAnalise resultado =
                Analisar(Pedido(Torre.Com(Tipo2, Pilar).Caminho(noSolo: true), destino: LongeDoBanheiro));
            Assert.All(resultado.Locais.Concat(resultado.Descartados), l => Assert.Null(l.Descida));
            Assert.Contains(resultado.Locais, l => l.Viavel);
            AssertDescartado(MotivoDeDescarte.EstruturaAbaixo, "Pilar 3 (EST)", NoFundo(resultado));
            AssertAvisos(resultado, ComDestino, SemAreaMarcadaNaRota);
        }

        /// <summary>Destes sete textos, só os esperados saem.</summary>
        private static void AssertAvisos(ResultadoDaAnalise resultado, params string[] esperados) => Assert.Equal(
            esperados.OrderBy(a => a), resultado.Avisos.Intersect(new[] { FundacaoNaoLida, SemAparelho, SemAreaMarcada,
                SemAreaMarcadaNaRota, ComDestino, PluvialAteOShaft, PluvialSoOcupa }).OrderBy(a => a));

        [Fact]
        public void AvisosDaDescida()
        {
            CaminhoDaDescida comBacia = Torre.Com(Terreo, Bacia).Caminho();
            AssertAvisos(Analisar(Pedido(comBacia, semTubo: LongeDoBanheiro)));
            AssertAvisos(Analisar(Pedido(comBacia)), SemAreaMarcada);
            AssertAvisos(Analisar(Pedido(Torre.Com(Terreo, Bacia).Caminho(noSolo: true), semTubo: LongeDoBanheiro)), FundacaoNaoLida);
            // a bancada e o vidro de box não são aparelhos
            AssertAvisos(Analisar(Pedido(Torre.Com(Terreo, Peca(TipoDePeca.Bancada, 300, 1200, 700, 1800),
                Peca(TipoDePeca.Box, 300, 1900, 700, 1910, id: 89)).Caminho(), semTubo: LongeDoBanheiro)), SemAparelho);
            // sem pavimento no caminho, não há onde ler aparelho
            AssertAvisos(Analisar(Pedido(Torre.Caminho(Tipo3), semTubo: LongeDoBanheiro)));
            // o aparelho do próprio analisado não conta
            AssertAvisos(Analisar(Pedido(Torre.Com(Tipo3, Bacia).Caminho(), semTubo: LongeDoBanheiro)), SemAparelho);
            // o pluvial desce com os outros; sem a descida, só ocupa espaço
            PrumadaDeEntrada[] comPluvial = { Prumada(RedeDaPrumada.Esgoto), Prumada(RedeDaPrumada.Pluvial) };
            AssertAvisos(Analisar(Pedido(comBacia, prumadas: comPluvial, semTubo: LongeDoBanheiro)), PluvialAteOShaft);
            AssertAvisos(Analisar(Pedido(comBacia, comSaida: false, prumadas: comPluvial, semTubo: LongeDoBanheiro)), PluvialSoOcupa);
            AssertAvisos(Analisar(Pedido(comBacia, prumadas: comPluvial, destino: LongeDoBanheiro)),
                ComDestino, SemAreaMarcadaNaRota, PluvialSoOcupa);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SemSaidaNadaMuda(bool comDestino)
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(Torre.Caminho(noSolo: true), comSaida: false,
                destino: comDestino ? LongeDoBanheiro : null));
            Assert.All(resultado.Locais.Concat(resultado.Descartados), l => Assert.Null(l.Descida));
            AssertAvisos(resultado, SemAreaMarcadaNaRota);
        }

        [Theory]
        [InlineData("Abra a planta de Tipo 3 para ver o local.")] // a saída fica logo abaixo
        [InlineData("Abra a planta de Tipo 3 ou de um pavimento abaixo dele, até Térreo, para ver o local.", Tipo2, Primeiro, Terreo)]
        public void PlantasDaPrevia(string esperado, params string[] abaixo) =>
            Assert.Equal(esperado, TextoDeShafts.DasPlantas(Tipo3, abaixo));

        [Fact]
        public void ObservacoesComecamPelaDescida()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(Torre.Com(Tipo2, Pilar).Caminho()));
            LocalAnalisado local = NoFundo(resultado);
            string[] linhas = TextoDeShafts.DasObservacoes(local, resultado).Split(new[] { "\r\n" }, StringSplitOptions.None);
            Assert.Equal(SituacaoDaDescida.Para, local.Descida.Situacao);
            Assert.Equal(new[] { TextoDaDescida.Observacao(local.Descida), "Não conferido: " + resultado.Pendencias[0] }, linhas.Take(2));
        }

        [Fact]
        public void OInseridoMantemADescida()
        {
            ResultadoDaAnalise resultado = Analisar(Pedido(Torre.Caminho()));
            LocalAnalisado local = NoFundo(resultado);
            ResultadoDaAnalise depois = resultado.ComInseridos(new Dictionary<LocalAnalisado, string> { [local] = "SH-01" });
            Assert.Equal("SH-01", NoFundo(depois).Verificacao.JaInserido);
            Assert.Same(local.Descida, NoFundo(depois).Descida);
        }

        [Fact]
        public void LocalReprovadoNaoAceitaDescida()
        {
            LocalAnalisado viavel = NoFundo(Analisar(Pedido(Torre.Caminho())));
            Assert.Throws<ArgumentException>(() => new LocalAnalisado(viavel.Local,
                new VerificacaoDoLocal(MotivoDeDescarte.SemQueda, "A", null, new string[0]), new Rota[0], null, new string[0], redes: 1,
                viavel.Descida));
        }

        [Fact]
        public void DescidaDeOutroPavimentoERecusada()
        {
            PavimentoLido outraLeitura = Torre.Caminho().Analisado.Pavimento;
            PedidoDeAnalise pedido = Pedido(Torre.Caminho());
            Assert.Throws<ArgumentException>(() => new PedidoDeAnalise(outraLeitura, pedido.Abaixo, pedido.AlturasDoAnalisado,
                pedido.AlturasDoAbaixo, pedido.Prumadas, pedido.Dimensoes, pedido.DescidaDaCurvaMm, pedido.AreasSemShaft,
                pedido.AreasSemTubo, pedido.Destinos, pedido.Existentes, pedido.PontosDoUsuario, pedido.PendenciasDaLeitura,
                descida: pedido.Descida));
        }

        [Fact]
        public void ProgressoVaiAteOFimComADescida()
        {
            var avancos = new Avancos();
            AnaliseDeShafts.Executar(Pedido(Torre.Caminho()), avancos, CancellationToken.None);
            Assert.Equal(new[] { 0.25, 0.5, 0.75, 1 }, avancos.Fracoes); // a grade, o gerador, a busca e a descida
        }

        private sealed class Avancos : IProgress<double>
        {
            public List<double> Fracoes { get; } = new List<double>();
            public void Report(double fracao) => Fracoes.Add(fracao);
        }
    }
}
