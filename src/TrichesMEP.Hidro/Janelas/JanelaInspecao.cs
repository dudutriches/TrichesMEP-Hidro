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
        internal static bool Escolher(IntPtr dono, double minimoMm, bool substituirJoelho, out double comprimentoMm) =>
            Mostrar(dono, minimoMm, substituirJoelho, false, out comprimentoMm);

        internal static bool EscolherHorizontal(IntPtr dono, double minimoMm, bool substituirJoelho, out double comprimentoMm) =>
            Mostrar(dono, minimoMm, substituirJoelho, true, out comprimentoMm);

        private static bool Mostrar(IntPtr dono, double minimoMm, bool substituirJoelho, bool horizontal, out double comprimentoMm)
        {
            string titulo = horizontal ? "Criar Inspeção Horizontal" : "Criar Inspeção Vertical";
            double mmPorUnidade = horizontal ? 10 : 1;
            string unidade = horizontal ? "cm" : "mm";
            const string medida = "Medido ao longo do tubo, da boca reta da junção até o encaixe do tampão.";
            var painel = new StackPanel { Margin = new Thickness(18) };
            var campo = new TextBox { Text = (150 / mmPorUnidade).ToString(CultureInfo.InvariantCulture), Padding = new Thickness(6, 4, 6, 4) };
            painel.Children.Add(RotuloDeCampo.Para(campo, $"Comprimento A ({unidade})", new Thickness(0, 0, 0, 4)));
            painel.Children.Add(campo);
            painel.Children.Add(new TextBlock { Text = medida, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0) });
            if (substituirJoelho)
                painel.Children.Add(new TextBlock { Text = "O joelho existente entre os dois tubos será substituído.",
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            var aviso = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
                Text = "Informe um comprimento maior que " + (minimoMm / mmPorUnidade).ToString("0.###", CultureInfo.GetCultureInfo("pt-BR")) + " " + unidade + "." };
            painel.Children.Add(aviso);

            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            var confirmar = new Button { Content = "Confirmar", IsDefault = true, Style = BotoesDasJanelas.Primario };
            acoes.Children.Add(confirmar);
            acoes.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Style = BotoesDasJanelas.Secundario,
                Margin = new Thickness(8, 0, 0, 0) });
            painel.Children.Add(acoes);

            bool Ler(out double mm)
            {
                bool valido = double.TryParse(campo.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double valor);
                mm = valor * mmPorUnidade;
                return valido && Medida.Positivo(mm) && mm > minimoMm;
            }
            void Validar()
            {
                confirmar.IsEnabled = Ler(out _);
                aviso.Visibility = confirmar.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetHelpText(campo, confirmar.IsEnabled ? medida : aviso.Text);
            }
            campo.TextChanged += (_, __) => Validar();
            campo.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };
            Validar();
            var janela = new Window { Title = titulo, Width = 360, SizeToContent = SizeToContent.Height,
                FontFamily = FonteDasJanelas.Familia, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false, Content = painel };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            confirmar.Click += (_, __) => janela.DialogResult = true;
            comprimentoMm = 0;
            Log.Info("pedido: janela " + titulo);
            return janela.ShowDialog() == true && Ler(out comprimentoMm);
        }
    }
}
