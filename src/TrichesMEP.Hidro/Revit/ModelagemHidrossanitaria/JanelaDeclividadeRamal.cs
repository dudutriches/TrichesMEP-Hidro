using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class JanelaDeclividadeRamal
    {
        /// <summary>Pede a declividade do ramal, em %, antes de a prévia abrir. Nulo quando o usuário cancela.</summary>
        internal static double? Informar(IntPtr dono, double dnMm)
        {
            double minimo = DeclividadeRamal.MinimoUsual(dnMm);
            var painel = new StackPanel { Margin = new Thickness(18) };
            painel.Children.Add(new TextBlock { Text = DeclividadeRamal.Sugestao(dnMm),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            var campo = new TextBox { MinWidth = 80, Text = minimo.ToString(CultureInfo.InvariantCulture) };
            painel.Children.Add(campo);
            var erro = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
            painel.Children.Add(erro);
            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            var continuar = new Button { Content = "Iniciar prévia", IsDefault = true, Padding = new Thickness(10, 4, 10, 4) };
            var cancelar = new Button { Content = "Cancelar", IsCancel = true, Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(10, 4, 10, 4) };
            acoes.Children.Add(continuar);
            acoes.Children.Add(cancelar);
            painel.Children.Add(acoes);
            var janela = new Window { Title = "Traçar Ramal", Width = 330, SizeToContent = SizeToContent.Height,
                FontFamily = Janelas.FonteDasJanelas.Familia,
                // Com dono nativo, CenterOwner erra a posição sob escala de exibição alta (ver JanelaWeb).
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ShowInTaskbar = false, Content = painel };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            janela.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };
            // Enter mantido não vale como segunda confirmação do aviso. Vale o bit de repetição da própria mensagem: o
            // IsRepeat do WPF compara com a última tecla que ele viu descer e só a esquece numa soltura que ele também
            // veja; a soltura do Enter que fecha esta janela vai para o Revit, e o primeiro Enter da abertura seguinte
            // seria ignorado.
            janela.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter
                    && ((long)ComponentDispatcher.CurrentKeyboardMessage.lParam & (1L << 30)) != 0) e.Handled = true;
            };
            double valor = 0, avisado = double.NaN;
            continuar.Click += (_, __) =>
            {
                if (!DeclividadeRamal.TentarLer(campo.Text, out valor)) erro.Text = "Digite um valor numérico positivo.";
                // Abaixo do mínimo usual só avisa: confirmar de novo o mesmo valor segue com ele.
                else if (valor < minimo && valor != avisado)
                {
                    avisado = valor;
                    erro.Text = DeclividadeRamal.AbaixoDoUsual(valor, dnMm);
                }
                else janela.DialogResult = true;
            };
            return janela.ShowDialog() == true ? (double?)valor : null;
        }
    }
}
