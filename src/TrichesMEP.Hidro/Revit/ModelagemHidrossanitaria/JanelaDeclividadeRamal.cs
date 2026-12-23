using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Janelas;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class JanelaDeclividadeRamal
    {
        private static TextBox Campo() => new TextBox { Padding = new Thickness(6, 4, 6, 4) };

        private static TextBlock MensagemDoCampo(StackPanel painel)
        {
            var mensagem = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
                Foreground = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : Brushes.SaddleBrown,
                Visibility = Visibility.Collapsed };
            painel.Children.Add(mensagem);
            return mensagem;
        }

        private static void Informar(TextBox campo, TextBlock mensagem, string texto)
        {
            mensagem.Text = texto;
            mensagem.Visibility = texto.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetHelpText(campo, texto);
        }

        /// <summary>Antes da seleção do tubo. Com a escolha confirmada, valor nulo mantém a inclinação dele.</summary>
        internal static bool Escolher(IntPtr dono, out OpcoesTracadoRamal opcoes)
        {
            var painel = new StackPanel { Margin = new Thickness(18) };
            var manter = new RadioButton { Content = "Manter inclinação do tubo selecionado", IsChecked = true };
            var escolher = new RadioButton { Content = "Escolher inclinação", Margin = new Thickness(0, 8, 0, 0) };
            painel.Children.Add(manter);
            painel.Children.Add(escolher);
            var opcoesManuais = new StackPanel { Margin = new Thickness(18, 6, 0, 0), Visibility = Visibility.Collapsed };
            var campo = Campo();
            opcoesManuais.Children.Add(RotuloDeCampo.Para(campo, "Inclinação do ramal (%)", new Thickness(0, 0, 0, 3)));
            opcoesManuais.Children.Add(campo);
            var erroInclinacao = MensagemDoCampo(opcoesManuais);
            campo.TextChanged += (sender, e) =>
            {
                if (DeclividadeRamal.TentarLer(campo.Text, out _)) Informar(campo, erroInclinacao, "");
            };
            painel.Children.Add(opcoesManuais);
            var diametro = Campo();
            painel.Children.Add(RotuloDeCampo.Para(diametro, "DN do ramal (mm)", new Thickness(0, 12, 0, 3)));
            painel.Children.Add(diametro);
            var erroDn = MensagemDoCampo(painel);
            diametro.TextChanged += (sender, e) =>
            {
                if (OpcoesTracadoRamal.LerDiametro(diametro.Text, out _)) Informar(diametro, erroDn, "");
            };
            painel.Children.Add(new TextBlock { Text = "Deixe em branco para usar o DN do tubo.", TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0) });
            var contra = new CheckBox { Content = "Desenhar contra o escoamento", Margin = new Thickness(0, 12, 0, 0) };
            painel.Children.Add(contra);
            painel.Children.Add(new TextBlock { Text = "Da principal em direção ao aparelho, o ramal sobe e escoa de volta para a principal.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 2, 0, 0) });
            escolher.Checked += (_, __) => { opcoesManuais.Visibility = Visibility.Visible; campo.Focus(); campo.SelectAll(); };
            manter.Checked += (_, __) => { opcoesManuais.Visibility = Visibility.Collapsed; Informar(campo, erroInclinacao, ""); };

            OpcoesTracadoRamal escolha = null;
            bool confirmou = Mostrar(dono, painel, "Selecionar tubo", janela =>
            {
                double? valor = null;
                if (escolher.IsChecked == true)
                {
                    if (!DeclividadeRamal.TentarLer(campo.Text, out double lida))
                    {
                        Informar(campo, erroInclinacao, "Informe um número maior que zero.");
                        campo.Focus();
                        return;
                    }
                    valor = lida;
                }
                if (!OpcoesTracadoRamal.LerDiametro(diametro.Text, out double? dn))
                {
                    Informar(diametro, erroDn, "Informe um DN maior que zero.");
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
        internal static double? ConfirmarAbaixoDoUsual(IntPtr dono, double dnMm, double informada) =>
            Informar(dono, dnMm, informada, DeclividadeRamal.AbaixoDoUsual(informada, dnMm));

        /// <summary>A ponta nivelada não tem inclinação para manter: sugere a usual do DN. O valor que a luva não alinha com
        /// o eixo da saída é recusado aqui, com o tubo ainda escolhido.</summary>
        internal static double? InformarNaPontaNivelada(IntPtr dono, double dnMm, Ponto eixoDaSaida) =>
            Informar(dono, dnMm, DeclividadeRamal.MinimoUsual(dnMm), "O tubo é horizontal. Informe a inclinação do ramal.",
                valor => TracadoRamal.SaidaAlinhada(eixoDaSaida.X, eixoDaSaida.Y, eixoDaSaida.Z, valor, out double queda)
                    ? null : SaidaDesalinhada(queda, valor));

        private static double? Informar(IntPtr dono, double dnMm, double informada, string mensagem, Func<double, string> recusar = null)
        {
            var painel = new StackPanel { Margin = new Thickness(18) };
            var campo = Campo();
            campo.Text = informada.ToString("R", CultureInfo.GetCultureInfo("pt-BR"));
            painel.Children.Add(RotuloDeCampo.Para(campo, $"Inclinação para DN {Numero(dnMm)} (%)", new Thickness(0, 0, 0, 3)));
            painel.Children.Add(campo);
            var aviso = MensagemDoCampo(painel);
            Informar(campo, aviso, mensagem);
            campo.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };
            double? avisado = informada;
            campo.TextChanged += (_, __) =>
            {
                avisado = null;
                Informar(campo, aviso, "");
            };
            double valor = informada;
            bool confirmou = Mostrar(dono, painel, "Iniciar prévia", janela =>
            {
                if (!DeclividadeRamal.TentarLer(campo.Text, out valor))
                {
                    avisado = null;
                    Informar(campo, aviso, "Informe um número maior que zero.");
                    campo.Focus();
                }
                else if (recusar?.Invoke(valor) is string recusa)
                {
                    Informar(campo, aviso, recusa);
                    campo.Focus();
                }
                else if (valor < DeclividadeRamal.MinimoUsual(dnMm) && valor != avisado)
                {
                    avisado = valor;
                    Informar(campo, aviso, DeclividadeRamal.AbaixoDoUsual(valor, dnMm));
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
            if (!SystemParameters.HighContrast)
            {
                continuar.Style = BotoesDasJanelas.Primario;
                cancelar.Style = BotoesDasJanelas.Secundario;
            }
            acoes.Children.Add(continuar);
            acoes.Children.Add(cancelar);
            painel.Children.Add(acoes);
            var janela = new Window { Title = "Traçar Ramal", Width = 330, SizeToContent = SizeToContent.Height, UseLayoutRounding = true,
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
