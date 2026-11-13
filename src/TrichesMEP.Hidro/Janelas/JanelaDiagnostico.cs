using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using TrichesMEP.Hidro.Core.Diagnostico;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Mostra dados já coletados. Os eventos da janela não acessam a API Revit.</summary>
    internal sealed class JanelaDiagnostico : Window
    {
        static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");
        readonly ResultadoDiagnostico _resultado;
        readonly string _projeto;
        readonly IdentidadeModelo _identidade;
        readonly RepositorioPremissas _repositorio;
        readonly LeituraPremissas _leitura;
        readonly IReadOnlyList<AchadoDiagnostico> _achadosPortas;
        PremissasDiagnostico _premissas;
        DataGrid _tabelaAchados;
        ComboBox _padrao, _aguaQuente, _recirculacao;
        TextBox _materialAF, _materialAQ;
        TextBlock _estadoPremissas;
        bool _salvas, _atualizando;

        public JanelaDiagnostico(string projeto, ResultadoDiagnostico resultado, IdentidadeModelo identidade, RepositorioPremissas repositorio)
        {
            _resultado = resultado ?? throw new ArgumentNullException(nameof(resultado));
            _projeto = projeto;
            _identidade = identidade ?? throw new ArgumentNullException(nameof(identidade));
            _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
            _leitura = _repositorio.Ler(identidade);
            _premissas = _leitura.Premissas;
            _salvas = _leitura.Carregada;
            _achadosPortas = AnalisadorPortas.Analisar(resultado);
            Title = "TrichesMEP Hidro — Diagnóstico de rede";
            Width = Math.Min(1160, SystemParameters.WorkArea.Width - 40);
            Height = Math.Min(680, SystemParameters.WorkArea.Height - 40);
            MinWidth = 640; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            var painel = new DockPanel { Margin = new Thickness(20) };
            Content = painel;
            var topo = new StackPanel();
            DockPanel.SetDock(topo, Dock.Top); painel.Children.Add(topo);
            topo.Children.Add(new TextBlock { Text = "Diagnóstico de rede de tubos", FontSize = 20, Margin = new Thickness(0, 0, 0, 8) });
            topo.Children.Add(new TextBlock
            {
                Text = projeto + " · " + (resultado.Parcial ? "Resultado parcial — confira os avisos" : "Concluído no escopo"),
                TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8)
            });
            topo.Children.Add(new TextBlock
            {
                Text = resultado.Componentes.Count + " elementos · Comprimento de tubos: "
                    + resultado.ComprimentoTotalMm.ToString("N3", Cultura)
                    + " mm · Pontas abertas conhecidas: " + resultado.PontasAbertasConhecidas,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
            });
            topo.Children.Add(new TextBlock
            {
                Text = "Partida: " + string.Join(", ", resultado.Inicios)
                    + ". Percurso pela rede física deste projeto, inclusive fora da vista. Equipamentos, acessórios e conexões não homologadas limitam a travessia.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });
            if (resultado.Avisos.Count > 0)
                topo.Children.Add(new TextBox
                {
                    Text = string.Join(Environment.NewLine, resultado.Avisos),
                    IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 90,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 10)
                });

            var rodape = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(rodape, Dock.Bottom); painel.Children.Add(rodape);
            rodape.Children.Add(new TextBlock
            {
                Text = "Somente leitura. Z em mm desde a origem interna. |i| é a declividade absoluta do eixo reto; "
                    + "vertical, curva e dado ausente ficam sem percentual. Não indica sentido de escoamento nem avalia válvulas.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
            });
            var botoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var exportar = new Button { Content = "Exportar CSV…", MinWidth = 120, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
            exportar.Click += Exportar;
            var fechar = new Button { Content = "Fechar", IsCancel = true, IsDefault = true, MinWidth = 90, Padding = new Thickness(12, 6, 12, 6) };
            fechar.Click += (s, e) => Close();
            var completo = new Button { Content = "Relatório JSON…", MinWidth = 130, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
            completo.Click += ExportarCompleto;
            botoes.Children.Add(exportar); botoes.Children.Add(completo); botoes.Children.Add(fechar); rodape.Children.Add(botoes);

            var tabela = new DataGrid
            {
                ItemsSource = resultado.Componentes, IsReadOnly = true, AutoGenerateColumns = false,
                CanUserAddRows = false, CanUserDeleteRows = false, SelectionUnit = DataGridSelectionUnit.FullRow,
                ClipboardCopyMode = DataGridClipboardCopyMode.None, HeadersVisibility = DataGridHeadersVisibility.Column
            };
            Coluna(tabela, "ID", "Id", 75);
            Coluna(tabela, "Tipo", "Tipo", 170);
            Coluna(tabela, "Sistema", "Sistema", 140);
            Coluna(tabela, "DN (mm)", "DiametroMm", 90, true);
            Coluna(tabela, "Comprimento (mm)", "ComprimentoMm", 130, true);
            Coluna(tabela, "|i| (%)", "DeclividadePercentual", 90, true);
            Coluna(tabela, "Pontas abertas", "PontasAbertas", 110);
            Coluna(tabela, "Z inicial (mm)", "CotaInicialMm", 120, true);
            Coluna(tabela, "Z final (mm)", "CotaFinalMm", 120, true);
            Coluna(tabela, "|ΔZ| (mm)", "DesnivelMm", 110, true);
            Coluna(tabela, "Categoria", "Categoria", 140);
            Coluna(tabela, "Observações", "Observacao", 340);
            var abas = new TabControl();
            abas.Items.Add(new TabItem { Header = "Elementos", Content = tabela });
            abas.Items.Add(new TabItem { Header = "Portas", Content = TabelaPortas() });
            _tabelaAchados = NovaTabela();
            Coluna(_tabelaAchados, "Situação", "Situacao", 110);
            Coluna(_tabelaAchados, "Descrição", "Mensagem", 440, false, true);
            Coluna(_tabelaAchados, "Origem", "Origem", 150);
            Coluna(_tabelaAchados, "Código", "Codigo", 200);
            Coluna(_tabelaAchados, "Elemento", "ElementoId", 80);
            Coluna(_tabelaAchados, "Porta", "ConectorId", 60);
            Coluna(_tabelaAchados, "Par: elemento", "ElementoRemotoId", 100);
            Coluna(_tabelaAchados, "Par: porta", "ConectorRemotoId", 80);
            Coluna(_tabelaAchados, "Medição", "Medicao", 90, true);
            Coluna(_tabelaAchados, "Tolerância", "Tolerancia", 90, true);
            Coluna(_tabelaAchados, "Unidade", "Unidade", 70);

            var verificacoes = new DockPanel();
            var limites = new TextBlock { Text = "Critérios técnicos: distância 1 mm; desvio da oposição 5°; diferença de diâmetro geométrico 0,1 mm. Não são limites normativos. Ausência de avisos não comprova conformidade.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
            DockPanel.SetDock(limites, Dock.Top); verificacoes.Children.Add(limites);
            verificacoes.Children.Add(_tabelaAchados);
            abas.Items.Add(new TabItem { Header = "Verificações", Content = verificacoes });
            abas.Items.Add(new TabItem { Header = "Premissas", Content = FichaPremissas() });
            AtualizarAchados();
            painel.Children.Add(abas);
        }

        static DataGrid NovaTabela() => new DataGrid
        {
            IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
            ClipboardCopyMode = DataGridClipboardCopyMode.None, HeadersVisibility = DataGridHeadersVisibility.Column
        };

        DataGrid TabelaPortas()
        {
            var tabela = NovaTabela();
            tabela.ItemsSource = _resultado.Componentes.SelectMany(c => c.Portas).Select(p => new
            {
                p.ElementoId, p.ConectorId, p.Dominio, p.Tipo, p.Forma, p.ClassificacaoSistema, p.DiametroGeometricoMm,
                Estado = p.Conectada.HasValue ? (p.Conectada.Value ? "Conectada" : "Livre") : "Indeterminado",
                Escopo = p.LimiteTravessia ? "Limite; sem travessia interna" : "Percurso",
                Posicao = Vetor(p.PosicaoMm), Normal = Vetor(p.Normal), p.Observacao,
                Referencias = string.Join(", ", p.Referencias.Select(r => r.ElementoId + ":" + r.ConectorId))
            }).ToArray();
            Coluna(tabela, "Elemento", "ElementoId", 85);
            Coluna(tabela, "Porta", "ConectorId", 65);
            Coluna(tabela, "Estado", "Estado", 100);
            Coluna(tabela, "Domínio", "Dominio", 95);
            Coluna(tabela, "Tipo", "Tipo", 85);
            Coluna(tabela, "Forma", "Forma", 85);
            Coluna(tabela, "Classificação nativa", "ClassificacaoSistema", 150);
            Coluna(tabela, "Ø geométrico (mm)", "DiametroGeometricoMm", 135, true);
            Coluna(tabela, "Posição XYZ (mm)", "Posicao", 230);
            Coluna(tabela, "Normal XYZ", "Normal", 180);
            Coluna(tabela, "Pares elemento:porta", "Referencias", 160);
            Coluna(tabela, "Escopo", "Escopo", 200);
            Coluna(tabela, "Observações", "Observacao", 350);
            return tabela;
        }

        static string Vetor(double[] vetor) => vetor == null ? "—"
            : string.Join("; ", vetor.Select(v => double.IsNaN(v) || double.IsInfinity(v) ? "—" : v.ToString("N3", Cultura)));

        FrameworkElement FichaPremissas()
        {
            var ficha = new StackPanel { Margin = new Thickness(12), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
            ficha.Children.Add(new TextBlock { Text = "Premissas declaradas pelo usuário. Não são inferidas pelos nomes das famílias. Salvar esta ficha grava um arquivo externo; o modelo Revit permanece somente leitura.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
            _padrao = Escolha(new Dictionary<PadraoImovel, string> {
                { PadraoImovel.NaoInformado, "Não informado" }, { PadraoImovel.Economico, "Econômico" },
                { PadraoImovel.Medio, "Médio" }, { PadraoImovel.Alto, "Alto" } }, _premissas.Padrao);
            _aguaQuente = Escolha(new Dictionary<ContextoAguaQuente, string> {
                { ContextoAguaQuente.NaoInformado, "Não informado" }, { ContextoAguaQuente.Ausente, "Sem água quente" },
                { ContextoAguaQuente.Individual, "Aquecimento individual" }, { ContextoAguaQuente.Central, "Aquecimento central" } }, _premissas.AguaQuente);
            _recirculacao = Escolha(new Dictionary<int, string> { { 0, "Não informado" }, { 1, "Não" }, { 2, "Sim" } },
                _premissas.Recirculacao.HasValue ? (_premissas.Recirculacao.Value ? 2 : 1) : 0);
            _materialAF = new TextBox { Text = _premissas.MaterialAF ?? "", MaxLength = 120, MinWidth = 240 };
            _materialAQ = new TextBox { Text = _premissas.MaterialAQ ?? "", MaxLength = 120, MinWidth = 240 };
            Campo(ficha, "Padrão do imóvel", _padrao);
            Campo(ficha, "Água quente", _aguaQuente);
            Campo(ficha, "Material AF (vazio = não informado)", _materialAF);
            Campo(ficha, "Material AQ (apenas com aquecimento definido)", _materialAQ);
            Campo(ficha, "Recirculação (apenas aquecimento central)", _recirculacao);
            _estadoPremissas = new TextBlock { Text = EstadoPremissas(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 10) };
            ficha.Children.Add(_estadoPremissas);
            var salvar = new Button { Content = "Salvar premissas para este arquivo", IsEnabled = _leitura.PodeSalvar,
                HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 6, 12, 6) };
            salvar.Click += (s, e) =>
            {
                try
                {
                    _repositorio.Salvar(_identidade, _premissas);
                    _salvas = true;
                    _estadoPremissas.Text = "Premissas salvas para este arquivo. Cópias em outro caminho possuem ficha própria.";
                }
                catch (Exception ex) { MessageBox.Show(this, "Não foi possível salvar as premissas: " + ex.Message, "TrichesMEP Hidro", MessageBoxButton.OK, MessageBoxImage.Error); }
            };
            ficha.Children.Add(salvar);
            Aplicabilidade();
            _padrao.SelectionChanged += (s, e) => PremissasAlteradas();
            _aguaQuente.SelectionChanged += (s, e) => PremissasAlteradas();
            _recirculacao.SelectionChanged += (s, e) => PremissasAlteradas();
            _materialAF.TextChanged += (s, e) => PremissasAlteradas();
            _materialAQ.TextChanged += (s, e) => PremissasAlteradas();
            return new ScrollViewer { Content = ficha, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        static ComboBox Escolha<T>(IDictionary<T, string> opcoes, T selecionado) => new ComboBox
        {
            ItemsSource = opcoes, DisplayMemberPath = "Value", SelectedValuePath = "Key", SelectedValue = selecionado, MinWidth = 240
        };

        static void Campo(Panel ficha, string rotulo, FrameworkElement editor)
        {
            ficha.Children.Add(new TextBlock { Text = rotulo, Margin = new Thickness(0, 8, 0, 4) });
            ficha.Children.Add(editor);
        }

        void Aplicabilidade()
        {
            var aq = (ContextoAguaQuente)_aguaQuente.SelectedValue;
            _materialAQ.IsEnabled = aq == ContextoAguaQuente.Individual || aq == ContextoAguaQuente.Central;
            _recirculacao.IsEnabled = aq == ContextoAguaQuente.Central;
            if (!_materialAQ.IsEnabled) _materialAQ.Text = "";
            if (!_recirculacao.IsEnabled) _recirculacao.SelectedValue = 0;
        }

        void PremissasAlteradas()
        {
            if (_atualizando) return;
            _atualizando = true;
            try
            {
                Aplicabilidade();
                int recirculacao = (int)_recirculacao.SelectedValue;
                _premissas = new PremissasDiagnostico { Padrao = (PadraoImovel)_padrao.SelectedValue,
                    AguaQuente = (ContextoAguaQuente)_aguaQuente.SelectedValue, MaterialAF = _materialAF.Text.Trim(),
                    MaterialAQ = _materialAQ.Text.Trim(), Recirculacao = recirculacao == 0 ? (bool?)null : recirculacao == 2 };
                _salvas = false;
                _estadoPremissas.Text = EstadoPremissas();
                AtualizarAchados();
            }
            finally { _atualizando = false; }
        }

        string EstadoPremissas() => (_salvas ? "Ficha carregada do arquivo externo." : "Ficha desta sessão; alterações ainda não salvas.")
            + (string.IsNullOrWhiteSpace(_leitura.Aviso) ? "" : " " + _leitura.Aviso)
            + (_identidade.Persistente || !string.IsNullOrWhiteSpace(_leitura.Aviso) ? "" : " " + _identidade.Motivo);

        void AtualizarAchados() => _tabelaAchados.ItemsSource = _achadosPortas.Concat(AnalisadorPremissas.Analisar(_premissas)).ToArray();

        void ExportarCompleto(object sender, RoutedEventArgs e)
        {
            var dialogo = new SaveFileDialog { Title = "Exportar relatório completo", FileName = "diagnostico-completo-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
                DefaultExt = ".json", AddExtension = true, OverwritePrompt = true, Filter = "Relatório completo JSON (*.json)|*.json" };
            if (dialogo.ShowDialog(this) != true) return;
            try { File.WriteAllText(dialogo.FileName, RelatorioCompletoDiagnostico.ParaJson(_projeto, _identidade, _resultado, _premissas, _salvas), new UTF8Encoding(false)); }
            catch (Exception ex) { MessageBox.Show(this, "Não foi possível exportar o relatório: " + ex.Message, "TrichesMEP Hidro", MessageBoxButton.OK, MessageBoxImage.Error); }
        }
        static void Coluna(DataGrid tabela, string titulo, string propriedade, double largura, bool numero = false, bool quebrar = false)
        {
            var binding = new Binding(propriedade) { TargetNullValue = "—", ConverterCulture = Cultura };
            if (numero) binding.StringFormat = "{0:N3}";
            var coluna = new DataGridTextColumn { Header = titulo, Binding = binding, Width = largura };
            if (quebrar)
            {
                coluna.ElementStyle = new Style(typeof(TextBlock));
                coluna.ElementStyle.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                coluna.ElementStyle.Setters.Add(new Setter(TextBlock.MarginProperty, new Thickness(2, 4, 2, 4)));
            }
            tabela.Columns.Add(coluna);
        }

        void Exportar(object sender, RoutedEventArgs e)
        {
            var dialogo = new SaveFileDialog
            {
                Title = "Exportar diagnóstico de rede", FileName = "diagnostico-redes-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
                DefaultExt = ".csv", AddExtension = true, OverwritePrompt = true,
                Filter = "Diagnóstico em CSV (*.csv)|*.csv"
            };
            if (dialogo.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialogo.FileName, RelatorioDiagnostico.ParaCsv(_resultado), new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível exportar o diagnóstico: " + ex.Message,
                    "TrichesMEP Hidro", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
