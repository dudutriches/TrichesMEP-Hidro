using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Janelas
{
    internal static class JanelaRecalcularDeclividade
    {
        internal static bool Escolher(IntPtr dono, double diametroMm,
            Func<double, IEnumerable<(int Elemento, bool Saida, double AntesMm, double DepoisMm)>> cotasDasPontas,
            out double percentual)
        {
            var cultura = CultureInfo.GetCultureInfo("pt-BR");
            double sugestao = DeclividadeRamal.MinimoUsual(diametroMm);
            var painel = new StackPanel { Margin = new Thickness(18) };
            var campo = new TextBox { Text = sugestao.ToString(cultura), Padding = new Thickness(6, 4, 6, 4) };
            painel.Children.Add(RotuloDeCampo.Para(campo, "Declividade da linha principal (%)", new Thickness(0, 0, 0, 4)));
            painel.Children.Add(campo);
            var aviso = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            painel.Children.Add(aviso);
            painel.Children.Add(new TextBlock { Text = "A rede gira em torno da saída fixa. Os ramais acompanham a rotação.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
            var cotas = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, IsTabStop = false, Focusable = false, CanUserAddRows = false,
                CanUserReorderColumns = false, CanUserSortColumns = false, HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, HorizontalGridLinesBrush = SystemColors.ControlLightBrush,
                MaxHeight = 200, Margin = new Thickness(0, 8, 0, 0) };
            AutomationProperties.SetName(cotas, "Prévia das cotas das pontas");
            cotas.Columns.Add(new DataGridTextColumn { Header = "Ponta", Binding = new Binding("Ponta"),
                Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            var numero = new Style(typeof(TextBlock));
            numero.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
            numero.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(4, 1, 8, 1)));
            foreach (string coluna in new[] { "Antes", "Depois" })
                cotas.Columns.Add(new DataGridTextColumn { Header = coluna + " (m)", Binding = new Binding(coluna),
                    ElementStyle = numero, Width = DataGridLength.SizeToCells, MinWidth = 86 });
            painel.Children.Add(cotas);

            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            var aplicar = new Button { Content = "Aplicar", IsDefault = true, Style = BotoesDasJanelas.Primario };
            acoes.Children.Add(aplicar);
            acoes.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Style = BotoesDasJanelas.Secundario,
                Margin = new Thickness(8, 0, 0, 0) });
            painel.Children.Add(acoes);

            void AtualizarPrevia()
            {
                aplicar.IsEnabled = DeclividadeRamal.TentarLer(campo.Text, out double valor);
                cotas.Visibility = aplicar.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
                aviso.Text = !aplicar.IsEnabled ? "Digite um percentual positivo." : valor < sugestao
                    ? $"Sugestão para DN {diametroMm.ToString("0.#", cultura)}: {sugestao}% ou mais." : "";
                aviso.Visibility = aviso.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetHelpText(campo, aviso.Text);
                if (!aplicar.IsEnabled)
                {
                    cotas.ItemsSource = null;
                    return;
                }
                string Cota(double mm) => (mm / 1000).ToString("0.0000", cultura);
                cotas.ItemsSource = cotasDasPontas(valor).OrderByDescending(p => p.Saida).ThenBy(p => p.Elemento)
                    .Select(p => new { Ponta = p.Saida ? "Saída fixa" : $"Elemento {p.Elemento}",
                        Antes = Cota(p.AntesMm), Depois = Cota(p.DepoisMm) }).ToArray();
            }

            campo.TextChanged += (_, __) => AtualizarPrevia();
            campo.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };
            AtualizarPrevia();
            var janela = new Window { Title = "Recalcular Declividade", Width = 410, SizeToContent = SizeToContent.Height,
                FontFamily = FonteDasJanelas.Familia, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false, Content = painel };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            aplicar.Click += (_, __) => janela.DialogResult = true;
            percentual = 0;
            Log.Info("pedido: janela Recalcular Declividade");
            return janela.ShowDialog() == true && DeclividadeRamal.TentarLer(campo.Text, out percentual);
        }
    }
}
