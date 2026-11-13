using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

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

        internal DicaTracadoRamal(IntPtr dono, double larguraMaxima)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            ShowInTaskbar = false; ShowActivated = false; Focusable = false; IsHitTestVisible = false;
            FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            _texto = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(27, 44, 62)), MaxWidth = larguraMaxima, TextWrapping = TextWrapping.Wrap };
            _borda = new Border { Background = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255)), BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(9, 5, 9, 6), Child = _texto };
            Content = _borda;
            new WindowInteropHelper(this).Owner = dono;
            // WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW: fora do teste de janela sob o cursor e do Alt+Tab.
            SourceInitialized += (_, __) => SetWindowLong(Handle, -20, GetWindowLong(Handle, -20) | 0x20 | 0x08000000 | 0x80);
        }

        /// <summary>Posição em pixels físicos do ponto da janela dado pelas âncoras: 0 é a borda esquerda ou o topo,
        /// 0,5 o meio e 1 a borda direita ou a base.</summary>
        internal void Mostrar(string texto, int estado, int x, int y, double ancoraX, double ancoraY)
        {
            _texto.Text = texto; _borda.BorderBrush = Bordas[estado];
            if (!IsVisible) Show();
            UpdateLayout();
            DpiScale escala = VisualTreeHelper.GetDpi(this);
            SetWindowPos(Handle, IntPtr.Zero, x - (int)(ActualWidth * escala.DpiScaleX * ancoraX),
                y - (int)(ActualHeight * escala.DpiScaleY * ancoraY), 0, 0, 0x0015); // sem redimensionar, reordenar ou ativar
        }

        internal void Ocultar() { if (IsVisible) Hide(); }

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr janela, int indice);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr janela, int indice, int valor);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr janela, IntPtr depois, int x, int y, int largura, int altura, uint opcoes);
    }
}
