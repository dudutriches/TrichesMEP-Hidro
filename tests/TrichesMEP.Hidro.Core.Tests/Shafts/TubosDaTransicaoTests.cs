using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O que a linha selecionada leva para a transição, com a descida calculada na torre. O shaft vai de 1000 a 1750 em X e de
    /// 2430 a 2550 em Y, na parede do fundo do banheiro.</summary>
    public sealed class TubosDaTransicaoTests
    {
        private static readonly LocalDeShaft Shaft = new LocalDeShaft(new Ponto(1375, 2490, 0), new Ponto(1, 0, 0),
            new DimensoesDoShaft(750, 120), null, -1, doUsuario: false);

        /// <summary>A menos de 3 m do shaft e fora do caminho dos tubos.</summary>
        private static readonly PecaLida Bacia = Peca(TipoDePeca.Bacia, 300, 1200, 700, 1800);

        /// <summary>A torre com uma janela atrás do shaft inteiro: neste pavimento, nenhum tubo dele passa.</summary>
        private static PredioEmTorre ComJanela(string pavimento) => Padrao().Com(pavimento,
            Elemento(CategoriaDoPrisma.PortaOuJanela, 30, 900, 2550, 1850, 2700, 1000, 2100));

        private static LocalAnalisado Linha(DescidaReta descida) => new LocalAnalisado(Shaft,
            new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]), new Rota[0], null, new string[0], redes: 1,
            descida);

        /// <summary>Com um tubo DN 100 de cada rede.</summary>
        private static LocalAnalisado Linha(CaminhoDaDescida caminho, params RedeDaPrumada[] redes) => Linha(DescidaReta.NaMelhorPosicao(
            Shaft, redes.Select(r => new TuboPedido(r, 100, TuboPedido.ExternoDoDn100Mm, soSeCouber: false)).ToList(), Shaft.Centro,
            caminho));

        private static void AssertNaoLeva(string motivo, LocalAnalisado linha)
        {
            Assert.Equal(motivo, TubosDaTransicao.MotivoParaNaoLevar(linha));
            Assert.Equal(motivo, Assert.Throws<InvalidOperationException>(() => TubosDaTransicao.De(linha)).Message);
        }

        [Fact]
        public void LevaOsTubosComRedeEDiametro()
        {
            // a linha dividida: a pia, o serviço e o pluvial no mesmo lugar
            RedeDaPrumada[] redes = { RedeDaPrumada.Gordura, RedeDaPrumada.Servico, RedeDaPrumada.Pluvial };
            LocalAnalisado linha = Linha(ComJanela(Terreo).Caminho(), redes);
            IReadOnlyList<TuboDaDescida> tubos = TubosDaTransicao.De(linha).Tubos;

            Assert.Equal(Terreo, linha.Descida.Pavimento);
            Assert.Equal(redes, tubos.Select(t => t.Rede));
            Assert.All(tubos, t => Assert.Equal((100, 101.6), (t.DnMm, t.ExternoMm)));
            Assert.Equal(linha.Descida.Tubos.Select(t => t.Centro), tubos.Select(t => t.Centro));
        }

        /// <summary>A prumada para no Primeiro.</summary>
        [Theory]
        [InlineData(Tipo2, false)] // só acima dele
        [InlineData(Primeiro, true)]
        [InlineData(Terreo, true)] // só abaixo dele: a ventilação passa por ele até lá
        public void VentilacaoVaiSeAindaHaAparelho(string comBacia, bool vai)
        {
            LocalAnalisado linha = Linha(ComJanela(Primeiro).Com(comBacia, Bacia).Caminho(), RedeDaPrumada.Esgoto,
                RedeDaPrumada.Ventilacao);

            Assert.Equal(Primeiro, linha.Descida.Pavimento);
            Assert.Contains(linha.Descida.Tubos, t => t.Rede == RedeDaPrumada.Ventilacao);
            Assert.Equal(vai ? new[] { RedeDaPrumada.Esgoto, RedeDaPrumada.Ventilacao } : new[] { RedeDaPrumada.Esgoto },
                TubosDaTransicao.De(linha).Tubos.Select(t => t.Rede));
        }

        [Fact]
        public void SoQuemParaPodeLevar()
        {
            Prisma vigaDoPiso = Elemento(CategoriaDoPrisma.Viga, 7, 700, 2000, 1900, 2700, -600, 0);

            Assert.Null(TubosDaTransicao.MotivoParaNaoLevar(Linha(ComJanela(Terreo).Caminho(), RedeDaPrumada.Esgoto)));
            AssertNaoLeva("Este lugar chega reto à saída: não há transição.", Linha(Padrao().Caminho(), RedeDaPrumada.Esgoto));
            AssertNaoLeva("Este lugar não desce da laje do pavimento.",
                Linha(Padrao().Com(Tipo3, vigaDoPiso).Caminho(), RedeDaPrumada.Esgoto));
            AssertNaoLeva("A descida deste lugar não foi conferida.",
                Linha(Padrao().So(Primeiro, Laje()).Caminho(), RedeDaPrumada.Esgoto)); // sem arquitetura lida
            AssertNaoLeva("Selecione na lista uma linha que parou num pavimento.", null);
        }

        [Fact]
        public void SemDescidaDizPorQue()
        {
            var reprovado = new LocalAnalisado(Shaft,
                new VerificacaoDoLocal(MotivoDeDescarte.ForaDaLaje, null, null, Array.Empty<string>()),
                Array.Empty<Rota>(), null, Array.Empty<string>(), 0);
            AssertNaoLeva("Este lugar foi reprovado: não há prumada para levar.", reprovado);
            AssertNaoLeva("A descida deste lugar não foi calculada. Informe onde o esgoto sai, sem Destino, e analise de novo.",
                Linha(descida: null));
        }

        [Fact]
        public void CadeiaAteASaida()
        {
            var torre = Padrao().Com(Tipo3, CenarioDoTipo.Chuveiro())
                .Com(Primeiro, Elemento(CategoriaDoPrisma.PortaOuJanela, 31, 950, 2550, 1850, 2700, 0, 2100))
                .Com(Terreo, Elemento(CategoriaDoPrisma.Pilar, 41, 1100, 150, 1750, 600, 0, 2850));
            var linhas = CenarioDoTipo.Analisar(torre).Locais;
            Assert.True(linhas.First().Descida.ChegaAoFim);
            // O canto original continua disponível para quem quiser seguir com as duas transições.
            var noTipo = Assert.Single(linhas, l => l.Lugar.SegundaLinha);
            Assert.Equal(Primeiro, noTipo.Descida.Pavimento);
            var noPrimeiro = Desviar(noTipo, new Ponto(1400, 200, 0));
            Assert.Equal(Terreo, noPrimeiro.Descida.Pavimento);
            var noTerreo = Desviar(noPrimeiro, new Ponto(800, 2500, 0));
            Assert.True(noTerreo.Descida.ChegaAoFim);
            Assert.Equal(noTipo.Descida.Caminho.Saida, noTerreo.Descida.Caminho.Saida);
            Assert.Equal(noTipo.Descida.Tubos.Select(t => t.ExternoMm), noTerreo.Descida.Tubos.Select(t => t.ExternoMm));
        }

        private static LocalAnalisado Desviar(LocalAnalisado de, Ponto ponto)
        {
            var levar = TubosDaTransicao.De(de);
            var antes = de.Descida.Caminho;
            int i = levar.Niveis.Analisado;
            var caminho = new CaminhoDaDescida(antes.Pavimentos[i], antes.Pavimentos.Skip(i + 1).ToList(),
                antes.Saida, antes.AreasSemTubo);
            var prumadas = levar.Tubos.Select(t => new PrumadaDeEntrada(TextoDeShafts.DaRede(t.Rede), t.Rede, t.Centro,
                t.DnMm, t.ExternoMm, null)).ToList();
            var alturas = new AlturasInformadas(2500, null, false, false);
            var pedido = new PedidoDeAnalise(caminho.Analisado.Pavimento, null, alturas, null, prumadas,
                DimensoesDoShaft.Sugerir(prumadas), AnaliseDeShafts.DescidaPadraoMm, caminho.Analisado.AreasSemShaft,
                caminho.AreasSemTubo, Array.Empty<RegiaoEmPlanta>(), Array.Empty<ShaftExistente>(), new[] { ponto },
                Array.Empty<string>(), descida: caminho);
            var linha = Assert.Single(AnaliseDeShafts.Executar(pedido, null, default).Locais, l => l.Local.DoUsuario);
            Assert.True(linha.Viavel, TextoDeShafts.DoMotivo(linha));
            return linha;
        }

        /// <summary>Sob o analisado, a torre tem o Tipo 2, o Primeiro e o Térreo. O −1 é o analisado de antes, e o que vem depois do
        /// último, o pavimento da saída.</summary>
        [Theory]
        [InlineData(Tipo2, Terreo, false, 0, -1, 1)]
        [InlineData(Primeiro, Terreo, false, 1, 0, 2)]
        [InlineData(Terreo, Terreo, false, 2, 1, 3)]
        [InlineData(Tipo2, Terreo, true, 0, -1, 1)]
        [InlineData(Primeiro, Terreo, true, 1, 0, 2)]
        [InlineData(Terreo, Terreo, true, 2, 1, null)] // o solo não tem pavimento de baixo
        [InlineData(Tipo2, Tipo2, false, 0, -1, 1)] // um pavimento só: o primeiro é também o último
        [InlineData(Tipo2, Tipo2, true, 0, -1, null)]
        public void NiveisDaTransicao(string para, string ultimo, bool noSolo, int analisado, int acima, int? abaixo) =>
            Assert.Equal((analisado, acima, abaixo),
                TubosDaTransicao.De(Linha(ComJanela(para).Caminho(ultimo, noSolo), RedeDaPrumada.Esgoto)).Niveis);

        [Fact]
        public void NiveisComOMesmoNomeNaoSeConfundem()
        {
            CaminhoDaDescida lido = ComJanela(Terreo).Caminho();
            var caminho = new CaminhoDaDescida(lido.Analisado, lido.Pavimentos.Select(p =>
                new PavimentoDaDescida("Tipo", p.Pavimento, p.AreasSemShaft, p.Vagas, p.Pecas)).ToList(), lido.Saida, lido.AreasSemTubo);

            Assert.Equal((2, 1, (int?)3), TubosDaTransicao.De(Linha(caminho, RedeDaPrumada.Esgoto)).Niveis);
        }
    }
}
