using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
            var campo = new TextBox { Text = sugestao.ToString(cultura) };
            painel.Children.Add(new Label { Content = "Declividade da linha principal (%)", Target = campo,
                Padding = new Thickness(0, 0, 0, 4) });
            painel.Children.Add(campo);
            painel.Children.Add(new TextBlock { Text = "A rede gira em torno da saída fixa. Os ramais acompanham a rotação.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
            var aviso = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            painel.Children.Add(aviso);
            var cotas = new TextBlock { TextWrapping = TextWrapping.Wrap };
            painel.Children.Add(new ScrollViewer { Content = cotas, MaxHeight = 180,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 8, 0, 0) });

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
                if (!aplicar.IsEnabled)
                {
                    aviso.Text = "Digite um percentual positivo.";
                    cotas.Text = "";
                    return;
                }
                aviso.Text = valor < sugestao ? $"Sugestão para DN {diametroMm.ToString("0.#", cultura)}: {sugestao}% ou mais." : "";
                string Cota(double mm) => (mm / 1000).ToString("0.0000", cultura) + " m";
                cotas.Text = string.Join(Environment.NewLine, cotasDasPontas(valor).OrderByDescending(p => p.Saida)
                    .ThenBy(p => p.Elemento).Select(p => (p.Saida ? "Saída fixa" : $"Ponta do elemento {p.Elemento}")
                        + $" · {Cota(p.AntesMm)} → {Cota(p.DepoisMm)}"));
            }

            campo.TextChanged += (_, __) => AtualizarPrevia();
            campo.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };
            AtualizarPrevia();
            var janela = new Window { Title = "Recalcular Declividade", Width = 380, SizeToContent = SizeToContent.Height,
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
