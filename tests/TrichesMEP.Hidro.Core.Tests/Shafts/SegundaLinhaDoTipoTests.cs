using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class SegundaLinhaDoTipoTests
    {
        private const string SemArea = "Nenhuma área sem tubo foi marcada: um lugar pode descer por dentro de elevador, " +
            "antecâmara ou duto. Marque-os em Sem shaft e sem tubo.";
        private const string SemVentilacao = "Ventilação fora da conta: nenhum aparelho foi lido abaixo de Tipo 3. " +
            "Reserve o lugar dela no shaft.";

        private static PredioEmTorre Torre => Padrao().Com(Tipo3, Chuveiro());

        private static Prisma Viga(double x, double y) => Elemento(CategoriaDoPrisma.Viga, 7, x, y, 1900, 2700, -500, 0);

        private static void AssertQuina(LocalAnalisado linha, double graus, double x)
        {
            Assert.False(linha.Lugar.VaoFechado);
            Ponto quina = Girado(new Ponto(x, 2550, 0), graus, default);
            Assert.Contains(linha.Local.Retangulo, p => Math.Abs(p.X - quina.X) <= 1 && Math.Abs(p.Y - quina.Y) <= 1);
        }

        private static (LocalAnalisado Primeira, LocalAnalisado Outra) Duas(ResultadoDaAnalise resultado)
        {
            Assert.Equal(new[] { false, true }, resultado.Locais.Select(l => l.Lugar.SegundaLinha));
            var primeira = resultado.Locais[0];
            var outra = resultado.Locais[1];
            Assert.Equal("outro canto de " + primeira.Lugar.Nome, TextoDeShafts.DoLocal(outra));
            Assert.False(outra.Lugar.VaoFechado);
            Assert.EndsWith("Sem lugar: 0.", resultado.Resumo);
            return (primeira, outra);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void VaoTomadoPorVigaMostraOCantoEmbaixo(double graus)
        {
            var torre = NoCanto().Com(Tipo3, Viga(1000, 2430));
            var (vao, canto) = Duas(Analisar(torre.Embaralhado((int)graus), graus: graus));
            Assert.True(vao.Lugar.VaoFechado);
            Assert.Equal(SituacaoDaDescida.NaoDesce, vao.Descida.Situacao);
            Assert.True(canto.Descida.ChegaAoFim);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void CantoTomadoPorVigaVemEmbaixo(double graus)
        {
            var torre = Torre.Com(Tipo3, Viga(1000, 1800));
            var (livre, tomado) = Duas(Analisar(torre.Embaralhado((int)graus), graus: graus));
            AssertQuina(livre, graus, 150);
            Assert.True(livre.Descida.ChegaAoFim);
            AssertQuina(tomado, graus, 1750);
            Assert.Equal(SituacaoDaDescida.NaoDesce, tomado.Descida.Situacao);
        }

        [Fact]
        public void EstruturaAusenteNosDoisCantosNaoEscondeOQueEvitaAParede()
        {
            var suposta = new Prisma(Laje().Referencia, CategoriaDoPrisma.LajeSuposta, Laje().Regiao, -150, 0);
            var torre = Torre.Com(Tipo2, suposta, Parede(31, 970, 2510, 1900, 2700), Parede(32, 1710, 1750, 1900, 2550));
            var (perto, livre) = Duas(Analisar(torre));
            Assert.Contains(perto.Descida.Avisos, a => a.Motivo == MotivoDaDescida.DentroDaParede);
            Assert.Contains(perto.Descida.Avisos, a => a.Motivo == MotivoDaDescida.EstruturaNaoLida);
            Assert.Equal(MotivoDaDescida.EstruturaNaoLida, Assert.Single(livre.Descida.Avisos).Motivo);
        }

        [Fact]
        public void NenhumCantoDesceContaSemLugar()
        {
            var resultado = Analisar(Torre.Com(Tipo3, Viga(0, 0)));
            var linha = Assert.Single(resultado.Locais);
            AssertQuina(linha, 0, 1750);
            Assert.Equal(SituacaoDaDescida.NaoDesce, linha.Descida.Situacao);
            Assert.EndsWith("Sem lugar: 1.", resultado.Resumo);
            Assert.Contains("Chuveiro 1: nenhum canto desce. O mais perto: viga 7.", resultado.Avisos);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void OutroCantoQueDesceMaisApareceEmbaixo(double graus)
        {
            // A quina NO recebe 400 mm de shaft, de x = 150 até x = 550. A porta larga impede o ajuste local de até 50 cm.
            ResultadoDaAnalise ComDistancia(double mm) => Analisar(Padrao().Com(Tipo3, Chuveiro(550 + mm))
                .Com(Terreo, Elemento(CategoriaDoPrisma.PortaOuJanela, 21, 800, 2550, 1850, 2700, 0, 2100))
                .Embaralhado((int)graus), larguraMm: 400, graus: graus);

            var (perto, livre) = Duas(ComDistancia(1000));
            AssertQuina(perto, graus, 1750);
            Assert.Equal(Terreo, perto.Descida.Pavimento);
            AssertQuina(livre, graus, 150);
            Assert.Equal(1000, livre.Lugar.DistanciaMm.Value, 3);
            Assert.True(livre.Descida.ChegaAoFim);
            AssertQuina(Assert.Single(ComDistancia(1001).Locais), graus, 1750);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void OutroCantoSemOAvisoApareceEmbaixo(double graus)
        {
            var torre = Torre.Com(Tipo2, Parede(31, 970, 2510, 1900, 2700), Parede(32, 1710, 1750, 1900, 2550));
            var (perto, livre) = Duas(Analisar(torre.Embaralhado((int)graus), graus: graus));
            AssertQuina(perto, graus, 1750);
            Assert.Contains(perto.Descida.Avisos, a => a.Motivo == MotivoDaDescida.DentroDaParede);
            AssertQuina(livre, graus, 150);
            Assert.Equal(perto.Descida.Vencidos, livre.Descida.Vencidos);
            Assert.Empty(livre.Descida.Avisos);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void CantoProprioEmbaixoDoVaoDoAmbienteAoLado(double graus)
        {
            var (vao, canto) = Duas(Analisar(AoNorte(false).Embaralhado((int)graus), graus: graus));
            Assert.Contains("vão do ambiente ao lado: confira", vao.Avisos);
            AssertQuina(canto, graus, 1750);
            Assert.Equal(0, canto.Lugar.DistanciaMm.Value, 3);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void ServicoSemVaoMostraDoisCantos(double graus)
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 150, 550, 350, 750),
                Peca(TipoDePeca.Lavadora, 150, 2050, 350, 2250));
            var resultado = Analisar(torre.Embaralhado((int)graus), graus: graus);
            var (primeira, outra) = Duas(resultado);
            Assert.Equal("Serviço 1", primeira.Lugar.Nome);
            Assert.NotEqual(primeira.Local.Centro, outra.Local.Centro);
            Assert.Equal("Lidos: 1 área de serviço. Clicados: nenhum. Sem lugar: 0.", resultado.Resumo);
        }

        [Fact]
        public void ClicadoVale()
        {
            var cliques = new[] { (TipoDeAparelho.Lavabo, new Ponto(400, 2400, 0)), (TipoDeAparelho.Pia, new Ponto(1550, 2400, 0)) };
            foreach (var ordem in new[] { cliques, cliques.Reverse().ToArray() })
            {
                var resultado = Analisar(Padrao(), clicados: ordem);
                Assert.Equal(new[] { "Pia 1", "Lavabo 1" }, resultado.Locais.Select(l => l.Lugar.Nome));
                Assert.Equal("Lidos: nenhum. Clicados: 1 pia, 1 lavabo. Sem lugar: 0.", resultado.Resumo);
            }
        }

        [Fact]
        public void OOutroCantoNaoFicaEmCimaDoShaftDoGrupo()
        {
            // A Pia e o Lavabo dividem o shaft junto do pilar, que para no Tipo 2. O canto ao lado chega à saída, mas pega metade dele.
            var torre = Padrao().Com(Tipo3, Parede(51, 850, 150, 950, 2550), Parede(52, 950, 1500, 1750, 1600),
                Elemento(CategoriaDoPrisma.Pilar, 60, 950, 1600, 1000, 1700, 0, 2850));
            var linha = Assert.Single(Analisar(torre, larguraMm: 400, clicados: new[] { (TipoDeAparelho.Lavabo, new Ponto(1550, 1900, 0)),
                (TipoDeAparelho.Pia, new Ponto(1300, 1700, 0)) }).Locais);
            Assert.StartsWith("Pia 1 e Lavabo 1", TextoDeShafts.DoLocal(linha));
            Assert.False(linha.Descida.ChegaAoFim);
        }

        [Fact]
        public void SemAparelhoAListaFicaVazia()
        {
            var resultado = Analisar(Padrao());
            Assert.Empty(resultado.Locais);
            Assert.Contains("Nenhum chuveiro, pia, tanque nem lavadora foi lido neste pavimento. Escolha o tipo em Aparelhos e " +
                "use Clicar aparelho.", resultado.Avisos);
        }

        [Fact]
        public void AparelhoSemVaoNemCantoGanhaAviso()
        {
            var resultado = Analisar(Padrao().Com(Tipo3, Chuveiro(5500, 4000)));
            Assert.Empty(resultado.Locais);
            Assert.EndsWith("Sem lugar: 1.", resultado.Resumo);
            Assert.Contains("Chuveiro 1: nenhum vão a até 2 m nem canto livre a até 3 m.", resultado.Avisos);
            Assert.Contains(SemArea, resultado.Avisos);
            Assert.Contains(SemVentilacao, resultado.Avisos);
        }

        [Fact]
        public void InseridoNaoPerdeOLugar()
        {
            var resultado = Analisar(Torre);
            var linha = Assert.Single(resultado.Locais);
            var depois = resultado.ComInseridos(new Dictionary<LocalAnalisado, string> { [linha] = "SH-03" });
            var inserido = Assert.Single(depois.Locais);
            Assert.Equal("SH-03", inserido.Verificacao.JaInserido);
            Assert.Same(linha.Lugar, inserido.Lugar);
            Assert.Same(linha.Descida, inserido.Descida);
            Assert.Equal(resultado.Resumo, depois.Resumo);
        }

        [Fact]
        public void ResumoContaOsLidos() => Assert.Equal("Lidos: 1 chuveiro. Clicados: nenhum. Sem lugar: 0.", Analisar(Torre).Resumo);

        [Fact]
        public void PendenciasDoTipo()
        {
            var vazio = Torre.So(Tipo3).So("Cobertura");
            Assert.Equal(new[]
            {
                "Nenhuma laje do teto lida: o fundo da laje e o contorno do prédio não foram conferidos. Se há laje ali, " +
                    "confira o vínculo da estrutura.",
                "Nenhuma laje do piso lida: a borda e as aberturas da laje sob o shaft não foram conferidas. Se há laje ali, " +
                    "confira o vínculo da estrutura.",
                "Nenhuma viga do piso lida: a descida do shaft não foi conferida contra vigas. Se o prédio tem vigas, " +
                    "confira o vínculo da estrutura.",
                "Nenhuma parede, porta nem forro da arquitetura foi lido: os locais não foram conferidos contra eles. " +
                    "Se o prédio tem arquitetura, confira o vínculo dela."
            }, Analisar(vazio).Pendencias);

            var suposta = Torre.So("Cobertura", Elemento(CategoriaDoPrisma.LajeSuposta, 8, 0, 0, 10000, 8000, -150, 0))
                .Com(Tipo3, Viga(0, 0));
            Assert.Equal("Pisos que podem não ser laje, contados como laje por falta de outra no lugar: 1 (Laje 8 (EST)). " +
                "Confira neles o fundo da laje e o contorno. Se são lajes de 70 mm ou mais, marque-os como estruturais no modelo de " +
                "origem.", Assert.Single(Analisar(suposta).Pendencias));
        }

        [Fact]
        public void ForroSemLajeEVigaDoTetoNaoSaoPendenciasDoTipo()
        {
            var torre = Torre.Com(Tipo3, Viga(0, 0), Elemento(CategoriaDoPrisma.Forro, 30, 0, 0, 10000, 8000, 2500, 2550))
                .So("Cobertura", Elemento(CategoriaDoPrisma.Laje, 1, 0, 0, 5000, 8000, -150, 0),
                    Elemento(CategoriaDoPrisma.Laje, 2, 8000, 0, 10000, 8000, -150, 0));
            Assert.True(torre.Caminho().Analisado.Pavimento.ForroSemLaje().AreaM2 > 0);
            Assert.Empty(Analisar(torre).Pendencias);
        }

        [Fact]
        public void SaidaNoSoloMostraOAvisoEUsaAAlturaInformada()
        {
            var torre = Torre.Com(Tipo2, Peca(TipoDePeca.Bacia, 500, 1200, 800, 1600)).ComAreaSemTubo(Regiao(5100, 1000, 6000, 3000));
            var pedido = new PedidoPorAparelho(torre.Caminho(noSolo: true), Array.Empty<(TipoDeAparelho, Ponto)>(), null, null,
                1, 1, Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(null, 2700, false, true),
                new[] { "Pendente." }, new[] { "Confira." });
            var resultado = AnalisePorAparelho.Executar(pedido, null, default);
            Assert.Contains("Pendente.", resultado.Pendencias);
            Assert.Contains("Confira.", resultado.Avisos);
            Assert.Contains("Esgoto no solo: a fundação não é lida. Confira blocos e baldrames.", resultado.Avisos);
            Assert.DoesNotContain(SemArea, resultado.Avisos);
            Assert.DoesNotContain(SemVentilacao, resultado.Avisos);
            Assert.Equal(11700, resultado.AlturasDoAnalisado.FundoDaLaje(new Ponto(1200, 2200, 0)).ValorMm);
        }
    }
}
