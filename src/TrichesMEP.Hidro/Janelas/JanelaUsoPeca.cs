using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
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
        {
            const string pergunta = "Qual saída receberá o ramal de descarga?";
            JanelaBoca3D janela;
            try
            {
                var vertices = new List<Ponto>();
                var triangulos = new List<int>();
                var arestas = new List<IReadOnlyList<Ponto>>();
                MalhaDaPeca.Ler(opcoes[0].Peca, vertices, triangulos, arestas);
                janela = new JanelaBoca3D(nome, pergunta, vertices, triangulos, arestas, opcoes.Select(b => new MarcaBoca(
                    b.Conector.Origin.EmMm(), b.Conector.CoordinateSystem.BasisZ.SemUnidade(), b.Resumo)).ToArray());
                new WindowInteropHelper(janela).Owner = dono;
            }
            catch (Exception ex)
            {
                // A prévia 3D é um conforto: se a peça não puder ser desenhada, a escolha segue pela lista.
                Log.Erro("One Click Modelling: prévia 3D da peça indisponível.", ex);
                return EscolherOpcao(dono, nome, pergunta, opcoes.Select(b => b.Descricao).ToArray());
            }
            janela.ShowDialog();
            return janela.Escolhida;
        }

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
            var usar = new Button { Content = "Usar na prévia", IsDefault = true, Style = BotoesDasJanelas.Primario };
            usar.Click += (_, __) => janela.DialogResult = true;
            acoes.Children.Add(usar);
            acoes.Children.Add(new Button { Content = "Deixar pendente", IsCancel = true,
                Style = BotoesDasJanelas.Secundario, Margin = new Thickness(8, 0, 0, 0) });
            painel.Children.Add(acoes);
            return janela.ShowDialog() == true ? (PerfilTuboDaPrevia)lista.SelectedItem : null;
        }

        internal static int EscolherOpcao(IntPtr dono, string nome, string pergunta, string[] opcoes, string titulo = "One Click Modelling")
        {
            var painel = new StackPanel { Margin = new Thickness(16) };
            var janela = new Window
            {
                Title = titulo, Width = 490, SizeToContent = SizeToContent.Height, Content = painel,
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
                    Style = BotoesDasJanelas.Primario, Margin = new Thickness(0, 3, 0, 3) };
                botao.Click += (s, e) => { escolhido = indice; janela.DialogResult = true; };
                painel.Children.Add(botao);
            }
            painel.Children.Add(new Button { Content = "Cancelar", IsCancel = true, Style = BotoesDasJanelas.Secundario, Margin = new Thickness(0, 8, 0, 0) });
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
