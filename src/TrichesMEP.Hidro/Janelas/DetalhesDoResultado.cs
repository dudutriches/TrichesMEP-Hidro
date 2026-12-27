using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Abaixo da lista: o detalhe da linha escolhida, os descartados, as pendências e os avisos.</summary>
    internal sealed class DetalhesDoResultado : StackPanel
    {
        private readonly StackPanel _detalhe = new StackPanel(), _pendencias = new StackPanel(), _avisos = new StackPanel();
        private readonly StackPanel _grupo = new StackPanel(), _comparacao = new StackPanel();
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
            foreach (UIElement bloco in new UIElement[] { _grupo, _comparacao, _detalhe, _expansor, _pendencias, _avisos }) Children.Add(bloco);
            Detalhar(null);
        }

        internal LocalAnalisado Selecionado => _descartados.Selecionado;
        internal void TirarSelecao() => _descartados.SelectedItem = null;
        internal IReadOnlyList<LocalAnalisado> Parceiras => _grupo.Children.OfType<CheckBox>()
            .Where(c => c.IsChecked == true).Select(c => (LocalAnalisado)c.Tag).ToList();

        internal void OferecerGrupo(LocalAnalisado origem, IReadOnlyList<LocalAnalisado> locais, Action aoMudar)
        {
            _grupo.Children.Clear();
            var opcoes = TubosDaTransicao.Parceiras(origem, locais);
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

        /// <param name="resultado">Nulo sem resultado: a janela esconde o bloco inteiro.</param>
        internal void Mostrar(ResultadoDaAnalise resultado)
        {
            _grupo.Children.Clear();
            Preencher(_comparacao, "Compartilhamento na transição", resultado?.Comparacao == null
                ? Array.Empty<TextBlock>() : new[] { BlocoDeTexto.Normal(resultado.Comparacao) });
            _descartados.ItemsSource = resultado?.Descartados
                .Select((local, i) => new LinhaDeLocal(local, i, resultado.Conferido)).ToList();
            if (resultado == null) return;
            _expansor.Header = $"Descartados ({resultado.Descartados.Count})";
            _expansor.IsEnabled = resultado.Descartados.Count > 0;
            Preencher(_pendencias, "Resultado não conferido", resultado.Pendencias.Select(BlocoDeTexto.Alerta));
            Preencher(_avisos, "Avisos da análise", resultado.Avisos.Select(BlocoDeTexto.Normal));
        }

        /// <param name="local">Nulo sem linha escolhida.</param>
        internal void Detalhar(LocalAnalisado local)
        {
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
