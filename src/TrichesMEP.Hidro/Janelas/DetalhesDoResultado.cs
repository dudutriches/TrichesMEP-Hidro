using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Abaixo da lista: a sugestão e o detalhe da linha escolhida, e depois os avisos que valem para o plano inteiro.</summary>
    internal sealed class DetalhesDoResultado : StackPanel
    {
        private readonly StackPanel _detalhe = new StackPanel(), _pendencias = new StackPanel(), _avisos = new StackPanel();
        private readonly StackPanel _grupo = new StackPanel(), _comparacao = new StackPanel();
        private readonly StackPanel _plano = new StackPanel(), _sugestao = new StackPanel(), _simulacao = new StackPanel();
        private readonly StackPanel _avisosDoPlano = new StackPanel();
        // Altura fixa: sem ela, a tabela cria as mil linhas de um pavimento grande, e a janela trava por segundos.
        private readonly TabelaDeLocais _descartados = new TabelaDeLocais("Descartados")
            { Height = 180, Margin = new Thickness(0, 4, 0, 0) };
        private readonly Expander _expansor = new Expander { Margin = new Thickness(0, 8, 0, 0) };

        internal DetalhesDoResultado(Action aoSelecionar)
        {
            _descartados.Local(2);
            _descartados.Texto("Motivo", nameof(LinhaDeLocal.Motivo), 3);
            _descartados.SelectionChanged += (_, __) => aoSelecionar();
            _expansor.Content = _descartados;
            foreach (UIElement bloco in new UIElement[]
                { _sugestao, _grupo, _plano, _comparacao, _simulacao, _detalhe, _expansor, _avisosDoPlano, _pendencias, _avisos }) Children.Add(bloco);
            Detalhar(null);
        }

        internal LocalAnalisado Selecionado => _descartados.Selecionado;
        internal void TirarSelecao() => _descartados.SelectedItem = null;
        internal OpcaoDeTransicao Sugestao { get; private set; }
        internal IReadOnlyList<LocalAnalisado> Parceiras => Sugestao != null ? Array.Empty<LocalAnalisado>() :
            _grupo.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (LocalAnalisado)c.Tag).ToList();

        private void LimparEscolhas()
        {
            Sugestao = null;
            _sugestao.Children.Clear();
            _grupo.Children.Clear();
            _grupo.Visibility = Visibility.Visible;
        }

        internal void OferecerGrupo(LocalAnalisado origem, ResultadoDaAnalise resultado, Action aoMudar)
        {
            LimparEscolhas();
            if (origem?.Lugar == null || resultado == null) return;
            if (resultado.Classificacao(origem) is ClassificacaoDeShaft classe) IndicadorDeShaft.Adicionar(_sugestao, classe);
            bool TemReserva(LocalAnalisado linha) => resultado.Plano?.Para(linha)?.Local.Verificacao.JaInserido != null;
            if (resultado.Plano?.Para(origem) is OpcaoDeTransicao opcao) MostrarTransicao(opcao, resultado.Plano, TemReserva(origem) ? null : aoMudar);
            // Quem já tem a reserva no modelo não entra em outra.
            var opcoes = TemReserva(origem) ? new List<LocalAnalisado>()
                : TubosDaTransicao.Parceiras(origem, resultado.Locais).Where(l => !TemReserva(l)).ToList();
            if (opcoes.Count == 0) return;
            _grupo.Children.Add(BlocoDeTexto.Titulo($"Estudar um shaft comum em {origem.Descida.Pavimento}"));
            _grupo.Children.Add(BlocoDeTexto.Nota("Escolha as outras origens e use Levar para a transição. Sem marcar, vai só a linha selecionada."));
            foreach (var outra in opcoes)
            {
                string texto = TextoDeShafts.Parceira(origem, outra);
                var caixa = new CheckBox { Tag = outra, Content = BlocoDeTexto.Normal(texto), Margin = new Thickness(0, 3, 0, 0) };
                AutomationProperties.SetName(caixa, texto);
                caixa.Checked += (_, __) => aoMudar();
                caixa.Unchecked += (_, __) => aoMudar();
                _grupo.Children.Add(caixa);
            }
        }

        /// <param name="aoMudar">Nulo na reserva que já está no modelo: não há sugestão para usar.</param>
        private void MostrarTransicao(OpcaoDeTransicao opcao, PlanoDeTransicoes plano, Action aoMudar)
        {
            _sugestao.Children.Add(BlocoDeTexto.Titulo(aoMudar == null ? "Transição já inserida" : "Transição sugerida"));
            // Antes dos textos: eles crescem depois de refinar, e a marca saía da vista.
            if (aoMudar != null) OferecerSugestao(opcao, aoMudar);
            _sugestao.Children.Add(BlocoDeTexto.Normal(opcao.Descricao));
            foreach (var aviso in opcao.Local.Avisos.Distinct()) _sugestao.Children.Add(BlocoDeTexto.Alerta(aviso));
            foreach (var aviso in new[] { plano.AvisoDaPendente(opcao), plano.AvisoDoCaminho(opcao) }.Where(a => a != null))
                _sugestao.Children.Add(BlocoDeTexto.Alerta(aviso));
            if (opcao.Simulacao != null)
                foreach (var texto in ComAvisos(opcao.Simulacao.Resumo, opcao.Simulacao.Avisos)) _sugestao.Children.Add(texto);
            PreviaDoDesvio.Oferecer(_sugestao, opcao.Simulacao, plano.NoCaminho(opcao));
        }

        private void OferecerSugestao(OpcaoDeTransicao opcao, Action aoMudar)
        {
            const string nome = "Usar sugestão do pavimento";
            const string ajuda = "Ao levar para a transição, use o nível e as prumadas sugeridos. Desmarque para escolher manualmente.";
            var usar = new CheckBox { Content = BlocoDeTexto.Normal(nome), Margin = new Thickness(0, 6, 0, 2) };
            AutomationProperties.SetName(usar, nome);
            AutomationProperties.SetHelpText(usar, ajuda);
            void Trocar(object sender, RoutedEventArgs args)
            {
                Sugestao = usar.IsChecked == true ? opcao : null;
                _grupo.Visibility = Sugestao == null ? Visibility.Visible : Visibility.Collapsed;
                aoMudar();
            }
            usar.Checked += Trocar;
            usar.Unchecked += Trocar;
            _sugestao.Children.Add(usar);
            _sugestao.Children.Add(BlocoDeTexto.Nota(ajuda));
        }

        /// <param name="resultado">Nulo sem resultado: a janela esconde o bloco inteiro.</param>
        internal void Mostrar(ResultadoDaAnalise resultado)
        {
            LimparEscolhas();
            var plano = resultado?.Plano;
            Preencher(_plano, "Transições do pavimento", plano == null ? Array.Empty<TextBlock>()
                : ComAvisos(plano.Resumo, plano.Impedimentos));
            Preencher(_avisosDoPlano, "Avisos do plano", plano == null ? Array.Empty<TextBlock>()
                : plano.Pendencias.Except(plano.Impedimentos).Select(BlocoDeTexto.Alerta));
            Preencher(_comparacao, "Compartilhamento na transição", resultado?.Comparacao == null
                ? Array.Empty<TextBlock>() : new[] { BlocoDeTexto.Normal(resultado.Comparacao) });
            _descartados.ItemsSource = resultado?.Descartados
                .Select((local, i) => new LinhaDeLocal(local, i, resultado)).ToList();
            if (resultado == null) return;
            _expansor.Header = $"Descartados ({resultado.Descartados.Count})";
            _expansor.IsEnabled = resultado.Descartados.Count > 0;
            Preencher(_pendencias, "Resultado não conferido", resultado.Pendencias.Select(BlocoDeTexto.Alerta));
            Preencher(_avisos, "Avisos da análise", resultado.Avisos.Select(BlocoDeTexto.Normal));
        }

        /// <param name="local">Nulo sem linha escolhida.</param>
        internal void Detalhar(LocalAnalisado local)
        {
            Preencher(_simulacao, "Simulação 3D do desvio", local?.Simulacao == null ? Array.Empty<TextBlock>()
                : ComAvisos(local.Simulacao.Resumo, local.Simulacao.AvisoDoCaminho is string caminho
                    ? local.Simulacao.Avisos.Append(caminho).ToList() : local.Simulacao.Avisos));
            PreviaDoDesvio.Oferecer(_simulacao, local?.Simulacao, local?.Simulacao?.NoCaminho);
            if (local == null)
            {
                Preencher(_detalhe, "Detalhe", new[]
                    { BlocoDeTexto.Nota("Escolha uma linha para ver avisos, vigas, paredes e, no reprovado, o que fazer.") });
                return;
            }
            var textos = new List<string>(local.Avisos);
            if (!local.Viavel) textos.Insert(0, TextoDeShafts.DoMotivo(local));
            else if (local.Lugar == null)
            {
                if (TextoDeShafts.EncontroDasRotas(local) is string encontro) textos.Add(encontro);
                textos.Add("Vigas: " + Nomes(local.Vigas));
                textos.Add("Paredes atravessadas: " + Nomes(local.Travessias));
            }
            if (local.Descida != null) textos.AddRange(TextoDaDescida.Detalhes(local.Descida, local.Local));
            Preencher(_detalhe, TextoDeShafts.DoLocal(local), textos.Select(BlocoDeTexto.Normal));
        }

        private static string Nomes(IReadOnlyList<string> nomes) => nomes.Count == 0 ? "nenhuma" : string.Join(", ", nomes);

        private static IEnumerable<TextBlock> ComAvisos(string resumo, IReadOnlyList<string> avisos)
        {
            yield return BlocoDeTexto.Normal(resumo);
            foreach (string aviso in avisos) yield return BlocoDeTexto.Alerta(aviso);
        }

        // Sem texto, o título também não aparece.
        private static void Preencher(StackPanel bloco, string titulo, IEnumerable<TextBlock> textos)
        {
            bloco.Children.Clear();
            foreach (TextBlock texto in textos)
            {
                if (bloco.Children.Count == 0) bloco.Children.Add(BlocoDeTexto.Titulo(titulo));
                bloco.Children.Add(texto);
            }
        }
    }
}
