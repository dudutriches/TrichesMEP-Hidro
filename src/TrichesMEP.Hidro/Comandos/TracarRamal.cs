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
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Janelas;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Comandos
{
    [Transaction(TransactionMode.Manual)]
    public sealed class TracarRamal : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIApplication aplicacao = commandData.Application;
                UIDocument ui = aplicacao.ActiveUIDocument;
                if (ui == null || ui.Document.IsFamilyDocument || ui.Document.IsReadOnly ||
                    !(ui.ActiveGraphicalView is ViewPlan planta) || planta.ViewType != ViewType.FloorPlan)
                    throw new InvalidOperationException("Abra uma planta de piso de um projeto editável.");

                Document doc = ui.Document;
                Reference escolha = ui.Selection.PickObject(ObjectType.Element, new FiltroTubo(),
                    "Clique perto da ponta livre do tubo sanitário que será a origem.");
                var tubo = (Pipe)doc.GetElement(escolha);
                Connector origem = MontadorRamal.EscolherOrigem(tubo, escolha.GlobalPoint);
                XYZ eixo = origem.CoordinateSystem.BasisZ;
                double? declividade = InformarDeclividade(aplicacao.MainWindowHandle);
                if (!declividade.HasValue) return Result.Cancelled;

                XYZ destino = ui.Selection.PickPoint(ObjectSnapTypes.Endpoints | ObjectSnapTypes.Intersections |
                    ObjectSnapTypes.Perpendicular, "Indique o destino em planta. Até 25 mm do eixo, o ramal fica reto.");
                RotaRamal rota = Calcular(doc, origem, eixo, destino, declividade.Value);
                XYZ[] pontos = rota.PontosMm.Select(p => new XYZ(p.X, p.Y, p.Z) / Medida.MmPorPe).ToArray();

                using (var previa = new PreviaRamal(ui, pontos, origem.Radius * 2))
                {
                    string forma = pontos.Length == 2 ? "Ramal reto" : "Ramal com desvio a 45°";
                    string dados = $"{forma} · DN {rota.DiametroMm:0.##} · {rota.DeclividadePercentual:0.##}%\n" +
                        $"Percurso em planta: {rota.ComprimentoHorizontalMm / 1000:0.###} m · Queda: {rota.QuedaMm:0.#} mm\n" +
                        $"Eixo final em relação ao nível do tubo: {(pontos.Last().Z - tubo.ReferenceLevel.ProjectElevation) * Medida.MmPorPe:0.#} mm\n\nGerar o ramal?";
                    if (!Dialogos.Perguntar(dados)) return Result.Cancelled;
                    previa.ExigirDisponivel();
                }

                MontadorRamal.Montar(doc, tubo.Id, origem.Id, pontos, rota);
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

        private static RotaRamal Calcular(Document doc, Connector origem, XYZ eixo, XYZ destino, double declividade)
        {
            var direcaoPlanta = new XYZ(eixo.X, eixo.Y, 0);
            XYZ unidade = direcaoPlanta.Normalize();
            XYZ inicio = origem.Origin;
            XYZ delta = new XYZ(destino.X - inicio.X, destino.Y - inicio.Y, 0);
            XYZ projetado = unidade.Multiply(delta.DotProduct(unidade));
            if (delta.DistanceTo(projetado) * Medida.MmPorPe <= 25)
                destino = inicio + projetado;

            double dn = 2 * origem.Radius * Medida.MmPorPe;
            // Deixa espaço para a tomada das conexões. A montagem ainda verifica o comprimento real.
            double minimo = Math.Max(2 * dn, doc.Application.ShortCurveTolerance * Medida.MmPorPe);
            XYZ mm = inicio * Medida.MmPorPe;
            if (!TracadoRamal.TentarCalcular(new Ponto(mm.X, mm.Y, mm.Z), eixo.X, eixo.Y,
                destino.X * Medida.MmPorPe, destino.Y * Medida.MmPorPe, dn, declividade, minimo, out var rota, out var motivo))
                throw new InvalidOperationException(motivo);
            return rota;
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
            var continuar = new Button { Content = "Indicar destino", IsDefault = true, Padding = new Thickness(10, 4, 10, 4) };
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
