using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Apresenta intenções; toda leitura/escrita Revit pertence à sessão.</summary>
    internal sealed class BarraTracadoRamal : Window
    {
        private readonly TextBlock _estado, _dados, _rodape;
        private readonly Button _alternar, _ajustar, _confirmar;
        private bool _fechando;
        internal IntPtr Handle => new WindowInteropHelper(this).Handle;

        internal BarraTracadoRamal(IntPtr dono, Action<AcaoTracadoRamal> pedir)
        {
            Title = "Traçar Ramal · Interativo";
            Width = 500; SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            FontFamily = Janelas.FonteDasJanelas.Familia; FontSize = 13;
            Background = Brushes.White; Foreground = new SolidColorBrush(Color.FromRgb(27, 44, 62));
            var painel = new StackPanel { Margin = new Thickness(16) };
            _estado = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            // Reserva cinco linhas para os dados: enquanto couberem nelas, trocar de rota ou de aviso não muda a altura da barra.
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
            Botao("Encerrar", AcaoTracadoRamal.Cancelar);
            painel.Children.Add(acoes);
            _rodape = new TextBlock { FontSize = 11, Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap };
            painel.Children.Add(_rodape);
            Content = painel;
            new WindowInteropHelper(this).Owner = dono;
            Closing += (_, e) => { if (!_fechando) { e.Cancel = true; pedir(AcaoTracadoRamal.Cancelar); } };
            PreviewKeyDown += (_, e) =>
            {
                // Na barra, Enter pertence somente ao botão focado. Esc sempre encerra a sessão: o hook da entrada já o
                // toma na barra (EntradaViewportRamal); este caminho fica para quando o hook falhou.
                if (e.Key == Key.Escape) { e.Handled = true; pedir(AcaoTracadoRamal.Cancelar); }
            };
        }

        internal void Atualizar(PainelTracadoRamal painel)
        {
            double antes = ActualHeight;
            _estado.Text = painel.Titulo; _dados.Text = painel.Dados; _rodape.Text = painel.Rodape;
            _alternar.IsEnabled = painel.PodeAlternar; _alternar.ToolTip = painel.DicaAlternar;
            _ajustar.IsEnabled = painel.PodeAjustar; _ajustar.ToolTip = painel.DicaAjustar;
            _confirmar.IsEnabled = painel.PodeConfirmar; _confirmar.ToolTip = painel.DicaConfirmar;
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
            if (!JanelaNativa.Area(Handle, out AreaViewportRamal janela)) return;
            if (_x.HasValue && (Math.Abs(janela.Esquerda - _x.Value) > 4 || Math.Abs(janela.Base - _base.Value) > 4)) return;
            _x = vista.Esquerda + 12; _base = vista.Base - 12;
            JanelaNativa.MoverSemAtivar(Handle, _x.Value, _base.Value - (janela.Base - janela.Topo));
        }
    }
}
