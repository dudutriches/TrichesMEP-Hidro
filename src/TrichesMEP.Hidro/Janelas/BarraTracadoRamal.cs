using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Apresenta intenções; toda leitura/escrita Revit pertence à sessão.</summary>
    internal sealed class BarraTracadoRamal : Window
    {
        private readonly TextBlock _estado, _dados, _rodape;
        private const string Rodape = "Encerrar mantém os trechos já confirmados. Cada confirmação pode ser desfeita no Revit.";
        private readonly Button _alternar, _ajustar, _confirmar, _continuar;
        private readonly Action<AcaoTracadoRamal> _pedir;
        private bool _fechando;
        internal IntPtr Handle => new WindowInteropHelper(this).Handle;

        internal BarraTracadoRamal(IntPtr dono, Action<AcaoTracadoRamal> pedir)
        {
            _pedir = pedir;
            Title = "Traçar Ramal · Interativo";
            Width = 500; SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            Background = Brushes.White; Foreground = new SolidColorBrush(Color.FromRgb(27, 44, 62));
            var painel = new StackPanel { Margin = new Thickness(16) };
            _estado = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            // Altura fixa de cinco linhas: a barra não cresce depois de posicionada no canto da vista.
            _dados = new TextBlock { Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap, MinHeight = 88 };
            painel.Children.Add(_estado); painel.Children.Add(_dados);
            var acoes = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            Button Botao(string texto, AcaoTracadoRamal acao)
            {
                var botao = new Button { Content = texto, Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 6, 6), MinHeight = 34 };
                ToolTipService.SetShowOnDisabled(botao, true);
                botao.Click += (_, __) => pedir(acao); acoes.Children.Add(botao); return botao;
            }
            _alternar = Botao("Alternar rota", AcaoTracadoRamal.Alternar);
            _ajustar = Botao("Ajustar destino", AcaoTracadoRamal.AjustarDestino);
            _confirmar = Botao("Confirmar", AcaoTracadoRamal.Confirmar);
            _continuar = Botao("Confirmar e continuar", AcaoTracadoRamal.Continuar);
            Botao("Encerrar", AcaoTracadoRamal.Cancelar);
            painel.Children.Add(acoes);
            _rodape = new TextBlock { Text = Rodape, FontSize = 11, Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap };
            painel.Children.Add(_rodape);
            Content = painel;
            new WindowInteropHelper(this).Owner = dono;
            Closing += (_, e) => { if (!_fechando) { e.Cancel = true; pedir(AcaoTracadoRamal.Cancelar); } };
            PreviewKeyDown += (_, e) =>
            {
                // Na barra, Enter pertence somente ao botão focado. Esc sempre encerra a sessão.
                if (e.Key == Key.Escape) { e.Handled = true; pedir(AcaoTracadoRamal.Cancelar); }
            };
        }

        /// <summary><paramref name="tuboCapturado"/>: tubo cuja ponta livre vai receber o ramal, quando há captura válida.</summary>
        /// <param name="resultado">O que a última confirmação criou; fica no rodapé enquanto a sessão continua.</param>
        internal void Atualizar(EstadoTracadoRamal estado, double nivelMm, string mensagem, bool ocupada = false,
            int? tuboCapturado = null, string resultado = null)
        {
            double antes = ActualHeight;
            _rodape.Text = resultado == null ? Rodape : resultado + "\n" + Rodape;
            var opcao = estado.Atual;
            _estado.Text = ocupada ? "Montando o ramal…" : estado.Fixado ? "Destino fixado · confira o traçado"
                : "Clique na planta para fixar o destino";
            if (opcao == null) _dados.Text = mensagem ?? "Indique um destino à frente da ponta selecionada.";
            else
            {
                var r = opcao.Rota;
                _dados.Text = $"{opcao.Nome} · opção {estado.Indice + 1}/{estado.Quantidade}\n" +
                    $"DN {r.DiametroMm:0.##} · {r.DeclividadePercentual:0.##}% · {r.ComprimentoHorizontalMm/1000:0.###} m\n" +
                    $"Queda {r.QuedaMm:0.#} mm · cota final {r.PontosMm[r.PontosMm.Count-1].Z-nivelMm:0.#} mm" +
                    (tuboCapturado.HasValue ? $"\nPresa à ponta livre do tubo {tuboCapturado}: confirmar liga os dois." : "") +
                    (string.IsNullOrEmpty(mensagem) ? "" : "\n" + mensagem);
            }
            _alternar.IsEnabled = !ocupada && estado.Quantidade > 1;
            _ajustar.IsEnabled = !ocupada && estado.Fixado;
            _confirmar.IsEnabled = !ocupada && estado.PodeConfirmar;
            _continuar.IsEnabled = _confirmar.IsEnabled && !tuboCapturado.HasValue;
            // Botão cinza sem explicação parecia travado: a dica aparece também no botão desabilitado.
            _alternar.ToolTip = !ocupada && estado.Quantidade == 1 ? "Só há uma rota para este destino." : null;
            _ajustar.ToolTip = _confirmar.ToolTip = _continuar.ToolTip = estado.Fixado ? null
                : "Clique na planta para fixar o destino primeiro.";
            if (estado.Fixado && tuboCapturado.HasValue)
                _continuar.ToolTip = "A ligação fecha o ramal: não sobra ponta livre para continuar.";
            // Resultado, aviso ou motivo longo mudam a altura: a barra cresce e encolhe para cima e a base fica onde a
            // sessão a deixou, dentro da vista. Posicionar reconhece o arraste por essa base.
            UpdateLayout();
            if (ActualHeight != antes) Top = Math.Max(SystemParameters.VirtualScreenTop, Top - (ActualHeight - antes));
        }
        internal void Fechar() { _fechando = true; Close(); }

        // Canto inferior esquerdo em que a sessão deixou a barra, em pixels físicos.
        private int? _x, _base;

        /// <summary>Canto inferior esquerdo da vista, em pixels físicos: CenterOwner erra sob escala de tela e cobria o traçado.
        /// A barra que o usuário arrastou fica onde ele a deixou.</summary>
        internal void Posicionar(AreaViewportRamal vista)
        {
            if (!GetWindowRect(Handle, out AreaViewportRamal janela)) return;
            if (_x.HasValue && (Math.Abs(janela.Esquerda - _x.Value) > 4 || Math.Abs(janela.Base - _base.Value) > 4)) return;
            _x = vista.Esquerda + 12; _base = vista.Base - 12;
            SetWindowPos(Handle, IntPtr.Zero, _x.Value, _base.Value - (janela.Base - janela.Topo),
                0, 0, 0x0015); // sem redimensionar, reordenar ou ativar
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr janela, out AreaViewportRamal area);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr janela, IntPtr depois, int x, int y, int largura, int altura, uint opcoes);
    }
}
