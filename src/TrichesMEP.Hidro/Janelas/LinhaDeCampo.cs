using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>As linhas do formulário: o rótulo, sempre da mesma largura, e o campo ao lado.</summary>
    internal static class LinhaDeCampo
    {
        internal static readonly GridLength LarguraDoRotulo = new GridLength(150);

        internal static Grid Montar(Grid linha, string rotulo, Control campo, GridLength larguraDoCampo)
        {
            linha.Margin = new Thickness(0, 2, 0, 2);
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = LarguraDoRotulo });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = larguraDoCampo });
            linha.Children.Add(RotuloDeCampo.Para(campo, rotulo, new Thickness(0, 4, 8, 4)));
            // Só com o rótulo ligado, o WPF dá o nome depois que o leitor de tela passa pelo rótulo.
            AutomationProperties.SetName(campo, rotulo);
            campo.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(campo, 1);
            linha.Children.Add(campo);
            return linha;
        }
    }
}
