using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using UIApplication = Autodesk.Revit.UI.UIApplication;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Janelas
{
    internal static class JanelaOneClickModelling
    {
        private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

        internal static void Mostrar(UIApplication app, IReadOnlyList<PecaSanitaria> pecas,
            IReadOnlyList<AlternativaSanitaria> alternativas)
        {
            var janela = Criar(pecas, alternativas);
            new WindowInteropHelper(janela).Owner = app.MainWindowHandle;
            janela.ShowDialog();
        }

        internal static Window Criar(IReadOnlyList<PecaSanitaria> pecas, IReadOnlyList<AlternativaSanitaria> alternativas)
            => Montar(pecas, alternativas, Array.Empty<string>());

        internal static void MostrarImplantacao(UIApplication app, ImplantacaoSanitaria proposta, MontagemVisualDaPrevia montagem)
        {
            var janela = Montar(proposta.Pecas, new[] { proposta.Rede },
                proposta.Pendencias.Concat(SessaoImplantacao.PendenciasDaMontagem(montagem)).Distinct().ToArray(), montagem);
            janela.Title = proposta.Nome + " · One Click Modelling";
            new WindowInteropHelper(janela).Owner = app.MainWindowHandle;
            janela.ShowDialog();
        }

        private static Window Montar(IReadOnlyList<PecaSanitaria> pecas, IReadOnlyList<AlternativaSanitaria> alternativas,
            IReadOnlyList<string> pendenciasImplantacao, MontagemVisualDaPrevia montagem = null)
        {
            var layout = new DockPanel { Margin = new Thickness(16) };
            var janela = new Window
            {
                Title = "One Click Modelling", FontFamily = FonteDasJanelas.Familia, Content = layout, Width = Math.Min(1040, SystemParameters.WorkArea.Width),
                Height = Math.Min(700, SystemParameters.WorkArea.Height), MinWidth = 550, MinHeight = 390,
                ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            var cabecalho = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var campo = new ComboBox { Name = "Alternativas", ItemsSource = alternativas, DisplayMemberPath = "Nome",
                MinWidth = 175, VerticalContentAlignment = VerticalAlignment.Center };
            var rotulo = new Label { Content = "_Configuração", Target = campo, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rotulo, Dock.Left);
            cabecalho.Children.Add(rotulo);
            cabecalho.Children.Add(campo);
            DockPanel.SetDock(cabecalho, Dock.Top);
            layout.Children.Add(cabecalho);

            var rodape = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var fechar = new Button { Content = "Fechar", IsCancel = true, Padding = new Thickness(16, 4, 16, 4) };
            DockPanel.SetDock(fechar, Dock.Right);
            rodape.Children.Add(fechar);
            var resumo = Texto("");
            resumo.VerticalAlignment = VerticalAlignment.Center;
            rodape.Children.Add(resumo);
            DockPanel.SetDock(rodape, Dock.Bottom);
            layout.Children.Add(rodape);

            var abas = new TabControl();
            layout.Children.Add(abas);
            var porId = pecas.ToDictionary(p => p.Id);
            var planta = new EsquemaSanitario(false);
            var isometria = new EsquemaSanitario(true);
            var tabela = new ListView { HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var grade = new GridView();
            foreach (var coluna in new[] { ("Origem", "Origem"), ("Rede", "Rede"), ("DN (mm)", "Dn"),
                ("UHC", "Uhc"), ("Inclinação", "Inclinacao"), ("Extensão (m)", "Comprimento"),
                ("Z inicial (m)", "Inicial"), ("Z final (m)", "Final") })
                grade.Columns.Add(new GridViewColumn { Header = coluna.Item1, DisplayMemberBinding = new Binding(coluna.Item2) });
            tabela.View = grade;
            var verificacoes = new StackPanel { Margin = new Thickness(14) };
            var abaVerificacoes = new TabItem { Content = new ScrollViewer { Content = verificacoes,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
            abas.Items.Add(new TabItem { Header = "Planta", Content = Vista(planta) });
            abas.Items.Add(new TabItem { Header = "Isométrica", Content = Vista(isometria) });
            abas.Items.Add(new TabItem { Header = "Trechos", Content = tabela });
            abas.Items.Add(abaVerificacoes);
            if (montagem != null)
            {
                var conexoes = montagem.Conexoes;
                var lista = new ListView();
                var colunas = new GridView();
                foreach (var coluna in new[] { ("Família do projeto", "Familia"), ("Tipo", "Tipo"),
                    ("Rede", "Rede"), ("DN das bocas (mm)", "Bocas"), ("Ângulo", "Angulo"), ("Quantidade", "Quantidade") })
                    colunas.Columns.Add(new GridViewColumn { Header = coluna.Item1, DisplayMemberBinding = new Binding(coluna.Item2) });
                lista.View = colunas;
                lista.ItemsSource = conexoes.GroupBy(c => new { c.Familia, c.Tipo, Rede = Rede(c.Sistema),
                    Bocas = string.Join(" × ", c.DiametrosMm.Select(d => F(d, "0.#"))),
                    Angulo = c.AnguloGraus.HasValue ? F(c.AnguloGraus.Value, "0.#") + "°" : "—" })
                    .Select(g => new { g.Key.Familia, g.Key.Tipo, g.Key.Rede, g.Key.Bocas, g.Key.Angulo, Quantidade = g.Count() })
                    .OrderBy(c => c.Familia).ToArray();
                var painelConexoes = new DockPanel();
                foreach (var nota in montagem.DestinosConferidos.Concat(montagem.NotasDeCatalogo))
                {
                    var info = Texto(nota);
                    DockPanel.SetDock(info, Dock.Bottom);
                    painelConexoes.Children.Add(info);
                }
                painelConexoes.Children.Add(lista);
                var aba = new TabItem { Header = "Conexões (" + conexoes.Count + ")", Content = painelConexoes };
                abas.Items.Add(aba);
                abas.SelectedItem = aba;
            }
            campo.SelectionChanged += (_, __) =>
            {
                if (!(campo.SelectedItem is AlternativaSanitaria alternativa)) return;
                planta.Exibir(pecas, alternativa);
                isometria.Exibir(pecas, alternativa);
                tabela.ItemsSource = alternativa.Trechos.Select(t => new
                {
                    Origem = t.PecaId.HasValue ? NomePeca(porId[t.PecaId.Value]) : "Ramal comum", Rede = Rede(t.Tipo),
                    Dn = F(t.DnMm, "0.#"), Uhc = F(t.Uhc, "0.#"),
                    Inclinacao = t.DeclividadePercentual.HasValue ? F(Math.Abs(t.DeclividadePercentual.Value), "0.##") + "%" : "Vertical",
                    Comprimento = F(Comprimento(t), "0.00"), Inicial = F(t.InicioMm.Z / 1000, "0.000"),
                    Final = F(t.FimMm.Z / 1000, "0.000")
                }).ToArray();
                var pendencias = alternativa.Pendencias.Concat(pendenciasImplantacao).Distinct().ToList();
                abaVerificacoes.Header = "Pendências (" + pendencias.Count + ")";
                verificacoes.Children.Clear();
                foreach (var mensagem in pendencias)
                    verificacoes.Children.Add(Texto("•  " + mensagem));
                resumo.Text = string.Format(Pt, "{0} peças   ·   {1} m de traçado   ·   {2} pendências de projeto",
                    pecas.Count, F(alternativa.Trechos.Sum(Comprimento), "0.00"), pendencias.Count);
            };
            campo.SelectedIndex = 0;
            return janela;
        }

        private static DockPanel Vista(EsquemaSanitario desenho)
        {
            var painel = new DockPanel();
            var legenda = new WrapPanel { Margin = new Thickness(10, 6, 10, 6) };
            foreach (TipoTrechoSanitario tipo in Enum.GetValues(typeof(TipoTrechoSanitario)))
            {
                var item = Texto(Rede(tipo));
                item.Foreground = EsquemaSanitario.Cor(tipo);
                item.Margin = new Thickness(0, 0, 20, 0);
                item.FontWeight = FontWeights.SemiBold;
                legenda.Children.Add(item);
            }
            legenda.Children.Add(Texto("Setas indicam o sentido do traçado"));
            DockPanel.SetDock(legenda, Dock.Bottom);
            painel.Children.Add(legenda);
            painel.Children.Add(desenho);
            return painel;
        }

        internal static string Rede(TipoTrechoSanitario tipo)
        {
            if (tipo == TipoTrechoSanitario.Ventilacao) return "Ventilação";
            if (tipo == TipoTrechoSanitario.Gordura) return "Gordura";
            if (tipo == TipoTrechoSanitario.Servico) return "Serviço";
            return tipo == TipoTrechoSanitario.Esgoto ? "Esgoto" : tipo.ToString();
        }

        internal static string NomePeca(PecaSanitaria peca)
        {
            string nome;
            switch (peca.Tipo)
            {
                case TipoPecaSanitaria.Lavatorio: nome = "Lavatório"; break;
                case TipoPecaSanitaria.CaixaSifonada: nome = "Caixa sifonada"; break;
                case TipoPecaSanitaria.RaloSeco: nome = "Ralo seco"; break;
                case TipoPecaSanitaria.RaloSifonado: nome = "Ralo sifonado"; break;
                case TipoPecaSanitaria.PiaCozinha: nome = "Pia de cozinha"; break;
                case TipoPecaSanitaria.MaquinaLavarLouca: nome = "Lava-louças"; break;
                case TipoPecaSanitaria.MaquinaLavarRoupa: nome = "Lava-roupas"; break;
                case TipoPecaSanitaria.MictorioValvula:
                case TipoPecaSanitaria.MictorioCaixa:
                case TipoPecaSanitaria.MictorioAutomatico: nome = "Mictório"; break;
                default: nome = peca.Tipo.ToString(); break;
            }
            return nome + " · " + peca.Id;
        }

        private static double Comprimento(TrechoSanitario trecho)
        {
            var a = trecho.InicioMm;
            var b = trecho.FimMm;
            double dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz) / 1000;
        }

        internal static string F(double valor, string formato) => valor.ToString(formato, Pt);
        private static TextBlock Texto(string texto) => new TextBlock { Text = texto,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 5) };
    }
}
