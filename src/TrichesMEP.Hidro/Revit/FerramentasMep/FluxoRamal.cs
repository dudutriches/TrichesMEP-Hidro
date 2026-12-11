using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Comandos.FerramentasMep;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal enum OperacaoDeRamal { Te, Aparar, Alinhar }

    internal static class FluxoRamal
    {
        internal static Result Executar(ExternalCommandData dados, OperacaoDeRamal operacao, bool comDeclividade)
        {
            string titulo = Titulo(operacao, comDeclividade);
            return ExecucaoDeFerramenta.Executar(dados, titulo, ui =>
            {
                bool aparar = operacao == OperacaoDeRamal.Aparar;
                var principal = Pedir(ui, aparar ? "Clique na parte do tubo principal que deseja manter" : "Escolha o tubo principal",
                    null, aparar);
                bool escolherLado = operacao != OperacaoDeRamal.Alinhar;
                var ramal = Pedir(ui, escolherLado ? "Clique na parte do ramal que deseja manter" : "Escolha o ramal a alinhar",
                    principal.Tubo.Id, escolherLado);
                Aplicar(principal.Tubo, principal.Ponto, ramal.Tubo, ramal.Ponto, operacao, comDeclividade);
            });
        }

        internal static void Aplicar(Pipe principal, XYZ cliquePrincipal, Pipe ramal, XYZ cliqueRamal,
            OperacaoDeRamal operacao, bool comDeclividade)
        {
            if (!principal.Document.Equals(ramal.Document) || principal.Id == ramal.Id)
                throw new InvalidOperationException("Escolha dois tubos diferentes do mesmo modelo.");
            if (ramal.Pinned || (operacao != OperacaoDeRamal.Alinhar && principal.Pinned))
                throw new InvalidOperationException("Desafixe o tubo que precisa ser alterado.");
            if (ramal.GroupId != ElementId.InvalidElementId ||
                (operacao != OperacaoDeRamal.Alinhar && principal.GroupId != ElementId.InvalidElementId))
                throw new InvalidOperationException("O tubo que precisa ser alterado pertence a um grupo.");
            string titulo = Titulo(operacao, comDeclividade);
            if (operacao == OperacaoDeRamal.Te)
            {
                FluxoTe.Aplicar(principal, cliquePrincipal, ramal, cliqueRamal, comDeclividade, titulo);
                return;
            }
            OperacoesMep.EmTransacao(principal.Document, titulo, () =>
            {
                switch (operacao)
                {
                    case OperacaoDeRamal.Aparar: FluxoApararRamal.Aplicar(principal, cliquePrincipal, ramal, cliqueRamal, comDeclividade); break;
                    case OperacaoDeRamal.Alinhar: FluxoAlinharRamal.Aplicar(principal, cliquePrincipal, ramal, cliqueRamal, comDeclividade); break;
                    default: throw new ArgumentOutOfRangeException(nameof(operacao));
                }
            });
        }

        private static string Titulo(OperacaoDeRamal operacao, bool comDeclividade)
        {
            string nome = operacao == OperacaoDeRamal.Te ? "Tê" :
                operacao == OperacaoDeRamal.Aparar ? "Aparar ramal" : "Alinhar ramal";
            return comDeclividade ? nome + " com declividade" : nome;
        }

        internal static (Pipe Tubo, XYZ Ponto) Pedir(UIDocument ui, string pedido, ElementId excluir, bool escolherLado)
        {
            var selecao = PedirPonto(ui, pedido, excluir);
            if (selecao.Ponto != null) return selecao;
            if (escolherLado)
                throw new InvalidOperationException("As pontas se sobrepõem nesta vista. Escolha o lado do tubo em um corte ou em 3D.");
            var eixo = ((LocationCurve)selecao.Tubo.Location).Curve;
            return (selecao.Tubo, eixo.Evaluate(0.5, true));
        }

        // Ponto nulo indica que a projeção da vista não permite distinguir os lados do tubo.
        internal static (Pipe Tubo, XYZ Ponto) PedirPonto(UIDocument ui, string pedido, ElementId excluir)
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
            return (tubo, a + d * Math.Max(0, Math.Min(1, t)));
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
