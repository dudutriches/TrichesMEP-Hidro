using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Pedidos de seleção das Ferramentas MEP. Cada pedido grava "pedido: &lt;texto&gt;" no log, que a bancada de
    /// testes usa para saber quando clicar; não mude o formato.</summary>
    internal static class SelecaoMep
    {
        /// <summary>Um elemento clicado, pelo <see cref="FiltroMep"/>. Esc lança Autodesk.Revit.Exceptions.OperationCanceledException.</summary>
        internal static Element Pedir(UIDocument ui, string pedido) => Pedir(ui, new FiltroMep(ui.Document), pedido);

        /// <summary>Um elemento clicado, pelo filtro dado. Esc lança Autodesk.Revit.Exceptions.OperationCanceledException.</summary>
        internal static Element Pedir(UIDocument ui, ISelectionFilter filtro, string pedido)
        {
            Log.Info("pedido: " + pedido);
            return ui.Document.GetElement(ui.Selection.PickObject(ObjectType.Element, filtro, pedido));
        }

        internal static IReadOnlyList<Element> SelecionarPeloMenosDois(UIDocument ui, string pedido, string recusa)
        {
            var filtro = new FiltroMep(ui.Document);
            var elementos = PreSelecao(ui, filtro);
            if (elementos.Count < 2) elementos = PedirVarios(ui, filtro, pedido);
            if (elementos.Count < 2) throw new InvalidOperationException(recusa);
            return elementos;
        }

        /// <summary>Vários elementos, até Concluir. Esc lança Autodesk.Revit.Exceptions.OperationCanceledException.</summary>
        internal static IReadOnlyList<Element> PedirVarios(UIDocument ui, ISelectionFilter filtro, string pedido)
        {
            Log.Info("pedido: " + pedido);
            return ui.Selection.PickObjects(ObjectType.Element, filtro, pedido).Select(ui.Document.GetElement).ToList();
        }

        /// <summary>A seleção atual, sem os elementos que o filtro recusa.</summary>
        internal static IReadOnlyList<Element> PreSelecao(UIDocument ui, ISelectionFilter filtro = null)
        {
            filtro = filtro ?? new FiltroMep(ui.Document);
            return ui.Selection.GetElementIds().Select(ui.Document.GetElement).Where(filtro.AllowElement).ToList();
        }

        internal static (Pipe Tubo, XYZ Ponto) PedirTrecho(UIDocument ui, string pedido, ElementId excluir, bool escolherLado)
        {
            var selecao = PedirPontoNoTrecho(ui, pedido, excluir);
            if (selecao.Ponto != null) return selecao;
            if (escolherLado)
                throw new InvalidOperationException("As pontas se sobrepõem nesta vista. Escolha o lado do tubo em um corte ou em 3D.");
            var eixo = ((LocationCurve)selecao.Tubo.Location).Curve;
            return (selecao.Tubo, eixo.Evaluate(0.5, true));
        }

        // Ponto nulo indica que a projeção da vista não permite distinguir os lados do tubo.
        internal static (Pipe Tubo, XYZ Ponto) PedirPontoNoTrecho(UIDocument ui, string pedido, ElementId excluir)
        {
            Log.Info("pedido: " + pedido);
            var referencia = ui.Selection.PickObject(ObjectType.PointOnElement, new FiltroDeTrecho(excluir), pedido);
            var tubo = (Pipe)ui.Document.GetElement(referencia);
            var eixo = (Line)((LocationCurve)tubo.Location).Curve;
            XYZ clique = referencia.GlobalPoint;
            if (clique == null) throw new InvalidOperationException("O Revit não informou o ponto escolhido.");
            var vista = ui.ActiveView;
            var raio = vista is View3D v && v.IsPerspective ? clique - v.GetOrientation().EyePosition : vista.ViewDirection;
            XYZ a = eixo.GetEndPoint(0), d = eixo.GetEndPoint(1) - a;
            XYZ normal = raio.Normalize();
            // Na planta o Z do GlobalPoint pode ser o da vista. Usamos a projeção ao longo do raio de seleção.
            XYZ projetado = d - normal * d.DotProduct(normal);
            double escala = projetado.DotProduct(projetado);
            if (escala < d.DotProduct(d) * 1e-12)
                return (tubo, null);
            double t = (clique - a).DotProduct(projetado) / escala;
            // Nunca na ponta exata: para o Tê, clique na ponta quer dizer ponta já ligada (FluxoRamal.Aplicar).
            double folga = 2 * TracadoRamal.ToleranciaDeLigacaoMm / Medida.MmPorPe / d.GetLength();
            return (tubo, a + d * Math.Max(folga, Math.Min(1 - folga, t)));
        }

        private sealed class FiltroDeTrecho : ISelectionFilter
        {
            private readonly ElementId _excluir;
            internal FiltroDeTrecho(ElementId excluir) { _excluir = excluir; }
            public bool AllowElement(Element e) => e is Pipe tubo && tubo.Id != _excluir && tubo.Location is LocationCurve l && l.Curve is Line;
            public bool AllowReference(Reference r, XYZ p) => r.ElementId != _excluir;
        }
    }
}
