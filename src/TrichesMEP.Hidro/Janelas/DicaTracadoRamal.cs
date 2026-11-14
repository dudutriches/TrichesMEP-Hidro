using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Texto sobre a planta que não recebe foco nem clique: o mouse atravessa a janela e chega à vista.
    /// Usada como cartão junto do cursor e como faixa de atalhos no topo da vista.</summary>
    internal sealed class DicaTracadoRamal : Window
    {
        // Rota pronta, liga com aviso, sem rota.
        private static readonly Brush[] Bordas =
        {
            new SolidColorBrush(Color.FromRgb(46, 160, 90)), new SolidColorBrush(Color.FromRgb(214, 150, 20)),
            new SolidColorBrush(Color.FromRgb(200, 60, 50))
        };
        private readonly TextBlock _texto;
        private readonly Border _borda;
        private IntPtr Handle => new WindowInteropHelper(this).Handle;

        internal DicaTracadoRamal(IntPtr dono)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            ShowInTaskbar = false; ShowActivated = false; Focusable = false; IsHitTestVisible = false;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            _texto = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(27, 44, 62)), MaxWidth = 460, TextWrapping = TextWrapping.Wrap };
            _borda = new Border { Background = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255)), BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(9, 5, 9, 6), Child = _texto };
            Content = _borda;
            new WindowInteropHelper(this).Owner = dono;
            // WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW: fora do teste de janela sob o cursor e do Alt+Tab.
            SourceInitialized += (_, __) => SetWindowLong(Handle, -20, GetWindowLong(Handle, -20) | 0x20 | 0x08000000 | 0x80);
        }

        /// <summary>Cartão junto do cursor (pixels físicos): acima e à direita dele, porque embaixo fica a dica nativa
        /// do Revit. Troca de lado quando sairia da área da vista.</summary>
        internal void MostrarJunto(string texto, int estado, int x, int y, AreaViewportRamal area)
        {
            if (!IsVisible) Show(); // a escala da tela só existe com a janela criada
            DpiScale escala = VisualTreeHelper.GetDpi(this);
            // Vista mais estreita que o cartão: o texto quebra em mais linhas e o cartão cabe nela (21 = borda e margem interna).
            Preparar(texto, estado, Math.Min(460, Math.Max(160, (area.Direita - area.Esquerda) / escala.DpiScaleX - 21)));
            int largura = (int)(ActualWidth * escala.DpiScaleX), altura = (int)(ActualHeight * escala.DpiScaleY);
            // Sem caber de nenhum lado do cursor (vista estreita), encosta na borda esquerda da vista.
            Mover(x + 22 + largura <= area.Direita ? x + 22 : Math.Max(area.Esquerda, x - 22 - largura),
                y - 18 - altura >= area.Topo ? y - 18 - altura : y + 26);
        }

        /// <summary>Faixa centralizada no topo da área da vista; em vista estreita quebra em linhas em vez de sobrar dela.</summary>
        internal void MostrarNoTopo(string texto, int estado, AreaViewportRamal area)
        {
            if (!IsVisible) Show(); // a escala da tela só existe com a janela criada
            Preparar(texto, estado, Math.Max(160, (area.Direita - area.Esquerda) / VisualTreeHelper.GetDpi(this).DpiScaleX - 60));
            Mover((area.Esquerda + area.Direita) / 2 - (int)(ActualWidth * VisualTreeHelper.GetDpi(this).DpiScaleX / 2), area.Topo + 10);
        }

        /// <summary>Mostra um texto final no topo da área e fecha a janela sozinha depois do prazo.</summary>
        internal void Despedir(string texto, AreaViewportRamal area, TimeSpan prazo)
        {
            MostrarNoTopo(texto, 0, area);
            var relogio = new DispatcherTimer { Interval = prazo };
            relogio.Tick += (_, __) => { relogio.Stop(); Close(); };
            relogio.Start();
        }

        private void Preparar(string texto, int estado, double larguraMaxima)
        {
            _texto.Text = texto; _texto.MaxWidth = larguraMaxima; _borda.BorderBrush = Bordas[estado];
            if (!IsVisible) Show();
            UpdateLayout();
        }

        private void Mover(int x, int y) => SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, 0x0015); // sem redimensionar, reordenar ou ativar

        internal void Ocultar() { if (IsVisible) Hide(); }

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr janela, int indice);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr janela, int indice, int valor);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr janela, IntPtr depois, int x, int y, int largura, int altura, uint opcoes);
    }
}
