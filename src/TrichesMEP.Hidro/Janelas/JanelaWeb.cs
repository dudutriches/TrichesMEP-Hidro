using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Servicos;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>
    /// Janela WPF com WebView2 que mostra uma página de ui\ (servida em https://trichesmep-hidro.localhost/) e troca
    /// mensagens JSON com o C#: "pronto" recebe a carga inicial; os demais comandos vão ao RoteadorMensagens
    /// e a resposta volta à página. DeveFechar é consultado depois de cada resposta.
    /// </summary>
    public sealed class JanelaWeb : Window
    {
        // Com .local, cada abertura esperava ~1,3 s na navegação (log de 17/12); .localhost não espera.
        public const string Host = "trichesmep-hidro.localhost";
        private const string Origem = "https://" + Host + "/";

        // Atributos do DWM para a barra de título (Windows 10 20H1 ou mais novo; cores só no Windows 11).
        private const int DwmwaModoEscuro = 20;
        private const int DwmwaCorBorda = 34;
        private const int DwmwaCorLegenda = 35;
        private const int DwmwaCorTexto = 36;
        private const int DwmCorPadrao = unchecked((int)0xFFFFFFFF);

        private enum EstadoImpressao { Livre, Preparada, Ocupada }

        private static bool _loaderPreparado;

        private readonly Microsoft.Web.WebView2.Wpf.WebView2 _web;
        private readonly RoteadorMensagens _roteador;
        private readonly JObject _cargaInicial;
        private readonly string _paginaRelativa;
        private readonly string _pastaVersao;
        private readonly string _pastaPerfil;
        private bool _fechada;
        private EstadoImpressao _impressao;
        private bool _paginaPronta;
        private bool _confirmandoFechamento;
        private bool _fechamentoAutorizado;
        // Tempo desde a criação da janela, para o log de cada etapa da abertura.
        private readonly System.Diagnostics.Stopwatch _relogio = System.Diagnostics.Stopwatch.StartNew();

        public JanelaWeb(string titulo, string paginaRelativa, double largura, double altura,
            RoteadorMensagens roteador, JObject cargaInicial)
        {
            _roteador = roteador ?? throw new ArgumentNullException(nameof(roteador));
            _roteador.Registrar("pronto", _ => ResultadoOperacao.Sucesso());
            _cargaInicial = cargaInicial ?? new JObject();
            _paginaRelativa = (paginaRelativa ?? "").Replace('\\', '/').TrimStart('/');
            // Lida agora: se o usuário trocar de versão com a janela abrindo, ela continua com os arquivos da sua versão.
            _pastaVersao = Caminhos.PastaVersao;
            _pastaPerfil = Caminhos.Padrao().PastaWebView2;
            bool escuro = (bool?)_cargaInicial.SelectToken("dados.preferencias." + RepositorioPreferencias.ChaveDoTemaEscuro) ?? true;

            // Cabe na área de trabalho (notebook 1366x768 a 125 %: ~580 DIP de altura); o tamanho pedido vale quando couber.
            largura = Math.Min(largura, SystemParameters.WorkArea.Width);
            altura = Math.Min(altura, SystemParameters.WorkArea.Height);

            Title = titulo;
            Width = largura;
            Height = altura;
            MinWidth = largura;
            MinHeight = altura;
            // Centro da tela: com dono nativo (WindowInteropHelper), CenterOwner aplica a escala do monitor duas vezes
            // ao retângulo do Revit e, a 200 %, abria a janela no canto superior esquerdo. O dono continua valendo.
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Pincel(escuro);

            _web = new Microsoft.Web.WebView2.Wpf.WebView2
            {
                DefaultBackgroundColor = escuro ? System.Drawing.Color.FromArgb(0x14, 0x14, 0x14) : System.Drawing.Color.White
            };
            Content = _web;

            SourceInitialized += (s, e) => AplicarTemaBarra(escuro);
            Loaded += AoCarregar;
            Closing += AoTentarFechar;
            Closed += AoFechar;
        }

        /// <summary>Consultado depois de cada resposta à página; true fecha a janela.</summary>
        public Func<bool> DeveFechar { get; set; }

        /// <summary>Os relatórios usam paisagem por padrão. O memorial sempre usa A4 retrato.</summary>
        public bool ImprimirPdfEmRetrato { get; set; }

        /// <summary>Congela exclusivamente o recorte recebido e mantém a janela ocupada até restaurar a página.</summary>
        public async Task ImprimirMemorialAsync(JObject conteudo, string caminho)
        {
            var core = IniciarImpressao(novoRecorte: true);
            bool concluida = false;
            try
            {
                await PrepararPaginaAsync(core, conteudo);
                concluida = await GerarPdfAsync(core, caminho, retrato: true, fundoBranco: true);
                if (!concluida) throw new IOException("A impressão do memorial não foi concluída.");
            }
            finally { await RestaurarPaginaAsync(preservarFalha: !concluida); }
        }

        public async Task PrepararImpressaoAsync(JObject conteudo)
        {
            var core = IniciarImpressao(novoRecorte: true);
            try
            {
                await PrepararPaginaAsync(core, conteudo);
                _impressao = EstadoImpressao.Preparada;
            }
            catch
            {
                await RestaurarPaginaAsync(preservarFalha: true);
                throw;
            }
        }

        public async Task LimparImpressaoAsync()
        {
            if (_impressao == EstadoImpressao.Ocupada)
                throw new InvalidOperationException("Uma exportação PDF já está em andamento.");
            _impressao = EstadoImpressao.Ocupada;
            await RestaurarPaginaAsync(preservarFalha: false);
        }

        public Task<bool> ImprimirPdfAsync(string caminho) => ImprimirRelatorioAsync(caminho, fundoBranco: false);

        public Task<bool> ImprimirPdfFundoBrancoAsync(string caminho) => ImprimirRelatorioAsync(caminho, fundoBranco: true);

        private async Task<bool> ImprimirRelatorioAsync(string caminho, bool fundoBranco)
        {
            var anterior = _impressao;
            var core = IniciarImpressao(novoRecorte: false);
            try { return await GerarPdfAsync(core, caminho, ImprimirPdfEmRetrato, fundoBranco); }
            finally { _impressao = anterior; }
        }

        private CoreWebView2 IniciarImpressao(bool novoRecorte)
        {
            if (_fechada || _web.CoreWebView2 == null)
                throw new InvalidOperationException("A página do relatório ainda não está pronta.");
            if (_impressao == EstadoImpressao.Ocupada || (novoRecorte && _impressao == EstadoImpressao.Preparada))
                throw new InvalidOperationException("Uma exportação PDF já está em andamento.");
            _impressao = EstadoImpressao.Ocupada;
            return _web.CoreWebView2;
        }

        private static async Task PrepararPaginaAsync(CoreWebView2 core, JObject conteudo)
        {
            string script = "window.prepararImpressaoRelatorio(" + conteudo.ToString(Formatting.None) + ")";
            if (await core.ExecuteScriptAsync(script) != "true")
                throw new InvalidOperationException("A página não preparou o recorte solicitado para impressão.");
        }

        private async Task RestaurarPaginaAsync(bool preservarFalha)
        {
            try
            {
                if (!_fechada && _web.CoreWebView2 != null)
                    await _web.CoreWebView2.ExecuteScriptAsync("window.limparImpressaoRelatorio()");
            }
            catch (Exception ex) when (preservarFalha)
            {
                Log.Erro("Falha ao restaurar a página após a impressão.", ex);
            }
            finally { _impressao = EstadoImpressao.Livre; }
        }

        private async Task<bool> GerarPdfAsync(CoreWebView2 core, string caminho, bool retrato, bool fundoBranco)
        {
            var ajustes = core.Environment.CreatePrintSettings();
            ajustes.Orientation = retrato ? CoreWebView2PrintOrientation.Portrait : CoreWebView2PrintOrientation.Landscape;
            ajustes.ShouldPrintBackgrounds = true;
            ajustes.ShouldPrintHeaderAndFooter = false;
            ajustes.PageWidth = retrato ? 210d / 25.4d : 8.27;
            ajustes.PageHeight = retrato ? 297d / 25.4d : 11.69;
            ajustes.MarginTop = ajustes.MarginBottom = ajustes.MarginLeft = ajustes.MarginRight = retrato ? 0 : 0.35;
            if (!fundoBranco) return await core.PrintToPdfAsync(caminho, ajustes);

            var anterior = _web.DefaultBackgroundColor;
            try
            {
                _web.DefaultBackgroundColor = System.Drawing.Color.White;
                return await core.PrintToPdfAsync(caminho, ajustes);
            }
            finally { if (!_fechada) _web.DefaultBackgroundColor = anterior; }
        }

        /// <summary>
        /// Antes de abrir uma janela: confere se o WebView2 Runtime está instalado e se a pasta do perfil aceita
        /// escrita. Se não, mostra o diálogo da seção 9 da spec e devolve false (o comando não abre a janela).
        /// </summary>
        public static bool VerificarAmbiente()
        {
            string pastaPerfil = Caminhos.Padrao().PastaWebView2;
            try
            {
                PrepararLoader(Caminhos.PastaVersao);
                if (string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()))
                {
                    Log.Erro("WebView2 Runtime não encontrado (versão vazia).");
                    Dialogos.WebView2Ausente();
                    return false;
                }
            }
            catch (WebView2RuntimeNotFoundException ex)
            {
                Log.Erro("WebView2 Runtime não encontrado.", ex);
                Dialogos.WebView2Ausente();
                return false;
            }
            catch (Exception ex)
            {
                Log.Erro("Falha ao verificar o WebView2.", ex);
                MostrarFalha(ex, pastaPerfil);
                return false;
            }

            if (!DiagnosticoWebView2.PastaGravavel(pastaPerfil))
            {
                Log.Erro("Sem permissão de escrita na pasta do perfil do WebView2: " + pastaPerfil);
                Dialogos.Erro(Dialogos.TituloPadrao, MensagemPerfil(pastaPerfil));
                return false;
            }
            return true;
        }

        /// <summary>Barra de título escura (#141414, texto #E6E6E6, borda #2A2A2A) ou a do sistema.</summary>
        public void AplicarTemaBarra(bool escuro)
        {
            Background = Pincel(escuro);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            DefinirAtributo(hwnd, DwmwaModoEscuro, escuro ? 1 : 0);
            DefinirAtributo(hwnd, DwmwaCorBorda, escuro ? 0x002A2A2A : DwmCorPadrao);
            DefinirAtributo(hwnd, DwmwaCorLegenda, escuro ? 0x00141414 : DwmCorPadrao);
            DefinirAtributo(hwnd, DwmwaCorTexto, escuro ? 0x00E6E6E6 : DwmCorPadrao);
        }

        private async void AoCarregar(object sender, RoutedEventArgs e)
        {
            Loaded -= AoCarregar;
            try
            {
                await IniciarAsync();
            }
            catch (Exception ex)
            {
                Log.Erro("Falha ao iniciar o WebView2.", ex);
                // Fora do evento Loaded: fecha a janela e mostra o diálogo sem reentrar no evento.
                _ = Dispatcher.BeginInvoke(new Action(() => FecharComFalha(ex)));
            }
        }

        private async Task IniciarAsync()
        {
            if (string.IsNullOrEmpty(_pastaVersao))
                throw new InvalidOperationException(
                    "A pasta da versão ativa não foi informada pelo loader (" + Caminhos.ChavePastaVersao + ").");
            PrepararLoader(_pastaVersao);
            Etapa("janela carregada");

            CoreWebView2Environment ambiente = await CoreWebView2Environment.CreateAsync(userDataFolder: _pastaPerfil);
            Etapa("ambiente WebView2 criado");
            if (_fechada) return;
            await _web.EnsureCoreWebView2Async(ambiente);
            Etapa("WebView2 pronto");
            if (_fechada) return;

            CoreWebView2 core = _web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            // F5/Ctrl+R recarregariam a página com a carga inicial antiga; impressão, busca e zoom também ficam desligados.
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(_pastaVersao, "ui"), CoreWebView2HostResourceAccessKind.Allow);
            core.NavigationStarting += (s, e) =>
            {
                // Só as páginas do TrichesMEP Hidro: um link externo não substitui o conteúdo da janela.
                if (!e.Uri.StartsWith(Origem, StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
            };
            // Popups bloqueados: target=_blank e window.open não abrem janela fora do bloqueio de navegação.
            core.NewWindowRequested += (s, e) => e.Handled = true;
            core.WebMessageReceived += AoReceberMensagem;
            try
            {
                // Todas as versões usam a mesma origem: sem cache, uma versão nova nunca recebe arquivos da anterior.
                await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache);
            }
            catch (Exception ex)
            {
                Log.Erro("Não foi possível limpar o cache do WebView2.", ex);
            }
            Etapa("cache limpo");
            if (_fechada) return;
            core.Navigate(Origem + _paginaRelativa);
        }

        private void Etapa(string nome) => Log.Info("Janela " + Title + ": " + nome + " em " + _relogio.ElapsedMilliseconds + " ms.");

        private void AoReceberMensagem(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string origem = e.Source ?? "";
            if (!origem.StartsWith(Origem, StringComparison.OrdinalIgnoreCase)) return;
            string json = e.WebMessageAsJson;
            // Responde fora do evento do WebView2: exportar e importar abrem diálogos modais,
            // e um diálogo modal dentro do evento trava a página.
            Dispatcher.BeginInvoke(new Action(() => Processar(json)));
        }

        private async void Processar(string json)
        {
            if (_fechada) return;
            try
            {
                JObject resposta = await _roteador.DespacharAsync(json);
                if (_fechada) return;
                if ((string)resposta["cmd"] == "pronto" && (bool)resposta["ok"])
                {
                    Etapa("página pronta");
                    Enviar(_cargaInicial);
                    _paginaPronta = true;
                    return;
                }
                Enviar(resposta);
                if (DeveFechar?.Invoke() == true) FecharAutorizado();
            }
            catch (Exception ex)
            {
                Log.Erro("Falha ao tratar a mensagem da página.", ex);
            }
        }

        internal void Enviar(JObject mensagem)
        {
            if (_fechada || mensagem == null) return;
            _web.CoreWebView2?.PostWebMessageAsJson(mensagem.ToString(Formatting.None));
        }

        private async void AoTentarFechar(object sender, CancelEventArgs e)
        {
            if (_impressao != EstadoImpressao.Livre) { e.Cancel = true; return; }
            if (!_paginaPronta || _fechamentoAutorizado) return;
            e.Cancel = true;
            if (_confirmandoFechamento) return;
            _confirmandoFechamento = true;
            try
            {
                await System.Windows.Threading.Dispatcher.Yield();
                string mensagem;
                try
                {
                    string resposta = await _web.CoreWebView2.ExecuteScriptAsync("window.mensagemAoFechar()");
                    mensagem = JsonConvert.DeserializeObject<string>(resposta)
                        ?? throw new InvalidOperationException("A página não informou o estado das alterações.");
                }
                catch (Exception ex)
                {
                    Log.Erro("Falha ao consultar a página antes do fechamento.", ex);
                    mensagem = "A página não respondeu. Fechar e descartar as alterações não salvas?";
                }
                if (!_fechada && (mensagem.Length == 0 || MessageBox.Show(this, mensagem, Title,
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes))
                    FecharAutorizado();
            }
            finally { _confirmandoFechamento = false; }
        }

        private void FecharAutorizado()
        {
            _fechamentoAutorizado = true;
            try { Close(); }
            finally { _fechamentoAutorizado = false; }
        }

        private void AoFechar(object sender, EventArgs e)
        {
            _fechada = true;
            // Closed roda no WndProc do WPF, na linha do Revit: nenhuma exceção pode escapar daqui.
            try
            {
                _web.Dispose();
            }
            catch (Exception ex)
            {
                Log.Erro("Falha ao liberar o WebView2.", ex);
            }
        }

        private void FecharComFalha(Exception ex)
        {
            if (_fechada) return; // o usuário fechou durante a inicialização: nada a mostrar
            try
            {
                Close();
            }
            catch (InvalidOperationException erro)
            {
                Log.Erro("Falha ao fechar a janela depois do erro do WebView2.", erro);
            }
            MostrarFalha(ex, _pastaPerfil);
        }

        private static void MostrarFalha(Exception ex, string pastaPerfil)
        {
            switch (DiagnosticoWebView2.Classificar(ex))
            {
                case FalhaWebView2.RuntimeAusente:
                    Dialogos.WebView2Ausente();
                    break;
                case FalhaWebView2.PerfilSemPermissao:
                    Dialogos.Erro(Dialogos.TituloPadrao, MensagemPerfil(pastaPerfil));
                    break;
                default:
                    Dialogos.Erro(Dialogos.TituloPadrao, "Não foi possível abrir a janela do TrichesMEP Hidro: " + ex.Message);
                    break;
            }
        }

        private static string MensagemPerfil(string pasta) =>
            "O navegador embutido não tem permissão para gravar na pasta do perfil:\n" + pasta +
            "\n\nVerifique as permissões dessa pasta (ou apague-a, para que seja criada de novo) e clique outra vez no botão.";

        /// <summary>Informa ao SDK onde está o WebView2Loader.dll nativo da versão ativa (uma vez por sessão).</summary>
        private static void PrepararLoader(string pastaVersao)
        {
            if (_loaderPreparado || string.IsNullOrEmpty(pastaVersao)) return;
            _loaderPreparado = true;
            string pastaNativa = Path.Combine(pastaVersao, "runtimes", "win-x64", "native");
            if (!File.Exists(Path.Combine(pastaNativa, "WebView2Loader.dll"))) return;
            try
            {
                CoreWebView2Environment.SetLoaderDllFolderPath(pastaNativa);
            }
            catch (Exception ex)
            {
                // Uma versão anterior já carregou o WebView2Loader.dll nesta sessão do Revit; ele continua valendo.
                Log.Info("WebView2Loader.dll já carregado: " + ex.Message);
            }
        }

        private static SolidColorBrush Pincel(bool escuro) =>
            new SolidColorBrush(escuro ? Color.FromRgb(0x14, 0x14, 0x14) : Colors.White);

        private static void DefinirAtributo(IntPtr hwnd, int atributo, int valor)
        {
            // Em versões do Windows sem o atributo, o DWM devolve erro e nada muda: o retorno é ignorado de propósito.
            DwmSetWindowAttribute(hwnd, atributo, ref valor, sizeof(int));
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamanho);
    }
}
