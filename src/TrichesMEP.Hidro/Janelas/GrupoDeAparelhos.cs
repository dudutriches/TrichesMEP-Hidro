using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>O tipo do próximo clique na planta e os tubos que cada aparelho pede.</summary>
    internal sealed class GrupoDeAparelhos : StackPanel
    {
        private readonly ComboBox _tipo, _esgoto, _pluvial;
        private readonly Button _clicar, _limpar;
        private readonly TextBlock _resumo = BlocoDeTexto.Nota();
        private readonly CheckBox _planejar = new CheckBox { Margin = new Thickness(0, 8, 0, 2) };

        internal GrupoDeAparelhos(Action<AcaoDaJanelaShafts> pedir, Action aoMudar)
        {
            Margin = new Thickness(0, 8, 0, 0);
            var aparelhos = new WrapPanel();
            _tipo = new ComboBox
            {
                ItemsSource = Enum.GetValues(typeof(TipoDeAparelho)).Cast<TipoDeAparelho>()
                    .Select(t => new Opcao<TipoDeAparelho>(t, t == TipoDeAparelho.Servico ? "Serviço" : t.ToString())).ToList(),
                SelectedIndex = 0, Width = 100, VerticalAlignment = VerticalAlignment.Center
            };
            var rotulo = RotuloDeCampo.Para(_tipo, "Aparelhos", new Thickness(0, 4, 8, 4));
            rotulo.FontWeight = FontWeights.SemiBold;
            AutomationProperties.SetName(_tipo, "Aparelhos");
            aparelhos.Children.Add(rotulo);
            aparelhos.Children.Add(_tipo);
            _clicar = GrupoDeEscolha.BotaoPequeno("Clicar aparelho", () => pedir(AcaoDaJanelaShafts.ClicarAparelho));
            _limpar = GrupoDeEscolha.BotaoPequeno("Limpar", () => pedir(AcaoDaJanelaShafts.LimparAparelhos));
            AutomationProperties.SetName(_limpar, "Limpar: Aparelhos");
            _clicar.Margin = _limpar.Margin = new Thickness(6, 0, 0, 0);
            aparelhos.Children.Add(_clicar);
            aparelhos.Children.Add(_limpar);
            Children.Add(aparelhos);
            _resumo.Margin = new Thickness(0, 4, 0, 4);
            Children.Add(_resumo);

            var tubos = new WrapPanel();
            var titulo = BlocoDeTexto.Normal("Tubos por shaft");
            titulo.VerticalAlignment = VerticalAlignment.Center;
            tubos.Children.Add(titulo);
            ComboBox Quantidade(string rede, int minimo)
            {
                const int maximo = 4;
                var campo = new ComboBox { ItemsSource = Enumerable.Range(minimo, maximo - minimo + 1).ToList(),
                    SelectedItem = 1, Width = 50, VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(campo, rede);
                tubos.Children.Add(RotuloDeCampo.Para(campo, rede, new Thickness(16, 4, 6, 4)));
                tubos.Children.Add(campo);
                campo.SelectionChanged += (_, __) => aoMudar();
                return campo;
            }
            _esgoto = Quantidade("Esgoto", 1);
            _pluvial = Quantidade("Pluvial", 0);
            Children.Add(tubos);

            const string nome = "Planejar transições do pavimento";
            const string ajuda = "Comparar níveis e rotas leva mais tempo. Nos pavimentos inferiores, o pé-direito informado " +
                "só entra onde faltar a leitura do forro.";
            _planejar.Content = BlocoDeTexto.Normal(nome);
            AutomationProperties.SetName(_planejar, nome);
            AutomationProperties.SetHelpText(_planejar, ajuda);
            _planejar.Checked += (_, __) => aoMudar();
            _planejar.Unchecked += (_, __) => aoMudar();
            Children.Add(_planejar);
            Children.Add(BlocoDeTexto.Nota(ajuda));
        }

        internal TipoDeAparelho Tipo => ((Opcao<TipoDeAparelho>)_tipo.SelectedItem).Valor;
        internal int TubosDeEsgoto => (int)_esgoto.SelectedItem;
        internal int TubosDePluvial => (int)_pluvial.SelectedItem;
        internal bool PlanejarTransicoes => _planejar.IsChecked == true;
        internal void DesmarcarPlanejamento() => _planejar.IsChecked = false;

        internal Action Guardar()
        {
            var (planejar, esgoto, pluvial) = (_planejar.IsChecked, _esgoto.SelectedItem, _pluvial.SelectedItem);
            return () => (_planejar.IsChecked, _esgoto.SelectedItem, _pluvial.SelectedItem) = (planejar, esgoto, pluvial);
        }

        internal void Mostrar(bool porAparelho, bool podeEscolher, int clicados, string resumo)
        {
            Visibility = porAparelho ? Visibility.Visible : Visibility.Collapsed;
            if (!porAparelho) return;
            _clicar.IsEnabled = podeEscolher;
            if (clicados == 0 && _limpar.IsKeyboardFocused) _clicar.Focus();
            _limpar.IsEnabled = podeEscolher && clicados > 0;
            BlocoDeTexto.Anunciar(_resumo, resumo ?? $"Clicados: {clicados}");
        }
    }
}
