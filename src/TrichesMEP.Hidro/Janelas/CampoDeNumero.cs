using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Janelas
{
    internal delegate bool LeituraDeNumero(string texto, out double valor);

    /// <summary>Um número que o usuário digita. Vazio vale o padrão, escrito ao lado. O que não serve mostra embaixo o que
    /// digitar.</summary>
    internal sealed class CampoDeNumero : Grid
    {
        private readonly TextBox _campo = new TextBox { Padding = new Thickness(6, 4, 6, 4) };
        private readonly LeituraDeNumero _ler;

        /// <param name="nome">O que diz de qual campo se trata fora do lugar dele: na recusa e no leitor de tela.</param>
        internal CampoDeNumero(string rotulo, string nome, LeituraDeNumero ler, string oQueDigitar, FrameworkElement aoLado, Action aoMudar)
        {
            Nome = nome; _ler = ler;
            LinhaDeCampo.Montar(this, rotulo, _campo, new GridLength(64));
            AutomationProperties.SetName(_campo, nome);
            ColumnDefinitions.Add(new ColumnDefinition());
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            aoLado.Margin = new Thickness(8, 0, 0, 0);
            aoLado.VerticalAlignment = VerticalAlignment.Center;
            SetColumn(aoLado, 2);
            Children.Add(aoLado);
            TextBlock motivo = BlocoDeTexto.Alerta();
            motivo.Visibility = Visibility.Collapsed;
            SetColumn(motivo, 1);
            SetRow(motivo, 1);
            SetColumnSpan(motivo, 2);
            Children.Add(motivo);
            _campo.TextChanged += (_, __) =>
            {
                string texto = Invalido ? oQueDigitar : "";
                BlocoDeTexto.Trocar(motivo, texto);
                AutomationProperties.SetHelpText(_campo, texto);
                aoMudar();
            };
        }

        internal string Nome { get; }

        internal void Limpar() => _campo.Clear();

        internal Action Guardar()
        {
            string texto = _campo.Text;
            return () => _campo.Text = texto;
        }

        /// <summary>Nulo com o campo vazio ou inválido.</summary>
        internal double? Valor => _ler(_campo.Text, out double valor) ? valor : (double?)null;

        internal bool Invalido => !string.IsNullOrWhiteSpace(_campo.Text) && Valor == null;

        /// <summary>Com vírgula ou ponto.</summary>
        internal static bool LerNumero(string texto, out double valor) =>
            double.TryParse(texto.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor) && Medida.Finito(valor);

        internal static bool LerPositivo(string texto, out double valor) => LerNumero(texto, out valor) && valor > 0;
    }
}
