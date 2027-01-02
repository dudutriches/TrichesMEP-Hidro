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

        internal static double? ConfirmarAbaixoDoUsual(IntPtr dono, double dnMm, double informada) =>
            Informar(dono, dnMm, informada, DeclividadeRamal.AbaixoDoUsual(informada, dnMm), "Aplicar");

        internal static double? InformarNaPontaNivelada(IntPtr dono, OpcoesTracadoRamal sugestao, Ponto eixoDaSaida)
        {
            string mensagem = sugestao.ContraEscoamento
                ? "A ventilação está nivelada. Informe a inclinação para subir em direção à prumada."
                : "O tubo está nivelado. Informe a inclinação do ramal.";
            return Informar(dono, sugestao.DiametroMm.Value, sugestao.DeclividadePercentual.Value, mensagem, "Iniciar prévia", eixoDaSaida);
        }

        internal static double? InformarNaBoca(IntPtr dono, OpcoesTracadoRamal sugestao, Ponto eixo) =>
            Informar(dono, sugestao.DiametroMm.Value, sugestao.DeclividadePercentual.Value,
                sugestao.ContraEscoamento ? "O ramal sobe a partir da boca da peça. Confira a inclinação."
                    : "O ramal desce a partir da boca da peça. Confira a inclinação.",
                "Iniciar prévia", eixo, ConferirNaBoca);

        private static string ConferirNaBoca(double dnMm, double valor, double? avisado, Ponto? eixoDaSaida)
        {
            var eixo = eixoDaSaida.Value;
            return TracadoRamal.SaidaDePecaAlinhada(eixo.X, eixo.Y, eixo.Z, valor, out double queda)
                ? ConferirInclinacao(dnMm, valor, avisado, null) : SaidaDePecaDesalinhada(queda, valor);
        }

        private static string ConferirInclinacao(double dnMm, double valor, double? avisado, Ponto? eixoDaSaida)
        {
            if (eixoDaSaida is Ponto eixo && !TracadoRamal.SaidaAlinhada(eixo.X, eixo.Y, eixo.Z, valor, out double queda))
                return SaidaDesalinhada(queda, valor);
            return valor < DeclividadeRamal.MinimoUsual(dnMm) && valor != avisado
                ? DeclividadeRamal.AbaixoDoUsual(valor, dnMm) : null;
        }

        private static double? Informar(IntPtr dono, double dnMm, double informada, string mensagem, string acao,
            Ponto? eixoDaSaida = null, Func<double, double, double?, Ponto?, string> conferir = null)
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
            bool confirmou = Mostrar(dono, painel, acao, janela =>
            {
                if (!DeclividadeRamal.TentarLer(campo.Text, out valor))
                {
                    avisado = null;
                    Informar(campo, aviso, "Informe um número maior que zero.");
                    campo.Focus();
                }
                else if ((conferir ?? ConferirInclinacao)(dnMm, valor, avisado, eixoDaSaida) is string mensagemDoCampo)
                {
                    avisado = valor;
                    Informar(campo, aviso, mensagemDoCampo);
                    campo.Focus();
                }
                else janela.DialogResult = true;
            });
            return confirmou ? (double?)valor : null;
        }

        // A soltura do Enter pode chegar ao Revit. IsRepeat do WPF então ignora a próxima confirmação legítima.
        internal static bool TeclaRepetida => ((long)ComponentDispatcher.CurrentKeyboardMessage.lParam & (1L << 30)) != 0;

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
            janela.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter && TeclaRepetida) e.Handled = true;
            };
            continuar.Click += (_, __) => confirmar(janela);
            return janela.ShowDialog() == true;
        }
    }
}
