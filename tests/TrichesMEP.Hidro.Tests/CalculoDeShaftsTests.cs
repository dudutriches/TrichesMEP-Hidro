using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Tests.ThreadSta;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O cálculo fora da thread da janela e a volta dele, com a janela de verdade: em que thread chega, em que ordem
    /// mexe no estado e na lista, e o que sobra dele para quem cancela, fecha ou pede outro.</summary>
    [Collection(ThreadSta.UmaPorVez)]
    public sealed class CalculoDeShaftsTests
    {
        private const string TextoDaRecusa =
            "Indique ao menos uma prumada de esgoto, gordura ou serviço. A de ventilação e a pluvial só ocupam espaço no shaft.";
        private const string Cancelada = "Análise cancelada.";
        private static readonly TimeSpan Limite = TimeSpan.FromSeconds(30);

        [Fact]
        public void OResultadoVoltaNaThreadDaJanela() => NaJanela(ensaio =>
        {
            Assert.True(ensaio.Iniciar(Aceito()));
            Assert.Equal(FaseDaAnalise.Calculando, ensaio.Estado.Fase);
            Assert.Contains("Calculando…", ensaio.Textos);
            Assert.True(ensaio.CancelarLigado);
            ensaio.EsperarAVolta();

            var (resultado, thread) = Assert.Single(ensaio.Guardados);
            Assert.Same(Thread.CurrentThread, thread);
            Assert.Equal(FaseDaAnalise.ComResultado, ensaio.Estado.Fase);
            Assert.Single(resultado.Locais);
            Assert.Equal(1, ensaio.LinhasNaLista); // zero, se a lista for mostrada antes de o estado mudar
            Assert.Contains("3,00 m (lido)", ensaio.Textos);
            Assert.Equal(1, ensaio.Progresso.Max());
        });

        /// <summary>O que a ação escreve no log do dia. O <see cref="Log"/> é estático: outra classe em paralelo pode somar linhas.</summary>
        internal static string NoLog(Action acao)
        {
            string pasta = Path.Combine(Path.GetTempPath(), "log-shafts-" + Guid.NewGuid().ToString("N"));
            Log.Configurar(pasta);
            try
            {
                acao();
                return File.ReadAllText(Log.ArquivoDeHoje);
            }
            finally
            {
                Log.Configurar(null);
                Directory.Delete(pasta, true);
            }
        }

        [Fact]
        public void OLogDaAnaliseContaAsTransicoes() => NaJanela(ensaio =>
        {
            var plano = JanelaDeRefinamentoDeShaftsTests.Propostas().Original;
            Assert.Single(plano.Plano.Escolhidas);
            Assert.Matches(@"análise em \d+ ms; .*transições=1, pendências=", NoLog(() =>
            {
                Assert.True(ensaio.Calcular((_, __) => plano));
                ensaio.EsperarAVolta();
            }));
        });

        [Fact]
        public void BuscaPreservaOPlanoEAbreAComparacaoSoComAVoltaValida() => NaJanela(ensaio =>
        {
            var plano = JanelaDeRefinamentoDeShaftsTests.PlanoComBloqueio();
            Assert.True(ensaio.Calcular((_, __) => plano));
            ensaio.EsperarAVolta();
            var voltas = new List<(RefinamentoDeShafts Estudo, Thread Thread)>();
            void Buscar() => ensaio.Chamar("Refinar", plano, true, new Action<RefinamentoDeShafts>(
                estudo => voltas.Add((estudo, Thread.CurrentThread))));

            Buscar();
            Assert.Contains("Buscando alternativas…", ensaio.Textos);
            Assert.True(ensaio.CancelarLigado);
            ensaio.Chamar("Cancelar");
            ensaio.EsperarAVolta();
            Assert.True(ensaio.Estado.PodeInserir);
            Assert.Empty(voltas);
            Assert.Contains("Comparação cancelada.", ensaio.Textos);

            Buscar();
            Assert.DoesNotContain("Comparação cancelada.", ensaio.Textos);
            ensaio.EsperarAVolta();
            var (busca, thread) = Assert.Single(voltas);
            Assert.Same(Thread.CurrentThread, thread);
            Assert.Same(plano, busca.Original);
            Assert.NotEmpty(busca.AvisosDaBusca);

            Buscar();
            ensaio.Estado.Mudou();
            ensaio.EsperarAVolta();
            Assert.Equal(FaseDaAnalise.Desatualizada, ensaio.Estado.Fase);
            Assert.Single(voltas);
            Assert.Same(plano, Assert.Single(ensaio.Guardados).Resultado);
        });

        [Fact]
        public void MudancaNoMeioDoCalculoMostraOResultadoJaDesatualizado() => NaJanela(ensaio =>
        {
            ensaio.Iniciar(Aceito());
            ensaio.Estado.Mudou();
            ensaio.EsperarAVolta();

            Assert.Equal(FaseDaAnalise.Desatualizada, ensaio.Estado.Fase);
            Assert.Equal(1, ensaio.LinhasNaLista);
        });

        [Fact]
        public void ARecusaVoltaComOTextoESaiNoCalculoSeguinte() => NaJanela(ensaio =>
        {
            ensaio.Iniciar(Recusado());
            ensaio.EsperarAVolta();
            Assert.Equal(FaseDaAnalise.SemResultado, ensaio.Estado.Fase);
            Assert.Contains(TextoDaRecusa, ensaio.Textos);
            Assert.Empty(ensaio.Guardados);

            ensaio.Iniciar(Aceito());
            ensaio.EsperarAVolta();
            Assert.DoesNotContain(TextoDaRecusa, ensaio.Textos);
        });

        [Fact]
        public void OutraFalhaMandaLerOLog() => NaJanela(ensaio =>
        {
            ensaio.Iniciar(null);
            ensaio.EsperarAVolta();

            Assert.Equal(FaseDaAnalise.SemResultado, ensaio.Estado.Fase);
            Assert.Contains("O cálculo falhou. Os detalhes estão no log.", ensaio.Textos);
        });

        [Fact]
        public void CancelarCortaOCalculoEDizQueCancelou() => NaJanela(ensaio =>
        {
            IReadOnlyList<string> antes = ensaio.Textos;
            ensaio.IniciarEPararNoPrimeiroAviso(Aceito(), () =>
            {
                ensaio.Chamar("Cancelar");
                Assert.Equal(FaseDaAnalise.Cancelando, ensaio.Estado.Fase);
                Assert.Contains("Cancelando…", ensaio.Textos);
                ensaio.Chamar("Cancelar"); // o segundo clique, ou o segundo Esc
            });
            ensaio.EsperarAVolta();

            Assert.True(ensaio.Progresso.Max() < 1); // sem o corte, o cálculo iria até o fim
            Assert.Equal(FaseDaAnalise.SemResultado, ensaio.Estado.Fase);
            Assert.Equal(new[] { Cancelada }, ensaio.Textos.Except(antes));
            Assert.Empty(ensaio.Guardados);
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CancelarComAVoltaJaACaminhoTambemDescartaOResultado(bool aceito) => NaJanela(ensaio =>
        {
            IReadOnlyList<string> antes = ensaio.Textos;
            ensaio.IniciarEEsperarAVoltaEntrarNaFila(aceito ? Aceito() : Recusado());
            ensaio.Chamar("Cancelar");
            ensaio.EsperarAVolta();

            Assert.Equal(FaseDaAnalise.SemResultado, ensaio.Estado.Fase);
            Assert.Equal(new[] { Cancelada }, ensaio.Textos.Except(antes));
            Assert.Empty(ensaio.Guardados);
        });

        [Fact]
        public void CancelarASegundaAnaliseDevolveAPrimeira() => NaJanela(ensaio =>
        {
            ensaio.Iniciar(Aceito());
            ensaio.EsperarAVolta();
            var primeiro = Assert.Single(ensaio.Guardados).Resultado;
            ensaio.IniciarEPararNoPrimeiroAviso(Aceito(), () => ensaio.Chamar("Cancelar"));
            ensaio.EsperarAVolta();

            Assert.Same(primeiro, Assert.Single(ensaio.Guardados).Resultado);
            Assert.True(ensaio.Estado.PodeInserir);
            Assert.Equal(1, ensaio.LinhasNaLista);
            Assert.Contains(Cancelada, ensaio.Textos);
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AVoltaDepoisDeEncerradaNaoChamaNinguem(bool aceito) => NaJanela(ensaio =>
        {
            ensaio.IniciarEEsperarAVoltaEntrarNaFila(aceito ? Aceito() : Recusado());
            IReadOnlyList<string> antes = ensaio.Textos;
            ensaio.Chamar("Encerrar");
            ensaio.AtenderAFila();

            Assert.Equal(FaseDaAnalise.Calculando, ensaio.Estado.Fase); // quem encerra o estado é a sessão
            Assert.Equal(antes, ensaio.Textos);
            Assert.Empty(ensaio.Progresso);
            Assert.Empty(ensaio.Guardados);
        });

        [Fact]
        public void EncerrarCortaOCalculoEmCurso() => NaJanela(ensaio =>
        {
            ensaio.IniciarEPararNoPrimeiroAviso(Aceito(), () => ensaio.Chamar("Encerrar"));
            ensaio.EsperarOCalculoSair();

            Assert.InRange(ensaio.VindasDoCalculo, 1, 2); // o aviso em que parou e a volta; sem o corte, viriam os outros
        });

        [Fact]
        public void FalhaAoGuardarNaoSobePelaJanela() => NaJanela(ensaio =>
        {
            ensaio.Chamar("Iniciar", Conta(Aceito()), new Action<ResultadoDaAnalise>(_ => throw new InvalidOperationException()));
            ensaio.EsperarAVolta(); // sem o try da volta, a exceção sairia por aqui

            Assert.Equal(FaseDaAnalise.ComResultado, ensaio.Estado.Fase);
        });

        [Fact]
        public void SegundoCalculoNaoComecaEnquantoOPrimeiroRoda() => NaJanela(ensaio =>
        {
            Assert.True(ensaio.Iniciar(Aceito()));
            Assert.False(ensaio.Iniciar(Recusado()));
            ensaio.EsperarAVolta();
            ensaio.AtenderAFila();

            Assert.Single(ensaio.Guardados);
            Assert.DoesNotContain(TextoDaRecusa, ensaio.Textos);
            Assert.True(ensaio.Iniciar(Aceito()));
            ensaio.EsperarAVolta();
            Assert.Equal(2, ensaio.Guardados.Count);
        });

        [Fact]
        public void CalculoRecebeAConta() => NaJanela(ensaio =>
        {
            var andar = new PavimentoDaDescida("Tipo", Aceito().Analisado, Array.Empty<RegiaoEmPlanta>(),
                Array.Empty<RegiaoEmPlanta>(), Array.Empty<PecaLida>());
            var caminho = new CaminhoDaDescida(andar, Array.Empty<PavimentoDaDescida>(),
                new SaidaDoEsgoto("Térreo", -3000, false), Array.Empty<RegiaoEmPlanta>());
            var pedido = new PedidoPorAparelho(caminho, new[] { (TipoDeAparelho.Lavabo, new Ponto(3600, 5200, 0)) },
                null, null, 1, 1, Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), AlturasInformadas.Nenhuma,
                Array.Empty<string>(), Array.Empty<string>());
            Thread janela = Thread.CurrentThread, calculo = null;
            Assert.True(ensaio.Calcular((progresso, cancelar) =>
            {
                calculo = Thread.CurrentThread;
                return AnalisePorAparelho.Executar(pedido, progresso, cancelar);
            }));
            ensaio.EsperarAVolta();
            var (resultado, volta) = Assert.Single(ensaio.Guardados);
            Assert.NotSame(janela, calculo);
            Assert.Same(janela, volta);
            Assert.Contains("Clicados: 1 lavabo", resultado.Resumo);
            Assert.Equal(1, ensaio.Progresso.Max());
        });

        private static Func<IProgress<double>, CancellationToken, ResultadoDaAnalise> Conta(PedidoDeAnalise pedido) =>
            (progresso, cancelar) => AnaliseDeShafts.Executar(pedido, progresso, cancelar);

        private static PedidoDeAnalise Aceito() => Pedido(RedeDaPrumada.Esgoto);
        private static PedidoDeAnalise Recusado() => Pedido(RedeDaPrumada.Ventilacao);

        /// <summary>Um pavimento de 10 × 8 m, sem pilar nem parede. O único local é o ponto do usuário, que fica sempre na
        /// lista.</summary>
        private static PedidoDeAnalise Pedido(RedeDaPrumada rede)
        {
            var contorno = new RegiaoEmPlanta(new[]
                { new Ponto(0, 0, 0), new Ponto(10000, 0, 0), new Ponto(10000, 8000, 0), new Ponto(0, 8000, 0) });
            var pavimento = new PavimentoLido(0, 3000, new[]
            {
                new Prisma("Piso 1", CategoriaDoPrisma.Piso, contorno, -50, 0),
                new Prisma("Forro 1", CategoriaDoPrisma.Forro, contorno, 2500, 2550),
                new Prisma("Laje 1", CategoriaDoPrisma.Laje, contorno, 3000, 3150),
            });
            var nenhuma = new RegiaoEmPlanta[0];
            return new PedidoDeAnalise(pavimento, null, AlturasInformadas.Nenhuma, AlturasInformadas.Nenhuma,
                new[] { new PrumadaDeEntrada("Prumada 1", rede, new Ponto(3000, 3000, 0), 100, null, null) },
                new DimensoesDoShaft(210, 210), AnaliseDeShafts.DescidaPadraoMm, nenhuma, nenhuma, nenhuma, new ShaftExistente[0],
                new[] { new Ponto(6000, 4000, 0) }, new string[0]);
        }

        private static void NaJanela(Action<Ensaio> corpo) => EmSta(() => corpo(new Ensaio()));

        /// <summary>A janela não aparece: os textos e a tabela são lidos da árvore dela.</summary>
        private sealed class Ensaio
        {
            private const BindingFlags Membros = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            private static readonly Assembly Produto = Repositorio.Produto("TrichesMEP.Hidro");

            private readonly Window _janela;
            private readonly object _calculo;
            internal readonly EstadoDeShafts Estado = new EstadoDeShafts();
            internal readonly List<(ResultadoDaAnalise Resultado, Thread Thread)> Guardados =
                new List<(ResultadoDaAnalise, Thread)>();
            internal readonly List<double> Progresso = new List<double>();
            internal int VindasDoCalculo; // o que ele mandou à fila da janela, em IniciarEPararNoPrimeiroAviso

            internal Ensaio()
            {
                _janela = (Window)Criar("TrichesMEP.Hidro.Janelas.JanelaShafts", IntPtr.Zero, Estado);
                _calculo = Criar("TrichesMEP.Hidro.Revit.Shafts.CalculoDeShafts", _janela, Estado);
                Dentro<ProgressBar>().Single().ValueChanged += (_, e) => Progresso.Add(e.NewValue);
            }

            private static object Criar(string tipo, params object[] args) =>
                Activator.CreateInstance(Produto.GetType(tipo, true), Membros, null, args, null);

            internal object Chamar(string metodo, params object[] args) =>
                _calculo.GetType().GetMethod(metodo, Membros).Invoke(_calculo, args);

            internal bool Iniciar(PedidoDeAnalise pedido) => Calcular(Conta(pedido));

            internal bool Calcular(Func<IProgress<double>, CancellationToken, ResultadoDaAnalise> conta) =>
                (bool)Chamar("Iniciar", conta, new Action<ResultadoDaAnalise>(resultado => Guardados.Add((resultado, Thread.CurrentThread))));

            /// <summary>O cálculo espera no primeiro aviso de progresso e só segue depois do que se faz ali.</summary>
            internal void IniciarEPararNoPrimeiroAviso(PedidoDeAnalise pedido, Action ali)
            {
                Thread daJanela = Thread.CurrentThread;
                var parou = new ManualResetEventSlim();
                var segue = new ManualResetEventSlim();
                Dispatcher.CurrentDispatcher.Hooks.OperationPosted += (_, __) =>
                {
                    if (Thread.CurrentThread == daJanela) return;
                    Interlocked.Increment(ref VindasDoCalculo);
                    parou.Set();
                    segue.Wait(Limite);
                };
                Iniciar(pedido);
                Assert.True(parou.Wait(Limite), "O cálculo não avançou.");
                ali();
                segue.Set();
            }

            /// <summary>O cálculo já terminou, e a janela ainda não atendeu nada do que ele mandou.</summary>
            internal void IniciarEEsperarAVoltaEntrarNaFila(PedidoDeAnalise pedido)
            {
                Thread daJanela = Thread.CurrentThread;
                using (var naFila = new CountdownEvent(Avisos(pedido) + 1))
                {
                    DispatcherHookEventHandler contar = (_, __) => { if (Thread.CurrentThread != daJanela) naFila.Signal(); };
                    Dispatcher.CurrentDispatcher.Hooks.OperationPosted += contar;
                    Iniciar(pedido);
                    bool chegou = naFila.Wait(Limite);
                    Dispatcher.CurrentDispatcher.Hooks.OperationPosted -= contar;
                    Assert.True(chegou, "O cálculo não terminou.");
                }
            }

            private static int Avisos(PedidoDeAnalise pedido)
            {
                var contador = new Contador();
                try { AnaliseDeShafts.Executar(pedido, contador, CancellationToken.None); }
                catch (InvalidOperationException) { } // a recusa
                return contador.Avisos;
            }

            private sealed class Contador : IProgress<double>
            {
                internal int Avisos;
                public void Report(double fracao) => Avisos++;
            }

            internal void EsperarAVolta() =>
                Esperar(() => Estado.Fase != FaseDaAnalise.Calculando && Estado.Fase != FaseDaAnalise.Cancelando);

            /// <summary>Depois de Encerrar, a volta não mostra mais nada: só solta o corte.</summary>
            internal void EsperarOCalculoSair()
            {
                FieldInfo corte = _calculo.GetType().GetField("_corte", Membros);
                Esperar(() => corte.GetValue(_calculo) == null);
            }

            private void Esperar(Func<bool> voltou)
            {
                var relogio = Stopwatch.StartNew();
                while (!voltou())
                {
                    Assert.True(relogio.Elapsed < Limite, "O cálculo não voltou.");
                    AtenderAFila();
                    Thread.Sleep(1);
                }
            }

            internal void AtenderAFila() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            internal IReadOnlyList<string> Textos =>
                Dentro<TextBlock>().Where(t => t.Visibility == Visibility.Visible).Select(t => t.Text).ToList();
            internal bool CancelarLigado => Dentro<Button>().Single(b => Equals(b.Content, "Cancelar")).IsEnabled;
            internal int LinhasNaLista => Dentro<DataGrid>().Single(t => AutomationProperties.GetName(t) == "Locais").Items.Count;

            private IEnumerable<T> Dentro<T>() where T : class => Dentro((DependencyObject)_janela.Content).OfType<T>();
            private static IEnumerable<DependencyObject> Dentro(DependencyObject raiz) => LogicalTreeHelper.GetChildren(raiz)
                .OfType<DependencyObject>().SelectMany(filho => Dentro(filho).Prepend(filho));
        }
    }
}
