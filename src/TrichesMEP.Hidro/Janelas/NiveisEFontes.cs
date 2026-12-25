using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>O que decide a leitura do modelo: os três níveis e o papel de cada fonte.</summary>
    internal sealed class NiveisEFontes : StackPanel
    {
        private static readonly IReadOnlyList<Opcao<PapelDaFonte>> Papeis = new[]
        {
            new Opcao<PapelDaFonte>(PapelDaFonte.Arq, "ARQ"), new Opcao<PapelDaFonte>(PapelDaFonte.Est, "EST"),
            new Opcao<PapelDaFonte>(PapelDaFonte.ArqEEst, "ARQ e EST"), new Opcao<PapelDaFonte>(PapelDaFonte.Ignorar, "Ignorar"),
        };

        private readonly ComboBox _analisado = new ComboBox(), _acima = new ComboBox(), _abaixo = new ComboBox();
        private readonly StackPanel _fontes = new StackPanel();
        private readonly Dictionary<string, PapelDaFonte> _papeis = new Dictionary<string, PapelDaFonte>();
        // O que o usuário mudou à mão, também na fonte que sair e voltar.
        private readonly Dictionary<string, PapelDaFonte> _corrigidos = new Dictionary<string, PapelDaFonte>();
        private readonly Action _aoTrocar;
        private IReadOnlyList<Opcao<int?>> _niveis = new Opcao<int?>[0];
        private bool _montando;

        /// <param name="aoTrocar">Só para o que o usuário troca, e não para o que a sessão mostra.</param>
        internal NiveisEFontes(Action aoTrocar)
        {
            _aoTrocar = aoTrocar;
            foreach (var (rotulo, campo) in new[] { ("Nível analisado", _analisado), ("De cima", _acima), ("De baixo", _abaixo) })
                Children.Add(LinhaDeCampo.Montar(new Grid(), rotulo, campo, new GridLength(1, GridUnitType.Star)));
            _analisado.SelectionChanged += (_, __) => AoTrocarNivel(() =>
                Oferecer(_niveis.ElementAtOrDefault(_analisado.SelectedIndex + 1)?.Valor,
                    _niveis.ElementAtOrDefault(_analisado.SelectedIndex - 1)?.Valor));
            _acima.SelectionChanged += (_, __) => AoTrocarNivel(null);
            _abaixo.SelectionChanged += (_, __) => AoTrocarNivel(null);
            Children.Add(BlocoDeTexto.Titulo("Fontes"));
            Children.Add(_fontes);
            Children.Add(BlocoDeTexto.Nota("Duas revisões da mesma disciplina: deixe uma em Ignorar."));
        }

        internal Opcao<int?> Analisado => _analisado.SelectedItem as Opcao<int?>;
        internal int? Acima => (_acima.SelectedItem as Opcao<int?>)?.Valor;
        /// <summary>O analisado é o nível mais alto do modelo.</summary>
        internal bool SemNivelAcima => Analisado != null && _acima.Items.Count == 0;
        internal int? Abaixo => (_abaixo.SelectedItem as Opcao<int?>)?.Valor;
        /// <summary>O nível de baixo escolhido saiu da lista, e a linha ficou em branco. "Nenhum" é uma escolha.</summary>
        internal bool FaltaAbaixo => _abaixo.SelectedItem == null;
        internal IReadOnlyDictionary<string, PapelDaFonte> PapelPorFonte => new Dictionary<string, PapelDaFonte>(_papeis);

        internal void MostrarNiveis(IReadOnlyList<(int Id, string Nome)> niveis, int analisado, int? acima, int? abaixo) => Montar(() =>
        {
            _niveis = niveis.Select(n => new Opcao<int?>(n.Id, n.Nome)).ToList();
            Preencher(_analisado, _niveis, analisado);
            Oferecer(acima, abaixo);
        });

        internal void MostrarFontes(IReadOnlyList<(string Id, string Nome, PapelDaFonte Sugerido)> fontes)
        {
            _fontes.Children.Clear();
            _papeis.Clear();
            foreach (var (id, nome, sugerido) in fontes)
            {
                _papeis[id] = _corrigidos.TryGetValue(id, out PapelDaFonte corrigido) ? corrigido : sugerido;
                var papel = new ComboBox { ItemsSource = Papeis, SelectedItem = Papeis.First(p => p.Valor == _papeis[id]) };
                papel.SelectionChanged += (_, __) =>
                {
                    _papeis[id] = _corrigidos[id] = ((Opcao<PapelDaFonte>)papel.SelectedItem).Valor;
                    _aoTrocar();
                };
                _fontes.Children.Add(Linha(nome, papel));
            }
        }

        // O nome inteiro, em quantas linhas precisar: é no fim dele que vem "(descarregado)".
        private static Grid Linha(string nome, ComboBox papel)
        {
            var linha = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            linha.ColumnDefinitions.Add(new ColumnDefinition());
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            // O nome vai num TextBlock: direto no Label, o sublinhado, comum em nome de arquivo, some como tecla de atalho.
            var rotulo = new Label { Content = BlocoDeTexto.Normal(nome), Target = papel, Padding = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(papel, nome);
            papel.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(papel, 1);
            linha.Children.Add(rotulo);
            linha.Children.Add(papel);
            return linha;
        }

        // De cada lado do analisado, só os níveis que ficam daquele lado.
        private void Oferecer(int? acima, int? abaixo)
        {
            int analisado = _analisado.SelectedIndex;
            Preencher(_acima, _niveis.Skip(analisado + 1).ToList(), acima);
            Preencher(_abaixo, _niveis.Take(analisado).Prepend(new Opcao<int?>(null, "Nenhum")).ToList(), abaixo);
        }

        private static void Preencher(ComboBox lista, IReadOnlyList<Opcao<int?>> niveis, int? escolhido)
        {
            lista.ItemsSource = niveis;
            lista.SelectedItem = niveis.FirstOrDefault(n => n.Valor == escolhido);
        }

        private void AoTrocarNivel(Action antes)
        {
            if (_montando) return;
            if (antes != null) Montar(antes);
            _aoTrocar();
        }

        private void Montar(Action montar)
        {
            _montando = true;
            try { montar(); }
            finally { _montando = false; }
        }
    }
}
