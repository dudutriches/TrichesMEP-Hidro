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
    public sealed class TransicaoCompartilhadaTests
    {
        private readonly CaminhoDaDescida _torre = Padrao().Caminho();

        private LocalAnalisado Origem(int n, double x, string peca = "Viga 7", int parada = 2, int ventila = -1,
            bool segunda = false, bool manual = false, bool incompleta = false, Aparelho mesmo = null,
            RedeDaPrumada rede = RedeDaPrumada.Esgoto, double deslocamento = 0)
        {
            var ponto = new Ponto(x, 2490, 0);
            var local = new LocalDeShaft(ponto, new Ponto(1, 0, 0), new DimensoesDoShaft(450, 120), "Parede 1", 0, manual);
            var aparelho = mesmo ?? new Aparelho(TipoDeAparelho.Chuveiro, n, new[] { ponto }, 1, false);
            var lugar = new LugarNoTipo(aparelho.Nome, new[] { aparelho }, 0, segunda, false, null);
            var tubos = new List<TuboDaDescida> { new TuboDaDescida(rede, 100, 101.6, new Ponto(x + deslocamento, 2490, 0)) };
            if (ventila >= 0) tubos.Add(new TuboDaDescida(RedeDaPrumada.Ventilacao, 50, 50, new Ponto(x + 100, 2490, 0)));
            var fora = incompleta ? new[] { new TuboPedido(RedeDaPrumada.Pluvial, 100, 101.6, true) } : Array.Empty<TuboPedido>();
            string nivel = parada == 2 ? Primeiro : Tipo2;
            var descida = new DescidaReta(_torre, SituacaoDaDescida.Para, parada, nivel,
                new ObstaculoDaDescida(MotivoDaDescida.Estrutura, peca, null, nivel),
                Array.Empty<ObstaculoDaDescida>(), tubos, ventila, fora, 450);
            return new LocalAnalisado(local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                Array.Empty<Rota>(), null, Array.Empty<string>(), 1, descida, lugar);
        }

        [Fact]
        public void MesmaBarreiraAntesDaDistancia()
        {
            var a = Origem(1, 1000);
            var b = Origem(2, 5000);
            var c = Origem(3, 1800, "Viga 8");
            var d = Origem(4, 3000);
            var linhas = new[] { a, b, c, d, Origem(5, 5001), Origem(6, 1500, parada: 1), Origem(7, 1100),
                Origem(8, 2000, segunda: true), Origem(9, 2000, manual: true), Origem(10, 2000, incompleta: true),
                Origem(11, 2000, mesmo: a.Lugar.Aparelhos[0]), Origem(12, 2000, rede: RedeDaPrumada.Pluvial),
                new TransicaoCompartilhadaTests().Origem(13, 2500) };
            Assert.Equal(new[] { d, b, c }, TubosDaTransicao.Parceiras(a, linhas));
            Assert.Empty(TubosDaTransicao.Parceiras(null, linhas));
            Assert.Empty(TubosDaTransicao.Parceiras(Origem(14, 1600, segunda: true), linhas));
        }

        [Fact]
        public void NaoBastaCadaUmaSerVizinhaDaSelecionada()
        {
            var a = Origem(1, 3500);
            var b = Origem(2, 1000);
            var c = Origem(3, 6000);
            var trio = new[] { a, b, c };
            Assert.Equal(2, TubosDaTransicao.Parceiras(a, trio).Count);
            Assert.Equal(TubosDaTransicao.MotivoDoGrupo(trio),
                Assert.Throws<InvalidOperationException>(() => TubosDaTransicao.DoGrupo(trio)).Message);
            Assert.Throws<InvalidOperationException>(() => TubosDaTransicao.DoGrupo(new[] { a }));
            Assert.Throws<InvalidOperationException>(() => TubosDaTransicao.DoGrupo(new[] { a, b, b }));
        }

        [Fact]
        public void ConservaRedesRepetidasEConfereAVentilacaoEmCadaOrigem()
        {
            var a = Origem(1, 1000, ventila: 1);
            var b = Origem(2, 2000, ventila: 2);
            var c = Origem(3, 3000, rede: RedeDaPrumada.Servico);
            var linhas = new[] { a, b, c };
            var grupo = TubosDaTransicao.DoGrupo(linhas);
            Assert.Equal(TubosDaTransicao.De(a).Niveis, grupo.Niveis);
            Assert.Equal(new[] { RedeDaPrumada.Esgoto, RedeDaPrumada.Esgoto, RedeDaPrumada.Ventilacao, RedeDaPrumada.Servico },
                grupo.Tubos.Select(t => t.Rede));
            Assert.Equal(linhas.SelectMany(l => TubosDaTransicao.De(l).Tubos), grupo.Tubos);
            Assert.Equal(2, a.Descida.Tubos.Count);
        }

        private PedidoDeAnalise Pedido(IEnumerable<TuboDaDescida> tubos, int indice = 1)
        {
            var caminho = new CaminhoDaDescida(_torre.Pavimentos[indice], _torre.Pavimentos.Skip(indice + 1).ToList(),
                _torre.Saida, _torre.AreasSemTubo);
            var prumadas = tubos.Select(t => new PrumadaDeEntrada(TextoDeShafts.DaRede(t.Rede), t.Rede, t.Centro,
                t.DnMm, t.ExternoMm, null)).ToList();
            return new PedidoDeAnalise(caminho.Analisado.Pavimento, null, new AlturasInformadas(2500, null, false, false),
                null, prumadas, DimensoesDoShaft.Sugerir(prumadas), AnaliseDeShafts.DescidaPadraoMm,
                caminho.Analisado.AreasSemShaft, caminho.AreasSemTubo, Array.Empty<RegiaoEmPlanta>(),
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), Array.Empty<string>(), descida: caminho);
        }

        [Fact]
        public void ComparaNaMesmaPlantaSemDescartarTubos()
        {
            var grupo = TubosDaTransicao.DoGrupo(new[] { Origem(1, 650), Origem(2, 1800) });
            var resultado = grupo.Analisar(Pedido(grupo.Tubos), null, default);
            var primeira = resultado.Locais.First(l => l.Viavel && l.Descida.Vencidos > 0);
            Assert.Equal(2, primeira.Trecho1.Count);
            Assert.Equal(2, primeira.Descida.Tubos.Count);
            Assert.Contains("Chuveiro 1", resultado.Comparacao);
            Assert.Contains("Chuveiro 2", resultado.Comparacao);
            Assert.Contains("Um shaft", resultado.Comparacao);
            Assert.Contains("Em separado, 2 shafts", resultado.Comparacao);
            Assert.Contains("2 de 2", resultado.Comparacao);
        }

        [Fact]
        public void MantemAComparacaoEProcuraReservasSeparadasQueNaoSeSobrepoem()
        {
            var grupo = TubosDaTransicao.DoGrupo(new[]
            {
                Origem(1, 950, deslocamento: 160), Origem(2, 1400, deslocamento: -160)
            });
            var resultado = grupo.Analisar(Pedido(grupo.Tubos), null, default);
            Assert.Contains("As reservas individuais se sobrepõem.", resultado.Comparacao);
            Assert.Contains("Separados sem sobreposição de reservas", resultado.Comparacao);
            var local = resultado.Locais.First(l => l.Viavel);
            var inserido = resultado.ComInseridos(new Dictionary<LocalAnalisado, string> { [local] = "SH-01" });
            Assert.Equal(resultado.Comparacao, inserido.Comparacao);
        }

        [Fact]
        public void DetalheMedeAReservaEOBordoDoTuboNaBancada()
        {
            var torre = Padrao().Com(Primeiro, Peca(TipoDePeca.Bancada, 100, 1900, 1800, 2450));
            var shaft = Origem(1, 1250).Local;
            var tubo = new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, shaft.Centro);
            var descida = DescidaReta.Conferir(shaft, new[] { tubo }, torre.Caminho());
            Assert.Contains(TextoDaDescida.Detalhes(descida, shaft), texto =>
                texto.Contains("20 mm na reserva") && texto.Contains("10,8 mm nos tubos"));
        }

        [Theory]
        [InlineData(0, 0, 500, 0, "0,50 m")]
        [InlineData(1400, 0, 100, 0, "0,90 m")]
        [InlineData(500, -500, 500, 500, null)]
        [InlineData(1000, 0, 1500, 0, null)]
        [InlineData(1000, 500, 1000, 0, "mesmo ponto")]
        [InlineData(0, 10, 1000, 10, null)]
        public void DistingueTrechoComumDeChegadaECruzamento(double x, double y, double u, double v, string esperado)
        {
            Rota Reta(Ponto a, Ponto b) => new Rota(new[] { a, b }, 1000, 55, Array.Empty<string>(), Array.Empty<string>());
            var linha = Origem(1, 1000);
            var rotas = new[] { Reta(new Ponto(0, 0, 0), new Ponto(1000, 0, -10)),
                Reta(new Ponto(x, y, -200), new Ponto(u, v, -210)) };
            var local = new LocalAnalisado(linha.Local, linha.Verificacao, rotas, null, Array.Empty<string>(), 2);
            string encontro = TextoDeShafts.EncontroDasRotas(local);
            if (esperado == null) Assert.Null(encontro);
            else Assert.Contains(esperado, encontro);
        }

        [Fact]
        public void RecusaTrocaDeNivelOuTubosECancelaSemResultadoParcial()
        {
            var grupo = TubosDaTransicao.DoGrupo(new[] { Origem(1, 650), Origem(2, 1800) });
            Assert.Throws<InvalidOperationException>(() => grupo.Analisar(Pedido(grupo.Tubos, 0), null, default));
            Assert.Throws<InvalidOperationException>(() => grupo.Analisar(Pedido(grupo.Tubos.Reverse()), null, default));
            Assert.Throws<OperationCanceledException>(() => grupo.Analisar(Pedido(grupo.Tubos), null, new CancellationToken(true)));
        }
    }
}
