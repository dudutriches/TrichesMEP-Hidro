using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Tests.ThreadSta;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>A janela do Analisar Shafts fora do Revit, sem exibi-la: o que ela diz, o que deixa ligado, o que pede à sessão e
    /// o nome que cada controle dá ao leitor de tela.</summary>
    [Collection(ThreadSta.UmaPorVez)]
    public sealed class JanelaShaftsTests
    {
        private const BindingFlags Membros = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const int Abaixo = 10, Analisado = 20, Acima = 30;
        private const int MenorAltura = 425; // 1366 × 768 em 150%, sem a barra de tarefas nem a de título

        private static readonly (int Id, string Nome, double NivelMm)[] Niveis =
            { (Abaixo, "Pavimento 1", 0), (Analisado, "Pavimento 2", 3000), (Acima, "Pavimento 3", 6000), (40, "Cobertura", 9000) };
        private static readonly (string Id, string Nome, PapelDaFonte Sugerido)[] Fontes =
            { ("a", "Arquitetura", PapelDaFonte.Arq), ("e", "Estrutura", PapelDaFonte.Est) };
        private static readonly PrumadaDeEntrada[] Prumadas = { Prumada("Esgoto 501", RedeDaPrumada.Esgoto) };

        private static PrumadaDeEntrada Prumada(string nome, RedeDaPrumada rede) =>
            new PrumadaDeEntrada(nome, rede, new Ponto(0, 0, 0), 100, null, null);

        /// <summary>Um pavimento de 10 × 8 m com pé-direito de 2,50 m e entreforro de 0,45 m.</summary>
        private static AlturasDoPavimento Alturas(bool comForro = true, bool comLaje = true, bool comPiso = true)
        {
            Prisma Placa(string nome, CategoriaDoPrisma categoria, double fundoMm, double topoMm) => new Prisma(nome, categoria,
                new RegiaoEmPlanta(new[] { new Ponto(0, 0, 0), new Ponto(10000, 0, 0), new Ponto(10000, 8000, 0), new Ponto(0, 8000, 0) }),
                fundoMm, topoMm);
            var elementos = new List<Prisma>();
            if (comPiso) elementos.Add(Placa("Piso 1", CategoriaDoPrisma.Piso, -50, 0));
            if (comLaje) elementos.Add(Placa("Laje 1", CategoriaDoPrisma.Laje, 3000, 3150));
            if (comForro) elementos.Add(Placa("Forro 1", CategoriaDoPrisma.Forro, 2500, 2550));
            return new AlturasDoPavimento(new PavimentoLido(0, 3000, elementos), AlturasInformadas.Nenhuma);
        }

        /// <summary>Sem direção, na face norte.</summary>
        private static LocalDeShaft Lugar(string apoio, double direcaoX = -1, double direcaoY = 0, bool doUsuario = false,
            double xMm = 0) =>
            new LocalDeShaft(new Ponto(xMm, 0, 0), new Ponto(direcaoX, direcaoY, 0), new DimensoesDoShaft(210, 210), apoio,
                apoio == null ? -1 : 0, doUsuario);

        private static LocalAnalisado Analisar(LocalDeShaft lugar, VerificacaoDoLocal verificacao, params Rota[] rotas) =>
            new LocalAnalisado(lugar, verificacao, rotas, null, verificacao.Avisos, redes: 1);

        private static LocalAnalisado Viavel(string apoio, double metros = 12.4, double sobraMm = 150, int vigas = 0, int paredes = 0,
            string jaInserido = null, params string[] avisos) => Viavel(Lugar(apoio), metros, sobraMm, vigas, paredes, jaInserido, avisos);
        private static LocalAnalisado Viavel(LocalDeShaft lugar, double metros, double sobraMm, int vigas, int paredes,
            string jaInserido = null, params string[] avisos) => Analisar(lugar,
                new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, jaInserido, avisos),
                new Rota(new Ponto[0], metros * 1000, sobraMm, Enumerable.Range(1, vigas).Select(i => $"Viga {i}").ToArray(),
                    Enumerable.Range(1, paredes).Select(i => $"Parede {i}").ToArray()));

        private static LocalAnalisado Reprovado(string apoio, MotivoDeDescarte motivo = MotivoDeDescarte.PortaOuJanela,
            string referencia = "Porta 221") => Analisar(Lugar(apoio), new VerificacaoDoLocal(motivo, referencia, null, new string[0]));

        private static PavimentoDaDescida Atravessado(string nome) => new PavimentoDaDescida(nome,
            new PavimentoLido(0, 3000, new Prisma[0]), new RegiaoEmPlanta[0], new RegiaoEmPlanta[0], new PecaLida[0]);
        /// <summary>Do Tipo 3 ao esgoto no teto do Subsolo.</summary>
        private static readonly CaminhoDaDescida Caminho = new CaminhoDaDescida(Atravessado("Tipo 3"),
            new[] { Atravessado("Tipo 2"), Atravessado("Intermediário"), Atravessado("Térreo") },
            new SaidaDoEsgoto("Subsolo", -3000, noSolo: false), new RegiaoEmPlanta[0]);

        /// <summary>O mesmo local, com um tubo de esgoto que uma porta para.</summary>
        /// <param name="vencidos">Zero não passa da laje do Tipo 3. Com os três pavimentos do caminho e a laje, chega à saída.</param>
        private static LocalAnalisado QueDesce(LocalAnalisado local, int vencidos, params ObstaculoDaDescida[] avisos)
        {
            int parada = vencidos - 1; // a primeira barreira vencida é a laje do analisado
            bool chega = parada == Caminho.Pavimentos.Count;
            string pavimento = vencidos == 0 || chega ? null : Caminho.Pavimentos[parada].Nome;
            var porta = new ObstaculoDaDescida(MotivoDaDescida.Porta, "porta 30 (ARQ)", null, pavimento);
            var descida = new DescidaReta(Caminho, chega ? SituacaoDaDescida.ChegaAoFim
                : vencidos == 0 ? SituacaoDaDescida.NaoDesce : SituacaoDaDescida.Para, vencidos, pavimento, chega ? null : porta, avisos,
                new[] { new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, local.Local.Centro) }, 0, new TuboPedido[0], 121.6);
            return new LocalAnalisado(local.Local, local.Verificacao, local.Trecho1, null, local.Avisos, redes: 1, descida);
        }
        private static LocalAnalisado QueDesce(string apoio, int vencidos) => QueDesce(Viavel(apoio), vencidos);

        private static ResultadoDaAnalise Resultado(IReadOnlyList<LocalAnalisado> locais, IReadOnlyList<LocalAnalisado> descartados = null,
            string pendencia = null, string aviso = null)
        {
            string[] Lista(string texto) => texto == null ? new string[0] : new[] { texto };
            return new ResultadoDaAnalise(locais, descartados ?? new LocalAnalisado[0], Lista(pendencia), Lista(aviso), Alturas(),
                null);
        }

        private static void NaJanela(Action<Janela> ensaio) => EmSta(() => { using (var janela = new Janela()) ensaio(janela); });

        /// <summary>Aberta como a sessão a abre, com uma prumada escolhida. O conteúdo fica numa janela do Windows que nunca
        /// aparece: assim ele tem teclado, medida e visibilidade de verdade.</summary>
        private sealed class Janela : IDisposable
        {
            private static readonly Assembly Produto = Repositorio.Produto("TrichesMEP.Hidro");
            internal const int SemMoldura = unchecked((int)0x80000000); // WS_POPUP sem WS_VISIBLE
            internal const int Largura = 484; // a da janela, sem as bordas

            private readonly HwndSource _tela;
            internal readonly Window Alvo;
            internal readonly EstadoDeShafts Estado = new EstadoDeShafts();
            internal readonly List<string> Pedidos = new List<string>();
            internal readonly List<LocalAnalisado> Selecionados = new List<LocalAnalisado>();

            internal static Window Criar(IntPtr dono, EstadoDeShafts estado) => (Window)Activator.CreateInstance(
                Produto.GetType("TrichesMEP.Hidro.Janelas.JanelaShafts", true), Membros, null, new object[] { dono, estado }, null);

            internal Janela(int altura = 860, bool aberta = true)
            {
                Alvo = Criar(IntPtr.Zero, Estado);
                Type acao = Produto.GetType("TrichesMEP.Hidro.Janelas.AcaoDaJanelaShafts", true);
                Ouvir("Pedido", (Delegate)GetType().GetMethod(nameof(Anotar), Membros).MakeGenericMethod(acao).Invoke(this, null));
                Ouvir("Selecionado", new Action<LocalAnalisado>(Selecionados.Add));
                Raiz.Width = Largura - Raiz.Margin.Left - Raiz.Margin.Right;
                Raiz.Height = altura - Raiz.Margin.Top - Raiz.Margin.Bottom;
                _tela = new HwndSource(new HwndSourceParameters("Ensaio") { WindowStyle = SemMoldura })
                    { SizeToContent = SizeToContent.WidthAndHeight, RootVisual = Raiz };
                if (aberta)
                {
                    Chamar("MostrarNiveis", Niveis, Analisado, (int?)Acima, (int?)Abaixo);
                    Chamar("MostrarFontes", new object[] { Fontes });
                    Chamar("MostrarPrumadas", new object[] { Prumadas });
                }
                Atualizar();
            }

            private Delegate Anotar<T>() => new Action<T>(acao => Pedidos.Add(acao.ToString()));
            private void Ouvir(string evento, Delegate tratador) =>
                Alvo.GetType().GetEvent(evento, Membros).GetAddMethod(true).Invoke(Alvo, new object[] { tratador });

            public void Dispose() => _tela.Dispose();

            internal FrameworkElement Raiz => (FrameworkElement)Alvo.Content;
            internal IReadOnlyList<LocalAnalisado> Marcados => (IReadOnlyList<LocalAnalisado>)Ler(Alvo, "Marcados");
            internal IReadOnlyList<LocalAnalisado> GrupoParaTransicao =>
                (IReadOnlyList<LocalAnalisado>)Ler(Alvo, "GrupoParaTransicao");
            internal object Escolhas => Ler(Alvo, "Escolhas");
            internal T Escolha<T>(string propriedade) => (T)Ler(Escolhas, propriedade);
            internal static object Ler(object de, string propriedade) => de.GetType().GetProperty(propriedade, Membros).GetValue(de);

            internal void Chamar(string metodo, params object[] args)
            {
                Alvo.GetType().GetMethod(metodo, Membros).Invoke(Alvo, args);
                Atualizar();
            }

            internal void Atualizar()
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Raiz.UpdateLayout();
            }

            /// <summary>Na ordem em que a sessão faz a volta do cálculo.</summary>
            internal void Mostrar(ResultadoDaAnalise resultado)
            {
                Estado.Iniciar();
                Estado.Terminar(true);
                Chamar("MostrarResultado", resultado);
                Chamar("MostrarEstado");
            }

            /// <summary>Na ordem da tela, também os escondidos, que só existem na árvore lógica.</summary>
            internal static IReadOnlyList<T> Todos<T>(DependencyObject raiz)
            {
                var achados = new List<DependencyObject>();
                var vistos = new HashSet<DependencyObject>();
                void Percorrer(DependencyObject de)
                {
                    if (!vistos.Add(de)) return;
                    achados.Add(de);
                    foreach (DependencyObject filho in LogicalTreeHelper.GetChildren(de).OfType<DependencyObject>()) Percorrer(filho);
                    if (!(de is Visual)) return;
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(de); i++) Percorrer(VisualTreeHelper.GetChild(de, i));
                }
                Percorrer(raiz);
                return achados.OfType<T>().ToList();
            }

            /// <summary>O que o leitor de tela lê.</summary>
            internal static string NomeDe(UIElement controle) => UIElementAutomationPeer.CreatePeerForElement(controle).GetName();
            internal T Controle<T>(string nome) where T : UIElement => Todos<T>(Raiz).Single(c => NomeDe(c) == nome);
            internal Button Botao(string nome) => Controle<Button>(nome);
            internal Button Inserir => Todos<Button>(Raiz).Single(b => $"{b.Content}".StartsWith("Inserir "));
            internal string Texto => string.Join("\n", Todos<TextBlock>(Raiz).Where(t => t.IsVisible).Select(t => t.Text));

            internal void Clicar(string botao) => Clicar(Botao(botao));
            internal void Clicar(ButtonBase botao)
            {
                Assert.True(botao.IsEnabled, NomeDe(botao) + " está desligado.");
                typeof(ButtonBase).GetMethod("OnClick", Membros).Invoke(botao, null);
                Atualizar();
            }
            internal void Digitar(string campo, string texto) { Controle<TextBox>(campo).Text = texto; Atualizar(); }
            internal void Escolher(string lista, string opcao)
            {
                var combo = Controle<ComboBox>(lista);
                combo.SelectedItem = combo.Items.Cast<object>().Single(i => i.ToString() == opcao);
                Atualizar();
            }
            internal string[] Opcoes(string lista) => Controle<ComboBox>(lista).Items.Cast<object>().Select(i => i.ToString()).ToArray();
            internal void Tecla(UIElement onde, Key tecla)
            {
                onde.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, _tela, 0, tecla) { RoutedEvent = Keyboard.KeyDownEvent });
                Atualizar();
            }

            /// <summary>Um passo da roda para baixo: como no Windows, o que trata a prévia do evento fica com ele.</summary>
            internal void Rodar(UIElement onde)
            {
                var passo = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -Mouse.MouseWheelDeltaForOneLine)
                    { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                onde.RaiseEvent(passo);
                if (!passo.Handled) { passo.RoutedEvent = Mouse.MouseWheelEvent; onde.RaiseEvent(passo); }
                Atualizar();
            }

            internal DataGrid Lista => Controle<DataGrid>("Locais");
            internal static DataGridRow[] Linhas(DataGrid tabela) => Enumerable.Range(0, tabela.Items.Count)
                .Select(i => (DataGridRow)tabela.ItemContainerGenerator.ContainerFromIndex(i)).Where(l => l != null).ToArray();
            /// <summary>Os textos das células de cada linha, na ordem da tela.</summary>
            internal string[][] Celulas(DataGrid tabela) => Linhas(tabela).Select(linha => Todos<DataGridCell>(linha)
                .Select(celula => string.Concat(Todos<TextBlock>(celula).Select(t => t.Text))).ToArray()).ToArray();
            internal string[] NomesNaLista => Celulas(Lista).Select(c => c[1].Split(',')[0]).ToArray();
            /// <summary>Os da lista, da esquerda para a direita.</summary>
            internal string[] Cabecalhos => Todos<DataGridColumnHeader>(Lista).Where(c => c.Column != null)
                .OrderBy(c => Area(c).Left).Select(c => NomeDe(c).Replace('\n', ' ')).ToArray();
            internal CheckBox Caixa(int linha) => Todos<CheckBox>(Linhas(Lista)[linha]).Single();
            internal void Selecionar(DataGrid tabela, int linha) { tabela.SelectedIndex = linha; Atualizar(); }
            internal void ClicarNoCabecalho(string titulo) =>
                Clicar(Todos<DataGridColumnHeader>(Lista).Single(c => NomeDe(c).Replace('\n', ' ') == titulo));

            internal UIElement Foco => (UIElement)Keyboard.FocusedElement;
            internal void Focar(UIElement controle) { Keyboard.Focus(controle); Atualizar(); Assert.Same(controle, Foco); }
            internal void Tab(FocusNavigationDirection sentido) { Foco.MoveFocus(new TraversalRequest(sentido)); Atualizar(); }
            internal Rect Area(FrameworkElement de) => de.TransformToAncestor(Raiz).TransformBounds(new Rect(de.RenderSize));
        }

        [Fact]
        public void AoAbrirAnalisarDizOQueFalta() => EmSta(() =>
        {
            using (var janela = new Janela(aberta: false))
            {
                Assert.False(janela.Botao("Analisar").IsEnabled);
                Assert.Contains("Escolha o nível de cima.", janela.Texto);
                janela.Chamar("MostrarNiveis", Niveis, Analisado, (int?)Acima, (int?)Abaixo);
                Assert.False(janela.Botao("Analisar").IsEnabled);
                Assert.Contains(SemPrumadasNemSaida, janela.Texto);
                janela.Chamar("MostrarPrumadas", new object[] { new[] { Prumada("Ventilação 7", RedeDaPrumada.Ventilacao) } });
                Assert.False(janela.Botao("Analisar").IsEnabled); // a ventilação não tem rota
                janela.Chamar("MostrarPrumadas", new object[] { Prumadas });
                Assert.True(janela.Botao("Analisar").IsEnabled); // sem leitura, quem lê e avisa é a sessão
            }
        });

        [Fact]
        public void SemNivelDeCimaAnalisarFicaDesligado() => NaJanela(janela =>
        {
            janela.Escolher("Nível analisado", "Cobertura");
            Assert.Empty(janela.Opcoes("De cima"));
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.False(janela.Botao("Meu ponto").IsEnabled);
            Assert.False(janela.Botao("Ler alturas").IsEnabled);
            Assert.Contains("Não há nível acima de Cobertura. Escolha outro nível analisado, ou crie o nível do teto no Revit, feche a " +
                "janela e abra a ferramenta de novo.", janela.Texto);
            Assert.Null(janela.Escolhas);

            janela.Escolher("Nível analisado", "Pavimento 3");
            Assert.True(janela.Botao("Analisar").IsEnabled);
        });

        [Fact]
        public void NivelDeCimaQueSaiuDaListaDesligaAnalisarAteAEscolha() => NaJanela(janela =>
        {
            janela.Chamar("MostrarNiveis", Niveis, Analisado, (int?)999, (int?)Abaixo); // apagado, ou já não fica acima
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.Contains("Escolha o nível de cima.", janela.Texto);

            janela.Escolher("De cima", "Pavimento 3");
            Assert.True(janela.Botao("Analisar").IsEnabled);
        });

        [Fact]
        public void SemNivelAnalisadoAnalisarFicaDesligado() => NaJanela(janela =>
        {
            janela.Chamar("MostrarNiveis", Niveis, 999, (int?)Acima, null); // um nível que a lista não tem
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.False(janela.Botao("Meu ponto").IsEnabled);
            Assert.Contains("Escolha o nível analisado.", janela.Texto);
            Assert.Null(janela.Escolhas);
        });

        [Fact]
        public void NivelDeBaixoQueSaiuDaListaDesligaAnalisarAteAEscolha() => NaJanela(janela =>
        {
            janela.Chamar("MostrarNiveis", Niveis, Analisado, (int?)Acima, (int?)999); // apagado, ou já não fica abaixo
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.False(janela.Botao("Meu ponto").IsEnabled);
            Assert.False(janela.Botao("Ler alturas").IsEnabled);
            Assert.Contains("Escolha o nível de baixo, ou Nenhum.", janela.Texto);
            Assert.Null(janela.Escolhas);

            janela.Escolher("De baixo", "Nenhum");
            Assert.True(janela.Botao("Analisar").IsEnabled);
            Assert.Null(janela.Escolha<int?>("Abaixo"));
        });

        [Fact]
        public void SemPeDireitoAnalisarFicaDesligado() => NaJanela(janela =>
        {
            janela.Chamar("MostrarAlturas", Alturas(comForro: false), null);
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.False(janela.Botao("Meu ponto").IsEnabled);
            Assert.Contains("Informe o pé-direito do pavimento analisado.", janela.Texto);
            janela.Digitar("Pé-direito do pavimento analisado (m)", "2,60");
            Assert.True(janela.Botao("Analisar").IsEnabled);
            Assert.True(janela.Botao("Meu ponto").IsEnabled);
            Assert.DoesNotContain("Informe", janela.Texto);
        });

        [Fact]
        public void SemAlturaAteALajeAnalisarFicaDesligado() => NaJanela(janela =>
        {
            janela.Chamar("MostrarAlturas", Alturas(comLaje: false), null);
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.Contains("Informe a altura até a laje do pavimento analisado.", janela.Texto);
            janela.Digitar("Altura até a laje do pavimento analisado (m)", "3");
            Assert.True(janela.Botao("Analisar").IsEnabled);
        });

        [Fact]
        public void OPavimentoDeBaixoSoContaComDestino() => NaJanela(janela =>
        {
            janela.Chamar("MostrarAlturas", Alturas(), Alturas(comForro: false));
            Assert.True(janela.Botao("Analisar").IsEnabled);
            Assert.DoesNotContain("pavimento de baixo", janela.Texto);
            janela.Digitar("Pé-direito do pavimento de baixo (m)", "abc"); // escondido, não trava nada
            Assert.NotNull(janela.Escolhas);
            janela.Digitar("Pé-direito do pavimento de baixo (m)", "2,40");
            Assert.Null(PeDireitoMm(janela.Escolha<AlturasInformadas>("AlturasDoAbaixo")));

            janela.Digitar("Pé-direito do pavimento de baixo (m)", "");
            janela.Chamar("MostrarAreas", 0, 0, 1, 0);
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.Contains("Informe o pé-direito do pavimento de baixo.", janela.Texto);
            janela.Digitar("Pé-direito do pavimento de baixo (m)", "2,40");
            Assert.True(janela.Botao("Analisar").IsEnabled);
            Assert.Equal(2400, PeDireitoMm(janela.Escolha<AlturasInformadas>("AlturasDoAbaixo")));
        });

        private static double? PeDireitoMm(AlturasInformadas alturas) => (double?)Janela.Ler(alturas, "PeDireitoMm");

        [Fact]
        public void AsAlturasLidasTrocamDeLugarComOBotaoDeLer() => NaJanela(janela =>
        {
            Assert.Contains("Alturas ainda não lidas", janela.Texto);
            janela.Clicar("Ler alturas");
            Assert.Equal(new[] { "LerAlturas" }, janela.Pedidos);
            janela.Chamar("MostrarAlturas", Alturas(), null);
            Assert.DoesNotContain("Alturas ainda não lidas", janela.Texto);
            Assert.False(janela.Botao("Ler alturas").IsVisible);
            Assert.Contains("Entreforro\n0,45 m (lido)\nPé-direito\n2,50 m (lido)\nAltura sob viga\nnão lido\n" +
                "Altura livre até a laje\n3,00 m (lido)", janela.Texto);
            AlturasDoPavimento comAviso = Alturas(comPiso: false);
            Assert.DoesNotContain(Assert.Single(comAviso.Avisos), janela.Texto);
            janela.Chamar("MostrarAlturas", comAviso, null);
            Assert.Contains(comAviso.Avisos[0], janela.Texto);
        });

        [Theory]
        [InlineData("Nível analisado", "Pavimento 3")]
        [InlineData("De cima", "Cobertura")]
        [InlineData("De baixo", "Nenhum")]
        [InlineData("Estrutura", "ARQ e EST")]
        public void TrocarNivelOuPapelApagaAsAlturas(string lista, string opcao) => NaJanela(janela =>
        {
            janela.Chamar("MostrarAlturas", Alturas(comForro: false), null);
            janela.Escolher(lista, opcao);
            Assert.Contains("Alturas ainda não lidas", janela.Texto);
            Assert.True(janela.Botao("Analisar").IsEnabled); // a falta era da outra leitura
        });

        [Fact]
        public void CadaNivelSoOfereceOsDoSeuLado() => NaJanela(janela =>
        {
            (int, int, int?) Escolhidos() =>
                (janela.Escolha<int>("Analisado"), janela.Escolha<int>("Acima"), janela.Escolha<int?>("Abaixo"));
            Assert.Equal(new[] { "Pavimento 3", "Cobertura" }, janela.Opcoes("De cima"));
            Assert.Equal(new[] { "Nenhum", "Pavimento 1" }, janela.Opcoes("De baixo"));
            Assert.Equal((Analisado, Acima, Abaixo), Escolhidos());
            janela.Escolher("De baixo", "Nenhum");
            Assert.Null(janela.Escolha<int?>("Abaixo"));

            janela.Escolher("Nível analisado", "Pavimento 3");
            Assert.Equal(new[] { "Cobertura" }, janela.Opcoes("De cima"));
            Assert.Equal((Acima, 40, Analisado), Escolhidos());
        });

        private const string EsgotoSaiEm = "Esgoto sai em", NaoInformado = "Não informado";
        private const string SaidaPerdida = "Escolha de novo onde o esgoto sai.";
        private const string Planejar = "Planejar transições do pavimento", UsarSugestao = "Usar sugestão do pavimento";

        private static readonly (int Id, string Nome, double NivelMm)[] Torre = { (1, "Subsolo", -3000), (2, "Térreo", 0),
            (3, "Tipo 1", 3000), (4, "Tipo 2", 6000), (5, "Tipo 3", 9000), (6, "Cobertura", 12000) };
        // O piso do subsolo só está na estrutura.
        private static Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> PavimentosDaTorre(
            string estrutura = "e") => papeis =>
                papeis.TryGetValue(estrutura, out PapelDaFonte papel) && papel != PapelDaFonte.Ignorar ? new[] { 1, 2, 3, 4, 5 }
                    : new[] { 2, 3, 4, 5 };

        /// <summary>Com o Tipo 3 analisado e o Tipo 2 em De baixo.</summary>
        private static void NaTorre(Action<Janela> ensaio) => NaJanela(janela =>
        {
            janela.Chamar("MostrarNiveis", Torre, 5, (int?)6, (int?)4);
            janela.Chamar("MostrarPavimentos", PavimentosDaTorre());
            ensaio(janela);
        });

        [Fact]
        public void SaidaComecaNaoInformada()
        {
            EmSta(() =>
            {
                using (var janela = new Janela(aberta: false)) Assert.Equal(NaoInformado, SaidaEm(janela));
            });
            NaTorre(janela =>
            {
                Assert.Equal(NaoInformado, SaidaEm(janela));
                Assert.Null(janela.Escolha<SaidaDoEsgoto>("Saida"));
                Assert.Empty(janela.Escolha<IReadOnlyList<int>>("Conferidos"));
                Assert.DoesNotContain(SaidaPerdida, janela.Texto);
            });
        }

        private static string SaidaEm(Janela janela) => $"{janela.Controle<ComboBox>(EsgotoSaiEm).SelectedItem}";

        private const string SemPrumadasNemSaida =
            "Escolha as prumadas ou, para achar um lugar por aparelho, informe onde o esgoto sai.";

        private static void PorAparelho(Janela janela)
        {
            janela.Chamar("MostrarPrumadas", new object[] { Array.Empty<PrumadaDeEntrada>() });
            janela.Escolher(EsgotoSaiEm, "teto: Subsolo");
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void OsQuatroModos(bool prumada, bool saida) => NaTorre(janela =>
        {
            if (!prumada) janela.Chamar("MostrarPrumadas", new object[] { Array.Empty<PrumadaDeEntrada>() });
            if (saida) janela.Escolher(EsgotoSaiEm, "teto: Subsolo");
            Assert.Equal(saida || prumada, janela.Botao("Analisar").IsEnabled);
            Assert.Equal(saida || prumada, janela.Botao("Meu ponto").IsEnabled);
            Assert.Equal(saida && !prumada, janela.Botao("Clicar aparelho").IsVisible);
            Assert.Equal(saida, janela.Escolha<SaidaDoEsgoto>("Saida") != null);
            Assert.Equal(!saida && !prumada, janela.Texto.Contains(SemPrumadasNemSaida));
        });

        [Fact]
        public void GrupoSoApareceNoModo() => NaTorre(janela =>
        {
            PorAparelho(janela);
            Assert.Contains("Tubos por shaft", janela.Texto);
            janela.Chamar("MostrarPrumadas", new object[] { Prumadas });
            Assert.DoesNotContain("Tubos por shaft", janela.Texto);
            janela.Chamar("MostrarPrumadas", new object[] { Array.Empty<PrumadaDeEntrada>() });
            Assert.Contains("Tubos por shaft", janela.Texto);
            janela.Escolher(EsgotoSaiEm, NaoInformado);
            Assert.DoesNotContain("Tubos por shaft", janela.Texto);
        });

        [Fact]
        public void PlanejarEOptativoEInvalidaAAnaliseEATransicaoPendente() => NaTorre(janela =>
        {
            bool Ativo() => (bool)Janela.Ler(janela.Alvo, "PlanejarTransicoes");
            var caixa = janela.Controle<CheckBox>(Planejar);
            Assert.False(caixa.IsVisible);
            PorAparelho(janela);
            Assert.True(caixa.IsVisible);
            Assert.False(Ativo());
            Assert.Contains("leva mais tempo", AutomationProperties.GetHelpText(caixa));
            Assert.Contains("onde faltar a leitura do forro", janela.Texto);
            var linha = DoTipo(1, 3);
            janela.Mostrar(Resultado(new[] { linha }));
            janela.Selecionar(janela.Lista, 0);
            janela.Clicar(Levar);
            janela.Clicar(caixa);
            Assert.True(Ativo());
            Assert.Equal(FaseDaAnalise.Desatualizada, janela.Estado.Fase);
            Assert.False(janela.Botao(Levar).IsEnabled);
            Assert.Null(Janela.Ler(janela.Alvo, "LugarParaTransicao"));
            Assert.Null(janela.GrupoParaTransicao);
            janela.Chamar("MostrarPrumadas", new object[] { Prumadas });
            Assert.False(Ativo());
            Assert.False(caixa.IsVisible);
        });

        [Fact]
        public void BuscaSoApareceParaQuemFicouSemSaidaENaoAceitaAnaliseDesatualizada() => NaTorre(janela =>
        {
            PorAparelho(janela);
            const string nome = "Buscar alternativas";
            var botao = janela.Botao(nome);
            Assert.False(botao.IsVisible);
            janela.Clicar(janela.Controle<CheckBox>(Planejar));
            janela.Mostrar(JanelaDeRefinamentoDeShaftsTests.Propostas().Original);
            Assert.False(botao.IsVisible);
            janela.Mostrar(JanelaDeRefinamentoDeShaftsTests.PlanoComBloqueio());
            Assert.True(botao.IsVisible && botao.IsEnabled);
            Assert.All(new[] { "primeira laje", "sem desvio", "aviso" }, t => Assert.Contains(t, AutomationProperties.GetHelpText(botao)));
            Assert.True(janela.Botao("Refinar soluções").IsEnabled);
            janela.Clicar(nome);
            Assert.Equal("BuscarAlternativas", janela.Pedidos.Last());
            janela.Clicar(janela.Controle<CheckBox>(Planejar));
            Assert.False(botao.IsEnabled);
        });

        [Fact]
        public void RefinarSoFicaDisponivelComPlanoValidoEAListaSobreviveAoCancelamento() => NaTorre(janela =>
        {
            PorAparelho(janela);
            const string nome = "Refinar soluções";
            var botao = janela.Botao(nome);
            Assert.False(botao.IsVisible);
            janela.Clicar(janela.Controle<CheckBox>(Planejar));
            var estudo = JanelaDeRefinamentoDeShaftsTests.Propostas();
            janela.Mostrar(estudo.Original);
            Assert.True(botao.IsVisible && botao.IsEnabled);
            janela.Clicar(nome);
            Assert.Equal("Refinar", janela.Pedidos.Last());
            janela.Selecionar(janela.Lista, 0);
            Assert.True(janela.Estado.IniciarRefinamento());
            janela.Chamar("MostrarEstado");
            Assert.False(botao.IsEnabled);
            Assert.True(janela.Estado.Cancelar());
            janela.Estado.Terminar(false);
            janela.Chamar("MostrarEstado");
            Assert.True(botao.IsEnabled);
            Assert.Same(estudo.Original.Locais[0], janela.Selecionados.Last());
            janela.Mostrar(estudo.Aplicar(estudo.Alteracoes));
            Assert.True(botao.IsEnabled);
            janela.Clicar(janela.Controle<CheckBox>(Planejar));
            Assert.False(botao.IsEnabled);
        });

        [Fact]
        public void OQueValeParaOPavimentoFicaAcimaDaLista() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var plano = JanelaDeRefinamentoDeShaftsTests.Propostas().Original;
            Assert.NotEmpty(plano.Quadro.DeTodos);
            Assert.NotEmpty(plano.Quadro.SemLeitura); // nenhuma viga no teto do andar do desvio
            StackPanel Alto() => Janela.Todos<StackPanel>(janela.Raiz).Single(p => AutomationProperties.GetAutomationId(p) == "AltoDaLista");
            Assert.False(Alto().IsVisible);
            janela.Mostrar(plano);
            Assert.True(Alto().IsVisible);
            var textos = Alto().Children.Cast<TextBlock>().ToList();
            // O que impede a conferência vem primeiro e com mais peso, sem depender da cor. Depois, a conta e o que vale para todos.
            Assert.Equal(plano.Quadro.SemLeitura, textos[0].Text);
            Assert.Equal(plano.Quadro.Resumo, string.Concat(textos[1].Inlines.Cast<Run>().Select(r => r.Text)));
            Assert.Equal(plano.Quadro.Resumo, AutomationProperties.GetName(textos[1]));
            Assert.Equal(plano.Quadro.DeTodos, textos.Skip(2).Select(t => t.Text));
            Assert.All(textos.Take(2), t => Assert.Equal(FontWeights.SemiBold, t.FontWeight));
            Assert.All(textos.Skip(2), t => Assert.Equal(FontWeights.Normal, t.FontWeight));
            Rect ultimo = janela.Area(textos.Last()),
                lista = janela.Area((FrameworkElement)janela.Alvo.GetType().GetField("_painelDaLista", Membros).GetValue(janela.Alvo));
            Assert.InRange(lista.Top - ultimo.Bottom, 0, 20); // encostado na lista, sem sobra
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            Assert.False(Alto().IsVisible);
        });

        [Fact]
        public void ClassificacaoAcompanhaASelecaoESeLimpaAoRetomarOPlanoInicial() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var estudo = JanelaDeRefinamentoDeShaftsTests.Propostas();
            var aplicado = estudo.Aplicar(estudo.Alteracoes);
            var classe = Assert.Single(estudo.Classificacoes(aplicado));
            janela.Mostrar(estudo.Original);
            var cabecalhos = janela.Cabecalhos;
            var motivo = janela.Celulas(janela.Lista)[0].Last();

            janela.Mostrar(aplicado);
            Assert.Equal(cabecalhos, janela.Cabecalhos);
            // A classe, o que a decidiu e o desvio. O que fazer e o motivo da parada ficam no detalhe.
            var linhas = janela.Celulas(janela.Lista)[0].Last().Split('\n');
            Assert.Equal(3, linhas.Length);
            Assert.Equal(classe.Titulo, linhas[0]);
            Assert.StartsWith(Regex.Replace(linhas[1], " E mais [0-9]+[.]$", ""), classe.Motivo);
            Assert.Matches(@"^Desvio de \d+,\d\d m em Andar 6000$", linhas[2]);
            Assert.Contains(classe.Rotulo, UIElementAutomationPeer.CreatePeerForElement(janela.Lista)
                .GetChildren().OfType<DataGridItemAutomationPeer>().First().GetName());
            janela.Selecionar(janela.Lista, 0);
            string titulo = $"{classe.Titulo} · {classe.Nome}";
            Assert.Contains(titulo, janela.Texto);
            Assert.Contains(classe.Motivo, janela.Texto);
            Assert.All(TextoDaDescida.Detalhes(aplicado.Locais[0].Descida, aplicado.Locais[0].Local), d => Assert.Contains(d, janela.Texto));
            Assert.Equal(classe.Detalhes,
                ((TextBlock)janela.Controle<Expander>("Detalhes técnicos de " + classe.Nome).Content).Text);
            janela.Mostrar(estudo.Original);
            Assert.Equal(motivo, janela.Celulas(janela.Lista)[0].Last());
            Assert.DoesNotContain(titulo, janela.Texto);
        });

        [Fact]
        public void AlturaVaziaNaoImpedeOTipo() => NaTorre(janela =>
        {
            PorAparelho(janela);
            janela.Chamar("MostrarAlturas", Alturas(comLaje: false), null);
            Assert.True(janela.Botao("Analisar").IsEnabled);
            janela.Chamar("MostrarPrumadas", new object[] { Prumadas });
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.Contains("Informe a altura até a laje", janela.Texto);
        });

        [Fact]
        public void ClicadoDeOutroNivelNaoConta() => NaTorre(janela =>
        {
            PorAparelho(janela);
            Assert.False(janela.Botao("Limpar: Aparelhos").IsEnabled);
            janela.Escolher("Aparelhos", "Lavabo");
            janela.Clicar("Clicar aparelho");
            Assert.Equal(TipoDeAparelho.Lavabo, janela.Escolha<TipoDeAparelho>("TipoDoAparelho"));
            janela.Chamar("MostrarAparelhos", new[] { 5, 4, 4 });
            Assert.Contains("Clicados: 1", janela.Texto);
            janela.Escolher("Nível analisado", "Tipo 2");
            Assert.Contains("Clicados: 2", janela.Texto);
            janela.Clicar("Limpar: Aparelhos");
            Assert.Equal(new[] { "ClicarAparelho", "LimparAparelhos" }, janela.Pedidos);
            const string resumo = "Lidos: 1 pia. Clicados: nenhum. Sem lugar: 0.";
            janela.Mostrar(new ResultadoDaAnalise(new LocalAnalisado[0], new LocalAnalisado[0], new string[0], new string[0],
                Alturas(), null, resumo));
            Assert.Contains(resumo, janela.Texto);
        });

        [Fact]
        public void TubosPorShaftVaoNoPedido() => NaTorre(janela =>
        {
            PorAparelho(janela);
            Assert.Equal(new[] { "Chuveiro", "Pia", "Serviço", "Lavabo" }, janela.Opcoes("Aparelhos"));
            Assert.Equal(new[] { "1", "2", "3", "4" }, janela.Opcoes("Esgoto"));
            Assert.Equal(new[] { "0", "1", "2", "3", "4" }, janela.Opcoes("Pluvial"));
            Assert.Equal(1, janela.Escolha<int>("TubosDeEsgoto"));
            Assert.Equal(1, janela.Escolha<int>("TubosDePluvial"));
            janela.Escolher("Esgoto", "2");
            janela.Escolher("Pluvial", "0");
            janela.Digitar("Largura (m)", "0,55");
            Assert.Equal(2, janela.Escolha<int>("TubosDeEsgoto"));
            Assert.Equal(0, janela.Escolha<int>("TubosDePluvial"));
            Assert.Equal(550, janela.Escolha<double?>("LarguraDigitadaMm"));
            Assert.Null(janela.Escolha<double?>("ProfundidadeDigitadaMm"));
        });

        [Fact]
        public void TabNosAparelhosSegueAOrdemDaTela() => NaTorre(janela =>
        {
            PorAparelho(janela);
            janela.Chamar("MostrarAparelhos", new[] { 5 });
            janela.Focar(janela.Controle<ComboBox>(EsgotoSaiEm));
            foreach (string nome in new[] { "Aparelhos", "Clicar aparelho", "Limpar: Aparelhos", "Esgoto", "Pluvial",
                Planejar, "Arquitetura" })
            {
                janela.Tab(FocusNavigationDirection.Next);
                Assert.Equal(nome, Janela.NomeDe(janela.Foco));
            }
        });

        [Fact]
        public void SaidaAcompanhaONivelEOPapel() => NaTorre(janela =>
        {
            void Conferir(string escolhida, params string[] saidas)
            {
                Assert.Equal(saidas.Prepend(NaoInformado), janela.Opcoes(EsgotoSaiEm));
                Assert.Equal(escolhida, SaidaEm(janela));
            }
            Conferir(NaoInformado, "teto: Tipo 2", "teto: Tipo 1", "teto: Térreo", "teto: Subsolo", "solo, sob Subsolo");

            janela.Escolher(EsgotoSaiEm, "teto: Térreo");
            janela.Escolher("De baixo", "Tipo 1");
            Conferir("teto: Térreo", "teto: Tipo 1", "teto: Térreo", "teto: Subsolo", "solo, sob Subsolo");
            janela.Escolher("Estrutura", "Ignorar"); // o subsolo deixa de ser pavimento
            Conferir("teto: Térreo", "teto: Tipo 1", "teto: Térreo", "solo, sob Térreo");
            Assert.DoesNotContain(SaidaPerdida, janela.Texto);

            janela.Escolher("Estrutura", "EST");
            janela.Escolher(EsgotoSaiEm, "teto: Subsolo");
            janela.Escolher("Estrutura", "Ignorar");
            Conferir(NaoInformado, "teto: Tipo 1", "teto: Térreo", "solo, sob Térreo");
            Assert.Null(janela.Escolha<SaidaDoEsgoto>("Saida"));
            Assert.Contains(SaidaPerdida, janela.Texto);
            janela.Escolher("De baixo", "Tipo 2");
            Assert.Contains(SaidaPerdida, janela.Texto); // até o usuário escolher
            janela.Escolher(EsgotoSaiEm, "teto: Tipo 2");
            Assert.DoesNotContain(SaidaPerdida, janela.Texto);

            janela.Escolher("De baixo", "Nenhum");
            Conferir(NaoInformado, "solo, sob Tipo 3");
            Assert.Contains(SaidaPerdida, janela.Texto);
            janela.Escolher(EsgotoSaiEm, "solo, sob Tipo 3");
            janela.Escolher("Nível analisado", "Tipo 2");
            Conferir(NaoInformado, "teto: Tipo 1", "teto: Térreo", "solo, sob Térreo");
            Assert.Contains(SaidaPerdida, janela.Texto);
        });

        /// <summary>Quem quer ficar sem a saída não tem o que trocar na lista. Ao analisar, ele já leu a nota.</summary>
        [Fact]
        public void ANotaDaSaidaPerdidaSomeAoAnalisar() => NaTorre(janela =>
        {
            void Perder()
            {
                janela.Escolher(EsgotoSaiEm, "teto: Térreo");
                janela.Escolher("De baixo", "Nenhum");
                janela.Escolher("De baixo", "Tipo 2");
                Assert.Equal(NaoInformado, SaidaEm(janela));
                Assert.Contains(SaidaPerdida, janela.Texto);
            }
            Perder();
            janela.Clicar("Selecionar tubos: Prumadas");
            Assert.Contains(SaidaPerdida, janela.Texto);
            janela.Clicar("Analisar");
            Assert.Equal(new[] { "SelecionarPrumadas", "Analisar" }, janela.Pedidos);
            Assert.DoesNotContain(SaidaPerdida, janela.Texto);
            Perder(); // perdida outra vez, ela volta
        });

        [Fact]
        public void SaidaDeMesmoNomeContinuaNoNivelDela() => NaJanela(janela =>
        {
            Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> todos = _ => new[] { 1, 2, 3, 4 };
            janela.Chamar("MostrarNiveis", new[] { (1, "Térreo", 0d), (2, "Cobertura", 3000d), (3, "Cobertura", 6000d),
                (4, "Tipo", 9000d), (5, "Ático", 12000d) }, 4, (int?)5, (int?)3);
            janela.Chamar("MostrarPavimentos", todos);
            Assert.Equal(new[] { NaoInformado, "teto: Cobertura", "teto: Cobertura", "teto: Térreo", "solo, sob Térreo" },
                janela.Opcoes(EsgotoSaiEm));

            janela.Controle<ComboBox>(EsgotoSaiEm).SelectedIndex = 2; // a de baixo
            janela.Escolher("Arquitetura", "ARQ e EST");
            Assert.Equal(3000, janela.Escolha<SaidaDoEsgoto>("Saida").NivelMm);
            Assert.Equal(new[] { 3 }, janela.Escolha<IReadOnlyList<int>>("Conferidos"));
            janela.Escolher(EsgotoSaiEm, "solo, sob Térreo");
            Assert.Equal(new[] { 3, 2, 1 }, janela.Escolha<IReadOnlyList<int>>("Conferidos"));
        });

        /// <summary>Religado, o vínculo tem outro id, e os pisos dele chegam depois da lista de fontes.</summary>
        [Fact]
        public void VinculoReligadoMantemASaida() => NaTorre(janela =>
        {
            janela.Escolher(EsgotoSaiEm, "teto: Subsolo");
            janela.Chamar("MostrarFontes", new object[] { new[] { Fontes[0], ("religada", "Estrutura", PapelDaFonte.Est) } });
            janela.Chamar("MostrarPavimentos", PavimentosDaTorre("religada"));
            Assert.Equal("teto: Subsolo", SaidaEm(janela));
            Assert.DoesNotContain(SaidaPerdida, janela.Texto);
        });

        /// <summary>Com eles, a sessão sabe o que ler: os que a prumada atravessa e o que só tem o esgoto no teto.</summary>
        [Theory]
        [InlineData("teto: Tipo 2", "", 4)]
        [InlineData("teto: Térreo", "4 3", 2)]
        [InlineData("solo, sob Subsolo", "4 3 2 1", null)]
        public void SaidaDizOsNiveisDoCaminho(string saida, string conferidos, int? daSaida) => NaTorre(janela =>
        {
            janela.Escolher(EsgotoSaiEm, saida);
            Assert.Equal(conferidos, string.Join(" ", janela.Escolha<IReadOnlyList<int>>("Conferidos")));
            Assert.Equal(daSaida, janela.Escolha<int?>("PavimentoDaSaida"));
        });

        /// <summary>De dois níveis na mesma cota, o caminho leva o que está em De baixo: é o par que a análise pede.</summary>
        [Fact]
        public void NaMesmaCotaOCaminhoLevaOEscolhidoEmDeBaixo() => NaJanela(janela =>
        {
            Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> umDeles = _ => new[] { 1, 3 };
            janela.Chamar("MostrarNiveis", new[] { (1, "Térreo", 0d), (2, "Térreo, estrutura", 0d), (3, "Tipo", 3000d),
                (4, "Ático", 6000d) }, 3, (int?)4, (int?)2);
            janela.Chamar("MostrarPavimentos", umDeles);
            janela.Escolher(EsgotoSaiEm, "solo, sob Térreo, estrutura");
            Assert.Equal(new[] { 2 }, janela.Escolha<IReadOnlyList<int>>("Conferidos"));
            janela.Escolher(EsgotoSaiEm, "teto: Térreo, estrutura");
            Assert.Equal(2, janela.Escolha<int?>("PavimentoDaSaida"));
        });

        [Fact]
        public void PavimentoPuladoNaoAnalisa() => NaTorre(janela =>
        {
            janela.Escolher("De baixo", "Tipo 1");
            Assert.True(janela.Botao("Analisar").IsEnabled); // sem a saída, como antes dela
            janela.Escolher(EsgotoSaiEm, "teto: Térreo");
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.False(janela.Botao("Meu ponto").IsEnabled);
            Assert.Contains("Há pavimento entre Tipo 3 e Tipo 1: Tipo 2. Escolha-o em De baixo.", janela.Texto);
            janela.Escolher(EsgotoSaiEm, NaoInformado);
            Assert.True(janela.Botao("Analisar").IsEnabled);

            janela.Escolher("De baixo", "Nenhum");
            Assert.True(janela.Botao("Analisar").IsEnabled);
            janela.Escolher(EsgotoSaiEm, "solo, sob Tipo 3");
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.Contains("Há pavimento abaixo de Tipo 3: Tipo 2, Tipo 1, Térreo, Subsolo. Escolha o de cima em De baixo.",
                janela.Texto);
        });

        [Fact]
        public void TrocarASaidaDesatualiza() => NaTorre(janela =>
        {
            janela.Chamar("MostrarAlturas", Alturas(), null);
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            janela.Clicar(janela.Caixa(0));
            Assert.True(janela.Inserir.IsEnabled);
            janela.Escolher(EsgotoSaiEm, "teto: Térreo");
            Assert.Equal(FaseDaAnalise.Desatualizada, janela.Estado.Fase);
            Assert.False(janela.Inserir.IsEnabled);
            Assert.DoesNotContain("Alturas ainda não lidas", janela.Texto); // as dos dois pavimentos continuam as mesmas

            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            janela.Chamar("MostrarPavimentos", PavimentosDaTorre()); // o que a sessão mostra não é escolha do usuário
            Assert.Equal(FaseDaAnalise.ComResultado, janela.Estado.Fase);
        });

        [Fact]
        public void RedeDoPontoOfereceOPluvial() => NaJanela(janela => Assert.Equal(
            new[] { "Esgoto", "Gordura", "Serviço", "Ventilação", "Pluvial" }, janela.Opcoes("Rede do ponto")));

        [Fact]
        public void OPapelEscolhidoResisteAMostrarFontesDeNovo() => NaJanela(janela =>
        {
            Assert.Contains("Duas revisões da mesma disciplina: deixe uma em Ignorar.", janela.Texto);
            janela.Escolher("Estrutura", "Ignorar");
            janela.Chamar("MostrarFontes", new object[] { new[]
                { ("a", "Arquitetura", PapelDaFonte.ArqEEst), ("e", "Estrutura (descarregado)", PapelDaFonte.Est) } });
            var papeis = janela.Escolha<IReadOnlyDictionary<string, PapelDaFonte>>("Papeis");
            Assert.Equal(PapelDaFonte.Ignorar, papeis["e"]);
            Assert.Equal(PapelDaFonte.ArqEEst, papeis["a"]); // sem correção, vale a sugestão nova
            Assert.Equal("Ignorar", janela.Controle<ComboBox>("Estrutura (descarregado)").SelectedItem.ToString());
        });

        [Fact]
        public void CampoVazioValeOPadraoEscritoAoLado() => NaJanela(janela =>
        {
            Assert.Contains("Sugerido: 0,21 × 0,21 m", janela.Texto);
            Assert.Contains("Vazio: a mínima de cada DN. Abaixo da mínima do DN, vale a mínima.", janela.Texto);
            Assert.Contains("Vazio: 80 mm", janela.Texto);
            var dimensoes = janela.Escolha<DimensoesDoShaft>("Dimensoes");
            Assert.Equal((210.0, 210.0), (dimensoes.LarguraMm, dimensoes.ProfundidadeMm));
            Assert.Equal(80, janela.Escolha<double>("DescidaDaCurvaMm"));
            Assert.Null(janela.Escolha<double?>("DeclividadePercentual"));
            Assert.Equal(RedeDaPrumada.Esgoto, janela.Escolha<RedeDaPrumada>("RedeDoPonto"));
            Assert.Equal(100, janela.Escolha<double>("DnDoPontoMm"));

            janela.Digitar("Largura (m)", "0,6"); // a profundidade continua a sugerida
            dimensoes = janela.Escolha<DimensoesDoShaft>("Dimensoes");
            Assert.Equal((600.0, 210.0), (dimensoes.LarguraMm, dimensoes.ProfundidadeMm));
            janela.Digitar("Largura (m)", "");
            janela.Digitar("Profundidade (m)", "0,3"); // e a largura volta à sugerida
            dimensoes = janela.Escolha<DimensoesDoShaft>("Dimensoes");
            Assert.Equal((210.0, 300.0), (dimensoes.LarguraMm, dimensoes.ProfundidadeMm));
            janela.Chamar("MostrarPrumadas", new object[] { new PrumadaDeEntrada[0] });
            Assert.DoesNotContain("Sugerido:", janela.Texto);
            Assert.Null(janela.Escolha<DimensoesDoShaft>("Dimensoes"));
        });

        [Fact]
        public void OTamanhoJustoAvisaAntesDeAnalisar() => NaJanela(janela =>
        {
            const string justo = "Shaft justo";
            Assert.DoesNotContain(justo, janela.Texto); // o sugerido tem folga
            janela.Digitar("Profundidade (m)", "0,13");
            Assert.Contains(justo, janela.Texto);
            Assert.Contains("use 0,17 × 0,17 m ou mais.", janela.Texto);
            janela.Chamar("MostrarPrumadas", new object[] { new[] { Prumadas[0], Prumada("Gordura 502", RedeDaPrumada.Gordura) } });
            Assert.Contains("use 0,31 × 0,17 m ou mais.", janela.Texto);
            janela.Digitar("Profundidade (m)", "0,17"); // o tamanho que o texto pede
            Assert.DoesNotContain(justo, janela.Texto);

            janela.Digitar("Largura (m)", "0,3");
            Assert.Contains(justo, janela.Texto);
            janela.Digitar("Profundidade (m)", "0,13"); // o outro campo continua justo
            janela.Digitar("Largura (m)", "0,3 m"); // quem fala é o campo inválido
            Assert.DoesNotContain(justo, janela.Texto);
            janela.Digitar("Largura (m)", "0,3");
            janela.Digitar("Profundidade (m)", "0,13 m");
            Assert.DoesNotContain(justo, janela.Texto);
            janela.Digitar("Profundidade (m)", "0,17");
            janela.Chamar("MostrarPrumadas", new object[] { Prumadas }); // com uma só, sobra folga
            Assert.DoesNotContain(justo, janela.Texto);
            janela.Digitar("Largura (m)", "0,13");
            Assert.Contains(justo, janela.Texto);
            janela.Chamar("MostrarPrumadas", new object[] { new PrumadaDeEntrada[0] });
            Assert.DoesNotContain(justo, janela.Texto);
        });

        [Fact]
        public void OQueSeDigitaChegaNasEscolhas() => NaJanela(janela =>
        {
            janela.Digitar("Pé-direito do pavimento analisado (m)", "2.60");
            janela.Digitar("Altura até a laje do pavimento analisado (m)", "3,05");
            janela.Controle<CheckBox>("Usar em todo o pavimento: Altura até a laje do pavimento analisado").IsChecked = true;
            janela.Digitar("Declividade (%)", "1,5");
            janela.Digitar("Descida da curva (mm)", "0");
            janela.Digitar("DN do ponto (mm)", "75");
            janela.Escolher("Rede do ponto", "Gordura");
            var alturas = janela.Escolha<AlturasInformadas>("AlturasDoAnalisado");
            Assert.Equal(2600, PeDireitoMm(alturas));
            Assert.Equal(3050.0, Janela.Ler(alturas, "AlturaAteALajeMm"));
            Assert.Equal(false, Janela.Ler(alturas, "PeDireitoEmTodoOPavimento"));
            Assert.Equal(true, Janela.Ler(alturas, "LajeEmTodoOPavimento"));
            Assert.Equal(1.5, janela.Escolha<double?>("DeclividadePercentual"));
            Assert.Equal(0, janela.Escolha<double>("DescidaDaCurvaMm"));
            Assert.Equal(RedeDaPrumada.Gordura, janela.Escolha<RedeDaPrumada>("RedeDoPonto"));
            Assert.Equal(75, janela.Escolha<double>("DnDoPontoMm"));
        });

        [Theory]
        [InlineData("DN do ponto (mm)", "0")]
        [InlineData("Pé-direito do pavimento analisado (m)", "260")] // centímetros
        [InlineData("Altura até a laje do pavimento analisado (m)", "três")]
        [InlineData("Largura (m)", "-1")]
        [InlineData("Largura (m)", "1e306")] // em milímetros, passa do maior número
        [InlineData("Profundidade (m)", "0,2 m")]
        [InlineData("Profundidade (m)", "0")]
        [InlineData("Declividade (%)", "1,5%")]
        [InlineData("Descida da curva (mm)", "oitenta")]
        [InlineData("Descida da curva (mm)", "Infinity")]
        public void CampoInvalidoDaEscolhasNulasEDizOQueDigitar(string campo, string texto) => NaJanela(janela =>
        {
            janela.Digitar(campo, texto);
            Assert.Null(janela.Escolhas);
            Assert.False(janela.Botao("Analisar").IsEnabled);
            Assert.False(janela.Botao("Ler alturas").IsEnabled);
            Assert.Contains($"Corrija o campo {campo}.", janela.Texto);
            string ajuda = AutomationProperties.GetHelpText(janela.Controle<TextBox>(campo));
            Assert.StartsWith("Digite", ajuda);
            Assert.Contains(ajuda, janela.Texto); // o mesmo, junto do campo

            janela.Digitar(campo, " ");
            Assert.NotNull(janela.Escolhas);
            Assert.True(janela.Botao("Analisar").IsEnabled);
            Assert.DoesNotContain(ajuda, janela.Texto);
        });

        [Theory]
        [InlineData("Pé-direito do pavimento analisado (m)", "0,30")]
        [InlineData("Altura até a laje do pavimento analisado (m)", "25")]
        public void AlturaForaDaFaixaDizOsLimites(string campo, string texto) => NaJanela(janela =>
        {
            janela.Digitar(campo, texto);
            Assert.Contains("Digite a altura em metros, de 0,50 a 20,00, como 2,60.", janela.Texto);
        });

        [Fact]
        public void CadaGrupoMostraAQuantidadeEOLimparLigaComAlgumaCoisa() => NaJanela(janela =>
        {
            Assert.Contains("Prumadas: 1", janela.Texto);
            Assert.Contains("Esgoto 501", janela.Texto);
            Assert.False(janela.Botao("Limpar: Sem shaft").IsEnabled);
            janela.Chamar("MostrarAreas", 0, 3, 0, 12);
            Assert.Contains("Sem shaft: 0, mais 12 vagas do modelo", janela.Texto);
            Assert.False(janela.Botao("Limpar: Sem shaft").IsEnabled); // a vaga vem do modelo: não há o que limpar
            Assert.Contains("Sem shaft e sem tubo: 3", janela.Texto);
            Assert.Contains("Destino, opcional: 0", janela.Texto);
            janela.Chamar("MostrarAreas", 2, 3, 1, 1);
            Assert.Contains("Sem shaft: 2, mais 1 vaga do modelo", janela.Texto);
            Assert.False(janela.Botao("Limpar pontos (0)").IsEnabled);
            janela.Chamar("MostrarPontos", 2);
            foreach (string botao in new[] { "Selecionar tubos: Prumadas", "Clicar ponto: Prumadas", "Limpar: Prumadas",
                "Escolher: Sem shaft", "Limpar: Sem shaft", "Escolher: Sem shaft e sem tubo", "Limpar: Sem shaft e sem tubo",
                "Escolher: Destino, opcional", "Limpar: Destino, opcional", "Analisar", "Meu ponto", "Limpar pontos (2)" })
                janela.Clicar(botao);
            Assert.Equal(new[] { "SelecionarPrumadas", "AdicionarPonto", "LimparPrumadas", "SelecionarSemShaft", "LimparSemShaft",
                "SelecionarSemTubo", "LimparSemTubo", "SelecionarDestino", "LimparDestino", "Analisar", "MeuPonto", "LimparPontos" },
                janela.Pedidos);
        });

        [Fact]
        public void ALinhaMostraONumeroDeCadaColuna() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[]
                { Viavel("Pilar 1", 12.36, 150.4, 2, 1), Viavel("Pilar 2", 8, 19.97, avisos: new[] { "a", "b" }) }));
            Assert.Equal(new[] { "", "Pilar 1, face norte", "12,4", "2", "1", "15", "" }, janela.Celulas(janela.Lista)[0]);
            Assert.Equal(new[] { "", "Pilar 2, face norte", "8,0", "0", "0", "1,9", "2 avisos" }, janela.Celulas(janela.Lista)[1]);
            Assert.Contains("2 locais na lista.", janela.Texto);
            Assert.Contains("Um local por face. Para outro trecho da mesma parede, use Meu ponto.", janela.Texto);
        });

        [Fact]
        public void ComparaOutroDesvioComORebaixoEVoltaANotaNormalNaProximaAnalise() => NaJanela(janela =>
        {
            var parcial = QueDesce(Viavel("Pilar 1", 0.32, 70), 2);
            var direta = QueDesce(Viavel("Parede 3", 2.11, -7.7), 4);
            janela.Mostrar(Resultado(new[] { parcial, direta }));
            Assert.Contains("Com o forro atual, a prumada para em Intermediário.", janela.Texto);
            Assert.Contains("Parede 3, face norte com rota de 2,11 m e rebaixo de 8 mm.", janela.Texto);
            janela.Mostrar(Resultado(new[] { parcial }));
            Assert.DoesNotContain("Para evitar outro desvio", janela.Texto);
            Assert.Contains("Um local por face.", janela.Texto);
        });

        [Fact]
        public void NaoConferidoApareceEmCadaLinha() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1"), Viavel("Pilar 2", sobraMm: -135.8), Reprovado("Pilar 3") }, null,
                "Nenhuma laje foi lida no teto."));
            Assert.All(janela.Celulas(janela.Lista), celulas => Assert.Contains("não conferido", celulas[6]));
            Assert.Contains("Resultado não conferido", janela.Texto);
            Assert.Contains("Nenhuma laje foi lida no teto.", janela.Texto);
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            Assert.DoesNotContain("não conferido", janela.Texto);
        });

        [Fact]
        public void ReprovadoEJaInseridoNaoPodemSerMarcados() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1"), Reprovado("Pilar 2"), Viavel("Pilar 3", jaInserido: "SH-01"),
                Viavel("Pilar 4", jaInserido: "") }));
            Assert.Equal(new[] { true, false, false, false }, Enumerable.Range(0, 4).Select(i => janela.Caixa(i).IsEnabled));
            for (int i = 0; i < 4; i++)
            {
                janela.Selecionar(janela.Lista, i);
                janela.Tecla(Janela.Linhas(janela.Lista)[i], Key.Space);
            }
            Assert.Equal(new bool?[] { true, false, false, false }, Enumerable.Range(0, 4).Select(i => janela.Caixa(i).IsChecked));
            Assert.Equal("Pilar 1", Assert.Single(janela.Marcados).Local.Apoio);
            Assert.Equal(new[] { "Na frente de Porta 221, a menos de 60 cm.", "já inserido: SH-01", "já inserido" },
                janela.Celulas(janela.Lista).Skip(1).Select(c => c[6]));
        });

        [Fact]
        public void OQuePedeForroMaisBaixoPodeSerMarcado() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1", sobraMm: -135.8) }));
            Assert.Equal(new[] { "-13,6", "forro mais baixo" }, janela.Celulas(janela.Lista)[0].Skip(5));
            janela.Clicar(janela.Caixa(0));
            Assert.Single(janela.Marcados);
            Assert.True(janela.Inserir.IsEnabled);
        });

        [Fact]
        public void InserirLigaComAlgumaMarcaEDizQuantas() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1"), Viavel("Pilar 2") }));
            Assert.False(janela.Inserir.IsEnabled);
            Assert.Equal("Inserir marcados (0)", janela.Inserir.Content);
            janela.Clicar(janela.Caixa(0));
            Assert.Contains("2 locais na lista, 1 marcado.", janela.Texto); // o leitor de tela lê: a marca não muda o foco
            janela.Clicar(janela.Caixa(1));
            Assert.Contains("2 locais na lista, 2 marcados.", janela.Texto);
            Assert.Equal("Inserir marcados (2)", janela.Inserir.Content);
            janela.Clicar(janela.Inserir);
            Assert.Equal(new[] { "Inserir" }, janela.Pedidos);
            janela.Clicar(janela.Caixa(0));
            Assert.Equal("Inserir marcados (1)", janela.Inserir.Content);

            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1"), Viavel("Pilar 2") })); // o resultado novo começa sem marca
            Assert.Empty(janela.Marcados);
            Assert.False(janela.Inserir.IsEnabled);
        });

        [Fact]
        public void MarcadosSaemNaOrdemDaAnalise() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1", 9), Viavel("Pilar 2", 7), Viavel("Pilar 3", 8) }));
            janela.ClicarNoCabecalho("Rota (m)");
            Assert.Equal(new[] { "Pilar 2", "Pilar 3", "Pilar 1" }, janela.NomesNaLista);
            foreach (int linha in new[] { 0, 1, 2 }) janela.Clicar(janela.Caixa(linha));
            Assert.Equal(new[] { "Pilar 1", "Pilar 2", "Pilar 3" }, janela.Marcados.Select(l => l.Local.Apoio));
        });

        [Theory]
        [InlineData("Rota (m)")]
        [InlineData("Vigas")]
        [InlineData("Paredes")]
        [InlineData("Sobra (cm)")]
        public void OSemNumeroFicaNoFimNosDoisSentidos(string coluna) => NaJanela(janela =>
        {
            // Como texto, "10" viria antes de "9".
            janela.Mostrar(Resultado(new[] { Reprovado("Pilar 1"), Viavel("Pilar 2", 10, 100, 10, 10), Viavel("Pilar 3", 9, 90, 9, 9),
                Reprovado("Pilar 4") }));
            janela.ClicarNoCabecalho(coluna);
            Assert.Equal(new[] { "Pilar 3", "Pilar 2", "Pilar 1", "Pilar 4" }, janela.NomesNaLista);
            janela.ClicarNoCabecalho(coluna);
            Assert.Equal(new[] { "Pilar 2", "Pilar 3", "Pilar 1", "Pilar 4" }, janela.NomesNaLista);
        });

        [Fact]
        public void OrdenarPorFazOMesmoQueOCabecalho() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1", 9), Viavel("Pilar 2", 7), Viavel("Pilar 3", 8, avisos: "a") }));
            Assert.Equal(new[] { "Ordem da análise", "Marcado", "Local", "Rota (m)", "Vigas", "Paredes", "Sobra (cm)", "Situação" },
                janela.Opcoes("Ordenar por"));
            janela.Escolher("Ordenar por", "Rota (m)");
            Assert.Equal(new[] { "Pilar 2", "Pilar 3", "Pilar 1" }, janela.NomesNaLista);
            janela.Clicar(janela.Controle<CheckBox>("Decrescente"));
            Assert.Equal(new[] { "Pilar 1", "Pilar 3", "Pilar 2" }, janela.NomesNaLista);
            janela.ClicarNoCabecalho("Situação"); // o que não tem nada a dizer vai para o fim
            Assert.Equal(new[] { "Pilar 3", "Pilar 1", "Pilar 2" }, janela.NomesNaLista);
            Assert.Equal("Situação", janela.Controle<ComboBox>("Ordenar por").SelectedItem.ToString());
            Assert.False(janela.Controle<CheckBox>("Decrescente").IsChecked);
            janela.Escolher("Ordenar por", "Ordem da análise");
            Assert.Equal(new[] { "Pilar 1", "Pilar 2", "Pilar 3" }, janela.NomesNaLista);
            Assert.False(janela.Controle<CheckBox>("Decrescente").IsEnabled);

            janela.Clicar(janela.Caixa(2));
            janela.ClicarNoCabecalho("Marcado");
            Assert.Equal(new[] { "Pilar 3", "Pilar 1", "Pilar 2" }, janela.NomesNaLista);
            Assert.Equal("Marcado", janela.Controle<ComboBox>("Ordenar por").SelectedItem.ToString());
            janela.Escolher("Ordenar por", "Local");
            janela.Clicar(janela.Controle<CheckBox>("Decrescente")); // crescente, seria igual à ordem da análise
            Assert.Equal(new[] { "Pilar 3", "Pilar 2", "Pilar 1" }, janela.NomesNaLista);
        });

        private const string RetoAte = "Reto até";
        private static readonly string[] ColunasDeHoje =
            { "Marcado", "Local", "Rota (m)", "Vigas", "Paredes", "Sobra (cm)", "Situação" };

        /// <summary>O texto de cada valor e de cada dica é de TextoDaDescida, que tem os testes dele.</summary>
        [Fact]
        public void RetoAteSoComDescida() => NaJanela(janela =>
        {
            void SemDescida()
            {
                janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
                Assert.Equal(ColunasDeHoje, janela.Cabecalhos);
                Assert.Equal(7, janela.Celulas(janela.Lista)[0].Length);
                Assert.DoesNotContain(RetoAte, janela.Opcoes("Ordenar por"));
            }
            SemDescida();
            for (int vez = 1; vez <= 2; vez++) // a coluna que saiu volta ao mesmo lugar
            {
                janela.Mostrar(Resultado(new[]
                    { QueDesce("Pilar 1", 3), QueDesce("Pilar 2", 4), QueDesce("Pilar 3", 0), Reprovado("Pilar 4") }));
                Assert.Equal(ColunasDeHoje.Take(6).Concat(new[] { RetoAte, "Situação" }), janela.Cabecalhos);
                Assert.Equal(new[] { "teto: Térreo", "saída: teto Subsolo", "não desce", "" },
                    janela.Celulas(janela.Lista).Select(c => c[6]));
                Assert.Equal(new[] { "porta 30 na frente", "chega reto", "porta 30 na frente", null },
                    Janela.Linhas(janela.Lista).Select(linha => Janela.Todos<DataGridCell>(linha)[6].ToolTip));
                SemDescida();
            }
        });

        /// <summary>A coluna aperta a lista. Sem ela, também depois de ela entrar e sair, as medidas são as de antes.</summary>
        [Fact]
        public void SemRetoAteAsMedidasDaListaSaoAsDeAntes() => NaJanela(janela =>
        {
            void SemDescida()
            {
                janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
                Assert.Equal(30, janela.Lista.Columns[0].MinWidth);
                Assert.Equal(new[] { ("Local", 4.0), ("Situação", 3.0) },
                    janela.Lista.Columns.Where(c => c.Width.IsStar).Select(c => ($"{c.Header}", c.Width.Value)));
                var margem = new Thickness(4, 2, 4, 2);
                Assert.Equal(new[] { margem, margem }, Janela.Todos<TextBlock>(janela.Lista)
                    .Where(t => t.TextWrapping == TextWrapping.Wrap).Select(t => t.Margin)); // os dois da linha
                Assert.Single(Janela.Todos<DataGridColumnHeader>(janela.Lista).Select(titulo => titulo.Padding).Distinct()); // a do WPF
            }
            SemDescida();
            janela.Mostrar(Resultado(new[] { QueDesce("Pilar 1", 4) }));
            SemDescida();
        });

        [Fact]
        public void OrdenarPorRetoAte() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[]
                { QueDesce("Pilar 1", 2), QueDesce("Pilar 2", 4), Reprovado("Pilar 3"), QueDesce("Pilar 4", 3) }));
            Assert.Equal(janela.Cabecalhos.Prepend("Ordem da análise"), janela.Opcoes("Ordenar por"));
            janela.Escolher("Ordenar por", RetoAte); // pelo texto, "teto: Intermediário" viria antes de "teto: Térreo"
            Assert.Equal(new[] { "Pilar 2", "Pilar 4", "Pilar 1", "Pilar 3" }, janela.NomesNaLista);
            janela.ClicarNoCabecalho(RetoAte);
            Assert.Equal(new[] { "Pilar 1", "Pilar 4", "Pilar 2", "Pilar 3" }, janela.NomesNaLista);
            Assert.True(janela.Controle<CheckBox>("Decrescente").IsChecked);
            janela.ClicarNoCabecalho("Situação");
            Assert.Equal("Situação", janela.Controle<ComboBox>("Ordenar por").SelectedItem.ToString());
        });

        [Fact]
        public void AOrdemEscolhidaResisteAOutraAnalise() => NaJanela(janela =>
        {
            void Analisar(params LocalAnalisado[] locais)
            {
                janela.Estado.Iniciar();
                janela.Chamar("MostrarEstado"); // durante o cálculo, a lista fica vazia
                janela.Estado.Terminar(true);
                janela.Chamar("MostrarResultado", Resultado(locais));
            }
            string Ordem() => $"{janela.Controle<ComboBox>("Ordenar por").SelectedItem}";
            LocalAnalisado[] comDescida = { QueDesce("Pilar 1", 1), QueDesce("Pilar 2", 4) };

            Analisar(comDescida);
            janela.Escolher("Ordenar por", RetoAte);
            Analisar(comDescida);
            Assert.Equal((RetoAte, "Pilar 2"), (Ordem(), janela.NomesNaLista[0]));
            janela.Escolher("Ordenar por", "Situação"); // muda de lugar quando a coluna antes dela sai
            Analisar(Viavel("Pilar 1"), Viavel("Pilar 2", jaInserido: "SH-01"));
            Assert.Equal(("Situação", "Pilar 2"), (Ordem(), janela.NomesNaLista[0]));
            Analisar(comDescida);
            Assert.Equal("Situação", Ordem());

            janela.Escolher("Ordenar por", RetoAte);
            Analisar(Viavel("Pilar 1", 9), Viavel("Pilar 2", 7));
            Assert.Equal(("Ordem da análise", "Pilar 1"), (Ordem(), janela.NomesNaLista[0]));
            Assert.False(janela.Controle<CheckBox>("Decrescente").IsEnabled);
        });

        [Fact]
        public void OsDetalhesTrazemADescida() => NaJanela(janela =>
        {
            LocalAnalisado local = QueDesce(Viavel("Pilar 1", avisos: "Confira o forro."), 3,
                new ObstaculoDaDescida(MotivoDaDescida.Bancada, "bancada 31 (ARQ)", null, "Tipo 2"));
            janela.Mostrar(Resultado(new[] { local, Viavel("Pilar 2") }));
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains(string.Join("\n", TextoDaDescida.Detalhes(local.Descida, local.Local)
                .Prepend("Paredes atravessadas: nenhuma").Prepend("Vigas: nenhuma").Prepend("Confira o forro.")), janela.Texto);
            janela.Selecionar(janela.Lista, 1);
            Assert.DoesNotContain("Reto até o teto", janela.Texto);
        });

        [Fact]
        public void ComRetoAteOTecladoEOLeitorDeTelaLeemALinhaInteira() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { QueDesce("Pilar 1", 1), QueDesce("Pilar 2", 4), Viavel("Pilar 3") }));
            Assert.Equal(new[] { "Pilar 1, face norte   12,4 m   0 vigas   sobra 15 cm   Reto até o teto: Tipo 2 (porta 30 na frente).",
                "Pilar 2, face norte   12,4 m   0 vigas   sobra 15 cm   Reto até a saída: teto Subsolo.",
                "Pilar 3, face norte   12,4 m   0 vigas   sobra 15 cm" }, UIElementAutomationPeer.CreatePeerForElement(janela.Lista)
                .GetChildren().OfType<DataGridItemAutomationPeer>().Select(l => l.GetName()));

            var ordem = new[] { "Ordenar por", "Pilar 1, face norte", "Detalhes do resultado" }; // a tabela é uma parada só
            string[] Percorrer(FocusNavigationDirection sentido) => ordem.Select(_ =>
            {
                string nome = Janela.NomeDe(janela.Foco);
                janela.Tab(sentido);
                return nome;
            }).ToArray();
            janela.Focar(janela.Controle<ComboBox>("Ordenar por"));
            Assert.Equal(ordem, Percorrer(FocusNavigationDirection.Next));
            janela.Focar(janela.Controle<ScrollViewer>("Detalhes do resultado"));
            Assert.Equal(ordem.Reverse(), Percorrer(FocusNavigationDirection.Previous));
        });

        private const string MostrarPerto = "Mostrar 2 perto de shaft de banheiro";

        private const string Levar = "Levar para a transição";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LevarSoLigaNaLinhaQueParou(bool porAparelho) => NaTorre(janela =>
        {
            if (porAparelho) PorAparelho(janela);
            LocalAnalisado Linha(int i) => porAparelho ? DoTipo(i, i) : QueDesce($"Pilar {i}", i);
            janela.Mostrar(Resultado(new[] { Linha(1), Linha(4) }));
            var levar = janela.Botao(Levar);
            Assert.False(levar.IsEnabled);
            Assert.True(ToolTipService.GetShowOnDisabled(levar));
            janela.Selecionar(janela.Lista, 1);
            Assert.False(levar.IsEnabled);
            Assert.Equal(TubosDaTransicao.MotivoParaNaoLevar(Linha(4)), levar.ToolTip);
            janela.Selecionar(janela.Lista, 0);
            janela.Clicar(levar);
            Assert.Equal("LevarParaATransicao", Assert.Single(janela.Pedidos));
            janela.Estado.Mudou();
            janela.Chamar("MostrarEstado");
            Assert.False(levar.IsEnabled);
            Assert.Equal(TextoDeShafts.AnaliseDesatualizada, levar.ToolTip);
        });

        [Fact]
        public void TrocarALinhaEnquantoORevitEsperaCancelaATransicao() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var primeira = DoTipo(1, 1);
            var outra = DoTipo(2, 2);
            janela.Mostrar(Resultado(new[] { primeira, outra }));
            janela.Selecionar(janela.Lista, 0);
            janela.Clicar(janela.Botao(Levar));
            Assert.Same(primeira, Janela.Ler(janela.Alvo, "LugarParaTransicao"));
            janela.Selecionar(janela.Lista, 1);
            Assert.Null(Janela.Ler(janela.Alvo, "LugarParaTransicao"));
            janela.Clicar(janela.Botao(Levar));
            Assert.Same(outra, Janela.Ler(janela.Alvo, "LugarParaTransicao"));
        });

        [Fact]
        public void TransicaoCabeNaLarguraMinima() => EmSta(() =>
        {
            using (var janela = new Janela(MenorAltura))
            {
                janela.Raiz.Width = janela.Alvo.MinWidth - 16 - janela.Raiz.Margin.Left - janela.Raiz.Margin.Right;
                janela.Mostrar(Resultado(new[] { DoTipo(1, 2) }));
                janela.Clicar(janela.Caixa(0));
                Rect levar = janela.Area(janela.Botao(Levar)), inserir = janela.Area(janela.Inserir);
                Assert.InRange(levar.Left, 0, inserir.Left);
                Assert.True(levar.Right <= inserir.Left);
                Assert.InRange(janela.Area(janela.Botao("Fechar")).Right, inserir.Right, janela.Raiz.ActualWidth);
                Assert.InRange(levar.Bottom, 1, janela.Raiz.ActualHeight);
            }
        });

        private static Type DaSessao(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);

        private static object EscolhaDaVista(Janela janela) => Activator.CreateInstance(DaSessao("EscolhaNaVista"), Membros, null,
            new object[] { null, janela.Alvo }, null);

        private static string LevarLinha(Janela janela, object escolha, LocalAnalisado local, bool aindaVale = true) =>
            (string)DaSessao("TransicaoDoShaft").GetMethod("Levar", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
                new object[] { janela.Estado, janela.Alvo, escolha, local, new[] { 5, 4, 3, 2 }, new Func<bool>(() => aindaVale) });

        private static IReadOnlyList<PrumadaDeEntrada> PrumadasDaVista(object escolha)
        {
            var (tubos, _) = ((IReadOnlyList<PrumadaDeEntrada>, IReadOnlyList<string>))escolha.GetType()
                .GetMethod("Prumadas", Membros).Invoke(escolha, new object[] { 0d, null });
            return tubos;
        }

        [Fact]
        public void PlanoSemPosicaoExibePendenciasEPreservaOEstudoManual() => NaTorre(janela =>
        {
            PorAparelho(janela);
            janela.Clicar(janela.Controle<CheckBox>(Planejar));
            var origem = DoTipo(1, 3);
            var resultado = Resultado(new[] { origem });
            var plano = PlanejamentoDeShafts.Escolher(resultado.Locais, Array.Empty<OpcaoDeTransicao>(), default);
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(resultado, plano);
            janela.Mostrar(resultado);
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains(plano.Resumo, janela.Texto);
            Assert.NotEmpty(plano.Pendencias);
            Assert.All(plano.Pendencias, p => Assert.Contains(p, janela.Texto));
            Assert.DoesNotContain(UsarSugestao, janela.Texto);
            Assert.True(janela.Botao(Levar).IsEnabled);
        });

        private static (LocalAnalisado, PrumadaDeEntrada[]) DesvioDoTipo2(double quedaMm, params TuboDaDescida[] semRota)
        {
            var chegada = Lugar("Parede 2", xMm: 3000);
            var tubo = new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, chegada.Centro);
            var caminho = new CaminhoDaDescida(Caminho.Pavimentos[0], Caminho.Pavimentos.Skip(1).ToList(),
                Caminho.Saida, Caminho.AreasSemTubo);
            var descida = new DescidaReta(caminho, SituacaoDaDescida.ChegaAoFim, 3, null, null,
                Array.Empty<ObstaculoDaDescida>(), semRota.Prepend(tubo).ToArray(), 0, Array.Empty<TuboPedido>(), 121.6);
            var entrada = new PrumadaDeEntrada("Chuveiro 1", tubo.Rede, new Ponto(0, 0, 0), tubo.DnMm, tubo.ExternoMm, 1);
            var rota = new Rota(new[] { new Ponto(0, 0, 2800), new Ponto(3000, 0, 2800 - quedaMm) },
                3000, 150, Array.Empty<string>(), Array.Empty<string>());
            var local = new LocalAnalisado(chegada, Viavel("Parede 2").Verificacao, new[] { rota }, null,
                Array.Empty<string>(), 1, descida);
            // Na partida, eles vêm 1,5 m antes do lugar em que descem.
            return (local, semRota.Select(t => new PrumadaDeEntrada("Sem rota", t.Rede, new Ponto(t.Centro.X - 1500, t.Centro.Y, 0),
                t.DnMm, t.ExternoMm, null)).Prepend(entrada).ToArray());
        }

        [Fact]
        public void SimulacaoMostraCotasEAvisosSomenteNaLinhaDoDesvio() => NaJanela(janela =>
        {
            var (desvio, entradas) = DesvioDoTipo2(0);
            var simulacao = SimulacaoDoDesvio.De(desvio, entradas);
            typeof(LocalAnalisado).GetProperty(nameof(LocalAnalisado.Simulacao)).SetValue(desvio, simulacao);
            janela.Mostrar(Resultado(new[] { desvio, Viavel("Parede 3") }));
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains("Simulação 3D do desvio", janela.Texto);
            Assert.Contains(simulacao.Resumo, janela.Texto);
            Assert.NotEmpty(simulacao.Avisos);
            Assert.All(simulacao.Avisos, aviso => Assert.Contains(aviso, janela.Texto));
            janela.Selecionar(janela.Lista, 1);
            Assert.DoesNotContain(simulacao.Resumo, janela.Texto);
            Assert.DoesNotContain("Simulação 3D do desvio", janela.Texto);
        });

        [Fact]
        public void Previa3DSoMontaAoExpandirEGiraComOsEixos() => NaJanela(janela =>
        {
            var (desvio, entradas) = DesvioDoTipo2(30);
            var simulacao = SimulacaoDoDesvio.De(desvio, entradas);
            typeof(LocalAnalisado).GetProperty(nameof(LocalAnalisado.Simulacao)).SetValue(desvio, simulacao);
            janela.Mostrar(Resultado(new[] { desvio }));
            janela.Selecionar(janela.Lista, 0);
            var abrir = janela.Controle<Expander>("Ver desvios em 3D");
            Assert.Null(abrir.Content);
            abrir.IsExpanded = true;
            janela.Atualizar();
            var vista = Assert.Single(Janela.Todos<Viewport3D>(abrir));
            var camera = Assert.IsType<OrthographicCamera>(vista.Camera);
            var modelo = Assert.IsType<ModelVisual3D>(vista.Children[0]);
            var tubos = Assert.IsType<Model3DGroup>(modelo.Content).Children.OfType<GeometryModel3D>();
            var malha = Assert.IsType<MeshGeometry3D>(Assert.Single(tubos).Geometry);
            Assert.NotEmpty(malha.TriangleIndices);
            Assert.All(malha.Positions, p => Assert.False(double.IsNaN(p.X + p.Y + p.Z)));
            var direcao = camera.LookDirection;
            janela.Clicar("Girar");
            Assert.NotEqual(direcao, camera.LookDirection);
            janela.Clicar(janela.Controle<CheckBox>("Eixos"));
            Assert.False(vista.IsVisible);
            var linha = Assert.Single(Janela.Todos<System.Windows.Shapes.Polyline>(abrir));
            Assert.True(linha.IsVisible);
            Assert.Equal(Assert.Single(simulacao.Eixos).Tracado3D.Count, linha.Points.Count);
            double antes = camera.Width;
            janela.Clicar("Aproximar desvios");
            Assert.True(camera.Width < antes);
            janela.Clicar("Restaurar");
            Assert.Equal(direcao, camera.LookDirection);
        });

        /// <summary>O pluvial no caminho sai com o nome na sugestão e com a cor do aviso no desenho.</summary>
        [Fact]
        public void PluvialNoCaminhoDoDesvioSaiNaSugestaoENaPrevia3D() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            var (desvio, entradas) = DesvioDoTipo2(30, new TuboDaDescida(RedeDaPrumada.Pluvial, 100, 101.6, new Ponto(3112, 0, 0)));
            var opcao = new OpcaoDeTransicao(new[] { origem }, 0, desvio, entradas, 80);
            var resultado = Resultado(new[] { origem });
            var plano = PlanejamentoDeShafts.Escolher(resultado.Locais, new[] { opcao }, default);
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(resultado, plano);
            janela.Mostrar(resultado);
            janela.Selecionar(janela.Lista, 0);
            const string tubo = "pluvial do próprio shaft, na partida";
            Assert.Contains($"O desvio passa pelo lugar do {tubo}. Troque a ordem dos tubos no shaft ou confira em corte.", janela.Texto);

            var abrir = janela.Controle<Expander>("Ver desvios em 3D");
            abrir.IsExpanded = true;
            janela.Atualizar();
            Assert.Contains($"No caminho: {tubo}. Confira em corte.", janela.Texto);
            var cores = Assert.IsType<Model3DGroup>(Assert.IsType<ModelVisual3D>(Assert.Single(Janela.Todos<Viewport3D>(abrir)).Children[0])
                .Content).Children.OfType<GeometryModel3D>().Select(m => Assert.IsType<DiffuseMaterial>(m.Material).Brush).ToList();
            Assert.Equal(2, cores.Count);
            Assert.Equal(System.Windows.Media.Brushes.SaddleBrown, cores[1]);
        });

        [Fact]
        public void SugestaoNoLugarDaPrumadaPendenteAvisa() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            var pendente = DoTipo(2, 3, xMm: 1500);
            var (desvio, entradas) = DesvioDoTipo2(30);
            var opcao = new OpcaoDeTransicao(new[] { origem }, 0, desvio, entradas, 80);
            var resultado = Resultado(new[] { origem, pendente });
            var plano = PlanejamentoDeShafts.Escolher(resultado.Locais, new[] { opcao }, default);
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(resultado, plano);
            janela.Mostrar(resultado);
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains($"A proposta ocupa o lugar da prumada de {pendente.Lugar.Nome}, que ficou sem proposta.", janela.Texto);
        });

        [Fact]
        public void SugestaoAntecipaONivelEIgnoraAMarcacaoManualEnquantoAtiva() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var planejar = janela.Controle<CheckBox>(Planejar);
            janela.Clicar(planejar);
            var origem = DoTipo(1, 3);
            var outra = DoTipo(2, 3, xMm: -2000);
            var (desvio, entradas) = DesvioDoTipo2(30);
            var opcao = new OpcaoDeTransicao(new[] { origem }, 0, desvio, entradas, 80);
            var resultado = Resultado(new[] { origem, outra });
            var plano = PlanejamentoDeShafts.Escolher(resultado.Locais, new[] { opcao }, default);
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(resultado, plano);
            janela.Mostrar(resultado);
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains(opcao.Descricao, janela.Texto);
            Assert.False(janela.Controle<Expander>("Ver desvios em 3D").IsExpanded);
            var usar = janela.Controle<CheckBox>(UsarSugestao);
            Assert.False(usar.IsChecked);
            var parceira = janela.Controle<CheckBox>(TextoDeShafts.Parceira(origem, outra));
            janela.Clicar(parceira);
            janela.Clicar(Levar);
            Assert.Equal(2, janela.GrupoParaTransicao.Count);
            janela.Clicar(usar);
            Assert.Null(janela.GrupoParaTransicao);
            Assert.False(parceira.IsVisible);
            janela.Clicar(Levar);
            Assert.Same(opcao, Janela.Ler(janela.Alvo, "PlanoParaTransicao"));
            Assert.Same(origem, Assert.Single(janela.GrupoParaTransicao));
            janela.Clicar(usar);
            Assert.Null(Janela.Ler(janela.Alvo, "PlanoParaTransicao"));
            Assert.True(parceira.IsVisible);
            Assert.True(parceira.IsChecked);
            janela.Clicar(usar);
            janela.Clicar(Levar);
            var escolha = EscolhaDaVista(janela);
            LevarLinha(janela, escolha, origem);
            janela.Atualizar();
            Assert.Equal(4, janela.Escolha<int>("Analisado"));
            Assert.Single(PrumadasDaVista(escolha));
            Assert.False(planejar.IsChecked);
            Assert.Null(Janela.Ler(janela.Alvo, "PlanoParaTransicao"));
        });

        /// <summary>O DN inválido não desatualiza a análise, e o Levar continua ligado.</summary>
        [Fact]
        public void LevarAteASaidaComODnDoPontoInvalidoDizOQueCorrigir() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            janela.Mostrar(Resultado(new[] { origem }));
            janela.Digitar("DN do ponto (mm)", "0");
            janela.Selecionar(janela.Lista, 0);
            janela.Clicar(Levar);
            var levar = DaSessao("TransicaoDoShaft").GetMethod("Levar", BindingFlags.Static | BindingFlags.NonPublic);
            var erro = Assert.Throws<TargetInvocationException>(() => levar.Invoke(null, new object[] { janela.Estado, janela.Alvo,
                EscolhaDaVista(janela), origem, new[] { 5 }, new Func<bool>(() => true) }));
            Assert.Equal("Corrija o campo DN do ponto (mm).", Assert.IsType<InvalidOperationException>(erro.InnerException).Message);
        });

        [Fact]
        public void LevarEscreveNoLogOAndarDeDestinoSemONome() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            janela.Mostrar(Resultado(new[] { origem }));
            janela.Selecionar(janela.Lista, 0);
            janela.Clicar(Levar);
            string log = CalculoDeShaftsTests.NoLog(() => LevarLinha(janela, EscolhaDaVista(janela), origem));
            int destino = janela.Escolha<int>("Analisado");
            Assert.Contains($"Analisar Shafts: transição levada para o nível id {destino}, ", log);
        });

        [Fact]
        public void ODetalheDaLinhaVemAntesDosAvisosDoPlano() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            var (desvio, entradas) = DesvioDoTipo2(30);
            var resultado = Resultado(new[] { origem, DoTipo(2, 3, xMm: -2000) });
            var opcao = new OpcaoDeTransicao(new[] { origem }, 0, desvio, entradas, 80);
            var plano = (PlanoDeTransicoes)Activator.CreateInstance(typeof(PlanoDeTransicoes), Membros, null,
                new object[] { resultado.Locais, new[] { opcao }, new[] { "Tipo 2 · Nenhuma viga do teto lida." }, 0, null, false }, null);
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(resultado, plano);
            janela.Mostrar(resultado);
            janela.Selecionar(janela.Lista, 0);
            string[] ordem = { UsarSugestao, opcao.Descricao, "Transições do pavimento", "Sem combinação até a saída para Chuveiro 2.",
                TextoDeShafts.DoLocal(origem) + "\n", "Descartados (0)", "Avisos do plano", "Tipo 2 · Nenhuma viga do teto lida." };
            Assert.Equal(ordem.OrderBy(t => janela.Texto.LastIndexOf(t, StringComparison.Ordinal)), ordem);
            Assert.All(ordem, t => Assert.Contains(t, janela.Texto));
        });

        [Fact]
        public void TransicaoJaInseridaMostraOCodigoENaoOfereceOutra() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            var outra = DoTipo(2, 3, xMm: -2000);
            var (desvio, entradas) = DesvioDoTipo2(30);
            var inserido = new LocalAnalisado(desvio.Local, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, "SH-10",
                Array.Empty<string>()), desvio.Trecho1, null, Array.Empty<string>(), 1, desvio.Descida);
            var opcao = new OpcaoDeTransicao(new[] { origem }, 0, inserido, entradas, 80);
            var resultado = Resultado(new[] { origem, outra });
            var plano = PlanejamentoDeShafts.Escolher(resultado.Locais, new[] { opcao }, default);
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(resultado, plano);
            janela.Mostrar(resultado);
            Assert.Contains("Já inseridas: Chuveiro 1 em SH-10. ", janela.Texto);
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains("Transição já inserida", janela.Texto);
            Assert.Contains(opcao.Descricao, janela.Texto);
            Assert.False(janela.Controle<Expander>("Ver desvios em 3D").IsExpanded);
            Assert.DoesNotContain(UsarSugestao, janela.Texto);
            Assert.DoesNotContain("Estudar um shaft comum", janela.Texto);
            // A vizinha sem reserva também não a chama para um shaft comum.
            janela.Selecionar(janela.Lista, 1);
            Assert.DoesNotContain("Transição já inserida", janela.Texto);
            Assert.DoesNotContain("Estudar um shaft comum", janela.Texto);
        });

        /// <summary>A reserva guarda os aparelhos do tipo, também quando os tubos já vêm de outra reserva.</summary>
        [Fact]
        public void LevarGuardaQuemOsTubosAtendemAteLimparAsPrumadas() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            janela.Mostrar(Resultado(new[] { origem }));
            janela.Selecionar(janela.Lista, 0);
            janela.Clicar(Levar);
            var escolha = EscolhaDaVista(janela);
            IdentidadeDoShaft Atende() => (IdentidadeDoShaft)escolha.GetType().GetProperty("Atende", Membros).GetValue(escolha);
            Assert.Null(Atende());
            LevarLinha(janela, escolha, origem);
            Assert.Equal(1, Atende().Transicao);
            Assert.Equal(origem.Descida.Caminho.Analisado.Pavimento.NivelMm, Atende().TipoMm);
            Assert.Equal(new Ponto(400, 100, 0), Assert.Single(Assert.Single(Atende().Atende, a => a.Tipo == TipoDeAparelho.Chuveiro).Pecas));

            // A linha da transição não tem aparelho: vale o que os tubos já traziam.
            escolha.GetType().GetMethod("TrocarPorPontos", Membros)
                .Invoke(escolha, new object[] { TubosDaTransicao.De(QueDesce(Viavel("Parede 3"), 3)), false });
            Assert.Equal(2, Atende().Transicao);
            Assert.Equal(new Ponto(400, 100, 0), Assert.Single(Assert.Single(Atende().Atende, a => a.Tipo == TipoDeAparelho.Chuveiro).Pecas));

            MethodInfo fazer = escolha.GetType().GetMethod("Fazer", Membros);
            fazer.Invoke(escolha, new[] { Enum.Parse(fazer.GetParameters()[0].ParameterType, "LimparPrumadas") });
            Assert.Null(Atende());
        });

        /// <summary>Dois aparelhos que param no caminho, com a sugestão do pavimento só para o primeiro.</summary>
        internal static (ResultadoDaAnalise Resultado, OpcaoDeTransicao Opcao) ComSugestao()
        {
            var origem = DoTipo(1, 3);
            var (desvio, entradas) = DesvioDoTipo2(30);
            var opcao = new OpcaoDeTransicao(new[] { origem }, 0, desvio, entradas, 80);
            var resultado = Resultado(new[] { origem, DoTipo(2, 3, xMm: -2000) });
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(resultado,
                PlanejamentoDeShafts.Escolher(resultado.Locais, new[] { opcao }, default));
            return (resultado, opcao);
        }

        [Fact]
        public void OsDesviosSoSeOferecemComReservaPorInserir() => NaTorre(janela =>
        {
            bool ComDesvios() => (bool)Janela.Ler(janela.Alvo, "ComDesvios");
            var caixa = janela.Controle<CheckBox>("Inserir também os desvios");
            PorAparelho(janela);
            janela.Mostrar(Resultado(new[] { DoTipo(1, 3) }));
            Assert.False(caixa.IsVisible);

            var (resultado, opcao) = ComSugestao();
            janela.Mostrar(resultado);
            Assert.True(caixa.IsVisible && caixa.IsEnabled);
            Assert.False(ComDesvios()); // inserir continua levando só os marcados até o usuário escolher
            janela.Clicar(caixa);
            Assert.True(ComDesvios());

            var pronta = TubosDaTransicao.DoPlano(opcao).Inserida(opcao.Local, "SH-07", opcao.Prumadas);
            janela.Chamar("AtualizarResultado", resultado.ComReservas(new[] { pronta }), new LocalAnalisado[0]);
            Assert.False(caixa.IsVisible);
            Assert.False(ComDesvios());

            // Depois que o shaft do tipo entrou, a linha não aceita mais a marca, e a reserva dela ainda pode entrar.
            janela.Chamar("AtualizarResultado", resultado.ComInseridos(new Dictionary<LocalAnalisado, string>
                { [resultado.Locais[0]] = "SH-01" }), new LocalAnalisado[0]);
            Assert.True(caixa.IsVisible && ComDesvios());

            janela.Mostrar(resultado);
            janela.Estado.Mudou();
            janela.Chamar("MostrarEstado");
            Assert.False(caixa.IsEnabled);
        });

        /// <summary>Sem nada marcado, o botão leva só as reservas de quem já está no modelo, e o nome dele diz quantas são.</summary>
        [Fact]
        public void ComOTipoNoModeloOInserirLevaSoAsReservas() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var (resultado, _) = ComSugestao();
            var caixa = janela.Controle<CheckBox>("Inserir também os desvios");
            janela.Mostrar(resultado);
            janela.Clicar(caixa);
            Assert.Equal("Inserir marcados (0)", janela.Inserir.Content); // a reserva pede o shaft do tipo marcado ou no modelo
            Assert.False(janela.Inserir.IsEnabled);

            var primeiro = resultado.ComInseridos(new Dictionary<LocalAnalisado, string> { [resultado.Locais[0]] = "SH-01" });
            janela.Chamar("AtualizarResultado", primeiro, new LocalAnalisado[0]);
            Assert.Equal("Inserir reservas (1)", janela.Inserir.Content);
            Assert.True(janela.Inserir.IsEnabled);
            janela.Clicar(janela.Caixa(1));
            Assert.Equal("Inserir marcados (1)", janela.Inserir.Content);
            janela.Clicar(janela.Caixa(1));
            janela.Clicar(caixa);
            Assert.Equal("Inserir marcados (0)", janela.Inserir.Content);
            Assert.False(janela.Inserir.IsEnabled);

            // Com o tipo inteiro no modelo, o próximo passo é a reserva, e não outra análise.
            janela.Chamar("AtualizarResultado", resultado.ComInseridos(resultado.Locais.Select((l, i) => (l, i))
                .ToDictionary(p => p.l, p => $"SH-{p.i + 1:00}")), new LocalAnalisado[0]);
            janela.Clicar(caixa);
            Assert.True(janela.Inserir.IsEnabled);
            Color Fundo(Button botao) => ((SolidColorBrush)botao.Background).Color;
            Assert.Equal(Color.FromRgb(0x3D, 0x6B, 0xDB), Fundo(janela.Inserir));
            Assert.Equal(Colors.White, Fundo(janela.Botao("Analisar")));
        });

        /// <summary>O desvio de uma pia recolhida ninguém pode levar: o próximo passo é outra análise, até ela ficar à vista.</summary>
        [Fact]
        public void ODesvioDeUmaLinhaRecolhidaNaoSeOferece() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var pia = DoTipo(1, 3, perto: true);
            var (desvio, entradas) = DesvioDoTipo2(30);
            var resultado = Resultado(new[] { DoTipo(2, inserido: "SH-01", xMm: -2000), pia });
            typeof(ResultadoDaAnalise).GetProperty(nameof(ResultadoDaAnalise.Plano)).SetValue(resultado, PlanejamentoDeShafts.Escolher(
                resultado.Locais, new[] { new OpcaoDeTransicao(new[] { pia }, 0, desvio, entradas, 80) }, default));
            janela.Mostrar(resultado);
            var caixa = janela.Controle<CheckBox>("Inserir também os desvios");
            Color Fundo(Button botao) => ((SolidColorBrush)botao.Background).Color;
            Assert.False(caixa.IsVisible);
            Assert.Equal((Colors.White, Color.FromRgb(0x3D, 0x6B, 0xDB)), (Fundo(janela.Inserir), Fundo(janela.Botao("Analisar"))));

            janela.Clicar(janela.Controle<CheckBox>("Mostrar 1 perto de shaft de banheiro"));
            Assert.True(caixa.IsVisible);
            Assert.Equal((Color.FromRgb(0x3D, 0x6B, 0xDB), Colors.White), (Fundo(janela.Inserir), Fundo(janela.Botao("Analisar"))));
        });

        /// <summary>O tipo como a sessão o guarda ao levar a sugestão do primeiro aparelho: um pé-direito digitado, Planejar ligado, o
        /// segundo aparelho marcado e uma área sem shaft.</summary>
        private static (object Tipo, object Escolha, OpcaoDeTransicao Opcao) LevarAoAndarDeBaixo(Janela janela, bool leituraVale = true)
        {
            PorAparelho(janela);
            janela.Clicar(janela.Controle<CheckBox>(Planejar));
            janela.Digitar("Pé-direito do pavimento analisado (m)", "2,60");
            janela.Digitar("Declividade (%)", "1,5");
            var (resultado, opcao) = ComSugestao();
            var origem = resultado.Locais[0];
            janela.Mostrar(resultado);
            janela.Clicar(janela.Caixa(1));
            janela.Selecionar(janela.Lista, 0);
            janela.Clicar(janela.Controle<CheckBox>(UsarSugestao));
            janela.Clicar(Levar);
            object escolha = EscolhaDaVista(janela);
            AreaSemShaft(escolha, 42);
            Array plantas = Array.CreateInstance(Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.ElementId", true), 0);
            object analise = Activator.CreateInstance(DaSessao("Analise"), Membros, null, new object[] { null, resultado, null, null, plantas }, null);
            object tipo = Activator.CreateInstance(DaSessao("EstudoDoTipo"), Membros, null,
                new[] { janela.Alvo, escolha, analise, new Func<bool>(() => leituraVale) }, null);
            LevarLinha(janela, escolha, origem);
            janela.Chamar("OferecerVolta", true);
            return (tipo, escolha, opcao);
        }

        private static void AreaSemShaft(object escolha, int id)
        {
            var regioes = (System.Collections.IDictionary)escolha.GetType().GetField("_regioes", Membros).GetValue(escolha);
            ((System.Collections.IList)regioes[Enum.Parse(DaSessao("PapelDaRegiao"), "SemShaft")]).Add(
                Activator.CreateInstance(Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.ElementId"), id));
        }

        private static ResultadoDaAnalise Devolver(object tipo) =>
            (ResultadoDaAnalise)Janela.Ler(tipo.GetType().GetMethod("Devolver", Membros).Invoke(tipo, null), "Resultado");

        [Fact]
        public void VoltarAoTipoSoApareceDepoisDeLevarEEsperaOCalculo() => NaTorre(janela =>
        {
            Button voltar = janela.Botao("Voltar ao tipo");
            Assert.False(voltar.IsVisible);
            LevarAoAndarDeBaixo(janela);
            Assert.True(voltar.IsVisible && voltar.IsEnabled); // antes mesmo de analisar a transição
            janela.Clicar(voltar);
            Assert.Equal("VoltarAoTipo", janela.Pedidos.Last());
            janela.Estado.Iniciar();
            janela.Chamar("MostrarEstado");
            Assert.False(voltar.IsEnabled);
            janela.Chamar("OferecerVolta", false);
            Assert.False(voltar.IsVisible);
        });

        [Fact]
        public void VoltarAoTipoDevolveAListaAsMarcasEOsAjustes() => NaTorre(janela =>
        {
            var (tipo, escolha, opcao) = LevarAoAndarDeBaixo(janela);
            Assert.Single(PrumadasDaVista(escolha));
            Assert.Equal(4, janela.Escolha<int>("Analisado"));
            Assert.False(janela.Controle<CheckBox>(Planejar).IsChecked);
            Assert.False(janela.Inserir.IsEnabled);
            janela.Digitar("Pé-direito do pavimento analisado (m)", "2,40"); // o do andar da transição
            var resultado = Devolver(tipo);
            janela.Atualizar();
            Assert.Equal(FaseDaAnalise.ComResultado, janela.Estado.Fase);
            Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 2" }, janela.NomesNaLista);
            Assert.Equal("Chuveiro 2", Assert.Single(janela.Marcados).Lugar.Nome);
            Assert.True(janela.Inserir.IsEnabled);
            Assert.Same(opcao, Assert.Single(resultado.Plano.Escolhidas));
            Assert.Empty(PrumadasDaVista(escolha));
            Assert.Equal((5, 6, (int?)4), (janela.Escolha<int>("Analisado"), janela.Escolha<int>("Acima"), janela.Escolha<int?>("Abaixo")));
            Assert.Equal("teto: Subsolo", SaidaEm(janela));
            Assert.True(janela.Controle<CheckBox>(Planejar).IsChecked);
            Assert.Equal(2600, PeDireitoMm(janela.Escolha<AlturasInformadas>("AlturasDoAnalisado")));
            Assert.Equal("1,5", janela.Controle<TextBox>("Declividade (%)").Text);
        });

        [Fact]
        public void AReservaInseridaNaTransicaoVoltaPronta() => NaTorre(janela =>
        {
            var (tipo, _, opcao) = LevarAoAndarDeBaixo(janela);
            Assert.Null(Janela.Ler(tipo, "Inseridos"));
            tipo.GetType().GetMethod("Receber", Membros).Invoke(tipo, new object[] { new[] { opcao.Local }, new[] { "SH-07" }, opcao.Prumadas });
            Assert.Equal("Inserido na transição: SH-07.", Janela.Ler(tipo, "Inseridos"));
            var plano = Devolver(tipo).Plano;
            janela.Atualizar();
            Assert.Contains("Já inseridas: Chuveiro 1 em SH-07.", janela.Texto);
            Assert.Equal("SH-07", Assert.Single(plano.Escolhidas).Local.Verificacao.JaInserido);
            Assert.Equal("Chuveiro 2", Assert.Single(janela.Marcados).Lugar.Nome);
            Assert.True(janela.Inserir.IsEnabled);
        });

        [Theory]
        [InlineData("o modelo mudou")]
        [InlineData("a leitura não vale")]
        [InlineData("outra área sem shaft")]
        public void ComMudancaPorForaOTipoVoltaPedindoOutraAnalise(string mudanca) => NaTorre(janela =>
        {
            var (tipo, escolha, _) = LevarAoAndarDeBaixo(janela, leituraVale: mudanca != "a leitura não vale");
            if (mudanca == "o modelo mudou") tipo.GetType().GetProperty("Desatualizado", Membros).SetValue(tipo, true);
            if (mudanca == "outra área sem shaft") AreaSemShaft(escolha, 43);
            Devolver(tipo);
            janela.Atualizar();
            Assert.Equal(FaseDaAnalise.Desatualizada, janela.Estado.Fase);
            Assert.Contains("O modelo ou uma escolha mudou. Analise de novo antes de inserir.", janela.Texto);
            Assert.False(janela.Inserir.IsEnabled);
            Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 2" }, janela.NomesNaLista);
        });

        [Fact]
        public void MarcasDeInserirEParceirasDaTransicaoSaoIndependentes() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            var outra = DoTipo(2, 3, xMm: 2000);
            janela.Mostrar(Resultado(new[] { origem, outra }));
            janela.Clicar(janela.Caixa(1));
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains("Estudar um shaft comum em Térreo", janela.Texto);
            var parceira = janela.Controle<CheckBox>("Chuveiro 2 · 2,00 m entre eixos · Esgoto");
            Assert.False(parceira.IsChecked);
            janela.Clicar(Levar);
            Assert.Same(origem, Assert.Single(janela.GrupoParaTransicao));
            janela.Clicar(parceira);
            Assert.Null(janela.GrupoParaTransicao);
            Assert.Null(Janela.Ler(janela.Alvo, "LugarParaTransicao"));
            Assert.Same(outra, Assert.Single(janela.Marcados));
            janela.Clicar(Levar);
            janela.Clicar(janela.Caixa(1));
            Assert.Empty(janela.Marcados);
            Assert.False(janela.Inserir.IsEnabled);
            Assert.True(parceira.IsChecked);
            Assert.Equal(new[] { origem, outra }, janela.GrupoParaTransicao);
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MudarLinhaOuDesmarcarParceiraEnquantoORevitEsperaCancelaOGrupo(bool trocarLinha) => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            var outra = DoTipo(2, 3, xMm: 2000);
            janela.Mostrar(Resultado(new[] { origem, outra }));
            janela.Selecionar(janela.Lista, 0);
            var parceira = janela.Controle<CheckBox>(TextoDeShafts.Parceira(origem, outra));
            janela.Clicar(parceira);
            janela.Clicar(Levar);
            Assert.Equal(new[] { origem, outra }, janela.GrupoParaTransicao);
            if (trocarLinha) janela.Selecionar(janela.Lista, 1);
            else janela.Clicar(parceira);
            Assert.Null(janela.GrupoParaTransicao);
            Assert.Null(Janela.Ler(janela.Alvo, "LugarParaTransicao"));
            janela.Clicar(Levar);
            Assert.Same(trocarLinha ? outra : origem, Assert.Single(janela.GrupoParaTransicao));
        });

        [Fact]
        public void ParceirasDistantesEntreSiDesligamSoLevar() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 3);
            var esquerda = DoTipo(2, 3, xMm: -3000);
            var direita = DoTipo(3, 3, xMm: 3000);
            janela.Mostrar(Resultado(new[] { origem, esquerda, direita }));
            janela.Clicar(janela.Caixa(0));
            janela.Selecionar(janela.Lista, 0);
            janela.Clicar(janela.Controle<CheckBox>(TextoDeShafts.Parceira(origem, esquerda)));
            var terceira = janela.Controle<CheckBox>(TextoDeShafts.Parceira(origem, direita));
            janela.Clicar(terceira);
            var levar = janela.Botao(Levar);
            Assert.False(levar.IsEnabled);
            Assert.Contains("4 m entre si", AutomationProperties.GetHelpText(levar));
            Assert.True(janela.Inserir.IsEnabled);
            janela.Clicar(terceira);
            janela.Clicar(levar);
            Assert.Equal(new[] { origem, esquerda }, janela.GrupoParaTransicao);
        });

        [Fact]
        public void LevarGrupoEntregaOsTubosNaOrdemDaEscolhaELimparPrumadasEsqueceOGrupo() => NaTorre(janela =>
        {
            PorAparelho(janela);
            var outra = DoTipo(1, 3);
            var origem = DoTipo(2, 3, xMm: 2000);
            janela.Mostrar(Resultado(new[] { outra, origem }));
            janela.Selecionar(janela.Lista, 1);
            janela.Clicar(janela.Controle<CheckBox>(TextoDeShafts.Parceira(origem, outra)));
            janela.Clicar(Levar);
            Assert.Equal("LevarParaATransicao", Assert.Single(janela.Pedidos));
            Assert.Same(origem, Janela.Ler(janela.Alvo, "LugarParaTransicao"));
            var escolha = EscolhaDaVista(janela);
            Assert.Equal("2 origens e 2 tubos para comparar. Abra uma planta de piso de Térreo e clique em Analisar.",
                LevarLinha(janela, escolha, origem));
            janela.Atualizar();
            var grupo = Assert.IsType<TubosDaTransicao>(Janela.Ler(escolha, "Grupo"));
            var tubos = PrumadasDaVista(escolha);
            Assert.Equal(new[] { origem.Local.Centro, outra.Local.Centro }, tubos.Select(t => t.Ponto));
            Assert.Equal(grupo.Tubos.Select(t => t.Centro), tubos.Select(t => t.Ponto));
            Assert.Equal(2, janela.Escolha<int>("Analisado"));
            Assert.Null(janela.GrupoParaTransicao);
            Assert.Null(janela.Selecionados.Last());
            Assert.Empty(janela.Lista.Items);
            Assert.DoesNotContain("Estudar um shaft comum", janela.Texto);
            janela.Chamar("MostrarPrumadas", new object[] { tubos });
            janela.Clicar("Limpar: Prumadas");
            var fazer = escolha.GetType().GetMethod("Fazer", Membros);
            fazer.Invoke(escolha, new[] { Enum.Parse(fazer.GetParameters().Single().ParameterType, janela.Pedidos.Last()) });
            Assert.Null(Janela.Ler(escolha, "Grupo"));
            Assert.Empty(PrumadasDaVista(escolha));
        });

        [Fact]
        public void LevarLimpaOQueEraDoOutroPavimento() => NaTorre(janela =>
        {
            PorAparelho(janela);
            janela.Chamar("MostrarAreas", 2, 1, 1, 0);
            janela.Chamar("MostrarPontos", 2);
            janela.Digitar("Largura (m)", "0,9");
            janela.Digitar("Profundidade (m)", "0,2");
            janela.Digitar("Pé-direito do pavimento analisado (m)", "2,7");
            janela.Clicar(janela.Controle<CheckBox>("Usar em todo o pavimento: Pé-direito do pavimento analisado"));
            janela.Digitar("Altura até a laje do pavimento de baixo (m)", "3");
            var linha = DoTipo(1, 3);
            janela.Mostrar(Resultado(new[] { linha }));
            janela.Selecionar(janela.Lista, 0);
            object escolha = EscolhaDaVista(janela);
            var pontos = (List<Ponto>)Janela.Ler(escolha, "MeusPontos");
            pontos.Add(new Ponto(1000, 1000, 0));
            var regioes = (System.Collections.IDictionary)escolha.GetType().GetField("_regioes", Membros).GetValue(escolha);
            System.Collections.IList Grupo(string papel) =>
                (System.Collections.IList)regioes[Enum.Parse(DaSessao("PapelDaRegiao"), papel)];
            var elemento = Activator.CreateInstance(Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.ElementId"), 42);
            Grupo("Destino").Add(elemento);
            Grupo("SemShaft").Add(elemento);
            Assert.Equal("Abra uma planta de piso de Térreo e clique em Analisar.", LevarLinha(janela, escolha, linha));
            janela.Atualizar();
            Assert.Empty(pontos);
            Assert.Empty(Grupo("Destino"));
            Assert.Single(Grupo("SemShaft"));
            Assert.Equal(2, janela.Escolha<int>("Analisado"));
            Assert.Equal(3, janela.Escolha<int>("Acima"));
            Assert.Equal(1, janela.Escolha<int?>("Abaixo"));
            Assert.Equal("teto: Subsolo", SaidaEm(janela));
            Assert.Null(janela.Escolha<double?>("LarguraDigitadaMm"));
            Assert.Null(janela.Escolha<double?>("ProfundidadeDigitadaMm"));
            Assert.Null(PeDireitoMm(janela.Escolha<AlturasInformadas>("AlturasDoAnalisado")));
            Assert.False(janela.Controle<CheckBox>("Usar em todo o pavimento: Pé-direito do pavimento analisado").IsChecked);
            Assert.Empty(janela.Controle<TextBox>("Altura até a laje do pavimento de baixo (m)").Text);
            Assert.Equal(FaseDaAnalise.SemResultado, janela.Estado.Fase);
            Assert.Null(janela.Selecionados.Last());
            Assert.Empty(janela.Lista.Items);
            Assert.Contains("Sem shaft: 2", janela.Texto);
            Assert.Contains("Sem shaft e sem tubo: 1", janela.Texto);
            Assert.Equal("ARQ", janela.Controle<ComboBox>("Arquitetura").SelectedItem.ToString());
            var tubo = Assert.Single(PrumadasDaVista(escolha));
            Assert.Equal(101.6, tubo.DiametroExternoDoDesvioMm);
            Assert.Equal(linha.Local.Centro, tubo.Ponto);
        });

        [Fact]
        public void AparelhosClicadosFicam() => NaTorre(janela =>
        {
            PorAparelho(janela);
            object escolha = EscolhaDaVista(janela);
            var cliques = (List<(int, TipoDeAparelho, Ponto)>)escolha.GetType().GetField("_aparelhos", Membros).GetValue(escolha);
            cliques.Add((5, TipoDeAparelho.Lavabo, new Ponto(2000, 3000, 0)));
            var linha = DoTipo(1, 1);
            janela.Mostrar(Resultado(new[] { linha }));
            LevarLinha(janela, escolha, linha);
            janela.Chamar("MostrarAparelhos", Janela.Ler(escolha, "NiveisDosAparelhos"));
            Assert.Contains("Clicados: 0", janela.Texto);
            janela.Escolher("Nível analisado", "Tipo 3");
            Assert.Contains("Clicados: 1", janela.Texto);
            Assert.Equal((5, TipoDeAparelho.Lavabo, new Ponto(2000, 3000, 0)), Assert.Single(cliques));
        });

        [Theory]
        [InlineData(RedeDaPrumada.Pluvial, " Fora do shaft: Pluvial. Se ele desce por aqui, clique o ponto dele.")]
        [InlineData(RedeDaPrumada.Ventilacao, "")]
        public void TuboQueNaoCoubeEAvisado(RedeDaPrumada rede, string complemento) => NaTorre(janela =>
        {
            PorAparelho(janela);
            var origem = DoTipo(1, 1);
            var d = origem.Descida;
            var descida = new DescidaReta(Caminho, d.Situacao, d.Vencidos, d.Pavimento, d.Obstaculo, d.Avisos, d.Tubos, 0,
                new[] { new TuboPedido(rede, 100, 101.6, true) }, 233.2);
            var linha = new LocalAnalisado(origem.Local, origem.Verificacao, origem.Trecho1, null, origem.Avisos, 1, descida, origem.Lugar);
            janela.Mostrar(Resultado(new[] { linha }));
            Assert.Equal("Abra uma planta de piso de Tipo 2 e clique em Analisar." + complemento,
                LevarLinha(janela, EscolhaDaVista(janela), linha));
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LevarDepoisDeOModeloMudarPedeOutraAnalise(bool mudou) => NaTorre(janela =>
        {
            PorAparelho(janela);
            var linha = DoTipo(1, 2);
            janela.Mostrar(Resultado(new[] { linha }));
            if (mudou) janela.Estado.Mudou();
            var erro = Assert.Throws<TargetInvocationException>(() => LevarLinha(janela, EscolhaDaVista(janela), linha, mudou));
            Assert.Equal(TextoDeShafts.AnaliseDesatualizada, erro.InnerException.Message);
            Assert.Equal(5, janela.Escolha<int>("Analisado"));
            Assert.Equal(FaseDaAnalise.Desatualizada, janela.Estado.Fase);
            Assert.Single(janela.Lista.Items.Cast<object>());
        });

        private static LocalAnalisado DoTipo(int numero, int vencidos = 4, bool segunda = false, bool perto = false,
            string inserido = null, string aviso = null, bool dividida = false, double xMm = 0)
        {
            Aparelho De(TipoDeAparelho tipo) => new Aparelho(tipo, numero, new[] { new Ponto(xMm + 400, 100, 0) }, 2, false);
            var aparelho = De(perto ? TipoDeAparelho.Pia : TipoDeAparelho.Chuveiro);
            var aparelhos = dividida ? new[] { aparelho, De(TipoDeAparelho.Servico) } : new[] { aparelho };
            string nome = segunda ? "outro canto" : string.Join(" e ", aparelhos.Select(a => a.Nome));
            var lugar = new LugarNoTipo(nome, aparelhos, segunda ? 840 : 300, segunda, false, perto ? "Chuveiro 1" : null);
            var local = QueDesce(Viavel(Lugar("Parede 1", xMm: xMm), 12.4, 150, 0, 0, inserido), vencidos);
            return new LocalAnalisado(local.Local, local.Verificacao, Array.Empty<Rota>(), null,
                aviso == null ? Array.Empty<string>() : new[] { aviso }, 1, local.Descida, lugar);
        }

        private static ResultadoDaAnalise ComRecolhidos() => Resultado(new[] { DoTipo(1), DoTipo(1, perto: true),
            DoTipo(2, 2), DoTipo(1, segunda: true, perto: true), DoTipo(2, perto: true) });

        [Fact]
        public void TabelaDoTipo() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { DoTipo(1, 0), DoTipo(1, 2, segunda: true), DoTipo(2, inserido: "SH-04") }));
            Assert.Equal(new[] { "Marcado", "Local", "Distância", "Reto até", "Motivo" }, janela.Cabecalhos);
            Assert.False(janela.Lista.CanUserSortColumns);
            Assert.DoesNotContain("Ordenar por", janela.Texto);
            var linhas = janela.Celulas(janela.Lista);
            Assert.Equal(new[] { "", "Chuveiro 1", "0,30 m", "não desce", "porta 30 na frente" }, linhas[0]);
            Assert.Equal(new[] { "", "outro canto", "0,84 m", "teto: Intermediário", "porta 30 na frente" }, linhas[1]);
            Assert.Equal(new[] { "", "Chuveiro 2", "0,30 m", "saída: teto Subsolo", "já inserido: SH-04" }, linhas[2]);
            double Esquerda(int linha) => janela.Area(Janela.Todos<TextBlock>(Janela.Linhas(janela.Lista)[linha]).First()).Left;
            Assert.True(Esquerda(1) > Esquerda(0));
            Assert.False(janela.Caixa(0).IsEnabled);
            Assert.False(janela.Caixa(2).IsEnabled);
            Assert.Equal("Marcar outro canto de Chuveiro 1", Janela.NomeDe(janela.Caixa(1)));
            janela.Clicar(janela.Caixa(1));
            Assert.True(Assert.Single(janela.Marcados).Lugar.SegundaLinha);
            janela.Selecionar(janela.Lista, 1);
            Assert.Contains("outro canto de Chuveiro 1", janela.Texto);
            Assert.Contains("Reto até o teto: Intermediário (porta 30 (ARQ) na frente).", janela.Texto);
            Assert.DoesNotContain("Vigas: nenhuma", janela.Texto);
        });

        [Fact]
        public void AvisoDoLugarEMarcaDeNaoConferido() => NaJanela(janela =>
        {
            const string aviso = "vão fechado na arquitetura: confira se é shaft";
            janela.Mostrar(Resultado(new[] { DoTipo(1, aviso: aviso) }, pendencia: "Falta a estrutura."));
            var linha = Assert.Single(janela.Celulas(janela.Lista));
            Assert.Equal("saída: teto Subsolo\nnão conferido", linha[3]);
            Assert.Equal(aviso, linha[4]);
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains(aviso, Janela.Todos<TextBlock>(janela.Controle<ScrollViewer>("Detalhes do resultado")).Select(t => t.Text));
        });

        [Fact]
        public void RecolhidosAtrasDaCaixa() => NaJanela(janela =>
        {
            janela.Mostrar(ComRecolhidos());
            Assert.Contains("A análise por aparelho não traça os ramais.", janela.Texto);
            Assert.DoesNotContain("O comprimento não inclui", janela.Texto);
            var caixa = janela.Controle<CheckBox>(MostrarPerto);
            Assert.False(caixa.IsChecked);
            Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 2" }, janela.NomesNaLista);
            janela.Clicar(caixa);
            Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 2", "Pia 1", "outro canto", "Pia 2" }, janela.NomesNaLista);
            Assert.Equal("perto de Chuveiro 1", Janela.Linhas(janela.Lista)[2].ToolTip);
            janela.Clicar(caixa);
            Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 2" }, janela.NomesNaLista);
            janela.Mostrar(Resultado(new[] { DoTipo(1, perto: true, dividida: true) }));
            janela.Clicar(janela.Controle<CheckBox>(MostrarPerto));
            Assert.Equal("Pia 1 e Serviço 1", Assert.Single(janela.NomesNaLista));
        });

        /// <summary>Um por aparelho. Ficam de fora o que não desce, o que já está no modelo, a segunda linha, o recolhido, também à vista,
        /// e o ponto do usuário, que é outra posição para comparar.</summary>
        [Fact]
        public void MarcarTodosMarcaALinhaPrincipalDeCadaAparelho() => NaJanela(janela =>
        {
            var ponto = QueDesce(Viavel(Lugar(null, doUsuario: true), 12.4, 150, 0, 0, null), 4);
            var meuPonto = new LocalAnalisado(ponto.Local, ponto.Verificacao, Array.Empty<Rota>(), null, Array.Empty<string>(), 1,
                ponto.Descida, new LugarNoTipo("Meu ponto 1", Array.Empty<Aparelho>(), null, false, false, null));
            janela.Mostrar(Resultado(new[] { DoTipo(1), DoTipo(1, 2, segunda: true), DoTipo(2, 0), DoTipo(3, 2),
                DoTipo(4, inserido: "SH-04"), DoTipo(1, perto: true), meuPonto }));
            string[] Marcados() => janela.Marcados.Select(l => l.Lugar.Nome).ToArray();
            int avisos = janela.Selecionados.Count;
            janela.Clicar("Marcar todos");
            Assert.Equal(new[] { "Chuveiro 1", "Chuveiro 3" }, Marcados());
            Assert.True(janela.Caixa(0).IsChecked);
            Assert.Contains("2 marcados", janela.Texto);
            Assert.Equal("Inserir marcados (2)", janela.Inserir.Content);
            Assert.Equal(avisos, janela.Selecionados.Count); // a linha escolhida não muda

            janela.Clicar(janela.Caixa(0)); // com uma a menos, volta a oferecer todas
            janela.Clicar(janela.Controle<CheckBox>("Mostrar 1 perto de shaft de banheiro"));
            janela.Clicar(janela.Caixa(1));
            janela.Clicar("Marcar todos");
            Assert.Equal(new[] { "Chuveiro 1", "outro canto", "Chuveiro 3" }, Marcados());
            janela.Clicar("Desmarcar todos"); // também a que o usuário marcou à parte
            Assert.Empty(janela.Marcados);
            Assert.False(janela.Inserir.IsEnabled);
            Assert.True(janela.Botao("Marcar todos").IsVisible);
        });

        [Fact]
        public void MarcarTodosSoApareceNaListaDoTipoComOQueMarcar() => NaJanela(janela =>
        {
            void SemBotao() => Assert.DoesNotContain(Janela.Todos<Button>(janela.Raiz), b => b.IsVisible && Janela.NomeDe(b).EndsWith("arcar todos"));
            SemBotao();
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1"), Viavel("Pilar 2") })); // as posições disputam os mesmos tubos
            SemBotao();
            janela.Mostrar(Resultado(new[] { DoTipo(1, inserido: "SH-01") }));
            SemBotao();
            janela.Mostrar(Resultado(new[] { DoTipo(1) }));
            janela.Focar(janela.Botao("Marcar todos"));
            janela.Tab(FocusNavigationDirection.Next);
            Assert.Equal("Chuveiro 1", Janela.NomeDe(janela.Foco)); // a tabela vem logo depois
        });

        /// <summary>O refinamento, as alternativas e a inserção trocam o resultado do mesmo estudo. A recolhida que segue marcada fica à
        /// vista: ninguém insere o que não vê.</summary>
        [Fact]
        public void AsMarcasFicamNaLinhaQueContinuouNoLugar() => NaJanela(janela =>
        {
            LocalAnalisado[] linhas = { DoTipo(1), DoTipo(2), DoTipo(3), DoTipo(1, perto: true) };
            // Como o Core devolve a linha: outra análise dela, com o mesmo lugar.
            LocalAnalisado De(int i, LocalAnalisado nova) => new LocalAnalisado(linhas[i].Local, nova.Verificacao, nova.Trecho1, null,
                nova.Avisos, 1, nova.Descida, nova.Lugar);
            janela.Mostrar(Resultado(linhas));
            janela.Clicar("Marcar todos");
            janela.Clicar(janela.Controle<CheckBox>("Mostrar 1 perto de shaft de banheiro"));
            janela.Clicar(janela.Caixa(3));
            janela.Chamar("AtualizarResultado", Resultado(new[] { De(0, DoTipo(1, inserido: "SH-01")), De(1, DoTipo(2, 2)),
                DoTipo(3, xMm: 900), De(2, DoTipo(3, segunda: true)), De(3, DoTipo(1, perto: true)) }), janela.Marcados);
            Assert.Equal(new[] { "Chuveiro 2", "Pia 1" }, janela.Marcados.Select(l => l.Lugar.Nome));
            Assert.Contains("Pia 1", janela.NomesNaLista);
            Assert.Equal("Inserir marcados (2)", janela.Inserir.Content);
            janela.Mostrar(Resultado(new[] { DoTipo(2, 2) })); // de outra análise, nenhuma
            Assert.Empty(janela.Marcados);
        });

        /// <summary>Perto de um shaft de banheiro, a pia que já tem o dela não se esconde.</summary>
        [Fact]
        public void APiaComShaftProprioFicaNaLista() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { DoTipo(1), DoTipo(1, perto: true, inserido: "SH-04"), DoTipo(2, perto: true) }));
            Assert.Equal(new[] { "Chuveiro 1", "Pia 1" }, janela.NomesNaLista);
            janela.Clicar(janela.Controle<CheckBox>("Mostrar 1 perto de shaft de banheiro"));
            Assert.Equal(new[] { "Chuveiro 1", "Pia 1", "Pia 2" }, janela.NomesNaLista);
        });

        [Fact]
        public void EsconderDesmarca() => NaJanela(janela =>
        {
            janela.Mostrar(ComRecolhidos());
            var caixa = janela.Controle<CheckBox>(MostrarPerto);
            janela.Clicar(janela.Caixa(0));
            janela.Clicar(caixa);
            janela.Clicar(janela.Caixa(3));
            janela.Selecionar(janela.Lista, 3);
            Assert.Equal(2, janela.Marcados.Count);
            janela.Clicar(caixa);
            Assert.Null(janela.Lista.SelectedItem);
            Assert.Equal("Chuveiro 1", Assert.Single(janela.Marcados).Lugar.Nome);
            janela.Clicar(caixa);
            Assert.False(janela.Caixa(3).IsChecked);
            janela.Mostrar(ComRecolhidos());
            Assert.False(janela.Controle<CheckBox>(MostrarPerto).IsChecked);
        });

        [Fact]
        public void TrocarDeModoTrocaATabela() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { DoTipo(1) }));
            janela.Clicar(janela.Caixa(0));
            janela.Selecionar(janela.Lista, 0);
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            Assert.Equal(ColunasDeHoje, janela.Cabecalhos);
            Assert.Null(janela.Selecionados.Last());
            Assert.Empty(janela.Marcados);
            janela.Selecionar(janela.Lista, 0);
            janela.Mostrar(Resultado(new[] { DoTipo(1) }));
            Assert.Null(janela.Selecionados.Last());
            Assert.Equal("Chuveiro 1", Assert.Single(janela.NomesNaLista));
            Assert.Empty(janela.Marcados);
        });

        [Fact]
        public void ListaDoTipoNoTecladoENoLeitorDeTela() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { DoTipo(1) }));
            Assert.Equal("Chuveiro 1   0,30 m   saída: teto Subsolo   chega reto", UIElementAutomationPeer.CreatePeerForElement(
                janela.Lista).GetChildren().OfType<DataGridItemAutomationPeer>().Single().GetName());
            janela.Focar(janela.Controle<ScrollViewer>("Detalhes do resultado"));
            janela.Tab(FocusNavigationDirection.Previous);
            Assert.Equal("Chuveiro 1", Janela.NomeDe(janela.Foco));
            janela.Tecla(janela.Foco, Key.Space);
            Assert.Single(janela.Marcados);
            janela.Tab(FocusNavigationDirection.Next);
            Assert.Equal("Detalhes do resultado", Janela.NomeDe(janela.Foco));
            janela.Mostrar(ComRecolhidos());
            janela.Focar(janela.Controle<ScrollViewer>("Detalhes do resultado"));
            janela.Tab(FocusNavigationDirection.Previous);
            Assert.Equal(MostrarPerto, Janela.NomeDe(janela.Foco));
            janela.Tab(FocusNavigationDirection.Previous);
            Assert.Equal("Chuveiro 1", Janela.NomeDe(janela.Foco));
        });

        [Fact]
        public void QuarentaLugaresRolamNaMenorTela() => EmSta(() =>
        {
            using (var janela = new Janela(MenorAltura))
            {
                janela.Mostrar(Resultado(Enumerable.Range(1, 40).Select(i => DoTipo(i)).ToArray()));
                foreach (var bloco in new FrameworkElement[] { janela.Botao("Analisar"), janela.Lista, janela.Inserir, janela.Botao("Fechar") })
                    Assert.InRange(janela.Area(bloco).Bottom, 1, janela.Raiz.ActualHeight);
                var rolagem = Janela.Todos<ScrollViewer>(janela.Lista).First();
                Assert.True(rolagem.ScrollableHeight > 0);
                rolagem.ScrollToEnd();
                janela.Atualizar();
                Assert.Contains("Chuveiro 40", janela.NomesNaLista);
            }
        });

        /// <summary>Com o plano, o que vale para o pavimento fica acima da lista e rola quando a tela é baixa: os botões de baixo não
        /// podem sair da janela.</summary>
        [Fact]
        public void ComOPlanoOInserirContinuaNaMenorTela() => EmSta(() =>
        {
            using (var janela = new Janela(MenorAltura))
            {
                janela.Mostrar(JanelaDeRefinamentoDeShaftsTests.Propostas().Original);
                var alto = Janela.Todos<StackPanel>(janela.Raiz).Single(p => AutomationProperties.GetAutomationId(p) == "AltoDaLista");
                alto.Children.Cast<TextBlock>().First().Text = "Leitura incompleta em " + // numa torre, a frase tem todos os andares
                    string.Join(", ", Enumerable.Range(1, 15).Select(i => $"Pavimento {i}")) + ".";
                janela.Atualizar();
                double cabem = MenorAltura - janela.Raiz.Margin.Top - janela.Raiz.Margin.Bottom; // a raiz cresce com o que não coube
                foreach (var bloco in new FrameworkElement[] { janela.Controle<CheckBox>("Inserir também os desvios"),
                    janela.Botao("Refinar soluções"), janela.Lista, janela.Inserir, janela.Botao("Fechar") })
                    Assert.InRange(janela.Area(bloco).Bottom, 1, cabem);
                var rolagem = Janela.Todos<ScrollViewer>(janela.Raiz).Single(r => r.Content == alto);
                Assert.True(rolagem.ViewportHeight > 10 && rolagem.ScrollableHeight > 0, $"{rolagem.ViewportHeight} de {rolagem.ExtentHeight}");
            }
        });

        [Fact]
        public void ListaVaziaMostraOMotivoMaisFrequente() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new LocalAnalisado[0], new[] { Reprovado("Pilar 1"), Reprovado("Pilar 2", referencia: "Porta 9"),
                Reprovado("Pilar 3", MotivoDeDescarte.ForaDaLaje, null) }));
            Assert.Contains("Nenhum local serviu. Motivo mais comum: na frente de porta ou janela (2 de 3).", janela.Texto);
            Assert.False(janela.Lista.IsVisible);
            Assert.False(janela.Inserir.IsEnabled);
        });

        [Fact]
        public void DesatualizadoDesligaInserir() => NaJanela(janela =>
        {
            const string aviso = "O modelo ou uma escolha mudou. Analise de novo antes de inserir.";
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            janela.Clicar(janela.Caixa(0));
            Assert.DoesNotContain(aviso, janela.Texto);
            janela.Estado.Mudou();
            janela.Chamar("MostrarEstado");
            Assert.False(janela.Inserir.IsEnabled);
            Assert.True(janela.Botao("Analisar").IsEnabled);
            Assert.Contains(aviso, janela.Texto);
            Assert.Equal(new[] { "Pilar 1" }, janela.NomesNaLista);
        });

        [Fact]
        public void SoAMudancaDoUsuarioDesatualiza() => NaJanela(janela =>
        {
            void Conferir(Action mudar, FaseDaAnalise esperada)
            {
                janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
                mudar();
                Assert.Equal(esperada, janela.Estado.Fase);
            }
            foreach (Action mostrar in new Action[]
            {
                () => janela.Chamar("MostrarNiveis", Niveis, Acima, (int?)40, (int?)Analisado),
                () => janela.Chamar("MostrarNiveis", Niveis, Analisado, (int?)Acima, (int?)Abaixo),
                () => janela.Chamar("MostrarFontes", new object[] { Fontes }),
                () => janela.Chamar("MostrarPrumadas", new object[] { Prumadas }),
                () => janela.Chamar("MostrarAreas", 1, 1, 1, 1),
                () => janela.Chamar("MostrarPontos", 1),
                () => janela.Chamar("MostrarAlturas", Alturas(), Alturas()),
                () => janela.Chamar("MostrarMensagem", "texto"),
                () => janela.Clicar(janela.Caixa(0)),
                () => janela.Escolher("Ordenar por", "Vigas"),
                // Valem para o próximo clique em Clicar ponto. A análise só muda quando o ponto entra.
                () => janela.Escolher("Rede do ponto", "Serviço"),
                () => janela.Digitar("DN do ponto (mm)", "75"),
            }) Conferir(mostrar, FaseDaAnalise.ComResultado);
            foreach (Action mudar in new Action[]
            {
                () => janela.Escolher("De baixo", "Nenhum"),
                () => janela.Escolher("Arquitetura", "Ignorar"),
                () => janela.Digitar("Descida da curva (mm)", "90"),
                () => janela.Digitar("Pé-direito do pavimento analisado (m)", "2,60"),
                () => janela.Clicar(janela.Controle<CheckBox>("Usar em todo o pavimento: Pé-direito do pavimento analisado")),
            })
            {
                Conferir(mudar, FaseDaAnalise.Desatualizada);
                Assert.Contains("Analise de novo antes de inserir.", janela.Texto);
            }
        });

        [Fact]
        public void DuranteOCalculoSoCancelarEFecharFicamLigados() => NaJanela(janela =>
        {
            string[] Ligados() => Janela.Todos<Control>(janela.Raiz).Where(c => c.IsVisible && c.IsEnabled && c.Focusable &&
                (c is Button || c is TextBox || c is ComboBox || c is CheckBox || c is DataGrid)).Select(Janela.NomeDe).ToArray();
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            janela.Selecionar(janela.Lista, 0);
            janela.Chamar("MostrarPontos", 2);
            janela.Estado.Iniciar();
            janela.Chamar("MostrarEstado");
            janela.Chamar("MostrarProgresso", 0.4);
            Assert.Equal(new[] { "Cancelar", "Fechar" }, Ligados());
            Assert.Contains("Calculando…", janela.Texto);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(
                Janela.Todos<TextBlock>(janela.Raiz).Single(t => t.Text == "Calculando…")));
            Assert.Equal(0.4, janela.Controle<ProgressBar>("Progresso do cálculo").Value);
            Assert.True(janela.Controle<ProgressBar>("Progresso do cálculo").IsVisible);
            Assert.Null(janela.Selecionados.Last()); // a lista antiga saiu, e o desenho dela também

            janela.Clicar("Cancelar");
            Assert.Equal(new[] { "CancelarCalculo" }, janela.Pedidos);
            janela.Estado.Cancelar();
            janela.Chamar("MostrarEstado");
            Assert.Equal(new[] { "Cancelar", "Fechar" }, Ligados()); // o cálculo ainda roda
            Assert.Contains("Cancelando…", janela.Texto);
            Assert.True(janela.Controle<ProgressBar>("Progresso do cálculo").IsVisible);

            janela.Estado.Terminar(false);
            janela.Chamar("MostrarEstado");
            Assert.True(janela.Botao("Analisar").IsEnabled);
            Assert.False(janela.Botao("Cancelar").IsEnabled);
            Assert.DoesNotContain("Cancelando…", janela.Texto);
            Assert.False(janela.Controle<ProgressBar>("Progresso do cálculo").IsVisible);
        });

        /// <summary>"Nenhum local serviu" escondia que o motivo era não haver aparelho, ou ele não ter lugar.</summary>
        [Fact]
        public void AListaVaziaDoTipoContaOsAparelhosEApontaOsAvisos() => NaTorre(janela =>
        {
            PorAparelho(janela);
            const string resumo = "Lidos: nenhum. Clicados: nenhum. Sem lugar: 0.", louca = "Projeto aberto: está em Ignorar e tem louças.";
            janela.Mostrar((ResultadoDaAnalise)Activator.CreateInstance(typeof(ResultadoDaAnalise), Membros, null, new object[]
                { new LocalAnalisado[0], new LocalAnalisado[0], new string[0], new[] { louca }, Alturas(), null, resumo }, null));
            Assert.Contains(resumo + " Veja o motivo em Avisos da análise.", janela.Texto);
            Assert.Contains("Avisos da análise\n" + louca, janela.Texto);
            Assert.DoesNotContain("Nenhum local serviu", janela.Texto);
        });

        /// <summary>A lista some enquanto o cálculo roda, e o cancelamento a devolve com as marcas e com o plano aceito.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CancelarDevolveAListaComAsMarcas(bool mudou) => NaTorre(janela =>
        {
            PorAparelho(janela);
            var estudo = JanelaDeRefinamentoDeShaftsTests.Propostas();
            var aplicado = estudo.Aplicar(estudo.Alteracoes);
            janela.Mostrar(aplicado);
            janela.Clicar(janela.Caixa(0));
            var celulas = janela.Celulas(janela.Lista)[0];
            var marcado = Assert.Single(janela.Marcados);
            janela.Selecionar(janela.Lista, 0);

            Assert.True(janela.Estado.Iniciar());
            janela.Chamar("MostrarEstado");
            janela.Atualizar();
            Assert.False(janela.Lista.IsVisible);
            Assert.Null(janela.Selecionados.Last());
            if (mudou) janela.Estado.Mudou();
            Assert.True(janela.Estado.Cancelar());
            janela.Estado.Terminar(false);
            janela.Chamar("MostrarEstado");
            janela.Atualizar();

            Assert.True(janela.Lista.IsVisible);
            Assert.Equal(celulas, janela.Celulas(janela.Lista)[0]);
            Assert.Same(marcado, Assert.Single(janela.Marcados));
            Assert.Equal(!mudou, janela.Inserir.IsEnabled);
            Assert.Equal(!mudou, janela.Botao("Refinar soluções").IsEnabled);
            Assert.Equal(mudou, janela.Texto.Contains("Analise de novo antes de inserir."));
            Assert.Contains("Transições do pavimento", janela.Texto);
        });

        [Fact]
        public void SoUmBotaoEAzulODoProximoPasso() => NaJanela(janela =>
        {
            string[] Azuis() => Janela.Todos<Button>(janela.Raiz)
                .Where(b => ((SolidColorBrush)b.Background).Color == Color.FromRgb(0x3D, 0x6B, 0xDB))
                .Select(b => $"{b.Content}".Split(' ')[0]).ToArray();
            Assert.Equal(new[] { "Analisar" }, Azuis());
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            Assert.Equal(new[] { "Inserir" }, Azuis());
            janela.Estado.Mudou();
            janela.Chamar("MostrarEstado");
            Assert.Equal(new[] { "Analisar" }, Azuis());
            janela.Mostrar(Resultado(new[] { Reprovado("Pilar 1") })); // nada para marcar
            Assert.Equal(new[] { "Analisar" }, Azuis());
        });

        [Fact]
        public void AMensagemFicaAteSerTrocadaOuLimpa() => NaJanela(janela =>
        {
            janela.Chamar("MostrarMensagem", "Termine o comando ativo no Revit.");
            Assert.Contains("Termine o comando ativo no Revit.", janela.Texto);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(
                Janela.Todos<TextBlock>(janela.Raiz).Single(t => t.Text == "Termine o comando ativo no Revit.")));
            janela.Chamar("MostrarMensagem", new object[] { null });
            Assert.DoesNotContain("Termine o comando ativo no Revit.", janela.Texto);
        });

        [Fact]
        public void SelecionarUmaLinhaMostraODetalheEAvisaASessao() => NaJanela(janela =>
        {
            LocalAnalisado viavel = Viavel("Pilar 1", vigas: 2, paredes: 1, avisos: "Confira o forro."), reprovado = Reprovado("Pilar 9");
            janela.Mostrar(Resultado(new[] { viavel, Viavel("Pilar 2") }, new[] { reprovado }));
            Assert.DoesNotContain("Confira o forro.", janela.Texto);
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains("Confira o forro.", janela.Texto);
            Assert.Contains("Vigas: Viga 1, Viga 2", janela.Texto);
            Assert.Contains("Paredes atravessadas: Parede 1", janela.Texto);
            janela.Escolher("Ordenar por", "Sobra (cm)"); // a mesma linha continua escolhida
            Assert.Equal(new[] { viavel }, janela.Selecionados);

            janela.Controle<Expander>("Descartados (1)").IsExpanded = true;
            janela.Atualizar();
            janela.Selecionar(janela.Controle<DataGrid>("Descartados"), 0);
            Assert.Equal(new[] { viavel, reprovado }, janela.Selecionados); // sem nulo no meio
            Assert.Null(janela.Lista.SelectedItem);
            Assert.DoesNotContain("Confira o forro.", janela.Texto);
            janela.Selecionar(janela.Lista, 0);
            Assert.Null(janela.Controle<DataGrid>("Descartados").SelectedItem);
            janela.Selecionar(janela.Lista, -1);
            Assert.Equal(new[] { viavel, reprovado, viavel, null }, janela.Selecionados);
        });

        [Fact]
        public void OReprovadoDizACausaNaLinhaEOQueFazerNoDetalhe() => NaJanela(janela =>
        {
            const string causa = "Nenhuma rota de Esgoto 501 até o shaft.";
            janela.Mostrar(Resultado(new[] { Reprovado("Pilar 1", MotivoDeDescarte.SemRota, "Esgoto 501") }));
            Assert.Equal(causa, janela.Celulas(janela.Lista)[0][6]);
            Assert.Contains("Escolha uma linha para ver avisos, vigas, paredes e, no reprovado, o que fazer.", janela.Texto);
            Assert.DoesNotContain("Confira no caminho", janela.Texto);
            janela.Selecionar(janela.Lista, 0);
            Assert.Contains(causa + " Confira no caminho ", janela.Texto);
        });

        [Fact]
        public void PendenciasEAvisosFicamSeparados() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }, null, "Elemento 7 ilegível.", "Nenhuma viga foi lida."));
            int pendencias = janela.Texto.IndexOf("Resultado não conferido", StringComparison.Ordinal);
            int avisos = janela.Texto.IndexOf("Avisos da análise", StringComparison.Ordinal);
            Assert.InRange(janela.Texto.IndexOf("Elemento 7 ilegível.", StringComparison.Ordinal), pendencias, avisos);
            Assert.True(janela.Texto.IndexOf("Nenhuma viga foi lida.", StringComparison.Ordinal) > avisos);
            Assert.Contains("1 local na lista. Resultado não conferido: veja as pendências. " +
                "Leia os avisos da análise, abaixo dos descartados.", janela.Texto);
            Assert.Contains("O comprimento não inclui ventilação do desvio, inspeção nem dimensionamento do tubo. " +
                "A rota é um estudo: as curvas e as conexões se conferem no lançamento.", janela.Texto);
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }, aviso: "Nenhuma viga foi lida."));
            Assert.Contains("1 local na lista. Leia os avisos da análise, abaixo dos descartados.", janela.Texto);
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }, pendencia: "Elemento 7 ilegível."));
            Assert.DoesNotContain("avisos da análise", janela.Texto);
        });

        [Fact]
        public void CliquesNoMesmoLugarDizemQueDividemALinha() => NaJanela(janela =>
        {
            var ponto = new LocalDeShaft(new Ponto(1000, 0, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(210, 210), "Pilar 1", 0, true);
            ResultadoDaAnalise comUmPonto = Resultado(new[] { Viavel(ponto, 8, 150, 0, 0), Viavel("Pilar 2") });
            janela.Chamar("MostrarPontos", 2);
            janela.Mostrar(comUmPonto);
            Assert.Contains("2 locais na lista. Cliques de Meu ponto no mesmo lugar dividem a linha.", janela.Texto);
            janela.Chamar("MostrarPontos", 1);
            janela.Mostrar(comUmPonto);
            Assert.DoesNotContain("dividem a linha", janela.Texto);
        });

        [Fact]
        public void MilDescartadosAparecemEmMenosDeMeioSegundo() => NaJanela(janela =>
        {
            var grupo = Janela.Todos<Expander>(janela.Raiz).Single();
            void Abrir(int descartados)
            {
                janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") },
                    Enumerable.Range(1, descartados).Select(i => Reprovado($"Pilar {i}")).ToArray()));
                Assert.Equal($"Descartados ({descartados})", grupo.Header);
                Assert.False(grupo.IsExpanded);
                grupo.IsExpanded = true;
                janela.Atualizar();
            }
            Abrir(2); // a primeira tabela paga também a carga do WPF
            grupo.IsExpanded = false;
            var relogio = Stopwatch.StartNew();
            Abrir(1138);
            Assert.InRange(relogio.ElapsedMilliseconds, 0, 500);
            var tabela = janela.Controle<DataGrid>("Descartados");
            Assert.Equal(1138, tabela.Items.Count);
            Assert.InRange(Janela.Linhas(tabela).Length, 2, 40); // só as visíveis
            Assert.Equal(new[] { "Pilar 1, face norte", "Na frente de Porta 221, a menos de 60 cm." }, janela.Celulas(tabela)[0]);
        });

        [Fact]
        public void EscNaJanelaPedeParaFecharEmQualquerLugar() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            foreach (UIElement onde in new UIElement[] { janela.Raiz, janela.Controle<TextBox>("Largura (m)"),
                janela.Controle<ComboBox>("De cima"), Janela.Todos<DataGridCell>(janela.Lista).First() })
            {
                janela.Pedidos.Clear();
                janela.Tecla(onde, Key.Escape);
                Assert.Equal(new[] { "Fechar" }, janela.Pedidos);
                Assert.Equal(Visibility.Hidden, janela.Alvo.Visibility);
            }
        });

        [Fact]
        public void EscComCalculoEmCursoPedeSoOCancelamento() => NaJanela(janela =>
        {
            janela.Estado.Iniciar();
            janela.Chamar("MostrarEstado");
            Visibility antes = janela.Alvo.Visibility;
            janela.Tecla(janela.Raiz, Key.Escape);
            Assert.Equal(new[] { "CancelarCalculo" }, janela.Pedidos);
            Assert.Equal(antes, janela.Alvo.Visibility);
            janela.Estado.Cancelar(); // o cálculo ainda roda: o segundo Esc não fecha
            janela.Tecla(janela.Raiz, Key.Escape);
            Assert.Equal(new[] { "CancelarCalculo", "CancelarCalculo" }, janela.Pedidos);
            Assert.Equal(antes, janela.Alvo.Visibility);
        });

        [Fact]
        public void EscComListaSuspensaAbertaEDaLista() => NaJanela(janela =>
        {
            var lista = janela.Controle<ComboBox>("De cima");
            lista.Template = new ControlTemplate(typeof(ComboBox)); // sem o pop-up, que apareceria na tela
            lista.IsDropDownOpen = true;
            Assert.True(lista.IsDropDownOpen);
            janela.Tecla(lista, Key.Escape);
            Assert.False(lista.IsDropDownOpen);
            Assert.Empty(janela.Pedidos);
            janela.Tecla(lista, Key.Escape);
            Assert.Equal(new[] { "Fechar" }, janela.Pedidos);
        });

        [Fact]
        public void OXNaoFechaSozinho() => NaJanela(janela =>
        {
            bool fechou = false;
            janela.Alvo.Closed += (_, __) => fechou = true;
            janela.Alvo.Close();
            janela.Clicar("Fechar");
            Assert.Equal(new[] { "Fechar", "Fechar" }, janela.Pedidos);
            Assert.Equal(Visibility.Hidden, janela.Alvo.Visibility);
            Assert.False(fechou);
            janela.Chamar("Encerrar");
            Assert.True(fechou);
            Assert.Equal(2, janela.Pedidos.Count);
        });

        [Fact]
        public void OTabPassaPorTudoNaOrdemDaTela() => NaJanela(janela =>
        {
            janela.Chamar("MostrarAreas", 1, 1, 1, 0);
            janela.Chamar("MostrarPontos", 1);
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1"), Viavel("Pilar 2") }, new[] { Reprovado("Pilar 3"), Reprovado("Pilar 4") }));
            Janela.Todos<Expander>(janela.Raiz).Single().IsExpanded = true;
            janela.Escolher("Ordenar por", "Local");
            janela.Clicar(janela.Caixa(0));
            janela.Selecionar(janela.Lista, 1);

            var ordem = new[] { "Nível analisado", "De cima", "De baixo", EsgotoSaiEm, "Arquitetura", "Estrutura",
                "Selecionar tubos: Prumadas", "Clicar ponto: Prumadas", "Limpar: Prumadas", "Rede do ponto", "DN do ponto (mm)",
                "Escolher: Sem shaft", "Limpar: Sem shaft", "Escolher: Sem shaft e sem tubo", "Limpar: Sem shaft e sem tubo",
                "Escolher: Destino, opcional", "Limpar: Destino, opcional", "Ler alturas",
                "Pé-direito do pavimento analisado (m)", "Usar em todo o pavimento: Pé-direito do pavimento analisado",
                "Altura até a laje do pavimento analisado (m)", "Usar em todo o pavimento: Altura até a laje do pavimento analisado",
                "Pé-direito do pavimento de baixo (m)", "Usar em todo o pavimento: Pé-direito do pavimento de baixo",
                "Altura até a laje do pavimento de baixo (m)", "Usar em todo o pavimento: Altura até a laje do pavimento de baixo",
                "Largura (m)", "Profundidade (m)", "Declividade (%)", "Descida da curva (mm)",
                "Analisar", "Meu ponto", "Limpar pontos (1)", "Ordenar por", "Decrescente",
                "Pilar 2, face norte", // a tabela é uma parada só, na linha escolhida
                "Detalhes do resultado", "Descartados (2)", "Pilar 3, face norte", "Inserir marcados (1)", "Fechar" };
            string[] Percorrer(FocusNavigationDirection sentido) => ordem.Select(_ =>
            {
                string nome = Janela.NomeDe(janela.Foco);
                janela.Tab(sentido);
                return nome;
            }).ToArray();
            janela.Focar(janela.Controle<ComboBox>("Nível analisado"));
            Assert.Equal(ordem, Percorrer(FocusNavigationDirection.Next));
            janela.Focar(janela.Botao("Fechar"));
            Assert.Equal(ordem.Reverse(), Percorrer(FocusNavigationDirection.Previous));
        });

        [Fact]
        public void NoTecladoAsSetasAndamNaTabelaEOEspacoMarca() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1"), Viavel("Pilar 2") }));
            janela.Focar(janela.Controle<ComboBox>("Ordenar por"));
            janela.Tab(FocusNavigationDirection.Next);
            janela.Tecla(janela.Foco, Key.Space); // na linha do foco, mesmo sem nenhuma escolhida
            Assert.Equal(new[] { "Pilar 1" }, janela.Marcados.Select(l => l.Local.Apoio));
            janela.Tecla(janela.Foco, Key.Down);
            Assert.Equal("Pilar 2", Assert.Single(janela.Selecionados).Local.Apoio);
            janela.Tecla(janela.Foco, Key.Space);
            Assert.Equal(new[] { "Pilar 1", "Pilar 2" }, janela.Marcados.Select(l => l.Local.Apoio));
        });

        [Fact]
        public void OFocoDoBotaoQueDesligaVaiParaOProximoPasso() => NaJanela(janela =>
        {
            janela.Focar(janela.Botao("Limpar: Prumadas"));
            janela.Chamar("MostrarPrumadas", new object[] { new PrumadaDeEntrada[0] });
            Assert.Same(janela.Botao("Clicar ponto: Prumadas"), janela.Foco);
            janela.Chamar("MostrarPrumadas", new object[] { Prumadas });
            janela.Focar(janela.Botao("Ler alturas"));
            janela.Chamar("MostrarAlturas", Alturas(), null);
            Assert.Same(janela.Controle<TextBox>("Pé-direito do pavimento analisado (m)"), janela.Foco);

            janela.Focar(janela.Botao("Analisar"));
            janela.Estado.Iniciar();
            janela.Chamar("MostrarEstado");
            Assert.Same(janela.Botao("Cancelar"), janela.Foco);
            janela.Estado.Cancelar();
            janela.Chamar("MostrarEstado");
            Assert.Same(janela.Botao("Cancelar"), janela.Foco);
            janela.Estado.Terminar(false);
            janela.Chamar("MostrarEstado");
            Assert.Same(janela.Botao("Analisar"), janela.Foco);

            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") }));
            janela.Clicar(janela.Caixa(0));
            janela.Focar(janela.Inserir);
            janela.Chamar("MostrarResultado", Resultado(new[] { Viavel("Pilar 1", jaInserido: "SH-01") }));
            Assert.Same(janela.Controle<ComboBox>("Ordenar por"), janela.Foco); // o alto da lista, onde o código apareceu
        });

        [Fact]
        public void ARodaDoMouseRolaOsAjustesSemTrocarAOpcao() => EmSta(() =>
        {
            using (var janela = new Janela(MenorAltura)) // baixa: sobra o que rolar em cada passo
            {
                var nivel = janela.Controle<ComboBox>("Nível analisado");
                ScrollViewer rolagem = Janela.Todos<ScrollViewer>(janela.Raiz).First();
                janela.Focar(nivel); // como fica depois de escolher
                janela.Rodar(nivel);
                Assert.Equal("Pavimento 2", nivel.SelectedItem.ToString());
                double antes = rolagem.VerticalOffset;
                Assert.True(antes > 0);

                Assert.True(Mouse.Capture(nivel)); // aberta, a lista prende o mouse, e a roda é dela
                janela.Rodar(nivel);
                Assert.Equal(antes, rolagem.VerticalOffset);
                Mouse.Capture(null);
                janela.Rodar(nivel);
                Assert.True(rolagem.VerticalOffset > antes);
            }
        });

        [Fact]
        public void NaMenorTelaAnalisarAListaEInserirFicamAVista() => EmSta(() =>
        {
            using (var janela = new Janela(MenorAltura))
            {
                janela.Chamar("MostrarAreas", 1, 1, 1, 1);
                janela.Mostrar(Resultado(Enumerable.Range(1, 8).Select(i => Viavel($"Pilar {i}")).ToArray(), new[] { Reprovado("Pilar 9") },
                    "Texto", "Texto"));
                foreach (FrameworkElement bloco in new FrameworkElement[]
                    { janela.Botao("Analisar"), janela.Lista, janela.Inserir, janela.Botao("Fechar") })
                    Assert.InRange(janela.Area(bloco).Bottom, 1, janela.Raiz.ActualHeight);
                Assert.True(janela.Area(Janela.Linhas(janela.Lista)[2]).Bottom <= janela.Area(janela.Lista).Bottom,
                    "Menos de três linhas à vista.");
            }
        });

        /// <summary>Duas, e não as três da lista sem a coluna: com ela, cada linha tem dois textos de altura. A primeira cabe inteira. Da
        /// segunda se lê tudo, e só a borda passa do fim da lista.</summary>
        [Fact]
        public void NaMenorTelaComRetoAteDuasLinhasFicamAVista() => EmSta(() =>
        {
            using (var janela = new Janela(MenorAltura))
            {
                janela.Mostrar(Resultado(Enumerable.Range(1, 8).Select(i => QueDesce($"Pilar {i}", 4)).ToArray(),
                    new[] { Reprovado("Pilar 9") }, "Texto", "Texto"));
                foreach (FrameworkElement bloco in new FrameworkElement[]
                    { janela.Botao("Analisar"), janela.Lista, janela.Inserir, janela.Botao("Fechar") })
                    Assert.InRange(janela.Area(bloco).Bottom, 1, janela.Raiz.ActualHeight);
                DataGridRow[] linhas = Janela.Linhas(janela.Lista);
                Assert.True(janela.Area(linhas[0]).Bottom <= janela.Area(janela.Lista).Bottom, "Nenhuma linha inteira à vista.");
                TerminaAVista(janela, linhas[1]);
            }
        });

        /// <summary>Rolando de linha em linha, o fim do motivo de um recusado, mais alto que a lista, nunca apareceria.</summary>
        [Fact]
        public void NaMenorTelaALinhaMaisAltaQueAListaSeLeInteira() => EmSta(() =>
        {
            using (var janela = new Janela(MenorAltura))
                // Sem a coluna, com ela e de novo sem.
                foreach (LocalAnalisado outro in new[] { Viavel("Pilar 1"), QueDesce("Pilar 1", 4), Viavel("Pilar 1") })
                {
                    janela.Mostrar(Resultado(new[] { outro, Analisar(Lugar(null, doUsuario: true),
                        new VerificacaoDoLocal(MotivoDeDescarte.SemQueda, "Esgoto 501", null, new string[0])) }, pendencia: "Texto"));
                    Janela.Todos<ScrollViewer>(janela.Lista).First().ScrollToEnd();
                    janela.Atualizar();
                    DataGridRow recusada = Janela.Linhas(janela.Lista).Last();
                    Assert.True(recusada.ActualHeight > janela.Lista.ActualHeight);
                    TerminaAVista(janela, recusada);
                }
        });

        private static void TerminaAVista(Janela janela, DataGridRow linha) => Assert.All(Janela.Todos<TextBlock>(linha),
            texto => Assert.True(janela.Area(texto).Bottom <= janela.Area(janela.Lista).Bottom, texto.Text));

        [Fact]
        public void ComRetoAteNenhumaPalavraDaListaQuebraNoMeio() => NaJanela(janela =>
        {
            LocalAnalisado Recusado(MotivoDeDescarte motivo, string referencia) => Analisar(Lugar("Parede 22105", 1, 1, true),
                new VerificacaoDoLocal(motivo, referencia, null, new string[0]));
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1") })); // a lista de antes não deixa as colunas mais largas
            janela.Mostrar(Resultado(new[]
            {
                QueDesce(Viavel("Parede 22105", sobraMm: -135.8, jaInserido: "SH-01", avisos: "Texto"), 4), QueDesce("Pilar 1234567", 2),
                Recusado(MotivoDeDescarte.VigaDoPiso, "Viga 1234"), Recusado(MotivoDeDescarte.SemQueda, "Esgoto 501"),
            }, pendencia: "Texto"));
            Assert.Equal(Visibility.Visible, Janela.Todos<ScrollViewer>(janela.Lista).First().ComputedVerticalScrollBarVisibility);
            NenhumaPalavraDaListaQuebraNoMeio(janela);
        });

        private static void NenhumaPalavraDaListaQuebraNoMeio(Janela janela)
        {
            foreach (object linha in janela.Lista.Items)
            {
                janela.Lista.ScrollIntoView(linha); // fora da vista, ela não tem texto
                janela.Atualizar();
                foreach (TextBlock texto in Janela.Todos<TextBlock>(janela.Lista.ItemContainerGenerator.ContainerFromItem(linha))
                    .Where(t => t.TextWrapping == TextWrapping.Wrap))
                    foreach (string palavra in texto.Text.Split(' ', '\n'))
                    {
                        var sozinha = new TextBlock { Text = palavra, FontFamily = texto.FontFamily, FontSize = texto.FontSize };
                        sozinha.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        Assert.True(sozinha.DesiredSize.Width <= texto.ActualWidth, palavra);
                    }
            }
        }

        /// <summary>Com pendência, toda linha diz "não conferido", com a vírgula quando há mais o que dizer. Das faces, "sudoeste" é a
        /// que pede mais largura, e só cabe com a rota de texto estreito: "20,0" já alarga a coluna dela e aperta Local.</summary>
        [Fact]
        public void NaJanelaMaisEstreitaOsTitulosEAsPalavrasDaListaCabem() => NaJanela(janela =>
        {
            janela.Raiz.Width -= janela.Alvo.Width - janela.Alvo.MinWidth;
            janela.Mostrar(Resultado(Enumerable.Range(1, 20).Select(i => QueDesce(
                Viavel(Lugar($"Pilar {i}", 1, -1), 12.4, 150, 0, 0, avisos: "Texto"), 2)).ToArray(), pendencia: "Texto"));
            Assert.Empty(Janela.Todos<DataGridColumnHeader>(janela.Lista).SelectMany(Janela.Todos<TextBlock>)
                .Where(titulo => LayoutInformation.GetLayoutClip(titulo) != null).Select(titulo => titulo.Text));
            Assert.Equal(Visibility.Collapsed, Janela.Todos<ScrollViewer>(janela.Lista).First().ComputedHorizontalScrollBarVisibility);
            NenhumaPalavraDaListaQuebraNoMeio(janela);
        });

        [Theory]
        [InlineData(2000, 1500)]
        [InlineData(700, 300)] // mais baixo que a janela: o que fica à vista é a barra de título
        public void AbreNoCantoDireitoDoRevit(int largura, int altura) => EmSta(() =>
        {
            using (var revit = new HwndSource(new HwndSourceParameters("Revit", largura, altura) { WindowStyle = Janela.SemMoldura,
                PositionX = 100, PositionY = 50 }))
            {
                Window janela = Janela.Criar(revit.Handle, new EstadoDeShafts());
                IntPtr tela = new WindowInteropHelper(janela).EnsureHandle();
                Assert.True(GetWindowRect(tela, out Retangulo area));
                Assert.Equal(100 + largura, area.Direita);
                Assert.Equal(Math.Max(50, 50 + altura - (area.Base - area.Topo)), area.Topo);
                janela.GetType().GetMethod("Encerrar", Membros).Invoke(janela, null);
            }
        });

        private struct Retangulo { public int Esquerda, Topo, Direita, Base; }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr janela, out Retangulo area);

        // Ferramenta de inspeção, não verifica nada: com HIDRO_RETRATO_SHAFTS (pasta de saída), grava a janela em PNG, com dados
        // fictícios, para conferência visual.
        [Fact]
        public void RetrataAJanela()
        {
            string pasta = Environment.GetEnvironmentVariable("HIDRO_RETRATO_SHAFTS");
            if (string.IsNullOrEmpty(pasta)) return;
            void Retratar(string nome, Action<Janela> preparar, int altura = 860, double escala = 1) => EmSta(() =>
            {
                using (var janela = new Janela(altura))
                {
                    janela.Chamar("MostrarFontes", new object[] { new[] { ("p", "Projeto aberto", PapelDaFonte.Ignorar),
                        ("a", "Arquitetura", PapelDaFonte.Arq), ("e", "Estrutura", PapelDaFonte.Est),
                        ("r", "Estrutura, revisão anterior (descarregado)", PapelDaFonte.Ignorar) } });
                    preparar(janela);
                    var imagem = new RenderTargetBitmap((int)(Janela.Largura * escala), (int)(altura * escala), 96 * escala, 96 * escala,
                        PixelFormats.Pbgra32);
                    var fundo = new DrawingVisual();
                    using (DrawingContext desenho = fundo.RenderOpen())
                        desenho.DrawRectangle(Brushes.White, null, new Rect(0, 0, Janela.Largura, altura));
                    imagem.Render(fundo);
                    imagem.Render(janela.Raiz);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(imagem));
                    using (FileStream arquivo = File.Create(Path.Combine(pasta, nome + ".png"))) png.Save(arquivo);
                }
            });
            void Escolher(Janela janela)
            {
                janela.Chamar("MostrarPrumadas", new object[] { new[] { Prumada("Esgoto 501", RedeDaPrumada.Esgoto),
                    Prumada("Gordura 502", RedeDaPrumada.Gordura), Prumada("Ventilação 503", RedeDaPrumada.Ventilacao) } });
                janela.Chamar("MostrarAreas", 2, 1, 1, 12);
                janela.Chamar("MostrarPontos", 2);
                janela.Chamar("MostrarAlturas", Alturas(), Alturas());
            }
            void ComLocais(Janela janela, Func<LocalAnalisado, int, LocalAnalisado> cada)
            {
                Escolher(janela);
                janela.Mostrar(Resultado(new[]
                {
                    Viavel(Lugar("Pilar 1234"), 12.4, 150, 0, 1), Viavel(Lugar("Pilar 1234", 0, 1), 12.9, 142, 0, 1),
                    Viavel(Lugar("Parede 22105", 1, 1), 14.1, 85, 1, 2),
                    Viavel(Lugar("Pilar 1240", 1, 0), 15, 19.97, 1, 2, null, "A sobra é de 19 mm: confira na obra antes de aprovar."),
                    Viavel(Lugar("Parede 22150, parte 2", -1, 1), 16.8, 30, 2, 3),
                    Viavel(Lugar("Pilar 1251", 0, -1), 17.3, -135.8, 2, 1, null,
                        "O forro precisa baixar 136 mm na rota.", "Passa sob duas vigas.", "Atravessa parede de vedação."),
                    Viavel(Lugar("Pilar 1234", 0, -1, true), 13.2, 121, 0, 1, "SH-01"),
                    Analisar(Lugar(null, doUsuario: true),
                        new VerificacaoDoLocal(MotivoDeDescarte.PortaOuJanela, "Porta 221", null, new string[0])),
                }.Select(cada).ToList(), Enumerable.Range(1, 41).Select(i => Reprovado($"Parede {22000 + i}")).ToArray()));
                janela.Clicar(janela.Caixa(0));
                janela.Selecionar(janela.Lista, 5);
            }
            void ComResultado(Janela janela) => ComLocais(janela, (local, _) => local);
            void ComASaida(Janela janela)
            {
                janela.Chamar("MostrarNiveis", Torre, 5, (int?)6, (int?)4);
                janela.Chamar("MostrarPavimentos", PavimentosDaTorre());
                janela.Escolher(EsgotoSaiEm, "teto: Subsolo");
                int[] vencidos = { 4, 4, 3, 3, 2, 2, 1 };
                ComLocais(janela, (local, i) => local.Viavel ? QueDesce(local, vencidos[i],
                    new ObstaculoDaDescida(MotivoDaDescida.Bancada, "bancada 31 (ARQ)", null, "Tipo 2")) : local);
            }
            void Rolar(Janela janela, string campo) { janela.Controle<TextBox>(campo).BringIntoView(); janela.Atualizar(); }
            Retratar("1-ao-abrir", janela => janela.Chamar("MostrarPrumadas", new object[] { new PrumadaDeEntrada[0] }));
            Retratar("2-pe-direito-faltando", janela =>
            {
                Escolher(janela);
                janela.Chamar("MostrarAlturas", Alturas(comForro: false), Alturas());
                Rolar(janela, "Altura até a laje do pavimento de baixo (m)");
            });
            Retratar("3-calculando", janela =>
            {
                Escolher(janela);
                janela.Estado.Iniciar();
                janela.Chamar("MostrarEstado");
                janela.Chamar("MostrarProgresso", 0.6);
            });
            Retratar("4-com-resultado", ComResultado);
            Retratar("5-desatualizada", janela => { ComResultado(janela); janela.Digitar("Descida da curva (mm)", "100"); });
            Retratar("6-lista-vazia", janela =>
            {
                Escolher(janela);
                janela.Mostrar(Resultado(new LocalAnalisado[0], Enumerable.Range(1, 60).Select(i => Reprovado($"Parede {22000 + i}",
                    i <= 41 ? MotivoDeDescarte.PortaOuJanela : MotivoDeDescarte.SemQueda, i <= 41 ? "Porta 221" : "Esgoto 501")).ToArray(),
                    "Nenhuma laje foi lida no pavimento de baixo."));
                Janela.Todos<Expander>(janela.Raiz).Single().IsExpanded = true;
                janela.Atualizar();
            });
            Retratar("7-altura-640", ComResultado, 601);
            Retratar("8-altura-1000", ComResultado, 961);
            Retratar("9-escala-150", ComResultado, 601, 1.5);
            Retratar("10-menor-tela", ComResultado, MenorAltura, 1.5);
            Retratar("11-campo-invalido", janela =>
            {
                Escolher(janela);
                janela.Digitar("Largura (m)", "0,5 m");
                janela.Digitar("Pé-direito do pavimento de baixo (m)", "260");
                Rolar(janela, "Descida da curva (mm)");
            });
            Retratar("12-com-a-saida", ComASaida);
            Retratar("13-com-a-saida-menor-tela", ComASaida, MenorAltura, 1.5);
            void ComLugares(Janela janela)
            {
                janela.Chamar("MostrarNiveis", Torre, 5, (int?)6, (int?)4);
                janela.Chamar("MostrarPavimentos", PavimentosDaTorre());
                janela.Escolher(EsgotoSaiEm, "teto: Subsolo");
                janela.Mostrar(Resultado(new[] { DoTipo(1), DoTipo(2, 2), DoTipo(2, 3, segunda: true),
                    DoTipo(3, inserido: "SH-04"), DoTipo(4, aviso: "vão fechado na arquitetura: confira se é shaft"),
                    DoTipo(1, perto: true), DoTipo(2, perto: true) }));
                janela.Clicar(janela.Caixa(0));
                janela.Selecionar(janela.Lista, 1);
            }
            Retratar("14-por-aparelho", ComLugares);
            Retratar("15-por-aparelho-menor-tela", ComLugares, MenorAltura, 1.5);
            void ComAparelhos(Janela janela)
            {
                janela.Chamar("MostrarNiveis", Torre, 5, (int?)6, (int?)4);
                janela.Chamar("MostrarPavimentos", PavimentosDaTorre());
                PorAparelho(janela);
                janela.Chamar("MostrarAparelhos", new[] { 5, 5 });
            }
            Retratar("16-aparelhos", ComAparelhos);
            Retratar("17-aparelhos-menor-tela", ComAparelhos, MenorAltura, 1.5);
        }

        [Fact]
        public void CadaControleTemNomeParaOLeitorDeTela() => NaJanela(janela =>
        {
            janela.Mostrar(Resultado(new[] { Viavel("Pilar 1"), Viavel("Pilar 2", 7, jaInserido: "SH-01") },
                new[] { Reprovado("Pilar 3") }));
            Assert.DoesNotContain(Janela.Todos<Control>(janela.Raiz).Where(c => c.IsVisible && c.IsTabStop && c.Focusable &&
                (c is ButtonBase || c is TextBox || c is ComboBox || c is DataGrid || c is ScrollViewer || c is ProgressBar)),
                c => string.IsNullOrWhiteSpace(Janela.NomeDe(c)));
            Assert.Equal("Marcar Pilar 1, face norte", Janela.NomeDe(janela.Caixa(0)));
            Assert.Equal(new[] { "Pilar 1, face norte   12,4 m   0 vigas   sobra 15 cm",
                "Pilar 2, face norte   7,0 m   0 vigas   sobra 15 cm   já inserido: SH-01" }, UIElementAutomationPeer
                .CreatePeerForElement(janela.Lista).GetChildren().OfType<DataGridItemAutomationPeer>().Select(l => l.GetName()));
        });
    }
}
