using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Janelas
{
    internal static class JanelaUsoPeca
    {
        internal static TipoPecaSanitaria Escolher(IntPtr dono, string nome, TipoPecaSanitaria[] opcoes)
        {
            var painel = new StackPanel { Margin = new Thickness(16) };
            var janela = new Window
            {
                Title = "One Click Modelling", Width = 420, SizeToContent = SizeToContent.Height, Content = painel,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
            };
            new WindowInteropHelper(janela).Owner = dono;
            painel.Children.Add(new TextBlock { Text = "Qual é o uso desta peça?", FontSize = 18 });
            painel.Children.Add(new TextBlock { Text = nome, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12) });
            var escolhido = TipoPecaSanitaria.Desconhecido;
            foreach (var tipo in opcoes)
            {
                var botao = new Button { Content = Rotulo(tipo), MinHeight = 31, Margin = new Thickness(0, 2, 0, 2) };
                botao.Click += (s, e) => { escolhido = tipo; janela.DialogResult = true; };
                painel.Children.Add(botao);
            }
            painel.Children.Add(new Button { Content = "Cancelar", IsCancel = true, MinHeight = 28, Margin = new Thickness(0, 8, 0, 0) });
            janela.ShowDialog();
            return escolhido;
        }

        private static string Rotulo(TipoPecaSanitaria tipo)
        {
            switch (tipo)
            {
                case TipoPecaSanitaria.Lavatorio: return "Lavatório de banheiro";
                case TipoPecaSanitaria.PiaCozinha: return "Pia residencial ou de preparação de alimentos";
                case TipoPecaSanitaria.RaloSeco: return "Ralo seco (sem sifão próprio)";
                case TipoPecaSanitaria.RaloSifonado: return "Ralo sifonado (com fecho hídrico)";
                case TipoPecaSanitaria.MictorioValvula: return "Mictório com válvula de descarga";
                case TipoPecaSanitaria.MictorioCaixa: return "Mictório com caixa de descarga";
                case TipoPecaSanitaria.MictorioAutomatico: return "Mictório com descarga automática";
                default: throw new ArgumentOutOfRangeException(nameof(tipo));
            }
        }
    }
}
