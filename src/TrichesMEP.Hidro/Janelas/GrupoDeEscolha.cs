using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>O que o usuário escolhe na vista: a quantidade, os botões que pedem a escolha e o Limpar, ligado só com alguma
    /// coisa escolhida.</summary>
    internal sealed class GrupoDeEscolha : Grid
    {
        private readonly string _nome;
        private readonly TextBlock _texto = BlocoDeTexto.Normal();
        private readonly Button _limpar;

        internal GrupoDeEscolha(string nome, Action limpar, params (string Texto, Action Pedir)[] escolhas)
        {
            _nome = nome;
            Margin = new Thickness(0, 2, 0, 2);
            ColumnDefinitions.Add(new ColumnDefinition());
            _texto.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(_texto);
            foreach (var (texto, pedir) in escolhas) Acrescentar(texto, pedir);
            _limpar = Acrescentar("Limpar", limpar);
            Mostrar(0);
        }

        internal int Quantidade { get; private set; }

        internal void Mostrar(int quantidade, string complemento = "")
        {
            Quantidade = quantidade;
            _texto.Text = $"{_nome}: {quantidade}{complemento}";
            // O botão que desliga solta o foco, e o Tab recomeçaria do alto da janela.
            if (quantidade == 0 && _limpar.IsKeyboardFocused) _limpar.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous));
            _limpar.IsEnabled = quantidade > 0;
        }

        internal static Button BotaoPequeno(string texto, Action aoClicar)
        {
            var botao = new Button { Content = texto, Style = BotoesDasJanelas.Secundario, FontSize = BlocoDeTexto.Pequeno,
                Padding = new Thickness(10, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center };
            botao.Click += (_, __) => aoClicar();
            return botao;
        }

        private Button Acrescentar(string texto, Action aoClicar)
        {
            Button botao = BotaoPequeno(texto, aoClicar);
            botao.Margin = new Thickness(6, 0, 0, 0);
            // Vários grupos têm botões com o mesmo texto: o leitor de tela diz de qual é.
            AutomationProperties.SetName(botao, $"{texto}: {_nome}");
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            SetColumn(botao, ColumnDefinitions.Count - 1);
            Children.Add(botao);
            return botao;
        }
    }
}
