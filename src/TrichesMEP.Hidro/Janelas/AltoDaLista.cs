using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>Acima da lista do tipo: quantos lugares há em cada classe e o que vale para o pavimento inteiro.</summary>
    internal sealed class AltoDaLista : StackPanel
    {
        internal AltoDaLista()
        {
            Margin = new Thickness(0, 0, 0, 8);
            AutomationProperties.SetAutomationId(this, "AltoDaLista");
        }

        /// <summary>Sem nada a dizer, o bloco não ocupa lugar.</summary>
        internal void Ligar(bool comResultado) =>
            Visibility = comResultado && Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        /// <param name="quadro">Nulo sem o plano do pavimento.</param>
        internal void Mostrar(QuadroDeShafts quadro)
        {
            Children.Clear();
            if (quadro == null) return;
            if (quadro.SemLeitura.Length > 0)
            {
                var alerta = BlocoDeTexto.Alerta(quadro.SemLeitura);
                alerta.FontWeight = FontWeights.SemiBold;
                Children.Add(alerta);
            }
            if (quadro.Contagem.Count > 0)
            {
                var contagem = BlocoDeTexto.Titulo("");
                contagem.Margin = new Thickness(0, 4, 0, 4);
                AutomationProperties.SetAutomationId(contagem, "ContagemDeShafts");
                IndicadorDeShaft.Contar(contagem, quadro);
                Children.Add(contagem);
            }
            foreach (string texto in quadro.DeTodos) Children.Add(BlocoDeTexto.Nota(texto));
        }
    }
}
