using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    /// <summary>Texto sobre a planta que não recebe foco nem clique: o mouse atravessa a janela e chega à vista.
    /// Usada como cartão junto do cursor e como faixa de atalhos no topo da vista.</summary>
    internal sealed class DicaTracadoRamal : Window
    {
        private static readonly Dictionary<TomTracadoRamal, Brush> Bordas = new Dictionary<TomTracadoRamal, Brush>
        {
            { TomTracadoRamal.RotaPronta, new SolidColorBrush(Color.FromRgb(59, 130, 246)) },
            { TomTracadoRamal.RotaComAviso, new SolidColorBrush(Color.FromRgb(214, 150, 20)) },
            { TomTracadoRamal.SemRota, new SolidColorBrush(Color.FromRgb(200, 60, 50)) }
        };
        private readonly TextBlock _texto;
        private readonly Border _borda;
        private readonly CorteDeCotaRamal _corte;
        private IntPtr Handle => new WindowInteropHelper(this).Handle;

        internal DicaTracadoRamal(IntPtr dono)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            ShowInTaskbar = false; ShowActivated = false; Focusable = false; IsHitTestVisible = false;
            FontFamily = Janelas.FonteDasJanelas.Familia; FontSize = 12.5;
            _texto = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(27, 44, 62)), MaxWidth = 460, TextWrapping = TextWrapping.Wrap };
            _corte = new CorteDeCotaRamal { Visibility = Visibility.Collapsed, Height = 52 };
            var painel = new StackPanel();
            painel.Children.Add(_texto); painel.Children.Add(_corte);
            _borda = new Border { Background = new SolidColorBrush(Color.FromArgb(240, 255, 255, 255)), BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(4), Padding = new Thickness(9, 5, 9, 6), Child = painel };
            Content = _borda;
            new WindowInteropHelper(this).Owner = dono;
            // WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW: fora do teste de janela sob o cursor e do Alt+Tab.
            SourceInitialized += (_, __) => SetWindowLong(Handle, -20, GetWindowLong(Handle, -20) | 0x20 | 0x08000000 | 0x80);
        }

        /// <summary>Cartão junto do cursor (pixels físicos): acima e à direita dele, porque embaixo fica a dica nativa
        /// do Revit. Troca de lado quando sairia da área da vista.</summary>
        internal void MostrarJunto(string texto, TomTracadoRamal tom, int x, int y, AreaViewportRamal area)
        {
            DpiScale escala = MostrarEMedirEscala();
            // Vista mais estreita que o cartão: o texto quebra em mais linhas e o cartão cabe nela (21 = borda e margem interna).
            Preparar(texto, tom, Math.Min(460, Math.Max(160, (area.Direita - area.Esquerda) / escala.DpiScaleX - 21)));
            int largura = (int)(ActualWidth * escala.DpiScaleX), altura = (int)(ActualHeight * escala.DpiScaleY);
            JanelaNativa.MoverSemAtivar(Handle,
                x + 22 + largura <= area.Direita ? x + 22 : Math.Max(area.Esquerda, x - 22 - largura),
                y - 18 - altura >= area.Topo ? y - 18 - altura : y + 26);
        }

        /// <summary>Faixa centralizada no topo da área da vista; em vista estreita quebra em linhas em vez de sobrar dela.</summary>
        internal void MostrarNoTopo(string texto, AreaViewportRamal area)
        {
            DpiScale escala = MostrarEMedirEscala();
            Preparar(texto, TomTracadoRamal.RotaPronta, Math.Max(160, (area.Direita - area.Esquerda) / escala.DpiScaleX - 60));
            JanelaNativa.MoverSemAtivar(Handle,
                (area.Esquerda + area.Direita) / 2 - (int)(ActualWidth * escala.DpiScaleX / 2), area.Topo + 10);
        }

        internal void Despedir(string texto, AreaViewportRamal area, TimeSpan prazo)
        {
            MostrarNoTopo(texto, area);
            var relogio = new DispatcherTimer { Interval = prazo };
            relogio.Tick += (_, __) => { relogio.Stop(); Close(); };
            relogio.Start();
        }

        // A escala da tela só existe com a janela criada: mostrar vem antes de medir.
        private DpiScale MostrarEMedirEscala()
        {
            if (!IsVisible) Show();
            return VisualTreeHelper.GetDpi(this);
        }

        private void Preparar(string texto, TomTracadoRamal tom, double larguraMaxima)
        {
            _texto.Text = texto; _texto.MaxWidth = larguraMaxima; _borda.BorderBrush = Bordas[tom];
            UpdateLayout();
        }

        internal void Ocultar() { if (IsVisible) Hide(); }
        internal void DefinirCorte(double? chegada, double? alvo, bool bocaDaPeca, RotaRamal rota = null,
            bool naPrumada = false, double diagonalMm = 0) =>
            _corte.Definir(chegada, alvo, bocaDaPeca, rota, naPrumada, diagonalMm);

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr janela, int indice);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr janela, int indice, int valor);
    }
}
