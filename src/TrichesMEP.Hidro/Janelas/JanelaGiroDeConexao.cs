using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Ângulo do Girar livre: atalhos, sentido e valor digitado de −360° a 360°.</summary>
    internal static class JanelaGiroDeConexao
    {
        private const string ForaDaFaixa = "Digite um valor entre −360° e 360°.";

        /// <summary>Com a escolha confirmada, <paramref name="graus"/> é positivo no sentido anti-horário de quem olha a vista ativa.</summary>
        internal static bool Escolher(IntPtr dono, out double graus)
        {
            var painel = new StackPanel { Margin = new Thickness(18) };
            var campo = new TextBox { Text = "90", Padding = new Thickness(6, 4, 6, 4) };
            painel.Children.Add(new TextBlock { Text = "Ângulo rápido" });
            var atalhos = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 10) };
            foreach (string atalho in new[] { "45", "90", "180" })
            {
                var botao = new Button { Content = atalho + "°", Style = BotoesDasJanelas.Secundario, Margin = new Thickness(0, 0, 8, 0) };
                botao.Click += (_, __) => { campo.Text = atalho; campo.Focus(); campo.SelectAll(); };
                atalhos.Children.Add(botao);
            }
            painel.Children.Add(atalhos);
            var antiHorario = new RadioButton { Content = "Sentido anti-horário", IsChecked = true };
            painel.Children.Add(antiHorario);
            painel.Children.Add(new RadioButton { Content = "Sentido horário", Margin = new Thickness(0, 6, 0, 0) });
            painel.Children.Add(RotuloDeCampo.Para(campo, "Ângulo (°)", new Thickness(0, 12, 0, 3)));
            painel.Children.Add(campo);
            var erro = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
                Visibility = Visibility.Collapsed };
            painel.Children.Add(erro);

            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            var girar = new Button { Content = "Girar", IsDefault = true, Style = BotoesDasJanelas.Primario };
            acoes.Children.Add(girar);
            acoes.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Style = BotoesDasJanelas.Secundario,
                Margin = new Thickness(8, 0, 0, 0) });
            painel.Children.Add(acoes);

            // Fora da faixa, o botão fica desabilitado e o Enter não confirma.
            campo.TextChanged += (_, __) =>
            {
                girar.IsEnabled = GiroDeConexao.TentarLerGraus(campo.Text, out double _);
                erro.Text = girar.IsEnabled ? "" : ForaDaFaixa;
                erro.Visibility = girar.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetHelpText(campo, erro.Text);
            };
            campo.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };

            var janela = new Window { Title = "Girar conexão", Width = 300, SizeToContent = SizeToContent.Height,
                FontFamily = FonteDasJanelas.Familia,
                // Com dono nativo, CenterOwner erra a posição sob escala de exibição alta (ver JanelaWeb).
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ShowInTaskbar = false, Content = painel };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            girar.Click += (_, __) => janela.DialogResult = true;

            graus = 0;
            Log.Info("pedido: janela Girar conexão"); // a bancada de testes espera esta linha para teclar
            if (janela.ShowDialog() != true || !GiroDeConexao.TentarLerGraus(campo.Text, out double valor)) return false;
            graus = antiHorario.IsChecked == true ? valor : -valor;
            return true;
        }
    }
}
