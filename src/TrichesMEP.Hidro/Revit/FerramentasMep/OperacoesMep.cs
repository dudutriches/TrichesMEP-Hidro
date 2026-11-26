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
        internal static void Mover(Document d, ICollection<ElementId> ids, Ponto vetorMm)
        {
            RecusarFixados(d, ids);
            ElementTransformUtils.MoveElements(d, ids, vetorMm.EmPes());
        }

        /// <summary>Gira em torno do eixo que passa pelo pivô; positivo é anti-horário visto da ponta do eixo.</summary>
        internal static void Girar(Document d, ElementId id, Ponto pivoMm, Ponto eixo, double radianos)
        {
            RecusarFixados(d, new[] { id });
            ElementTransformUtils.RotateElement(d, id, Line.CreateUnbound(pivoMm.EmPes(), new XYZ(eixo.X, eixo.Y, eixo.Z)), radianos);
        }

        /// <summary>Mesmo DN liga direto; DN diferente insere a redução pela regra do tipo (o Revit lança sem regra).</summary>
        internal static void Ligar(Document d, Connector a, Connector b)
        {
            if (Math.Abs(MontadorRamal.DnMm(a) - MontadorRamal.DnMm(b)) <= TracadoRamal.ToleranciaDeDnMm) a.ConnectTo(b);
            else d.Create.NewTransitionFitting(a, b);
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
