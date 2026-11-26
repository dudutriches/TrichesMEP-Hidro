using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Operações das Ferramentas MEP sobre o modelo. Rodam dentro da transação do comando, que reverte tudo na falha.</summary>
    internal static class OperacoesMep
    {
        /// <summary>Roda <paramref name="corpo"/> numa transação só: exceção ou falha do Revit revertem tudo.</summary>
        internal static void EmTransacao(Document d, string nome, Action corpo)
        {
            using (var tx = new Transaction(d, nome))
            {
                if (tx.Start() != TransactionStatus.Started) throw new InvalidOperationException("O Revit não abriu a transação.");
                var falhas = new MontadorRamal.ErrosMontagem();
                tx.SetFailureHandlingOptions(tx.GetFailureHandlingOptions().SetClearAfterRollback(true)
                    .SetFailuresPreprocessor(falhas).SetForcedModalHandling(true));
                corpo(); // uma exceção aqui sai sem Commit, e o Dispose reverte
                if (tx.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException(falhas.Mensagem ?? "O Revit reverteu a operação.");
            }
        }

        internal static void Mover(Document d, ICollection<ElementId> ids, Ponto vetorMm)
        {
            RecusarFixados(d, ids);
            ElementTransformUtils.MoveElements(d, ids, vetorMm.EmPes());
        }

        /// <summary>Os trechos e conexões novos pertencem à fase em que o usuário está modelando.</summary>
        internal static void AplicarFaseDaVista(Document d, Element novo)
        {
            ElementId fase = d.ActiveView?.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();
            if (fase == null || fase == ElementId.InvalidElementId || !novo.HasPhases() || novo.CreatedPhaseId == fase) return;
            if (!novo.ArePhasesModifiable() || !novo.IsPhaseCreatedValid(fase))
                throw new InvalidOperationException("Não foi possível criar o elemento na fase da vista ativa.");
            novo.CreatedPhaseId = fase;
        }

        /// <summary>Gira em torno do eixo que passa pelo pivô; positivo é anti-horário visto da ponta do eixo.</summary>
        internal static void Girar(Document d, ElementId id, Ponto pivoMm, Ponto eixo, double radianos) =>
            Girar(d, new[] { id }, pivoMm, eixo, radianos);

        /// <summary>Gira o conjunto de uma vez, como um corpo só.</summary>
        internal static void Girar(Document d, ICollection<ElementId> ids, Ponto pivoMm, Ponto eixo, double radianos)
        {
            RecusarFixados(d, ids);
            ElementTransformUtils.RotateElements(d, ids, Line.CreateUnbound(pivoMm.EmPes(), new XYZ(eixo.X, eixo.Y, eixo.Z)), radianos);
        }

        /// <summary>Mesmo DN liga direto; DN diferente insere a redução pela regra do tipo. Falta de tubo ou de regra vira
        /// recusa, para o comando avisar e reverter.</summary>
        internal static void Ligar(Document d, Connector a, Connector b)
        {
            if (Math.Abs(MontadorRamal.DnMm(a) - MontadorRamal.DnMm(b)) <= TracadoRamal.ToleranciaDeDnMm) { a.ConnectTo(b); return; }
            // O Revit exige que o primeiro conector da redução seja de um tubo.
            if (!(a.Owner is MEPCurve)) (a, b) = (b, a);
            if (!(a.Owner is MEPCurve)) throw new InvalidOperationException("Para inserir a redução, um dos elementos precisa ser um tubo.");
            try { d.Create.NewTransitionFitting(a, b); }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex) when (ex is Autodesk.Revit.Exceptions.InvalidOperationException
                || ex is Autodesk.Revit.Exceptions.ArgumentException)
            {
                throw new InvalidOperationException("O tipo do tubo não tem regra de redução para ligar esses diâmetros.");
            }
        }

        internal static void Desligar(Connector a, Connector b)
        {
            if (a.IsConnectedTo(b)) a.DisconnectFrom(b);
        }

        private static void RecusarFixados(Document d, IEnumerable<ElementId> ids)
        {
            if (ids.Any(id => d.GetElement(id)?.Pinned == true))
                throw new InvalidOperationException("O elemento está fixado. Desafixe e tente de novo.");
        }
    }
}
