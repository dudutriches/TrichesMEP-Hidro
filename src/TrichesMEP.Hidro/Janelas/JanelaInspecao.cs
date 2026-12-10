using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Janelas
{
    internal static class JanelaInspecao
    {
        internal static bool Escolher(IntPtr dono, double minimoMm, bool substituirJoelho, out double comprimentoMm)
        {
            const string medida = "Medido ao longo do tubo, da boca reta da junção até o encaixe do tampão.";
            var painel = new StackPanel { Margin = new Thickness(18) };
            var campo = new TextBox { Text = "150", Padding = new Thickness(6, 4, 6, 4) };
            painel.Children.Add(RotuloDeCampo.Para(campo, "Comprimento A (mm)", new Thickness(0, 0, 0, 4)));
            painel.Children.Add(campo);
            painel.Children.Add(new TextBlock { Text = medida, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0) });
            if (substituirJoelho)
                painel.Children.Add(new TextBlock { Text = "O joelho existente entre a coluna e o coletor será substituído.",
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            var aviso = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
                Text = "Informe um comprimento maior que " + minimoMm.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")) + " mm." };
            painel.Children.Add(aviso);

            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            var confirmar = new Button { Content = "Confirmar", IsDefault = true, Style = BotoesDasJanelas.Primario };
            acoes.Children.Add(confirmar);
            acoes.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Style = BotoesDasJanelas.Secundario,
                Margin = new Thickness(8, 0, 0, 0) });
            painel.Children.Add(acoes);

            bool Ler(out double mm) => double.TryParse(campo.Text.Replace(',', '.'), NumberStyles.Float,
                CultureInfo.InvariantCulture, out mm) && Medida.Positivo(mm) && mm > minimoMm;
            void Validar()
            {
                confirmar.IsEnabled = Ler(out _);
                aviso.Visibility = confirmar.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetHelpText(campo, confirmar.IsEnabled ? medida : aviso.Text);
            }
            campo.TextChanged += (_, __) => Validar();
            campo.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };
            Validar();
            var janela = new Window { Title = "Criar inspeção", Width = 360, SizeToContent = SizeToContent.Height,
                FontFamily = FonteDasJanelas.Familia, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false, Content = painel };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            confirmar.Click += (_, __) => janela.DialogResult = true;
            comprimentoMm = 0;
            Log.Info("pedido: janela Criar inspeção");
            return janela.ShowDialog() == true && Ler(out comprimentoMm);
        }
    }
}
