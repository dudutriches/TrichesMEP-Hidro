using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class FluxoApararRamal
    {
        internal static void Aplicar(Pipe principal, XYZ cliquePrincipal, Pipe ramal, XYZ cliqueRamal, bool comDeclividade)
        {
            Document doc = principal.Document;
            Curve p = ((LocationCurve)principal.Location).Curve;
            Curve r = ((LocationCurve)ramal.Location).Curve;
            // Como no plugin de referência, o ramal não gira em planta: o cotovelo toma o ângulo que ele já tem.
            var plano = EncontroDeRamais.Calcular(p.GetEndPoint(0).EmMm(), p.GetEndPoint(1).EmMm(),
                r.GetEndPoint(0).EmMm(), r.GetEndPoint(1).EmMm(), cliquePrincipal.EmMm(), cliqueRamal.EmMm(),
                comDeclividade, exigirLadoPrincipal: true);
            XYZ encontro = plano.Encontro.EmPes();
            XYZ manterPrincipal = plano.PontaMantidaPrincipal.EmPes();
            XYZ manterRamal = plano.PontaMantidaRamal.EmPes();
            // O TrechoParaEncaixe também recusa; aqui a mensagem diz o que fazer, porque em planta o tubo vertical não tem outra parte para clicar.
            if (ConexoesDaPrevia.Ponta(principal, p.GetEndPoint(1 - plano.IndiceMantidoPrincipal)).IsConnected &&
                !ConexoesDaPrevia.Ponta(principal, p.GetEndPoint(plano.IndiceMantidoPrincipal)).IsConnected)
                throw new InvalidOperationException("A ponta do principal que receberia o cotovelo já está ligada. " +
                    "Se o ramal cruza o principal, clique na outra parte dele; com o principal vertical, em um corte ou em 3D.");
            var tronco = new TrechoParaEncaixe(principal, plano.IndiceMantidoPrincipal, manterPrincipal, encontro);
            var derivado = new TrechoParaEncaixe(ramal, plano.IndiceMantidoRamal, manterRamal, encontro, levarPontaLigada: true);

            tronco.Ajustar();
            derivado.Ajustar();
            doc.Regenerate();
            double angulo = (encontro - manterPrincipal).AngleTo(manterRamal - encontro) * 180 / Math.PI;
            FamilyInstance joelho;
            // Como no plugin de referência, a boca do ramal vem primeiro: em plano vertical, a ordem decide de que lado nascem a bolsa e a luva da família.
            try { joelho = doc.Create.NewElbowFitting(derivado.Boca, tronco.Boca); }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException ex)
            {
                // Sem girar o ramal, a parte clicada do principal pode pedir uma curva fechada, que o Revit não monta.
                throw new InvalidOperationException($"O Revit não montou um cotovelo de {angulo:0.#}° com estes tubos. " +
                    "Clique na outra parte do principal (se ele for vertical, em um corte ou em 3D), acerte o ângulo do ramal ou confira a regra de cotovelos do tipo de tubo.", ex);
            }
            if (!(joelho?.MEPModel is MechanicalFitting modelo) || modelo.PartType != PartType.Elbow)
                throw new InvalidOperationException("As preferências dos tubos não produziram um cotovelo no encontro.");
            doc.Regenerate();
            foreach (int id in ConexoesDaPrevia.ConferirLigacoes(joelho, new[] { principal, ramal }))
                OperacoesMep.AplicarFaseDaVista(doc, doc.GetElement(new ElementId(id)));
            doc.Regenerate();
            ConexoesDaPrevia.ConferirAnguloDoJoelho(joelho, angulo);
            tronco.Conferir();
            derivado.Conferir();
        }
    }
}
