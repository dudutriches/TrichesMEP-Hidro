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
        private bool _juntas;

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

        /// <summary>Para montar outras: a coluna que o WPF já mediu não encolhe.</summary>
        /// <param name="juntas">As próximas, com menos espaço dos lados do texto, para caber uma a mais.</param>
        internal void TirarColunas(bool juntas) { Columns.Clear(); _juntas = juntas; }

        /// <summary>A coluna que diz qual é a linha, onde o Tab para.</summary>
        internal DataGridTextColumn Local(double partes)
        {
            DataGridTextColumn coluna = Texto("Local", nameof(LinhaDeLocal.Nome), partes);
            coluna.CellStyle = new Style(typeof(DataGridCell));
            return coluna;
        }

        /// <summary>Até onde a prumada desce reta e, na dica, o motivo.</summary>
        internal DataGridColumn RetoAte(double partes)
        {
            DataGridColumn coluna = Texto("Reto até", nameof(LinhaDeLocal.RetoAte), partes);
            coluna.MinWidth = 85; // cabe "Intermediário"
            coluna.CellStyle = new Style(typeof(DataGridCell), CellStyle);
            coluna.CellStyle.Setters.Add(new Setter(ToolTipProperty, new Binding(nameof(LinhaDeLocal.MotivoDoRetoAte))));
            return coluna;
        }

        /// <param name="partes">Quanto da largura que sobra fica com a coluna.</param>
        internal DataGridTextColumn Texto(string titulo, string propriedade, double partes)
        {
            var celula = new Style(typeof(TextBlock));
            celula.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            celula.Setters.Add(new Setter(MarginProperty, _juntas ? new Thickness(3, 2, 3, 2) : new Thickness(4, 2, 4, 2)));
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
            if (_juntas) coluna.HeaderStyle.Setters.Add(new Setter(PaddingProperty, new Thickness(3, 4, 3, 4))); // no WPF, 5 dos lados
            return coluna;
        }

        private DataGridTextColumn Coluna(string titulo, Binding valor, Style celula, DataGridLength largura)
        {
            celula.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
            var coluna = new DataGridTextColumn { Header = titulo, Binding = valor, ElementStyle = celula, Width = largura };
            Columns.Add(coluna);
            return coluna;
        }
    }
}
