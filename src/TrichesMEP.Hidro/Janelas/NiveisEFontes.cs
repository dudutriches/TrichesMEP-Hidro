using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>O que decide a leitura do modelo: os três níveis, onde o esgoto sai e o papel de cada fonte.</summary>
    internal sealed class NiveisEFontes : StackPanel
    {
        internal const string SaidaPerdida = "Escolha de novo onde o esgoto sai.";

        private static readonly IReadOnlyList<Opcao<PapelDaFonte>> Papeis = new[]
        {
            new Opcao<PapelDaFonte>(PapelDaFonte.Arq, "ARQ"), new Opcao<PapelDaFonte>(PapelDaFonte.Est, "EST"),
            new Opcao<PapelDaFonte>(PapelDaFonte.ArqEEst, "ARQ e EST"), new Opcao<PapelDaFonte>(PapelDaFonte.Ignorar, "Ignorar"),
        };

        private readonly ComboBox _analisado = new ComboBox(), _acima = new ComboBox(), _abaixo = new ComboBox(), _saida = new ComboBox();
        private readonly TextBlock _avisoDaSaida = BlocoDeTexto.Alerta();
        private readonly StackPanel _fontes = new StackPanel();
        private readonly Dictionary<string, PapelDaFonte> _papeis = new Dictionary<string, PapelDaFonte>();
        // O que o usuário mudou à mão, também na fonte que sair e voltar.
        private readonly Dictionary<string, PapelDaFonte> _corrigidos = new Dictionary<string, PapelDaFonte>();
        private readonly Action _aoTrocar;
        private IReadOnlyList<(int Id, string Nome, double NivelMm)> _niveis = new (int, string, double)[0];
        // Dos níveis, os que são pavimento com os papéis escolhidos, e quem diz quais são.
        private IReadOnlyList<(int Id, string Nome, double NivelMm)> _pavimentos;
        private Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> _contados = _ => new int[0];
        private bool _montando;

        /// <summary>As duas ações são só para o que o usuário troca, e não para o que a sessão mostra.</summary>
        /// <param name="aoTrocar">Um nível ou um papel.</param>
        /// <param name="aoTrocarSaida">Só a saída do esgoto: os dois pavimentos que dão as alturas continuam os mesmos.</param>
        internal NiveisEFontes(Action aoTrocar, Action aoTrocarSaida, GrupoDeAparelhos aparelhos)
        {
            _aoTrocar = aoTrocar;
            foreach (var (rotulo, campo) in new[] { ("Nível analisado", _analisado), ("De cima", _acima), ("De baixo", _abaixo),
                ("Esgoto sai em", _saida) })
                Children.Add(LinhaDeCampo.Montar(new Grid(), rotulo, campo, new GridLength(1, GridUnitType.Star)));
            int? Vizinho(int passo) =>
                _analisado.Items.Cast<Opcao<int?>>().ElementAtOrDefault(_analisado.SelectedIndex + passo)?.Valor;
            _analisado.SelectionChanged += (_, __) => AoTrocar(() => Oferecer(Vizinho(1), Vizinho(-1)));
            _acima.SelectionChanged += (_, __) => AoTrocar(OferecerSaidas);
            _abaixo.SelectionChanged += (_, __) => AoTrocar(OferecerSaidas);
            _saida.SelectionChanged += (_, __) =>
            {
                if (_montando) return;
                BlocoDeTexto.Trocar(_avisoDaSaida, null);
                aoTrocarSaida();
            };
            BlocoDeTexto.Trocar(_avisoDaSaida, null);
            Children.Add(_avisoDaSaida);
            Children.Add(aparelhos);
            Children.Add(BlocoDeTexto.Titulo("Fontes"));
            Children.Add(_fontes);
            Children.Add(BlocoDeTexto.Nota("Duas revisões da mesma disciplina: deixe uma em Ignorar."));
            Montar(OferecerSaidas);
        }

        internal Opcao<int?> Analisado => _analisado.SelectedItem as Opcao<int?>;
        internal int? Acima => (_acima.SelectedItem as Opcao<int?>)?.Valor;
        /// <summary>O analisado é o nível mais alto do modelo.</summary>
        internal bool SemNivelAcima => Analisado != null && _acima.Items.Count == 0;
        internal int? Abaixo => (_abaixo.SelectedItem as Opcao<int?>)?.Valor;
        /// <summary>O nível de baixo escolhido saiu da lista, e a linha ficou em branco. "Nenhum" é uma escolha.</summary>
        internal bool FaltaAbaixo => _abaixo.SelectedItem == null;
        /// <summary>Nula: não informada.</summary>
        internal SaidaDoEsgoto Saida => (_saida.SelectedItem as Opcao<SaidaDoEsgoto>)?.Valor;
        /// <summary>Os níveis dos pavimentos que a descida confere até a saída, de cima para baixo. Nenhum sem ela.</summary>
        internal IReadOnlyList<int> Conferidos => Saida == null ? new int[0]
            : Saida.Conferidos(Pavimentos, Nivel(Abaixo)).Select(pavimento => IdNaCota(pavimento.NivelMm)).ToArray();
        /// <summary>O nível do pavimento que tem o esgoto no teto. Nulo com ele no solo e sem a saída.</summary>
        internal int? PavimentoDaSaida => Saida == null || Saida.NoSolo ? (int?)null : IdNaCota(Saida.NivelMm);
        /// <summary>A recusa quando a descida até a saída passaria por pavimento que não seria lido. Nula quando não há e sem a
        /// saída.</summary>
        internal string Pulado =>
            Saida == null ? null : SaidaDoEsgoto.Pulado(Pavimentos, Nivel(Analisado.Valor).Value, Nivel(Abaixo));
        internal IReadOnlyDictionary<string, PapelDaFonte> PapelPorFonte => new Dictionary<string, PapelDaFonte>(_papeis);

        private IReadOnlyList<(string Nome, double NivelMm)> Pavimentos => _pavimentos.Select(n => (n.Nome, n.NivelMm)).ToList();

        /// <summary>Tira a nota até a saída se perder outra vez: quem quer ficar em "Não informado" não tem o que trocar.</summary>
        internal void EsquecerSaidaPerdida() => BlocoDeTexto.Trocar(_avisoDaSaida, null);

        internal void NaTransicao(int analisado, int acima, int? abaixo) => MostrarNiveis(_niveis, analisado, acima, abaixo);

        /// <summary>Os três níveis e a saída. O papel das fontes fica com a última correção do usuário.</summary>
        internal Action Guardar()
        {
            int? analisado = Analisado?.Valor, acima = Acima, abaixo = Abaixo;
            SaidaDoEsgoto saida = Saida;
            return () => Montar(() =>
            {
                Preencher(_analisado, Opcoes(_niveis), analisado);
                Oferecer(acima, abaixo);
                EsquecerSaidaPerdida();
                OferecerSaidas(saida);
            });
        }

        internal void MostrarNiveis(IReadOnlyList<(int Id, string Nome, double NivelMm)> niveis, int analisado, int? acima,
            int? abaixo) => Montar(() =>
        {
            _niveis = niveis;
            Preencher(_analisado, Opcoes(niveis), analisado);
            Oferecer(acima, abaixo);
        });

        /// <param name="contados">Os ids dos níveis que são pavimento com cada escolha de papéis.</param>
        internal void MostrarPavimentos(Func<IReadOnlyDictionary<string, PapelDaFonte>, IReadOnlyCollection<int>> contados)
        {
            _contados = contados;
            Montar(OferecerSaidas);
        }

        /// <summary>Quem é pavimento com elas vem em seguida, por <see cref="MostrarPavimentos"/>: com os pisos das fontes de antes, a
        /// saída escolhida se perderia sem motivo.</summary>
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
                    AoTrocar(OferecerSaidas);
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
            Preencher(_acima, Opcoes(_niveis.Skip(analisado + 1)), acima);
            Preencher(_abaixo, Opcoes(_niveis.Take(analisado)).Prepend(new Opcao<int?>(null, "Nenhum")).ToList(), abaixo);
            OferecerSaidas();
        }

        private void OferecerSaidas() => OferecerSaidas(Saida); // a mesma, pela cota

        private void OferecerSaidas(SaidaDoEsgoto escolhida)
        {
            IReadOnlyCollection<int> contados = _contados(PapelPorFonte);
            _pavimentos = _niveis.Where(n => contados.Contains(n.Id)).ToList();
            var saidas = new List<Opcao<SaidaDoEsgoto>> { new Opcao<SaidaDoEsgoto>(null, "Não informado") };
            var analisado = Nivel(Analisado?.Valor);
            if (analisado.HasValue)
                saidas.AddRange(SaidaDoEsgoto.Opcoes(Pavimentos, analisado.Value, Nivel(Abaixo))
                    .Select(saida => new Opcao<SaidaDoEsgoto>(saida, TextoDaDescida.DaSaida(saida))));
            Preencher(_saida, saidas, escolhida);
            if (_saida.SelectedItem != null) return;
            _saida.SelectedIndex = 0;
            BlocoDeTexto.Anunciar(_avisoDaSaida, SaidaPerdida);
        }

        private (string Nome, double NivelMm)? Nivel(int? id) => _niveis.Where(n => n.Id == id)
            .Select(n => ((string, double)?)(n.Nome, n.NivelMm)).FirstOrDefault();

        // Nunca pelo nome, que pode se repetir. De dois níveis na mesma cota, vale o escolhido em De baixo.
        private int IdNaCota(double nivelMm) =>
            _niveis.Where(n => n.Id == Abaixo).Concat(_pavimentos).First(n => n.NivelMm == nivelMm).Id;

        private static List<Opcao<int?>> Opcoes(IEnumerable<(int Id, string Nome, double NivelMm)> niveis) =>
            niveis.Select(n => new Opcao<int?>(n.Id, n.Nome)).ToList();

        private static void Preencher<T>(ComboBox lista, IReadOnlyList<Opcao<T>> opcoes, T escolhida)
        {
            lista.ItemsSource = opcoes;
            lista.SelectedItem = opcoes.FirstOrDefault(opcao => Equals(opcao.Valor, escolhida));
        }

        private void AoTrocar(Action refazer)
        {
            if (_montando) return;
            Montar(refazer);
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
