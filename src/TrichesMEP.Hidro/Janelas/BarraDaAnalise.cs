using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Os botões da análise e, embaixo deles, por que ela está desligada, a mensagem da sessão, a situação e o
    /// progresso.</summary>
    internal sealed class BarraDaAnalise : StackPanel
    {
        private readonly Button _analisar, _cancelar, _meuPonto, _limparPontos;
        private readonly TextBlock _motivo = BlocoDeTexto.Alerta(), _mensagem = BlocoDeTexto.Alerta(), _situacao = BlocoDeTexto.Normal();
        private readonly ProgressBar _progresso = new ProgressBar { Height = 6, Maximum = 1, Margin = new Thickness(0, 4, 0, 0) };

        internal BarraDaAnalise(Action<AcaoDaJanelaShafts> pedir)
        {
            Margin = new Thickness(0, 0, 0, 8);
            var botoes = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button Botao(string texto, AcaoDaJanelaShafts acao)
            {
                var botao = new Button { Content = texto, Style = BotoesDasJanelas.Secundario, Margin = new Thickness(0, 0, 8, 0) };
                botao.Click += (_, __) => pedir(acao);
                botoes.Children.Add(botao);
                return botao;
            }
            _analisar = Botao("Analisar", AcaoDaJanelaShafts.Analisar);
            _cancelar = Botao("Cancelar", AcaoDaJanelaShafts.CancelarCalculo);
            _meuPonto = Botao("Meu ponto", AcaoDaJanelaShafts.MeuPonto);
            _limparPontos = Botao("Limpar pontos", AcaoDaJanelaShafts.LimparPontos);
            Children.Add(botoes);
            foreach (TextBlock texto in new[] { _motivo, _mensagem, _situacao })
            {
                BlocoDeTexto.Trocar(texto, null);
                Children.Add(texto);
            }
            AutomationProperties.SetName(_progresso, "Progresso do cálculo");
            Children.Add(_progresso);
        }

        internal void Dizer(string mensagem) => BlocoDeTexto.Anunciar(_mensagem, mensagem);

        internal void Avancar(double fracao) => _progresso.Value = fracao;

        /// <param name="motivo">Por que não dá para analisar. Nulo quando dá.</param>
        /// <param name="proximoPasso">Se o próximo passo é analisar, e o botão azul é ele.</param>
        internal void Mostrar(EstadoDeShafts estado, string motivo, string situacao, int pontos, bool proximoPasso)
        {
            // Em Cancelando, o cálculo ainda roda.
            bool calculando = estado.Fase == FaseDaAnalise.Calculando || estado.Fase == FaseDaAnalise.Cancelando,
                comFoco = IsKeyboardFocusWithin;
            _analisar.IsEnabled = _meuPonto.IsEnabled = estado.PodeAnalisar && motivo == null;
            _analisar.Style = proximoPasso ? BotoesDasJanelas.Primario : BotoesDasJanelas.Secundario;
            _cancelar.IsEnabled = calculando;
            _limparPontos.IsEnabled = estado.PodeAnalisar && pontos > 0;
            _limparPontos.Content = $"Limpar pontos ({pontos})";
            // O botão que desliga solta o foco, e o Tab recomeçaria do alto da janela.
            if (comFoco && Keyboard.FocusedElement is Button botao && !botao.IsEnabled) (calculando ? _cancelar : _analisar).Focus();

            BlocoDeTexto.Trocar(_motivo, estado.PodeAnalisar ? motivo : null);
            AutomationProperties.SetHelpText(_analisar, _motivo.Text);
            BlocoDeTexto.Anunciar(_situacao, situacao);
            _progresso.Visibility = calculando ? Visibility.Visible : Visibility.Collapsed;
            if (!calculando) _progresso.Value = 0;
        }
    }
}
