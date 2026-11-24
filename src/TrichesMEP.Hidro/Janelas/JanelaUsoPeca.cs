using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Janelas
{
    internal static class JanelaUsoPeca
    {
        internal static TipoPecaSanitaria Escolher(IntPtr dono, string nome, TipoPecaSanitaria[] opcoes)
        {
            int i = EscolherOpcao(dono, nome, "Qual é o uso desta peça?", opcoes.Select(Rotulo).ToArray());
            return i < 0 ? TipoPecaSanitaria.Desconhecido : opcoes[i];
        }

        internal static int EscolherBoca(IntPtr dono, string nome, BocaRaloCatalogo[] opcoes)
            => EscolherOpcao(dono, nome, "Qual boca receberá o ramal de descarga?", opcoes.Select(b => b.Descricao).ToArray());

        internal static int EscolherDestino(IntPtr dono, string nome, string[] bocas)
            => EscolherOpcao(dono, nome, "Em qual boca o ramal deve chegar?", bocas);

        internal static PerfilTuboDaPrevia EscolherPerfil(IntPtr dono, TipoTrechoSanitario rede,
            double diametro, IReadOnlyList<PerfilTuboDaPrevia> perfis)
        {
            var painel = new StackPanel { Margin = new Thickness(16) };
            var janela = new Window { Title = "One Click Modelling", Width = 560, Content = painel,
                FontFamily = FonteDasJanelas.Familia,
                SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
            new WindowInteropHelper(janela).Owner = dono;
            painel.Children.Add(new TextBlock { Text = $"Qual sistema e tipo de tubo usar para {rede} DN {diametro:0}?",
                TextWrapping = TextWrapping.Wrap, FontSize = 16 });
            var lista = new ComboBox { ItemsSource = perfis, SelectedIndex = 0, Margin = new Thickness(0, 12, 0, 12) };
            painel.Children.Add(lista);
            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var usar = new Button { Content = "Usar na prévia", IsDefault = true, Padding = new Thickness(10, 4, 10, 4) };
            usar.Click += (_, __) => janela.DialogResult = true;
            acoes.Children.Add(usar);
            acoes.Children.Add(new Button { Content = "Deixar pendente", IsCancel = true,
                Padding = usar.Padding, Margin = new Thickness(8, 0, 0, 0) });
            painel.Children.Add(acoes);
            return janela.ShowDialog() == true ? (PerfilTuboDaPrevia)lista.SelectedItem : null;
        }

        private static int EscolherOpcao(IntPtr dono, string nome, string pergunta, string[] opcoes)
        {
            var painel = new StackPanel { Margin = new Thickness(16) };
            var janela = new Window
            {
                Title = "One Click Modelling", Width = 490, SizeToContent = SizeToContent.Height, Content = painel,
                FontFamily = FonteDasJanelas.Familia,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
            };
            new WindowInteropHelper(janela).Owner = dono;
            painel.Children.Add(new TextBlock { Text = pergunta, FontSize = 18 });
            painel.Children.Add(new TextBlock { Text = nome, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12) });
            int escolhido = -1;
            for (int i = 0; i < opcoes.Length; i++)
            {
                int indice = i;
                var botao = new Button { Content = new TextBlock { Text = opcoes[i], TextWrapping = TextWrapping.Wrap },
                    MinHeight = 31, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(0, 2, 0, 2) };
                botao.Click += (s, e) => { escolhido = indice; janela.DialogResult = true; };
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
