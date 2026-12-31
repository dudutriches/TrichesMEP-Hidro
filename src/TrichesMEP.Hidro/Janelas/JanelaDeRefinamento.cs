using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    internal sealed class JanelaDeRefinamento : Window
    {
        internal ResultadoDaAnalise Escolhido { get; private set; }

        internal JanelaDeRefinamento(RefinamentoDeShafts refinamento) : this(refinamento, refinamento.Original, false) { }

        /// <param name="buscar">O botão clicado. O estudo não serve: depois de aceita, a busca é o estudo também do Refinar soluções.</param>
        internal JanelaDeRefinamento(RefinamentoDeShafts refinamento, ResultadoDaAnalise atual, bool buscar)
        {
            Title = buscar ? "Buscar alternativas" : "Refinar soluções";
            Width = Math.Min(800, SystemParameters.WorkArea.Width);
            Height = Math.Min(720, SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(460, Width);
            MinHeight = Math.Min(400, Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.ToolWindow;
            ShowInTaskbar = false;
            UseLayoutRounding = true;
            FontFamily = FonteDasJanelas.Familia;
            FontSize = 13;

            var anteriores = new HashSet<AlteracaoDeShafts>(atual.AlteracoesAceitas);
            var opcoes = new List<CheckBox>();
            var resumo = BlocoDeTexto.Normal();
            var contagem = BlocoDeTexto.Titulo("");
            contagem.Margin = new Thickness(0, 6, 0, 4);
            AutomationProperties.SetAutomationId(contagem, "ContagemDeShafts");
            var conferir = new Expander { IsExpanded = refinamento.Alteracoes.Count == 0,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 8, 0, 8) };
            AutomationProperties.SetAutomationId(conferir, "ClassificacaoDaSelecao");
            IReadOnlyList<ClassificacaoDeShaft> locais = null;
            conferir.Expanded += (_, __) => conferir.Content ??= Detalhes(locais);
            var aplicar = new Button { Content = "Aplicar seleção", Style = BotoesDasJanelas.Primario, IsDefault = true };
            var cancelar = new Button { Content = "Cancelar", Style = BotoesDasJanelas.Secundario, IsCancel = true,
                Margin = new Thickness(0, 0, 8, 0) };
            var previa = atual;
            bool emLote = false;

            void Atualizar()
            {
                if (emLote) return;
                var aceitas = refinamento.Alteracoes.Where((_, i) => opcoes[i].IsChecked == true).ToList();
                bool mudou = !anteriores.SetEquals(aceitas);
                previa = mudou ? refinamento.Aplicar(aceitas) : atual;
                aplicar.IsEnabled = mudou;
                var quadro = refinamento.Quadro(previa);
                locais = quadro.Classificacoes;
                IndicadorDeShaft.Contar(contagem, quadro);
                AutomationProperties.SetHelpText(conferir, quadro.Resumo);
                conferir.Header = "Compatibilização da seleção · " +
                    (locais.Count == 1 ? "1 local" : $"{locais.Count} locais");
                AutomationProperties.SetName(conferir, (string)conferir.Header);
                conferir.Content = conferir.IsExpanded ? Detalhes(locais) : null;
                BlocoDeTexto.Anunciar(resumo, opcoes.Count == 0 ? previa.Plano.Resumo
                    : $"Propostas marcadas · {aceitas.Count} de {opcoes.Count}. {previa.Plano.Resumo}");
            }

            void MarcarTodas(bool marcar)
            {
                emLote = true;
                foreach (var opcao in opcoes) opcao.IsChecked = marcar;
                emLote = false;
                Atualizar();
            }

            var painel = new Grid { Margin = new Thickness(18) };
            painel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            painel.RowDefinitions.Add(new RowDefinition());
            painel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cabecalho = new StackPanel();
            cabecalho.Children.Add(BlocoDeTexto.Normal(Instrucao(refinamento)));
            var botoes = new WrapPanel { Margin = new Thickness(0, 10, 0, 4) };
            var todas = GrupoDeEscolha.BotaoPequeno("Marcar todas", () => MarcarTodas(true));
            todas.Margin = new Thickness(0, 0, 8, 0);
            botoes.Children.Add(todas);
            botoes.Children.Add(GrupoDeEscolha.BotaoPequeno("Desmarcar todas", () => MarcarTodas(false)));
            if (refinamento.Alteracoes.Count > 0) cabecalho.Children.Add(botoes);
            cabecalho.Children.Add(contagem);
            if (refinamento.SemMontagem.Length > 0)
            {
                var falta = BlocoDeTexto.Alerta(refinamento.SemMontagem);
                AutomationProperties.SetAutomationId(falta, "DesviosSemMontagem");
                cabecalho.Children.Add(falta);
            }
            painel.Children.Add(cabecalho);

            var lista = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            if (refinamento.AvisosDaBusca.Count > 0)
            {
                var avisos = new StackPanel();
                AutomationProperties.SetAutomationId(avisos, "AvisosDaBusca");
                foreach (string aviso in refinamento.AvisosDaBusca) avisos.Children.Add(BlocoDeTexto.Nota(aviso));
                lista.Children.Add(avisos);
            }
            lista.Children.Add(conferir);
            foreach (var proposta in refinamento.Alteracoes)
            {
                var nome = BlocoDeTexto.Titulo(proposta.RecuperaDescida ? "Alternativa · " + proposta.Nome : proposta.Nome);
                nome.Margin = new Thickness(4, 0, 0, 0);
                var caixa = new CheckBox { Content = nome, IsChecked = anteriores.Contains(proposta),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
                if (proposta.RecuperaDescida) AutomationProperties.SetAutomationId(caixa, "AlternativaDeDescida");
                AutomationProperties.SetName(caixa, "Aceitar " + nome.Text);
                AutomationProperties.SetHelpText(caixa, $"Antes, {Classes(proposta.ClassesAntes)}. {proposta.Antes} Depois, " +
                    $"{Classes(proposta.ClassesDepois)}. {proposta.Depois} {proposta.Motivo} {proposta.Piora}".TrimEnd());
                caixa.Checked += (_, __) => Atualizar();
                caixa.Unchecked += (_, __) => Atualizar();
                opcoes.Add(caixa);
                lista.Children.Add(Comparacao(proposta, caixa));
            }
            var rolagem = new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            AutomationProperties.SetName(rolagem, "Compatibilização e propostas de refinamento");
            Grid.SetRow(rolagem, 1);
            painel.Children.Add(rolagem);

            var rodape = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            rodape.Children.Add(resumo);
            var acoes = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            acoes.Children.Add(cancelar);
            if (refinamento.Alteracoes.Count > 0) acoes.Children.Add(aplicar);
            else cancelar.Content = "Fechar";
            rodape.Children.Add(acoes);
            Grid.SetRow(rodape, 2);
            painel.Children.Add(rodape);
            Content = painel;
            aplicar.Click += (_, __) => { Escolhido = previa; DialogResult = true; };
            Atualizar();
        }

        private static string Instrucao(RefinamentoDeShafts estudo)
        {
            if (estudo.Alteracoes.Count == 0)
                return "Nenhum ajuste adicional encontrado. Confira a classificação de cada local.";
            if (estudo.AvisosDaBusca.Count == 0)
                return "Marque as propostas que deseja aceitar. As demais mantêm a solução original.";
            int alternativas = estudo.Alteracoes.Count(p => p.RecuperaDescida);
            if (alternativas == 0) return "Confira abaixo as propostas do refinamento. As marcações anteriores foram mantidas.";
            if (alternativas == estudo.Alteracoes.Count) return "Marque as alternativas que deseja aceitar para as posições sem saída.";
            return "As alternativas para as posições sem saída vêm primeiro. A seguir, confira as propostas do refinamento com as marcações anteriores.";
        }

        private static StackPanel Detalhes(IReadOnlyList<ClassificacaoDeShaft> locais)
        {
            var painel = new StackPanel { Margin = new Thickness(18, 8, 0, 8) };
            painel.Children.Add(BlocoDeTexto.Nota("As passagens nas lajes são projeções dos tubos e das bolsas. " +
                "Confira em corte antes de inserir. Nenhuma abertura é executada."));
            foreach (var local in locais.OrderByDescending(l => l.Classe))
                IndicadorDeShaft.Adicionar(painel, local);
            return painel;
        }

        private static string Classes(IEnumerable<ClassificacaoDeShaft> lugares) => string.Join(", ", lugares.Select(l => l.Titulo));

        private static Border Comparacao(AlteracaoDeShafts proposta, CheckBox caixa)
        {
            var grupo = new StackPanel();
            grupo.Children.Add(caixa);
            var colunas = new Grid { Margin = new Thickness(20, 0, 0, 8) };
            void Coluna(string titulo, string texto, IReadOnlyList<ClassificacaoDeShaft> classes)
            {
                var coluna = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                coluna.Children.Add(BlocoDeTexto.Titulo(titulo));
                foreach (var classe in classes) IndicadorDeShaft.Resumir(coluna, classe, classes.Count > 1);
                coluna.Children.Add(BlocoDeTexto.Normal(texto));
                Grid.SetColumn(coluna, colunas.ColumnDefinitions.Count);
                colunas.ColumnDefinitions.Add(new ColumnDefinition());
                colunas.Children.Add(coluna);
            }
            Coluna("Antes", proposta.Antes, proposta.ClassesAntes);
            Coluna("Depois", proposta.Depois, proposta.ClassesDepois);
            grupo.Children.Add(colunas);
            if (proposta.Piora.Length > 0)
            {
                var piora = BlocoDeTexto.Alerta(proposta.Piora);
                piora.Margin = new Thickness(20, 0, 0, 4);
                grupo.Children.Add(piora);
            }
            var motivo = BlocoDeTexto.Nota(proposta.Motivo);
            motivo.Margin = new Thickness(20, 0, 0, 0);
            grupo.Children.Add(motivo);
            return new Border { Child = grupo, Padding = new Thickness(0, 12, 0, 12),
                BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = SystemColors.ControlDarkBrush };
        }
    }
}
