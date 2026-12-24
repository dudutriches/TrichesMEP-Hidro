using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>A tabela dos locais do resultado e a dos descartados: a mesma aparência e o mesmo comportamento.</summary>
    internal sealed class TabelaDeLocais : DataGrid
    {
        private static readonly CultureInfo Portugues = CultureInfo.GetCultureInfo("pt-BR");

        internal TabelaDeLocais(string nome)
        {
            AutomationProperties.SetName(this, nome);
            AutoGenerateColumns = CanUserAddRows = CanUserDeleteRows = CanUserReorderColumns = false;
            IsReadOnly = true;
            IsSynchronizedWithCurrentItem = false; // com a ordem própria da lista, o WPF escolheria a primeira linha sozinho
            SelectionMode = DataGridSelectionMode.Single;
            HeadersVisibility = DataGridHeadersVisibility.Column;
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal;
            HorizontalGridLinesBrush = SystemColors.ControlLightBrush;
            Background = SystemColors.WindowBrush;
            FontSize = BlocoDeTexto.Pequeno;

            // O Tab para na tabela uma vez só, no local da linha escolhida ou da primeira. Dentro dela andam as setas.
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
            CellStyle = new Style(typeof(DataGridCell));
            CellStyle.Setters.Add(new Setter(IsTabStopProperty, false));
            RowStyle = new Style(typeof(DataGridRow));
            RowStyle.Setters.Add(new Setter(KeyboardNavigation.TabNavigationProperty, KeyboardNavigationMode.Once));
            RowStyle.Setters.Add(new Setter(TabIndexProperty, 1));
            var escolhida = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true };
            escolhida.Setters.Add(new Setter(TabIndexProperty, 0));
            RowStyle.Triggers.Add(escolhida);
        }

        internal LocalAnalisado Selecionado => (SelectedItem as LinhaDeLocal)?.Local;

        /// <summary>A coluna que diz qual é a linha, onde o Tab para.</summary>
        internal DataGridColumn Local(double partes)
        {
            DataGridColumn coluna = Texto("Local", nameof(LinhaDeLocal.Nome), partes);
            coluna.CellStyle = new Style(typeof(DataGridCell));
            return coluna;
        }

        /// <param name="partes">Quanto da largura que sobra fica com a coluna.</param>
        internal DataGridColumn Texto(string titulo, string propriedade, double partes)
        {
            var celula = new Style(typeof(TextBlock));
            celula.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            celula.Setters.Add(new Setter(MarginProperty, new Thickness(4, 2, 4, 2)));
            return Coluna(titulo, new Binding(propriedade), celula, new DataGridLength(partes, DataGridLengthUnitType.Star));
        }

        internal DataGridColumn Numero(string titulo, string propriedade, string formato = "0")
        {
            var celula = new Style(typeof(TextBlock));
            celula.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
            celula.Setters.Add(new Setter(MarginProperty, new Thickness(4, 2, 6, 2)));
            var valor = new Binding(propriedade) { StringFormat = formato, ConverterCulture = Portugues };
            DataGridColumn coluna = Coluna(titulo, valor, celula, DataGridLength.Auto);
            coluna.HeaderStyle = new Style(typeof(DataGridColumnHeader));
            coluna.HeaderStyle.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Right));
            return coluna;
        }

        private DataGridColumn Coluna(string titulo, Binding valor, Style celula, DataGridLength largura)
        {
            celula.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
            var coluna = new DataGridTextColumn { Header = titulo, Binding = valor, ElementStyle = celula, Width = largura };
            Columns.Add(coluna);
            return coluna;
        }
    }
}
