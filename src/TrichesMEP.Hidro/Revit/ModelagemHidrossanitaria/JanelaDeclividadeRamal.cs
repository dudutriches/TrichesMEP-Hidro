using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class JanelaDeclividadeRamal
    {
        /// <summary>Antes da seleção do tubo. Com a escolha confirmada, valor nulo mantém a inclinação dele.</summary>
        internal static bool Escolher(IntPtr dono, out OpcoesTracadoRamal opcoes)
        {
            var painel = new StackPanel { Margin = new Thickness(18) };
            var manter = new RadioButton { Content = "Manter inclinação do tubo selecionado", IsChecked = true };
            var escolher = new RadioButton { Content = "Escolher inclinação", Margin = new Thickness(0, 8, 0, 0) };
            painel.Children.Add(manter);
            painel.Children.Add(escolher);
            var opcoesManuais = new StackPanel { Margin = new Thickness(18, 6, 0, 0), Visibility = Visibility.Collapsed };
            var campo = new TextBox();
            opcoesManuais.Children.Add(new Label { Content = "Inclinação do ramal (%)", Target = campo, Padding = new Thickness(0, 0, 0, 3) });
            opcoesManuais.Children.Add(campo);
            painel.Children.Add(opcoesManuais);
            var diametro = new TextBox();
            painel.Children.Add(new Label { Content = "DN do ramal", Target = diametro, Padding = new Thickness(0, 8, 0, 3) });
            painel.Children.Add(diametro);
            painel.Children.Add(new TextBlock { Text = "DN 50 → digite 50. Em branco, usa o DN do tubo selecionado.", TextWrapping = TextWrapping.Wrap });
            var contra = new CheckBox { Content = "Desenhar contra o escoamento", Margin = new Thickness(0, 12, 0, 0) };
            painel.Children.Add(contra);
            painel.Children.Add(new TextBlock { Text = "Da principal em direção ao aparelho, o ramal sobe e escoa de volta para a principal.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 2, 0, 0) });
            var erro = new TextBlock { TextWrapping = TextWrapping.Wrap };
            painel.Children.Add(erro);
            escolher.Checked += (_, __) => { opcoesManuais.Visibility = Visibility.Visible; campo.Focus(); campo.SelectAll(); };
            manter.Checked += (_, __) => { opcoesManuais.Visibility = Visibility.Collapsed; erro.Text = ""; };

            OpcoesTracadoRamal escolha = null;
            bool confirmou = Mostrar(dono, painel, "Selecionar tubo", janela =>
            {
                double? valor = null;
                if (escolher.IsChecked == true)
                {
                    if (!DeclividadeRamal.TentarLer(campo.Text, out double lida))
                    {
                        erro.Text = "Digite um valor numérico positivo.";
                        campo.Focus();
                        return;
                    }
                    valor = lida;
                }
                if (!OpcoesTracadoRamal.LerDiametro(diametro.Text, out double? dn))
                {
                    erro.Text = "Informe um DN positivo ou deixe o campo em branco.";
                    diametro.Focus();
                    return;
                }
                escolha = new OpcoesTracadoRamal(valor, dn, contra.IsChecked == true);
                janela.DialogResult = true;
            });
            opcoes = escolha;
            return confirmou;
        }

        /// <summary>O DN só fica conhecido após a seleção. A entrada manual abaixo do usual pode ser revista aqui.</summary>
        internal static double? ConfirmarAbaixoDoUsual(IntPtr dono, double dnMm, double informada)
        {
            var painel = new StackPanel { Margin = new Thickness(18) };
            var campo = new TextBox { Text = informada.ToString("R", CultureInfo.GetCultureInfo("pt-BR")) };
            painel.Children.Add(new Label { Content = $"Inclinação para DN {Numero(dnMm)} (%)", Target = campo, Padding = new Thickness(0, 0, 0, 3) });
            painel.Children.Add(campo);
            var aviso = new TextBlock { Text = DeclividadeRamal.AbaixoDoUsual(informada, dnMm),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
            painel.Children.Add(aviso);
            campo.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };
            double? avisado = informada;
            double valor = informada;
            bool confirmou = Mostrar(dono, painel, "Iniciar prévia", janela =>
            {
                if (!DeclividadeRamal.TentarLer(campo.Text, out valor))
                {
                    avisado = null;
                    aviso.Text = "Digite um valor numérico positivo.";
                }
                else if (valor < DeclividadeRamal.MinimoUsual(dnMm) && valor != avisado)
                {
                    avisado = valor;
                    aviso.Text = DeclividadeRamal.AbaixoDoUsual(valor, dnMm);
                }
                else janela.DialogResult = true;
            });
            return confirmou ? (double?)valor : null;
        }

        private static bool Mostrar(IntPtr dono, StackPanel painel, string acao, Action<Window> confirmar)
        {
            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            var continuar = new Button { Content = acao, IsDefault = true, Padding = new Thickness(10, 4, 10, 4) };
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
            // Enter mantido não vale como segunda confirmação do aviso. Vale o bit de repetição da própria mensagem: o
            // IsRepeat do WPF compara com a última tecla que ele viu descer e só a esquece numa soltura que ele também
            // veja; a soltura do Enter que fecha esta janela vai para o Revit, e o primeiro Enter da abertura seguinte
            // seria ignorado.
            janela.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter
                    && ((long)ComponentDispatcher.CurrentKeyboardMessage.lParam & (1L << 30)) != 0) e.Handled = true;
            };
            continuar.Click += (_, __) => confirmar(janela);
            return janela.ShowDialog() == true;
        }
    }
}
