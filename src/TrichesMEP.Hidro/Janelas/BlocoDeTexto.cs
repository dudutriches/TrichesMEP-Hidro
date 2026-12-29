using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Os textos da janela do Analisar Shafts. Todos quebram a linha: nenhum some na largura mínima.</summary>
    internal static class BlocoDeTexto
    {
        internal const double Pequeno = 12;

        internal static TextBlock Normal(string texto = "") => new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap };

        internal static TextBlock Titulo(string texto) => new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) };

        internal static TextBlock Nota(string texto = "") => EmCor(Brushes.DimGray, texto);

        /// <summary>O que impede ou pede conferência. A cor só reforça: o texto diz tudo.</summary>
        internal static TextBlock Alerta(string texto = "") => EmCor(CorDeAlerta, texto);
        internal static readonly SolidColorBrush CorDeAlerta = Brushes.SaddleBrown;

        private static TextBlock EmCor(Brush cor, string texto) => new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap,
            FontSize = Pequeno, Foreground = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : cor };

        /// <summary>Sem texto, o bloco não ocupa lugar.</summary>
        internal static void Trocar(TextBlock bloco, string texto)
        {
            bloco.Text = texto ?? "";
            bloco.Visibility = string.IsNullOrEmpty(texto) ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>O mesmo, e o leitor de tela lê o texto novo sem tirar o foco de onde está.</summary>
        internal static void Anunciar(TextBlock bloco, string texto)
        {
            if (bloco.Text == (texto ?? "")) return;
            Trocar(bloco, texto);
            AutomationProperties.SetLiveSetting(bloco, AutomationLiveSetting.Polite);
            UIElementAutomationPeer.CreatePeerForElement(bloco).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
