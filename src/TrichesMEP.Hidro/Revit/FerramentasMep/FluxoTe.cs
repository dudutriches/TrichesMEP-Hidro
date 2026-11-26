using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class FluxoTe
    {
        internal static void Aplicar(Pipe principal, XYZ cliquePrincipal, Pipe ramal, XYZ cliqueRamal, bool comDeclividade)
        {
            if (principal.Id == ramal.Id)
                throw new InvalidOperationException("Escolha dois tubos diferentes para o tê.");
            if (principal.Pinned || ramal.Pinned || principal.GroupId != ElementId.InvalidElementId || ramal.GroupId != ElementId.InvalidElementId)
                throw new InvalidOperationException("O tê precisa de tubos editáveis. Confira se estão fixados ou em um grupo.");
            if (!((principal.Location as LocationCurve)?.Curve is Line eixo) || !((ramal.Location as LocationCurve)?.Curve is Line lateral))
                throw new InvalidOperationException("Escolha dois trechos retos de tubulação.");
            if (principal.ReferenceLevel == null || MontadorRamal.Sistema(principal) == null)
                throw new InvalidOperationException("A tubulação principal precisa ter nível e tipo de sistema definidos.");

            var doc = principal.Document;
            var p0 = eixo.GetEndPoint(0).EmMm();
            var p1 = eixo.GetEndPoint(1).EmMm();
            var r0 = lateral.GetEndPoint(0).EmMm();
            var r1 = lateral.GetEndPoint(1).EmMm();
            double medido = EncontroDeRamais.AnguloAgudo(p0, p1, r0, r1);
            double tolerancia = ToleranciaMep.Graus(doc);
            double alvo = AnguloDeJuncao(principal, ramal, medido, tolerancia);
            var plano = EncontroDeRamais.Calcular(p0, p1, r0, r1, cliquePrincipal.EmMm(), cliqueRamal.EmMm(),
                comDeclividade, alvo, tolerancia);
            XYZ centro = plano.Encontro.EmPes(), mantida = plano.PontaMantidaRamal.EmPes();

            // Capturar as ligações dos dois tubos antes da primeira alteração. A divisão verifica as
            // duas metades após inserir a peça. O recorte verifica novamente o lado escolhido do ramal.
            var divisao = new MontadorRamal.PrincipalDividida(principal, centro, mantida, alvo, tolerancia);
            var trecho = new TrechoParaEncaixe(ramal, plano.IndiceMantidoRamal, mantida, centro);
            trecho.Ajustar();
            doc.Regenerate();
            divisao.Ligar(ramal);
            foreach (var id in divisao.Pecas)
                OperacoesMep.AplicarFaseDaVista(doc, doc.GetElement(id));
            doc.Regenerate();
            divisao.Conferir(trecho.Boca);
            trecho.Conferir();
        }

        private static double AnguloDeJuncao(Pipe principal, Pipe ramal, double medido, double tolerancia)
        {
            var doc = principal.Document;
            var ajustes = PipeSettings.GetPipeSettings(doc);
            bool especificos = ajustes.FittingAngleUsage == FittingAngleUsage.UseSpecificAngles;
            var candidatos = new List<double>();
            foreach (double a in new[] { 90.0, 45.0 })
                if (!especificos || ajustes.GetSpecificFittingAngleStatus(a)) candidatos.Add(a);
            // Um ângulo permitido na tubulação também pode ser exclusivo de cotovelos. Só
            // aceitar a junção de 22,5° se as três bocas de uma peça da regra comprovarem o DN e o ângulo.
            double dn = principal.Diameter * Medida.MmPorPe, dnRamal = ramal.Diameter * Medida.MmPorPe;
            if (especificos && ajustes.GetSpecificFittingAngleStatus(22.5) && Math.Abs(medido - 22.5) <= tolerancia &&
                MontagemLateralMedida.Exemplares(principal, dn).Any(f =>
                    CatalogoJuncaoPrevia.NoReferencial(f, dn, dnRamal, 22.5) != null))
                candidatos.Add(22.5);
            if (candidatos.Count == 0)
                throw new InvalidOperationException("As configurações de tubulação não oferecem um ângulo de tê ou junção para estes tubos.");
            return candidatos.OrderBy(a => Math.Abs(a - medido)).First();
        }
    }
}
