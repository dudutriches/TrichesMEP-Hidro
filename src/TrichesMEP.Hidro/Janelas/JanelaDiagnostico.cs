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
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;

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
            FontFamily = FonteDasJanelas.Familia;
            Width = Math.Min(1160, SystemParameters.WorkArea.Width - 40);
            Height = Math.Min(680, SystemParameters.WorkArea.Height - 40);
            MinWidth = 640; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen; // com dono nativo, CenterOwner erra a posição sob escala de exibição alta (ver JanelaWeb)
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
                Text = (resultado.Componentes.Count == 1 ? "1 elemento" : resultado.Componentes.Count + " elementos") + " · Comprimento de tubos: "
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
            exportar.Click += (s, e) => Exportar("Exportar diagnóstico de rede", "diagnostico-redes-", ".csv", "Diagnóstico em CSV (*.csv)|*.csv",
                () => RelatorioDiagnostico.ParaCsv(_resultado), true, "o diagnóstico");
            var fechar = new Button { Content = "Fechar", IsCancel = true, MinWidth = 90, Padding = new Thickness(12, 6, 12, 6) };
            fechar.Click += (s, e) => Close();
            var completo = new Button { Content = "Relatório JSON…", MinWidth = 130, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
            completo.Click += (s, e) => Exportar("Exportar relatório completo", "diagnostico-completo-", ".json", "Relatório completo JSON (*.json)|*.json",
                () => RelatorioCompletoDiagnostico.ParaJson(_projeto, _identidade, _resultado, _premissas, _salvas), false, "o relatório");
            botoes.Children.Add(exportar); botoes.Children.Add(completo); botoes.Children.Add(fechar); rodape.Children.Add(botoes);

            var tabela = NovaTabela();
            tabela.ItemsSource = resultado.Componentes;
            Coluna(tabela, "ID", nameof(ComponenteRede.Id), 75);
            Coluna(tabela, "Tipo", nameof(ComponenteRede.Tipo), 170);
            Coluna(tabela, "Sistema", nameof(ComponenteRede.Sistema), 140);
            Coluna(tabela, "DN (mm)", nameof(ComponenteRede.DiametroMm), 90, true);
            Coluna(tabela, "Comprimento (mm)", nameof(ComponenteRede.ComprimentoMm), 130, true);
            Coluna(tabela, "|i| (%)", nameof(ComponenteRede.DeclividadePercentual), 90, true);
            Coluna(tabela, "Pontas abertas", nameof(ComponenteRede.PontasAbertas), 110);
            Coluna(tabela, "Z inicial (mm)", nameof(ComponenteRede.CotaInicialMm), 120, true);
            Coluna(tabela, "Z final (mm)", nameof(ComponenteRede.CotaFinalMm), 120, true);
            Coluna(tabela, "|ΔZ| (mm)", nameof(ComponenteRede.DesnivelMm), 110, true);
            Coluna(tabela, "Categoria", nameof(ComponenteRede.Categoria), 140);
            Coluna(tabela, "Observações", nameof(ComponenteRede.Observacao), 340);
            var abas = new TabControl();
            abas.Items.Add(new TabItem { Header = "Elementos", Content = tabela });
            abas.Items.Add(new TabItem { Header = "Portas", Content = TabelaPortas() });
            _tabelaAchados = NovaTabela();
            Coluna(_tabelaAchados, "Situação", nameof(AchadoDiagnostico.Situacao), 110);
            Coluna(_tabelaAchados, "Descrição", nameof(AchadoDiagnostico.Mensagem), 440).ElementStyle = new Style(typeof(TextBlock))
            {
                Setters =
                {
                    new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap),
                    new Setter(TextBlock.MarginProperty, new Thickness(2, 4, 2, 4))
                }
            };
            Coluna(_tabelaAchados, "Origem", nameof(AchadoDiagnostico.Origem), 150);
            Coluna(_tabelaAchados, "Código", nameof(AchadoDiagnostico.Codigo), 200);
            Coluna(_tabelaAchados, "Elemento", nameof(AchadoDiagnostico.ElementoId), 80);
            Coluna(_tabelaAchados, "Porta", nameof(AchadoDiagnostico.ConectorId), 60);
            Coluna(_tabelaAchados, "Par: elemento", nameof(AchadoDiagnostico.ElementoRemotoId), 100);
            Coluna(_tabelaAchados, "Par: porta", nameof(AchadoDiagnostico.ConectorRemotoId), 80);
            Coluna(_tabelaAchados, "Medição", nameof(AchadoDiagnostico.Medicao), 90, true);
            Coluna(_tabelaAchados, "Tolerância", nameof(AchadoDiagnostico.Tolerancia), 90, true);
            Coluna(_tabelaAchados, "Unidade", nameof(AchadoDiagnostico.Unidade), 70);

            var verificacoes = new DockPanel();
            var limites = new TextBlock { Text = string.Format(Cultura, "Critérios técnicos: distância {0} mm; desvio da oposição {1}°; diferença de diâmetro geométrico {2} mm. Não são limites normativos. Ausência de avisos não comprova conformidade.", AnalisadorPortas.ToleranciaDistanciaMm, AnalisadorPortas.ToleranciaOposicaoGraus, AnalisadorPortas.ToleranciaDiametroMm), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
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
            tabela.ItemsSource = _resultado.Componentes.SelectMany(c => c.Portas).Select(p => new LinhaPorta
            {
                Porta = p,
                Estado = p.Conectada.HasValue ? (p.Conectada.Value ? "Conectada" : "Livre") : "Indeterminado",
                Escopo = p.LimiteTravessia ? "Limite; sem travessia interna" : "Percurso",
                Posicao = Vetor(p.PosicaoMm), Normal = Vetor(p.Normal),
                Referencias = string.Join(", ", p.Referencias.Select(r => r.ElementoId + ":" + r.ConectorId))
            }).ToArray();
            const string porta = nameof(LinhaPorta.Porta) + ".";
            Coluna(tabela, "Elemento", porta + nameof(PortaRede.ElementoId), 85);
            Coluna(tabela, "Porta", porta + nameof(PortaRede.ConectorId), 65);
            Coluna(tabela, "Estado", nameof(LinhaPorta.Estado), 100);
            Coluna(tabela, "Domínio", porta + nameof(PortaRede.Dominio), 95);
            Coluna(tabela, "Tipo", porta + nameof(PortaRede.Tipo), 85);
            Coluna(tabela, "Forma", porta + nameof(PortaRede.Forma), 85);
            Coluna(tabela, "Classificação nativa", porta + nameof(PortaRede.ClassificacaoSistema), 150);
            Coluna(tabela, "Ø geométrico (mm)", porta + nameof(PortaRede.DiametroGeometricoMm), 135, true);
            Coluna(tabela, "Posição XYZ (mm)", nameof(LinhaPorta.Posicao), 230);
            Coluna(tabela, "Normal XYZ", nameof(LinhaPorta.Normal), 180);
            Coluna(tabela, "Pares elemento:porta", nameof(LinhaPorta.Referencias), 160);
            Coluna(tabela, "Escopo", nameof(LinhaPorta.Escopo), 200);
            Coluna(tabela, "Observações", porta + nameof(PortaRede.Observacao), 350);
            return tabela;
        }

        sealed class LinhaPorta
        {
            public PortaRede Porta { get; set; }
            public string Estado { get; set; }
            public string Escopo { get; set; }
            public string Posicao { get; set; }
            public string Normal { get; set; }
            public string Referencias { get; set; }
        }

        static string Vetor(double[] vetor) => vetor == null ? "—"
            : string.Join("; ", vetor.Select(v => Medida.Finito(v) ? v.ToString("N3", Cultura) : "—"));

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
            _materialAF = new TextBox { Text = _premissas.MaterialAF ?? "", MaxLength = PremissasDiagnostico.MaximoCaracteresMaterial, MinWidth = 240 };
            _materialAQ = new TextBox { Text = _premissas.MaterialAQ ?? "", MaxLength = PremissasDiagnostico.MaximoCaracteresMaterial, MinWidth = 240 };
            Campo(ficha, "Padrão do imóvel", _padrao);
            Campo(ficha, "Água quente", _aguaQuente);
            Campo(ficha, "Material AF (vazio = não informado)", _materialAF);
            Campo(ficha, "Material AQ (" + PremissasDiagnostico.CondicaoMaterialAQ + ")", _materialAQ);
            Campo(ficha, "Recirculação (" + PremissasDiagnostico.CondicaoRecirculacao + ")", _recirculacao);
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
                catch (Exception ex) { Falha("salvar as premissas", ex); }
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
            ficha.Children.Add(RotuloDeCampo.Para(editor, rotulo, new Thickness(0, 8, 0, 4)));
            ficha.Children.Add(editor);
        }

        void Aplicabilidade()
        {
            var aq = (ContextoAguaQuente)_aguaQuente.SelectedValue;
            _materialAQ.IsEnabled = PremissasDiagnostico.AdmiteMaterialAQ(aq);
            _recirculacao.IsEnabled = PremissasDiagnostico.AdmiteRecirculacao(aq);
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
            + (string.IsNullOrWhiteSpace(_leitura.Aviso) ? "" : " " + _leitura.Aviso);

        void AtualizarAchados() => _tabelaAchados.ItemsSource = AchadosDiagnostico.Listar(_achadosPortas, _premissas);

        /// <param name="comBom">O CSV leva BOM para o Excel reconhecer o UTF-8; o JSON não.</param>
        void Exportar(string titulo, string prefixo, string extensao, string filtro, Func<string> conteudo, bool comBom, string oQue)
        {
            var dialogo = new SaveFileDialog
            {
                Title = titulo, FileName = prefixo + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
                DefaultExt = extensao, AddExtension = true, OverwritePrompt = true, Filter = filtro
            };
            if (dialogo.ShowDialog(this) != true) return;
            try { File.WriteAllText(dialogo.FileName, conteudo(), new UTF8Encoding(comBom)); }
            catch (Exception ex) { Falha("exportar " + oQue, ex); }
        }

        void Falha(string acao, Exception ex)
        {
            Log.Erro("Diagnóstico de rede: não foi possível " + acao + ".", ex);
            MessageBox.Show(this, "Não foi possível " + acao + ": " + ex.Message, Dialogos.TituloPadrao, MessageBoxButton.OK, MessageBoxImage.Error);
        }

        static DataGridTextColumn Coluna(DataGrid tabela, string titulo, string propriedade, double largura, bool numero = false)
        {
            var binding = new Binding(propriedade) { TargetNullValue = "—", ConverterCulture = Cultura };
            if (numero) binding.StringFormat = "{0:N3}";
            var coluna = new DataGridTextColumn { Header = titulo, Binding = binding, Width = largura };
            tabela.Columns.Add(coluna);
            return coluna;
        }
    }
}
