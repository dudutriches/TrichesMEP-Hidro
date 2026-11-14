using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Janelas;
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

                // Antes de pedir tubo e declividade: com a aba da vista destacada, a janela dela não fica dentro da
                // principal e a entrada do traçado não a alcança.
                var r = ui.GetOpenUIViews().First(v => v.ViewId == planta.Id).GetWindowRectangle();
                if (EntradaViewportRamal.LocalizarVista(aplicacao.MainWindowHandle, new AreaViewportRamal
                        { Esquerda = r.Left, Topo = r.Top, Direita = r.Right, Base = r.Bottom }) == IntPtr.Zero)
                    throw new InvalidOperationException("Não foi possível identificar a planta dentro da janela principal do Revit. " +
                        "Se a aba da vista está destacada, encaixe-a de volta e chame o comando de novo.");

                Document doc = ui.Document;
                // Ponta recusada não encerra o comando: o motivo aparece e a escolha se repete, até acertar ou Esc.
                while (true)
                {
                    Reference escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroTubo(),
                        "Clique perto da ponta livre do tubo sanitário que será a origem. Esc sai.");
                    try
                    {
                        var tubo = (Pipe)doc.GetElement(escolha);
                        Connector origem = MontadorRamal.EscolherOrigem(tubo, escolha.GlobalPoint);
                        double? declividade = InformarDeclividade(aplicacao.MainWindowHandle, 2 * origem.Radius * Medida.MmPorPe);
                        if (!declividade.HasValue) return Result.Cancelled;
                        SessaoTracadoRamal.Iniciar(aplicacao, tubo.Id, origem.Id, declividade.Value);
                        return Result.Succeeded;
                    }
                    catch (InvalidOperationException ex) { Dialogos.Aviso(ex.Message); }
                }
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                Log.Erro("Traçar Ramal", ex);
                message = "Traçar Ramal: " + ex.Message;
                return Result.Failed;
            }
        }

        private static double? InformarDeclividade(IntPtr dono, double dnMm)
        {
            var painel = new StackPanel { Margin = new Thickness(18) };
            painel.Children.Add(new TextBlock { Text = $"Declividade do ramal em %. Sugestão para DN {dnMm:0.##}: 2% até DN 75, 1% a partir de DN 100.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            var campo = new System.Windows.Controls.TextBox { MinWidth = 80, Text = dnMm <= 75 ? "2" : "1" };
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
            janela.Loaded += (_, __) => { campo.Focus(); campo.SelectAll(); };
            // Enter mantido não vale como segunda confirmação do aviso. Vale o bit de repetição da própria mensagem: o
            // IsRepeat do WPF compara com a última tecla que ele viu descer e só a esquece numa soltura que ele também
            // veja; a soltura do Enter que fecha esta janela vai para o Revit, e o primeiro Enter da abertura seguinte
            // seria ignorado.
            janela.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter
                    && ((long)ComponentDispatcher.CurrentKeyboardMessage.lParam & (1L << 30)) != 0) e.Handled = true;
            };
            double valor = 0, minimo = dnMm <= 75 ? 2 : 1, avisado = double.NaN;
            continuar.Click += (_, __) =>
            {
                // Vírgula ou ponto: "1,5" e "1.5" valem em qualquer formato regional.
                if (!double.TryParse(campo.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor) ||
                    !(valor > 0) || double.IsInfinity(valor))
                    erro.Text = "Digite um valor numérico positivo.";
                // Abaixo do mínimo usual só avisa: confirmar de novo o mesmo valor segue com ele.
                else if (valor < minimo && valor != avisado)
                {
                    avisado = valor;
                    erro.Text = $"Abaixo de {minimo}%, o mínimo usual para DN {dnMm:0.##}. Confirme de novo para usar {valor:0.##}% assim mesmo.";
                }
                else janela.DialogResult = true;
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
