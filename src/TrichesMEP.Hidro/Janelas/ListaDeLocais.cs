using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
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
    /// <summary>Os locais do resultado: a tabela, as marcas e a ordem, pelo cabeçalho ou pelo teclado.</summary>
    internal sealed class ListaDeLocais : DockPanel
    {
        private const string Marcado = "Marcado";

        private readonly TabelaDeLocais _tabela = new TabelaDeLocais("Locais");
        private readonly Dictionary<DataGridColumn, Func<LinhaDeLocal, IComparable>> _valores =
            new Dictionary<DataGridColumn, Func<LinhaDeLocal, IComparable>>();
        private readonly ComboBox _ordenarPor = new ComboBox { Width = 140 };
        private readonly CheckBox _decrescente = new CheckBox { Content = "Decrescente", Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _semLinhas = BlocoDeTexto.Normal(),
            _nota = BlocoDeTexto.Nota("Um local por face. Para outro trecho da mesma parede, use Meu ponto.");
        private readonly StackPanel _ordem = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        private readonly Action _aoMarcar;
        private bool _comRetoAte;
        private List<LinhaDeLocal> _linhas = new List<LinhaDeLocal>();

        internal ListaDeLocais(Action aoMarcar, Action aoSelecionar)
        {
            _aoMarcar = aoMarcar;
            // Rolando de linha em linha, a que passa da altura da lista, na menor tela, não se leria inteira.
            VirtualizingPanel.SetScrollUnit(_tabela, ScrollUnit.Pixel);
            Colunas();
            _tabela.SelectionChanged += (_, __) => aoSelecionar();
            _tabela.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Space || !((e.OriginalSource as FrameworkElement)?.DataContext is LinhaDeLocal linha)) return;
                linha.Marcado = !linha.Marcado;
                e.Handled = true;
            };
            _tabela.Sorting += (_, e) =>
            {
                e.Handled = true; // a ordem do WPF põe o nulo no começo
                _decrescente.IsChecked = e.Column.SortDirection == ListSortDirection.Ascending;
                _ordenarPor.SelectedIndex = 1 + _tabela.Columns.IndexOf(e.Column);
            };
            _ordenarPor.SelectionChanged += (_, __) => Ordenar();
            _decrescente.Checked += (_, __) => Ordenar();
            _decrescente.Unchecked += (_, __) => Ordenar();
            _ordem.Children.Add(RotuloDeCampo.Para(_ordenarPor, "Ordenar por", new Thickness(0, 4, 8, 4)));
            AutomationProperties.SetName(_ordenarPor, "Ordenar por");
            _ordem.Children.Add(_ordenarPor);
            _ordem.Children.Add(_decrescente);
            foreach (var (bloco, lado) in new (UIElement, Dock)[] { (_semLinhas, Dock.Top), (_ordem, Dock.Top), (_nota, Dock.Bottom) })
            {
                SetDock(bloco, lado);
                Children.Add(bloco);
            }
            Children.Add(_tabela);
            _semLinhas.Margin = new Thickness(0, 0, 0, 8);
            _nota.Margin = new Thickness(0, 4, 0, 0);
            Mostrar(null);
        }

        internal LocalAnalisado Selecionado => _tabela.Selecionado;
        internal void TirarSelecao() => _tabela.SelectedItem = null;

        /// <summary>Na ordem da análise, qualquer que seja a da tela.</summary>
        internal IReadOnlyList<LocalAnalisado> Marcados => _linhas.Where(l => l.Marcado).Select(l => l.Local).ToList();
        internal bool TemOQueMarcar => _linhas.Any(l => l.PodeMarcar);
        internal int Quantidade => _linhas.Count;

        /// <param name="resultado">Nulo sem resultado.</param>
        internal void Mostrar(ResultadoDaAnalise resultado)
        {
            _linhas = resultado == null ? new List<LinhaDeLocal>()
                : resultado.Locais.Select((local, i) => new LinhaDeLocal(local, i, resultado.Conferido)).ToList();
            foreach (LinhaDeLocal linha in _linhas) linha.PropertyChanged += (_, __) => _aoMarcar();
            bool comRetoAte = _linhas.Any(l => l.RetoAte != null);
            if (Quantidade > 0 && comRetoAte != _comRetoAte) // vazia durante o cálculo, a lista guarda a ordem
            {
                _comRetoAte = comRetoAte;
                Colunas();
            }
            _tabela.ItemsSource = new ListCollectionView(_linhas);
            Ordenar();
            _semLinhas.Text = resultado == null ? "A lista aparece depois de Analisar."
                : TextoDeShafts.DoMotivoMaisFrequente(resultado.Descartados);
            _semLinhas.Visibility = Quantidade == 0 ? Visibility.Visible : Visibility.Collapsed;
            _ordem.Visibility = _nota.Visibility = _tabela.Visibility = Quantidade == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>De novo quando "Reto até" entra ou sai. A ordem escolhida continua, a não ser que a coluna dela tenha saído.</summary>
        private void Colunas()
        {
            string escolhida = $"{_ordenarPor.SelectedItem}";
            _tabela.TirarColunas(juntas: _comRetoAte);
            _valores.Clear();
            // As larguras em que nenhuma palavra quebra no meio, na janela como ela abre. Com "Reto até", a caixa é quase só a marca: o que
            // ela cede vai para Situação, e Local não encolhe na janela mais estreita.
            (double larguraDaCaixa, double partesDoLocal, double partesDoTexto) = _comRetoAte ? (20, 6, 5) : (30, 4, 3);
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
                MinWidth = larguraDaCaixa, SortMemberPath = nameof(LinhaDeLocal.Marcado),
                HeaderStyle = new Style(typeof(DataGridColumnHeader)) };
            marcado.HeaderStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, Marcado));
            marcado.HeaderStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            _tabela.Columns.Add(marcado);
            _valores[marcado] = l => !l.Marcado; // os marcados primeiro
            _valores[_tabela.Local(partesDoLocal)] = l => l.Nome;
            _valores[_tabela.Numero("Rota\n(m)", nameof(LinhaDeLocal.RotaM), "0.0")] = l => l.RotaM;
            _valores[_tabela.Numero("Vigas", nameof(LinhaDeLocal.Vigas))] = l => l.Vigas;
            _valores[_tabela.Numero("Paredes", nameof(LinhaDeLocal.Paredes))] = l => l.Paredes;
            _valores[_tabela.Numero("Sobra\n(cm)", nameof(LinhaDeLocal.SobraCm), "0.#")] = l => l.SobraCm;
            if (_comRetoAte) _valores[_tabela.RetoAte(partesDoTexto)] = l => -l.Local.Descida?.Vencidos; // quem desce mais primeiro
            DataGridColumn situacao = _tabela.Texto("Situação", nameof(LinhaDeLocal.Situacao), partesDoTexto);
            situacao.MinWidth = 65; // cabe "conferido,", na janela mais estreita
            _valores[situacao] = l => l.Situacao;

            var ordens = new List<Opcao<DataGridColumn>> { new Opcao<DataGridColumn>(null, "Ordem da análise"),
                new Opcao<DataGridColumn>(marcado, Marcado) };
            ordens.AddRange(_tabela.Columns.Skip(1).Select(c => new Opcao<DataGridColumn>(c, $"{c.Header}".Replace('\n', ' '))));
            _ordenarPor.ItemsSource = ordens;
            _ordenarPor.SelectedIndex = Math.Max(0, ordens.FindIndex(o => o.ToString() == escolhida));
        }

        private void Ordenar()
        {
            DataGridColumn coluna = (_ordenarPor.SelectedItem as Opcao<DataGridColumn>)?.Valor;
            bool decrescente = _decrescente.IsChecked == true;
            _decrescente.IsEnabled = coluna != null;
            foreach (DataGridColumn outra in _tabela.Columns) outra.SortDirection = null;
            if (coluna != null) coluna.SortDirection = decrescente ? ListSortDirection.Descending : ListSortDirection.Ascending;
            if (_tabela.ItemsSource is ListCollectionView vista)
                vista.CustomSort = coluna == null ? null : new PorValor(_valores[coluna], decrescente ? -1 : 1);
        }

        /// <summary>O que não tem valor fica no fim nos dois sentidos, e o empate segue a ordem da análise.</summary>
        private sealed class PorValor : IComparer
        {
            private readonly Func<LinhaDeLocal, IComparable> _valor;
            private readonly int _sentido;

            internal PorValor(Func<LinhaDeLocal, IComparable> valor, int sentido) { _valor = valor; _sentido = sentido; }

            public int Compare(object a, object b)
            {
                LinhaDeLocal primeira = (LinhaDeLocal)a, segunda = (LinhaDeLocal)b;
                IComparable valorA = _valor(primeira), valorB = _valor(segunda);
                int ordem = valorA == null || valorB == null ? (valorA == null).CompareTo(valorB == null)
                    : _sentido * valorA.CompareTo(valorB);
                return ordem != 0 ? ordem : primeira.Ordem - segunda.Ordem;
            }
        }
    }
}
