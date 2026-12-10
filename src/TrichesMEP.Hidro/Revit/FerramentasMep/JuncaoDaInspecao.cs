using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    internal static class JuncaoDaInspecao
    {
        private const RoutingPreferenceRuleGroupType Grupo = RoutingPreferenceRuleGroupType.Junctions;

        internal static FamilyInstance Montar(Pipe coletor, Pipe inspecao, Pipe diagonal, XYZ centro, XYZ verticeJoelho)
        {
            var tubos = new[] { coletor, inspecao, diagonal };
            double tolerancia = TracadoRamal.ToleranciaDeLigacaoMm / Medida.MmPorPe;
            double toleranciaDn = TracadoRamal.ToleranciaDeDnMm / Medida.MmPorPe;
            if (Math.Abs(coletor.Diameter - inspecao.Diameter) > toleranciaDn || diagonal.Diameter > coletor.Diameter + toleranciaDn)
                throw new InvalidOperationException("A inspeção precisa manter o DN do coletor, que deve comportar a descarga da coluna.");
            var trechos = tubos.Select(tubo =>
            {
                var ponta = ConexoesDaPrevia.Ponta(tubo, centro);
                if (ponta == null || ponta.IsConnected || ponta.Origin.DistanceTo(centro) > tolerancia)
                    throw new InvalidOperationException("A junção precisa de três pontas livres no encontro dos eixos.");
                var linha = ((LocationCurve)tubo.Location).Curve;
                int ladoMantido = linha.GetEndPoint(0).DistanceTo(centro) < linha.GetEndPoint(1).DistanceTo(centro) ? 1 : 0;
                return new TrechoParaEncaixe(tubo, ladoMantido, linha.GetEndPoint(ladoMantido), centro);
            }).ToArray();

            void Conferir(FamilyInstance peca)
            {
                if (!(peca.MEPModel is MechanicalFitting junta) ||
                    (junta.PartType != PartType.Tee && junta.PartType != PartType.LateralTee && junta.PartType != PartType.Wye))
                    throw new InvalidOperationException("A regra do coletor não forneceu uma junção de três bocas.");
                var pecas = ConexoesDaPrevia.ConferirLigacoes(peca, tubos);
                foreach (int id in pecas.Where(id => id != peca.Id.IntegerValue))
                {
                    var conexao = coletor.Document.GetElement(new ElementId(id)) as FamilyInstance;
                    if (!(conexao?.MEPModel is MechanicalFitting reducao) || reducao.PartType != PartType.Transition)
                        throw new InvalidOperationException("O encaixe entre a junção e a coluna exige uma redução compatível.");
                }
                foreach (var trecho in trechos) trecho.Conferir(conferirSistema: false);
            }

            FamilyInstance MontarPelaRegraAtual() => MontadorRamal.PrincipalDividida.MontarEntreTrechos(
                coletor, inspecao, diagonal, centro, verticeJoelho, 45, PlanoInspecao.ToleranciaAngularGraus, Conferir);

            var doc = coletor.Document;
            var tipoId = coletor.GetTypeId();
            // Um rollback interno pode invalidar o gerenciador anterior, mesmo preservando o PipeType.
            RoutingPreferenceManager Preferencias() => ((PipeType)doc.GetElement(tipoId)).RoutingPreferenceManager;
            int quantidade = Preferencias().GetNumberOfRules(Grupo);
            try { return MontarPelaRegraAtual(); }
            catch (InvalidOperationException) when (quantidade > 1 && Preferencias().PreferredJunctionType != PreferredJunctionType.Tap)
            {
                // Um tê fixo de 90° pode preceder a junção de 45° para o mesmo DN. Testar as regras
                // seguintes na ordem do projeto, mantendo todos os critérios e os tipos dos três tubos.
                string ultimaRecusa = null;
                for (int i = 1; i < quantidade; i++)
                using (var regra = Preferencias().GetRule(Grupo, i))
                {
                    if (!(doc.GetElement(regra.MEPPartId) is FamilySymbol simbolo) || !AceitaDiametro(regra, coletor.Diameter))
                        continue;
                    var familiaId = simbolo.Family.Id;
                    string familia = simbolo.FamilyName;
                    using (var tentativa = new SubTransaction(doc))
                    {
                        if (tentativa.Start() != TransactionStatus.Started)
                            throw new InvalidOperationException("O Revit não iniciou o ensaio da regra de junção.");
                        try
                        {
                            Preferencias().AddRule(Grupo, regra, 0);
                            var peca = MontarPelaRegraAtual();
                            if (peca.Symbol.Family.Id != familiaId)
                                throw new InvalidOperationException("O Revit não usou a família indicada pela regra.");
                            // Só a cópia no índice zero é removida. Em qualquer falha, a subtransação
                            // reverte a prioridade e todos os encaixes feitos durante esta tentativa.
                            Preferencias().RemoveRule(Grupo, 0);
                            doc.Regenerate();
                            Conferir(peca);
                            if (tentativa.Commit() != TransactionStatus.Committed)
                                throw new InvalidOperationException("O Revit não confirmou a montagem com a regra de junção.");
                            return peca;
                        }
                        catch (InvalidOperationException ex) when (tentativa.GetStatus() == TransactionStatus.Started)
                        {
                            if (tentativa.RollBack() != TransactionStatus.RolledBack) throw;
                            ultimaRecusa = familia + ": " + ex.Message;
                        }
                    }
                }
                if (ultimaRecusa != null) throw new InvalidOperationException("As regras de junção do coletor não montaram a inspeção. " + ultimaRecusa);
                throw;
            }
        }

        private static bool AceitaDiametro(RoutingPreferenceRule regra, double dn)
        {
            for (int i = 0; i < regra.NumberOfCriteria; i++)
            using (var criterio = regra.GetCriterion(i))
                if (!(criterio is PrimarySizeCriterion faixa) || dn < faixa.MinimumSize - 1e-8 || dn > faixa.MaximumSize + 1e-8)
                    return false;
            return true;
        }
    }
}
