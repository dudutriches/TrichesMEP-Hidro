using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Janela de acompanhamento da rota. A sessão é responsável pelas operações no modelo.</summary>
    internal sealed class BarraTracadoRamal : Window
    {
        private static Brush Cor(byte r, byte g, byte b, Brush altoContraste)
        {
            if (SystemParameters.HighContrast) return altoContraste;
            var cor = new SolidColorBrush(Color.FromRgb(r, g, b));
            cor.Freeze();
            return cor;
        }

        private static readonly Brush Papel = Cor(255, 255, 255, SystemColors.WindowBrush);
        private static readonly Brush Tinta = Cor(24, 42, 68, SystemColors.WindowTextBrush);
        private static readonly Brush Secundaria = Cor(71, 85, 105, SystemColors.WindowTextBrush);
        private static readonly Brush Linha = Cor(204, 217, 236, SystemColors.WindowTextBrush);
        private static readonly Brush FundoMedidas = Cor(238, 245, 255, SystemColors.WindowBrush);
        private static readonly Brush Azul = Cor(47, 111, 214, SystemColors.HighlightBrush);
        private static readonly Brush Realce = Cor(59, 130, 246, SystemColors.HighlightBrush);
        private static readonly Brush Ambar = Cor(132, 75, 8, SystemColors.WindowTextBrush);
        private static readonly Brush FundoAviso = Cor(255, 246, 224, SystemColors.WindowBrush);

        private readonly TextBlock _estado, _instrucao, _rota, _opcao, _diametro, _inclinacao;
        private readonly TextBlock _comprimento, _queda, _cota, _detalhe, _resultado;
        private readonly StackPanel _blocoRota;
        private readonly Border _aviso, _marcaEstado;
        private readonly Button _desfazerTrecho, _alternar, _ajustar, _confirmar;
        private readonly ScrollViewer _rolagemCorpo, _rolagemJanela;
        private readonly WrapPanel _ajustes = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
        private readonly TextBox _campoDn = new TextBox(), _campoInclinacao = new TextBox();
        private readonly CheckBox _caixaContraEscoamento = new CheckBox();
        private readonly Button _aplicarParametros = new Button();
        private readonly TextBlock _avisoAjuste = Texto(12.5, FontWeights.SemiBold, Ambar);
        private bool _fechando;
        internal IntPtr Handle => new WindowInteropHelper(this).Handle;
        internal bool EditandoParametros => _ajustes.IsKeyboardFocusWithin;

        internal BarraTracadoRamal(IntPtr dono, Action<AcaoTracadoRamal> pedir, Action<OpcoesTracadoRamal> aplicar)
        {
            Title = "Traçar Ramal · Interativo";
            Width = 480;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontFamily = Janelas.FonteDasJanelas.Familia;
            FontSize = 13;
            UseLayoutRounding = true;
            Background = Papel;
            Foreground = Tinta;

            var painel = new DockPanel();
            var topo = new DockPanel { Margin = new Thickness(16, 13, 16, 10) };
            _marcaEstado = new Border { Width = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 10, 1) };
            topo.Children.Add(_marcaEstado);
            var cabecalho = new StackPanel();
            _estado = Texto(19, FontWeights.SemiBold, Tinta);
            _instrucao = Texto(13, FontWeights.Normal, Secundaria);
            cabecalho.Children.Add(_estado);
            cabecalho.Children.Add(_instrucao);
            topo.Children.Add(cabecalho);
            DockPanel.SetDock(topo, Dock.Top);
            painel.Children.Add(topo);

            var sessao = new WrapPanel();
            var rota = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            var acoes = new StackPanel { Children = { sessao, rota } };
            Button Botao(WrapPanel grupo, string nome, AcaoTracadoRamal acao)
            {
                bool principal = acao == AcaoTracadoRamal.Confirmar;
                var botao = new Button { Content = nome, Padding = new Thickness(11, 4, 11, 4),
                    Margin = new Thickness(3, 2, 0, 2), MinHeight = 31, FontSize = 12.5,
                    FontWeight = principal ? FontWeights.SemiBold : FontWeights.Normal };
                if (!SystemParameters.HighContrast) botao.Style = EstiloBotao(principal, acao == AcaoTracadoRamal.Cancelar);
                ToolTipService.SetShowOnDisabled(botao, true);
                botao.GotKeyboardFocus += (_, __) => botao.BringIntoView();
                botao.Click += (_, __) => { if (botao.IsEnabled) pedir(acao); };
                grupo.Children.Add(botao);
                return botao;
            }
            Botao(sessao, "Encerrar", AcaoTracadoRamal.Cancelar).ToolTip =
                "Encerrar mantém os trechos já confirmados.";
            _desfazerTrecho = Botao(sessao, "Desfazer trecho", AcaoTracadoRamal.DesfazerTrecho);
            AtualizarDesfazer(false, false, false);
            _alternar = Botao(rota, "Alternar rota", AcaoTracadoRamal.Alternar);
            _ajustar = Botao(rota, "Ajustar destino", AcaoTracadoRamal.AjustarDestino);
            _confirmar = Botao(rota, "Confirmar", AcaoTracadoRamal.Confirmar);
            var rodape = new Border { Child = acoes, BorderBrush = Linha, BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(10, 6, 14, 6) };
            DockPanel.SetDock(rodape, Dock.Bottom);
            painel.Children.Add(rodape);

            var corpo = new StackPanel { Margin = new Thickness(16, 0, 16, 9) };
            AdicionarAjustes(corpo, aplicar);
            _blocoRota = new StackPanel();
            var linhaRota = new DockPanel();
            _opcao = Texto(11.5, FontWeights.Normal, Secundaria);
            _opcao.Margin = new Thickness(8, 2, 0, 0);
            DockPanel.SetDock(_opcao, Dock.Right);
            linhaRota.Children.Add(_opcao);
            _rota = Texto(14, FontWeights.SemiBold, Tinta);
            linhaRota.Children.Add(_rota);
            _blocoRota.Children.Add(linhaRota);

            var dimensoes = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            _diametro = Texto(12.5, FontWeights.SemiBold, Secundaria);
            _diametro.Margin = new Thickness(0, 0, 14, 0);
            _inclinacao = Texto(12.5, FontWeights.Normal, Secundaria);
            dimensoes.Children.Add(_diametro);
            dimensoes.Children.Add(_inclinacao);
            _blocoRota.Children.Add(dimensoes);

            var medidas = new Grid();
            _comprimento = Medida(medidas, "Comprimento");
            _queda = Medida(medidas, "Queda");
            _cota = Medida(medidas, "Cota final");
            _blocoRota.Children.Add(new Border { Child = medidas, Background = FundoMedidas, Padding = new Thickness(0, 8, 0, 8),
                CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 0, 4) });
            corpo.Children.Add(_blocoRota);

            _detalhe = Texto(12.5, FontWeights.Normal, Secundaria);
            _aviso = new Border { Child = _detalhe, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 3, 0, 0) };
            corpo.Children.Add(_aviso);
            _resultado = Texto(12, FontWeights.SemiBold, Azul);
            _resultado.Margin = new Thickness(0, 5, 0, 0);
            corpo.Children.Add(_resultado);
            _rolagemCorpo = new ScrollViewer { Content = corpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            painel.Children.Add(_rolagemCorpo);
            _rolagemJanela = new RolagemDaBarra(topo, rodape, _rolagemCorpo) { Content = painel };
            Content = _rolagemJanela;
            new WindowInteropHelper(this).Owner = dono;
            Closing += (_, e) => { if (!_fechando) { e.Cancel = true; pedir(AcaoTracadoRamal.Cancelar); } };
            PreviewKeyDown += (_, e) =>
            {
                // Enter pertence ao botão focado; Esc também encerra se o hook da vista estiver indisponível.
                if (e.Key == Key.Escape) { e.Handled = true; pedir(AcaoTracadoRamal.Cancelar); }
            };
        }

        private void AdicionarAjustes(StackPanel corpo, Action<OpcoesTracadoRamal> aplicar)
        {
            void Campo(TextBox campo, string rotulo)
            {
                var coluna = new StackPanel { Margin = new Thickness(0, 0, 10, 3) };
                coluna.Children.Add(Janelas.RotuloDeCampo.Para(campo, rotulo, new Thickness(0, 0, 0, 3)));
                campo.Padding = new Thickness(6, 4, 6, 4);
                campo.Width = 90;
                campo.TextChanged += (_, __) => AvisarAjuste(null);
                coluna.Children.Add(campo);
                _ajustes.Children.Add(coluna);
            }

            Campo(_campoDn, "DN (mm)");
            Campo(_campoInclinacao, "Inclinação (%)");
            _caixaContraEscoamento.Content = "Contra o escoamento";
            _caixaContraEscoamento.ToolTip = "O ramal sobe a partir da origem e escoa de volta para ela.";
            _caixaContraEscoamento.VerticalAlignment = VerticalAlignment.Bottom;
            _caixaContraEscoamento.Margin = new Thickness(0, 5, 10, 9);
            _caixaContraEscoamento.Checked += (_, __) => AvisarAjuste(null);
            _caixaContraEscoamento.Unchecked += (_, __) => AvisarAjuste(null);
            _ajustes.Children.Add(_caixaContraEscoamento);
            _aplicarParametros.Content = "Aplicar";
            _aplicarParametros.ToolTip = "Atualizar a prévia sem criar o trecho (Enter).";
            _aplicarParametros.Padding = new Thickness(10, 4, 10, 4);
            _aplicarParametros.Margin = new Thickness(0, 0, 0, 3);
            _aplicarParametros.VerticalAlignment = VerticalAlignment.Bottom;
            if (!SystemParameters.HighContrast) _aplicarParametros.Style = EstiloBotao(false, false);
            _aplicarParametros.Click += (_, __) => AplicarParametros(aplicar);
            _ajustes.Children.Add(_aplicarParametros);
            _ajustes.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                if (!JanelaDeclividadeRamal.TeclaRepetida) AplicarParametros(aplicar);
            };
            corpo.Children.Add(_ajustes);
            corpo.Children.Add(_avisoAjuste);
            AvisarAjuste(null);
        }

        private void AplicarParametros(Action<OpcoesTracadoRamal> aplicar)
        {
            if (!_ajustes.IsEnabled) return;
            if (!OpcoesTracadoRamal.LerDiametro(_campoDn.Text, out double? dn) || !dn.HasValue)
            {
                AvisarAjuste("Informe um DN maior que zero.");
                _campoDn.Focus();
            }
            else if (!DeclividadeRamal.TentarLer(_campoInclinacao.Text, out double queda))
            {
                AvisarAjuste("Informe uma inclinação maior que zero.");
                _campoInclinacao.Focus();
            }
            else aplicar(new OpcoesTracadoRamal(queda, dn, _caixaContraEscoamento.IsChecked == true));
        }

        internal void HabilitarAjustes(bool habilitar) => _ajustes.IsEnabled = habilitar;

        internal void AtualizarDesfazer(bool temPasso, bool ocupada, bool inicioLateral)
        {
            _desfazerTrecho.IsEnabled = temPasso && !ocupada;
            _desfazerTrecho.ToolTip = ocupada ? "Aguarde o fim da operação."
                : temPasso ? "Desfazer o último trecho confirmado e continuar da ponta anterior."
                : inicioLateral ? "Encerre o traçado e use Ctrl+Z no Revit até desfazer a derivação na principal."
                : "Ainda não há trecho confirmado para desfazer.";
        }

        internal void AvisarAjuste(string mensagem)
        {
            Opcional(_avisoAjuste, mensagem);
            AutomationProperties.SetHelpText(_aplicarParametros, mensagem ?? "");
            if (!string.IsNullOrEmpty(mensagem)) _avisoAjuste.BringIntoView();
        }

        internal void DefinirOpcoes(OpcoesTracadoRamal opcoes)
        {
            _campoDn.Text = TextoTracadoRamal.Numero(opcoes.DiametroMm.Value, "R");
            _campoInclinacao.Text = TextoTracadoRamal.Numero(opcoes.DeclividadePercentual.Value, "R");
            _caixaContraEscoamento.IsChecked = opcoes.ContraEscoamento;
            AvisarAjuste(null);
            // A vista só retoma a captura depois que a sessão aceitou os valores editados.
            if (EditandoParametros) Keyboard.ClearFocus();
        }

        private sealed class RolagemDaBarra : ScrollViewer
        {
            private readonly FrameworkElement _topo, _rodape;
            private readonly ScrollViewer _corpo;

            internal RolagemDaBarra(FrameworkElement topo, FrameworkElement rodape, ScrollViewer corpo)
            {
                _topo = topo; _rodape = rodape; _corpo = corpo;
                HorizontalScrollBarVisibility = VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                Focusable = false;
            }

            protected override Size MeasureOverride(Size espaco)
            {
                var largura = new Size(espaco.Width, double.PositiveInfinity);
                _topo.Measure(largura);
                _rodape.Measure(largura);
                // Reserva espaço para duas linhas do motivo entre o cabeçalho e os botões.
                // Se nem isso couber, a janela inteira passa a rolar, usando os mesmos controles.
                bool compacta = espaco.Height - _topo.DesiredSize.Height - _rodape.DesiredSize.Height < 44;
                VerticalScrollBarVisibility = compacta ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
                _corpo.VerticalScrollBarVisibility = compacta ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
                return base.MeasureOverride(espaco);
            }

            protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
            {
                // O ScrollViewer interno também consome a roda quando a rolagem dele está desativada.
                if (VerticalScrollBarVisibility == ScrollBarVisibility.Auto) base.OnMouseWheel(e);
                else base.OnPreviewMouseWheel(e);
            }
        }

        private static TextBlock Texto(double tamanho, FontWeight peso, Brush cor) => new TextBlock
        {
            FontSize = tamanho, FontWeight = peso, Foreground = cor, TextWrapping = TextWrapping.Wrap
        };

        private static TextBlock Medida(Grid grade, string nome)
        {
            int coluna = grade.ColumnDefinitions.Count;
            grade.ColumnDefinitions.Add(new ColumnDefinition());
            var conteudo = new StackPanel { Margin = new Thickness(10, 0, 6, 0) };
            var rotulo = Texto(11.5, FontWeights.Normal, Secundaria);
            rotulo.Text = nome;
            conteudo.Children.Add(rotulo);
            var valor = Texto(17, FontWeights.SemiBold, Tinta);
            conteudo.Children.Add(valor);
            var celula = new Border { Child = conteudo, BorderBrush = Linha,
                BorderThickness = new Thickness(coluna == 0 ? 0 : 1, 0, 0, 0) };
            Grid.SetColumn(celula, coluna);
            grade.Children.Add(celula);
            return valor;
        }

        private static Style EstiloBotao(bool principal, bool discreto)
        {
            var estilo = new Style(typeof(Button));
            var borda = new FrameworkElementFactory(typeof(Border));
            borda.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            borda.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            borda.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            borda.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            borda.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var conteudo = new FrameworkElementFactory(typeof(ContentPresenter));
            conteudo.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            conteudo.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            borda.AppendChild(conteudo);
            estilo.Setters.Add(new Setter(TemplateProperty, new ControlTemplate(typeof(Button)) { VisualTree = borda }));
            estilo.Setters.Add(new Setter(BackgroundProperty, principal ? Azul : Papel));
            estilo.Setters.Add(new Setter(ForegroundProperty, principal ? Brushes.White : Tinta));
            estilo.Setters.Add(new Setter(BorderBrushProperty, principal ? Azul : discreto ? Papel : Linha));
            void Estado(DependencyProperty propriedade, bool valor, Brush fundo, Brush texto, Brush contorno)
            {
                var gatilho = new Trigger { Property = propriedade, Value = valor };
                gatilho.Setters.Add(new Setter(BackgroundProperty, fundo));
                gatilho.Setters.Add(new Setter(ForegroundProperty, texto));
                gatilho.Setters.Add(new Setter(BorderBrushProperty, contorno));
                estilo.Triggers.Add(gatilho);
            }
            Estado(IsMouseOverProperty, true, principal ? Tinta : FundoMedidas, principal ? Brushes.White : Tinta, Azul);
            Estado(Button.IsPressedProperty, true, principal ? Secundaria : Linha, principal ? Brushes.White : Tinta, Azul);
            Estado(IsKeyboardFocusedProperty, true, principal ? Azul : FundoMedidas, principal ? Brushes.White : Tinta, Tinta);
            Estado(IsEnabledProperty, false, FundoMedidas, Brushes.SlateGray, FundoMedidas);
            return estilo;
        }

        private static void Opcional(TextBlock bloco, string valor)
        {
            bloco.Text = valor ?? "";
            bloco.Visibility = string.IsNullOrWhiteSpace(valor) ? Visibility.Collapsed : Visibility.Visible;
        }

        internal void Atualizar(PainelTracadoRamal painel)
        {
            double antes = ActualHeight;
            _estado.Text = painel.EstadoCurto;
            Opcional(_instrucao, painel.Instrucao);
            _marcaEstado.Background = painel.TemImpedimento ? Ambar : painel.Fixado ? Azul : Realce;
            _blocoRota.Visibility = painel.NomeRota == null ? Visibility.Collapsed : Visibility.Visible;
            _rota.Text = painel.NomeRota;
            Opcional(_opcao, painel.OpcaoRota);
            _diametro.Text = painel.Diametro;
            _inclinacao.Text = painel.Inclinacao == null ? "" : "Inclinação " + painel.Inclinacao;
            _comprimento.Text = painel.Comprimento;
            _queda.Text = painel.Queda;
            _cota.Text = painel.Cota;
            bool novoImpedimento = painel.TemImpedimento && _detalhe.Text != painel.Detalhe;
            _detalhe.Text = painel.Detalhe;
            _aviso.Visibility = string.IsNullOrWhiteSpace(painel.Detalhe) ? Visibility.Collapsed : Visibility.Visible;
            _aviso.Background = painel.TemImpedimento ? FundoAviso : Papel;
            _aviso.Padding = painel.TemImpedimento ? new Thickness(9, 7, 9, 7) : new Thickness(0);
            _detalhe.Foreground = painel.TemImpedimento ? Ambar : Secundaria;
            _detalhe.FontWeight = painel.TemImpedimento ? FontWeights.SemiBold : FontWeights.Normal;
            Opcional(_resultado, painel.UltimoResultado);
            _alternar.IsEnabled = painel.PodeAlternar; _alternar.ToolTip = painel.DicaAlternar;
            _ajustar.IsEnabled = painel.PodeAjustar; _ajustar.ToolTip = painel.DicaAjustar;
            _confirmar.IsEnabled = painel.PodeConfirmar; _confirmar.ToolTip = painel.DicaConfirmar;
            if (novoImpedimento) { _rolagemCorpo.ScrollToTop(); _rolagemJanela.ScrollToTop(); }
            UpdateLayout();
            // Mantém o canto inferior na mesma posição quando o texto ou as medidas mudam.
            if (IsVisible && !double.IsNaN(Top) && ActualHeight != antes)
                Top = Math.Max(SystemParameters.VirtualScreenTop, Top - (ActualHeight - antes));
        }
        internal void Fechar() { _fechando = true; Close(); }

        // Canto inferior esquerdo em que a sessão deixou a barra, em pixels físicos.
        private int? _x, _base;

        /// <summary>Canto inferior esquerdo da vista, em pixels físicos: CenterOwner erra sob escala de tela e cobria o traçado.
        /// A barra que o usuário arrastou fica onde ele a deixou.</summary>
        internal void Posicionar(AreaViewportRamal vista)
        {
            if (!JanelaNativa.Area(Handle, out AreaViewportRamal anterior)) return;
            bool arrastada = _x.HasValue && (Math.Abs(anterior.Esquerda - _x.Value) > 4 || Math.Abs(anterior.Base - _base.Value) > 4);
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            Width = Math.Min(480, Math.Max(160, (vista.Direita - vista.Esquerda - 24) / dpi.DpiScaleX));
            MaxHeight = Math.Max(110, (vista.Base - vista.Topo - 24) / dpi.DpiScaleY);
            UpdateLayout();
            if (arrastada) return;
            if (!JanelaNativa.Area(Handle, out AreaViewportRamal janela)) return;
            _x = vista.Esquerda + 12; _base = vista.Base - 12;
            JanelaNativa.MoverSemAtivar(Handle, _x.Value, _base.Value - (janela.Base - janela.Topo));
        }
    }
}
