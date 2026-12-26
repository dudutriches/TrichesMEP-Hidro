using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using Xunit.Abstractions;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    [Collection(EstudoDeReferenciaTests.ForaDoTesteDeDesempenho)]
    public sealed class DesempenhoDoTipoTests
    {
        private const int Pavimentos = 15, Ambientes = 35, Prumadas = 12;
        private const double LadoMm = 30000, AlturaMm = 3150, LimiteS = 10;
        private readonly ITestOutputHelper _saida;

        public DesempenhoDoTipoTests(ITestOutputHelper saida) => _saida = saida;

        [Fact]
        public void PlantaDeSetentaAparelhos()
        {
            var pedido = PedidoDoTipo();
            var tempo = Stopwatch.StartNew();
            var resultado = AnalisePorAparelho.Executar(pedido, null, CancellationToken.None);
            tempo.Stop();

            _saida.WriteLine($"Análise por aparelho: {tempo.Elapsed.TotalMilliseconds:0} ms. {resultado.Resumo}");
            var lidos = resultado.Locais.Where(l => !l.Lugar.SegundaLinha).SelectMany(l => l.Lugar.Aparelhos);
            Assert.Equal(2 * Ambientes, lidos.Select(a => a.Nome).Distinct().Count());
            Assert.Contains(resultado.Locais, l => l.Descida.ChegaAoFim);
            Assert.True(tempo.Elapsed.TotalSeconds <= LimiteS, $"Análise por aparelho em {tempo.Elapsed.TotalSeconds:0.00} s.");
        }

        [Fact]
        public void AnaliseDeHojeComQuinzePavimentos()
        {
            var caminho = Torre(porAparelho: false);
            var prumadas = Enumerable.Range(0, Prumadas).Select(i => new PrumadaDeEntrada($"TQ-{i + 1}", RedeDaPrumada.Esgoto,
                new Ponto(11050 + 1500 * (i % 4), 13050 + 1500 * (i / 4), 0), 100, 110, 1)).ToArray();
            var vazio = Array.Empty<RegiaoEmPlanta>();
            var pedido = new PedidoDeAnalise(caminho.Analisado.Pavimento, null, null, null, prumadas,
                DimensoesDoShaft.Sugerir(prumadas), AnaliseDeShafts.DescidaPadraoMm, vazio, vazio, vazio,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), Array.Empty<string>(), descida: caminho);

            var tempo = Stopwatch.StartNew();
            var resultado = AnaliseDeShafts.Executar(pedido, null, CancellationToken.None);
            tempo.Stop();

            _saida.WriteLine($"Análise com prumadas: {tempo.Elapsed.TotalMilliseconds:0} ms.");
            Assert.Contains(resultado.Locais, l => l.Descida.Vencidos == Pavimentos);
            Assert.All(resultado.Locais, l => Assert.Equal(Prumadas, l.Trecho1.Count));
            Assert.True(tempo.Elapsed.TotalSeconds <= LimiteS, $"Análise com prumadas em {tempo.Elapsed.TotalSeconds:0.00} s.");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(25)]
        [InlineData(50)]
        [InlineData(75)]
        public void CancelarValeEmCadaEtapa(int percentual)
        {
            var pedido = PedidoDoTipo();
            using var cancelar = new CancellationTokenSource();
            var atraso = new Stopwatch();
            var progresso = new Progresso(fracao =>
            {
                if (fracao * 100 < percentual || cancelar.IsCancellationRequested) return;
                atraso.Start();
                cancelar.Cancel();
            });
            progresso.Report(0); // o cancelamento a 0% precede o primeiro relato da análise
            var erro = Assert.Throws<OperationCanceledException>(() => AnalisePorAparelho.Executar(pedido, progresso, cancelar.Token));
            atraso.Stop();

            _saida.WriteLine($"Cancelamento a {percentual}%: {atraso.Elapsed.TotalMilliseconds:0.00} ms.");
            Assert.True(cancelar.IsCancellationRequested);
            Assert.Equal(cancelar.Token, erro.CancellationToken);
            Assert.True(atraso.Elapsed.TotalSeconds <= 1, $"O cancelamento levou {atraso.Elapsed.TotalSeconds:0.00} s.");
        }

        // O callback síncrono mede a partir do pedido de cancelamento, sem a fila da interface.
        private sealed class Progresso : IProgress<double>
        {
            private readonly Action<double> _relatar;
            internal Progresso(Action<double> relatar) => _relatar = relatar;
            public void Report(double fracao) => _relatar(fracao);
        }

        private static PedidoPorAparelho PedidoDoTipo() => new PedidoPorAparelho(Torre(porAparelho: true),
            Array.Empty<(TipoDeAparelho, Ponto)>(), null, null, 1, 1, Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(),
            AlturasInformadas.Nenhuma, Array.Empty<string>(), Array.Empty<string>());

        // Do 15º ao 1º, com saída no teto do térreo. Cada pavimento tem sua própria leitura em cotas absolutas.
        private static CaminhoDaDescida Torre(bool porAparelho)
        {
            var plantas = Enumerable.Range(1, Pavimentos).Reverse().Select(i => Planta(i, porAparelho)).ToList();
            return new CaminhoDaDescida(plantas[0], plantas.Skip(1).ToList(), new SaidaDoEsgoto("Térreo", 0, false),
                Array.Empty<RegiaoEmPlanta>());
        }

        private static PavimentoDaDescida Planta(int andar, bool porAparelho)
        {
            double nivel = andar * AlturaMm;
            var elementos = new List<Prisma>();
            var pecas = new List<PecaLida>();
            void Somar(CategoriaDoPrisma categoria, double x, double y, double fimX, double fimY, double fundo = 0, double topo = 3000) =>
                elementos.Add(Elemento(categoria, elementos.Count + 1, x, y, fimX, fimY, nivel + fundo, nivel + topo));
            Somar(CategoriaDoPrisma.Laje, 0, 0, LadoMm, LadoMm, -150, 0);
            Somar(CategoriaDoPrisma.Laje, 0, 0, LadoMm, LadoMm, 3000, AlturaMm);
            Somar(CategoriaDoPrisma.Piso, 0, 0, LadoMm, LadoMm, -50, 0);
            Somar(CategoriaDoPrisma.Forro, 0, 0, LadoMm, LadoMm, 2500, 2550);
            for (int i = 0; i < 6; i++)
                Somar(CategoriaDoPrisma.Viga, 4000 + 4400 * i, 0, 4200 + 4400 * i, LadoMm, 2800 + 20 * i, AlturaMm);

            if (porAparelho)
            {
                // Cinco colunas de sete ambientes, alternando banheiro com dois chuveiros e cozinha com pia e tanque.
                for (int i = 0; i < Ambientes; i++)
                {
                    double x = 700 + 6000 * (i % 5), y = 500 + 4200 * (i / 5);
                    Somar(CategoriaDoPrisma.ParedeLeve, x, y, x + 3400, y + 150);
                    Somar(CategoriaDoPrisma.ParedeLeve, x, y + 2850, x + 3400, y + 3000);
                    Somar(CategoriaDoPrisma.ParedeLeve, x, y + 150, x + 150, y + 2850);
                    Somar(CategoriaDoPrisma.ParedeLeve, x + 3250, y + 150, x + 3400, y + 2850);
                    Somar(CategoriaDoPrisma.PortaOuJanela, x + 1150, y, x + 2050, y + 150, 0, 2100);
                    void Aparelho(TipoDePeca tipo, double centro)
                    {
                        var corpo = Regiao(centro - 100, y + 2650, centro + 100, y + 2850);
                        double fundo = nivel + (tipo == TipoDePeca.Chuveiro ? 2000 : 600);
                        pecas.Add(new PecaLida(tipo, corpo, fundo, fundo + 200, $"Peça {pecas.Count + 1}"));
                    }
                    Aparelho(i % 2 == 0 ? TipoDePeca.Chuveiro : TipoDePeca.Pia, x + 500);
                    Aparelho(i % 2 == 0 ? TipoDePeca.Chuveiro : TipoDePeca.Tanque, x + 2900);
                }
            }
            else
            {
                // A mesma distribuição de pilares e paredes de PavimentoGrandeEmAteDezSegundos.
                for (int i = 0; i < 16; i++)
                    Somar(CategoriaDoPrisma.Pilar, 2000 + 8000 * (i % 4), 2000 + 8000 * (i / 4),
                        2300 + 8000 * (i % 4), 2300 + 8000 * (i / 4));
                for (int i = 0; i < 12; i++)
                    Somar(CategoriaDoPrisma.ParedeLeve, 5000 + 8000 * (i % 3), 6000 + 6000 * (i / 3),
                        9000 + 8000 * (i % 3), 6150 + 6000 * (i / 3));
            }

            var vazio = Array.Empty<RegiaoEmPlanta>();
            return new PavimentoDaDescida($"Andar {andar}", new PavimentoLido(nivel, nivel + AlturaMm, elementos), vazio, vazio, pecas);
        }
    }
}
