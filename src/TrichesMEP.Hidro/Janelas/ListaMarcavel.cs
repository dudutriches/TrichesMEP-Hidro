using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>O que as duas listas de resultado têm em comum: seleção, marcas e operação pelo teclado.</summary>
    internal abstract class ListaMarcavel : DockPanel
    {
        protected const string Marcado = "Marcado";
        protected readonly TabelaDeLocais Tabela = new TabelaDeLocais("Locais");
        private readonly Action _aoMarcar;
        private bool _emLote;
        protected List<LinhaDeLocal> Linhas { get; private set; } = new List<LinhaDeLocal>();

        protected ListaMarcavel(Action aoMarcar, Action aoSelecionar)
        {
            _aoMarcar = aoMarcar;
            // Na menor tela, uma linha pode ser mais alta que a tabela.
            VirtualizingPanel.SetScrollUnit(Tabela, ScrollUnit.Pixel);
            Tabela.SelectionChanged += (_, __) => aoSelecionar();
            Tabela.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Space || !((e.OriginalSource as FrameworkElement)?.DataContext is LinhaDeLocal linha)) return;
                linha.Marcado = !linha.Marcado;
                e.Handled = true;
            };
        }

        internal LocalAnalisado Selecionado => Tabela.Selecionado;
        internal void TirarSelecao() => Tabela.SelectedItem = null;

        /// <summary>Na ordem da análise, qualquer que seja a da tela.</summary>
        internal IReadOnlyList<LocalAnalisado> Marcados => Linhas.Where(l => l.Marcado).Select(l => l.Local).ToList();
        /// <summary>Só as que estão à vista.</summary>
        internal IReadOnlyList<LocalAnalisado> Marcaveis =>
            Tabela.Items.Cast<LinhaDeLocal>().Where(l => l.PodeMarcar).Select(l => l.Local).ToList();
        internal int Quantidade => Tabela.Items.Count;

        /// <param name="resultado">Nulo sem resultado.</param>
        /// <param name="marcados">As linhas que nascem marcadas, se ainda estiverem no mesmo lugar.</param>
        internal void Mostrar(ResultadoDaAnalise resultado, IReadOnlyList<LocalAnalisado> marcados)
        {
            Linhas = resultado == null ? new List<LinhaDeLocal>() : resultado.Locais.Select((local, i) =>
                new LinhaDeLocal(local, i, resultado) { Marcado = marcados.Any(local.MesmaLinha) }).ToList();
            foreach (LinhaDeLocal linha in Linhas) linha.PropertyChanged += (_, __) => { if (!_emLote) AoMarcar(); };
            Preencher(resultado);
        }

        /// <summary>Várias marcas de uma vez: a janela responde, e o leitor de tela fala, uma vez só.</summary>
        protected void Marcar(IEnumerable<LinhaDeLocal> linhas, bool marcado)
        {
            _emLote = true;
            foreach (LinhaDeLocal linha in linhas) linha.Marcado = marcado;
            _emLote = false;
            AoMarcar();
        }

        protected virtual void AoMarcar() => _aoMarcar();

        protected abstract void Preencher(ResultadoDaAnalise resultado);

        protected DataGridColumn ColunaDaMarca(double largura)
        {
            var caixa = new FrameworkElementFactory(typeof(CheckBox));
            caixa.SetValue(FocusableProperty, false); // no teclado, quem marca é o Espaço na linha
            caixa.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            caixa.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            caixa.SetBinding(ToggleButton.IsCheckedProperty,
                new Binding(nameof(LinhaDeLocal.Marcado)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            caixa.SetBinding(IsEnabledProperty, new Binding(nameof(LinhaDeLocal.PodeMarcar)) { Mode = BindingMode.OneWay });
            caixa.SetBinding(AutomationProperties.NameProperty,
                new Binding(nameof(LinhaDeLocal.NomeDaCaixa)) { Mode = BindingMode.OneWay });
            // Sem o SortMemberPath, o WPF não deixa ordenar uma coluna de modelo.
            var marcado = new DataGridTemplateColumn { Header = "✓", CellTemplate = new DataTemplate { VisualTree = caixa },
                MinWidth = largura, SortMemberPath = nameof(LinhaDeLocal.Marcado), HeaderStyle = new Style(typeof(DataGridColumnHeader)) };
            marcado.HeaderStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, Marcado));
            marcado.HeaderStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            Tabela.Columns.Add(marcado);
            return marcado;
        }
    }
}
