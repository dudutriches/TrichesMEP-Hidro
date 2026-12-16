using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Janelas
{
    internal static class JanelaAlturaJuncao
    {
        internal static bool Escolher(IntPtr dono, out double alturaMm)
        {
            const string titulo = "Conectar Prumada";
            const string ajuda = "Do piso acabado ao centro da junção. Vale até sair do comando.";
            var painel = new StackPanel { Margin = new Thickness(18) };
            var campo = new TextBox { Padding = new Thickness(6, 4, 6, 4),
                Text = (LigacaoNaPrumada.AlturaPadraoMm / 1000).ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")) };
            painel.Children.Add(RotuloDeCampo.Para(campo, "Altura da junção (m)", new Thickness(0, 0, 0, 4)));
            painel.Children.Add(campo);
            painel.Children.Add(new TextBlock { Text = ajuda, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0) });
            var aviso = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
                Text = "Informe uma altura entre 0,30 m e 3,00 m." };
            painel.Children.Add(aviso);

            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            var confirmar = new Button { Content = "Confirmar", IsDefault = true, Style = BotoesDasJanelas.Primario };
            acoes.Children.Add(confirmar);
            acoes.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Style = BotoesDasJanelas.Secundario,
                Margin = new Thickness(8, 0, 0, 0) });
            painel.Children.Add(acoes);

            void Validar()
            {
                confirmar.IsEnabled = LigacaoNaPrumada.LerAltura(campo.Text, out _);
                aviso.Visibility = confirmar.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetHelpText(campo, confirmar.IsEnabled ? ajuda : aviso.Text);
            }
            campo.TextChanged += (_, __) => Validar();
            campo.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };
            Validar();
            var janela = new Window { Title = titulo, Width = 360, SizeToContent = SizeToContent.Height,
                FontFamily = FonteDasJanelas.Familia, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false, Content = painel };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            confirmar.Click += (_, __) => janela.DialogResult = true;
            alturaMm = 0;
            Log.Info("pedido: janela " + titulo);
            return janela.ShowDialog() == true && LigacaoNaPrumada.LerAltura(campo.Text, out alturaMm);
        }
    }
}
