using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Um lugar por aparelho ou grupo, com a alternativa logo abaixo. A ordem é sempre a da análise.</summary>
    internal sealed class ListaDeLugares : ListaMarcavel
    {
        private const double LarguraDaMarca = 30, RecuoDaAlternativa = 14, LarguraDoMotivo = 115;
        private readonly TextBlock _semLinhas = BlocoDeTexto.Normal();
        private readonly CheckBox _mostrar = new CheckBox { Margin = new Thickness(0, 4, 0, 0) };
        private readonly Button _todos;

        internal ListaDeLugares(Action aoMarcar, Action aoSelecionar) : base(aoMarcar, aoSelecionar)
        {
            Tabela.CanUserSortColumns = false;
            // O botão de cima, a tabela e a caixa de baixo, sem mudar a ordem dos controles fora da lista.
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Local);
            _todos = GrupoDeEscolha.BotaoPequeno("", () =>
            {
                if (TudoMarcado) Marcar(Linhas.Where(l => l.Marcado), false);
                else Marcar(Linhas.Where(l => l.Principal), true);
            });
            _todos.HorizontalAlignment = HorizontalAlignment.Right;
            _todos.Margin = new Thickness(0, 0, 0, 4);
            _todos.TabIndex = 0;
            Tabela.TabIndex = 1;
            Tabela.RowStyle.Setters.Add(new Setter(ToolTipProperty, new Binding(nameof(LinhaDeLocal.Dica))));
            ColunaDaMarca(LarguraDaMarca);
            DataGridTextColumn local = Tabela.Local(3);
            var segunda = new DataTrigger { Binding = new Binding(nameof(LinhaDeLocal.SegundaLinha)), Value = true };
            segunda.Setters.Add(new Setter(MarginProperty, new Thickness(RecuoDaAlternativa, 2, 4, 2)));
            local.ElementStyle.Triggers.Add(segunda);
            Tabela.Numero("Distância", nameof(LinhaDeLocal.DistanciaM), "0.00' m'");
            Tabela.RetoAte(4);
            var motivo = Tabela.Texto("Motivo", nameof(LinhaDeLocal.Motivo), 5);
            motivo.MinWidth = LarguraDoMotivo;
            // Na seleção vale o contraste do Windows.
            var origem = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DataGridRow), 1);
            var livre = new DataTrigger { Binding = new Binding(nameof(DataGridRow.IsSelected)) { RelativeSource = origem }, Value = false };
            livre.Setters.Add(new Setter(TextBlock.ForegroundProperty, new Binding(nameof(LinhaDeLocal.CorDoMotivo))));
            motivo.ElementStyle.Triggers.Add(livre);

            SetDock(_mostrar, Dock.Bottom);
            _mostrar.Click += (_, __) =>
            {
                Filtrar();
                Marcar(Linhas.Where(l => l.Marcado && l.Recolhida && _mostrar.IsChecked != true), false);
            };
            SetDock(_semLinhas, Dock.Top);
            Children.Add(_semLinhas);
            SetDock(_todos, Dock.Top);
            Children.Add(_todos);
            Children.Add(Tabela);
        }

        protected override void Preencher(ResultadoDaAnalise resultado)
        {
            int quantos = Linhas.Where(l => l.Recolhida).SelectMany(l => l.Local.Lugar.Aparelhos)
                .Select(a => (a.Tipo, a.Numero)).Distinct().Count();
            BlocoDeTexto.Trocar(_semLinhas, resultado != null && Linhas.Count == 0
                ? $"{resultado.Resumo} Veja o motivo em Avisos da análise.".TrimStart() : null);
            _mostrar.IsChecked = Linhas.Any(l => l.Marcado && l.Recolhida); // nenhuma marca fora da vista
            _mostrar.Content = $"Mostrar {quantos} perto de shaft de banheiro";
            if (quantos == 0) Children.Remove(_mostrar);
            else if (!Children.Contains(_mostrar)) Children.Insert(0, _mostrar);
            Tabela.ItemsSource = new ListCollectionView(Linhas.OrderBy(l => l.Recolhida).ToList());
            Filtrar();
            MostrarTodos();
        }

        private bool TudoMarcado => Linhas.Where(l => l.Principal).All(l => l.Marcado);

        protected override void AoMarcar()
        {
            MostrarTodos();
            base.AoMarcar();
        }

        private void MostrarTodos()
        {
            _todos.Content = TudoMarcado ? "Desmarcar todos" : "Marcar todos";
            _todos.Visibility = Linhas.Any(l => l.Principal) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Filtrar()
        {
            Tabela.Items.Filter = item => _mostrar.IsChecked == true || !((LinhaDeLocal)item).Recolhida;
            Tabela.Visibility = Quantidade > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
