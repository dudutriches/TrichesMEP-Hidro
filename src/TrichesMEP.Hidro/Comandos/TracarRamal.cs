using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Comandos
{
    [Transaction(TransactionMode.Manual)]
    public sealed class TracarRamal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Log.Configurar(Caminhos.Padrao().PastaLogs);
            try
            {
                UIApplication aplicacao = commandData.Application;
                if (SessaoTracadoRamal.MostrarSeAtiva()) return Result.Succeeded;
                UIDocument ui = aplicacao.ActiveUIDocument;
                if (ui == null || ui.Document.IsFamilyDocument || ui.Document.IsReadOnly ||
                    !(ui.ActiveGraphicalView is ViewPlan planta) || planta.ViewType != ViewType.FloorPlan)
                    throw new InvalidOperationException("Abra uma planta de piso de um projeto editável.");

                Document doc = ui.Document;
                Reference escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroTubo(),
                    "Clique perto da ponta livre do tubo sanitário que será a origem.");
                var tubo = (Pipe)doc.GetElement(escolha);
                Connector origem = MontadorRamal.EscolherOrigem(tubo, escolha.GlobalPoint);
                double? declividade = InformarDeclividade(aplicacao.MainWindowHandle);
                if (!declividade.HasValue) return Result.Cancelled;
                SessaoTracadoRamal.Iniciar(aplicacao, tubo.Id, origem.Id, declividade.Value);
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                Log.Erro("Traçar Ramal", ex);
                message = "Traçar Ramal: " + ex.Message;
                return Result.Failed;
            }
        }

        private static double? InformarDeclividade(IntPtr dono)
        {
            var painel = new StackPanel { Margin = new Thickness(18) };
            painel.Children.Add(new TextBlock { Text = "Informe a declividade do ramal em %.", Margin = new Thickness(0, 0, 0, 6) });
            var campo = new System.Windows.Controls.TextBox { MinWidth = 80 };
            painel.Children.Add(campo);
            var erro = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
            painel.Children.Add(erro);
            var acoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0) };
            var continuar = new Button { Content = "Iniciar prévia", IsDefault = true, Padding = new Thickness(10, 4, 10, 4) };
            var cancelar = new Button { Content = "Cancelar", IsCancel = true, Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(10, 4, 10, 4) };
            acoes.Children.Add(continuar);
            acoes.Children.Add(cancelar);
            painel.Children.Add(acoes);
            var janela = new Window { Title = "Traçar Ramal", Width = 330, SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false, Content = painel };
            if (dono != IntPtr.Zero) new WindowInteropHelper(janela).Owner = dono;
            janela.Loaded += (_, __) => campo.Focus();
            double valor = 0;
            continuar.Click += (_, __) =>
            {
                if (double.TryParse(campo.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out valor) &&
                    valor > 0 && !double.IsInfinity(valor))
                    janela.DialogResult = true;
                else
                    erro.Text = "Digite um valor numérico positivo.";
            };
            return janela.ShowDialog() == true ? (double?)valor : null;
        }

        private sealed class FiltroTubo : ISelectionFilter
        {
            public bool AllowElement(Element elemento) => elemento is Pipe;
            public bool AllowReference(Reference referencia, XYZ ponto) => false;
        }
    }
}
