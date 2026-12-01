using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TrichesMEP.Hidro.Janelas
{
    internal static class RotuloDeCampo
    {
        internal static Label Para(UIElement campo, string texto, Thickness? padding = null)
        {
            var rotulo = new Label { Content = texto, Target = campo };
            if (padding.HasValue) rotulo.Padding = padding.Value;
            AutomationProperties.SetLabeledBy(campo, rotulo);
            return rotulo;
        }
    }
}
