using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    internal static class IndicadorDeShaft
    {
        private static readonly Brush Verde = Pincel(0x17, 0x72, 0x3B);
        private static readonly Brush Azul = Pincel(0x1B, 0x5E, 0x9E);
        private static readonly Brush Ocre = Pincel(0x89, 0x66, 0x00);
        private static readonly Brush Laranja = Pincel(0xA3, 0x40, 0x00);
        private static readonly Brush Vermelho = Pincel(0xB4, 0x23, 0x18);

        internal static Brush Cor(ClasseDeShaft classe) => SystemParameters.HighContrast
            ? SystemColors.WindowTextBrush
            : classe switch
            {
                ClasseDeShaft.Pronto => Verde,
                ClasseDeShaft.SoPedirOFuro => Azul,
                ClasseDeShaft.FaltaConferir => Ocre,
                ClasseDeShaft.MudaProjetoDeOutro => Laranja,
                ClasseDeShaft.SemSaida => Vermelho,
                _ => SystemColors.WindowTextBrush
            };

        /// <summary>A conta do pavimento, cada classe na cor dela. O texto diz tudo: a cor só ajuda a achar.</summary>
        internal static void Contar(TextBlock bloco, QuadroDeShafts quadro)
        {
            bloco.Inlines.Clear();
            foreach (var classe in quadro.Contagem)
            {
                if (bloco.Inlines.Count > 0) bloco.Inlines.Add(new Run(" · "));
                bloco.Inlines.Add(new Run(classe.Value) { Foreground = Cor(classe.Key) });
            }
            AutomationProperties.SetName(bloco, quadro.Resumo);
        }

        /// <summary>A classe e o pior fato, em poucas linhas, para comparar o antes e o depois de uma proposta.</summary>
        internal static void Resumir(StackPanel painel, ClassificacaoDeShaft local, bool comNome)
        {
            var titulo = BlocoDeTexto.Titulo(comNome ? $"{local.Titulo} · {local.Nome}" : local.Titulo);
            titulo.Foreground = Cor(local.Classe);
            titulo.Margin = new Thickness(0, 0, 0, 2);
            painel.Children.Add(titulo);
            var motivo = BlocoDeTexto.Normal(local.Motivo);
            motivo.Margin = new Thickness(0, 0, 0, 6);
            painel.Children.Add(motivo);
        }

        internal static void Adicionar(StackPanel painel, ClassificacaoDeShaft local)
        {
            var titulo = BlocoDeTexto.Titulo($"{local.Titulo} · {local.Nome}");
            titulo.Foreground = Cor(local.Classe);
            painel.Children.Add(titulo);
            painel.Children.Add(BlocoDeTexto.Normal(local.Motivo));
            if (!string.IsNullOrEmpty(local.Alternativa))
                painel.Children.Add(BlocoDeTexto.Nota(local.Alternativa));
            if (string.IsNullOrEmpty(local.Detalhes)) return;
            var texto = BlocoDeTexto.Normal(local.Detalhes);
            texto.Margin = new Thickness(18, 4, 0, 0);
            var detalhes = new Expander { Header = "Detalhes técnicos", Content = texto,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 4, 0, 0) };
            AutomationProperties.SetName(detalhes, $"Detalhes técnicos de {local.Nome}");
            painel.Children.Add(detalhes);
        }

        private static Brush Pincel(byte r, byte g, byte b)
        {
            var pincel = new SolidColorBrush(Color.FromRgb(r, g, b));
            pincel.Freeze();
            return pincel;
        }
    }
}
