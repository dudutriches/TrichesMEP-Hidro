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
        internal static void Aplicar(Pipe principal, XYZ cliquePrincipal, Pipe ramal, XYZ cliqueRamal, bool comDeclividade, string titulo)
        {
            if (principal.Id == ramal.Id)
                throw new InvalidOperationException("Escolha dois tubos diferentes para o tê.");
            if (principal.Pinned || ramal.Pinned || principal.GroupId != ElementId.InvalidElementId || ramal.GroupId != ElementId.InvalidElementId)
                throw new InvalidOperationException("O tê precisa de tubos editáveis. Confira se estão fixados ou em um grupo.");
            if (!((principal.Location as LocationCurve)?.Curve is Line eixo) || !((ramal.Location as LocationCurve)?.Curve is Line lateral))
                throw new InvalidOperationException("Escolha dois trechos retos de tubulação.");
            if (principal.ReferenceLevel == null || LeituraDeTubo.Sistema(principal) == null)
                throw new InvalidOperationException("A tubulação principal precisa ter nível e tipo de sistema definidos.");

            var doc = principal.Document;
            var p0 = eixo.GetEndPoint(0).EmMm();
            var p1 = eixo.GetEndPoint(1).EmMm();
            var r0 = lateral.GetEndPoint(0).EmMm();
            var r1 = lateral.GetEndPoint(1).EmMm();
            double medido = EncontroDeRamais.AnguloAgudo(p0, p1, r0, r1);
            double tolerancia = ToleranciaMep.Graus(doc);
            double alvo = AnguloDeJuncao(principal, ramal, medido, tolerancia);
            // Como no plugin de referência, o ramal é endireitado até o ângulo da peça mesmo dentro da tolerância.
            // Com tomada no corpo dele, o giro a tiraria do lugar: dentro da tolerância, o ramal fica como está.
            bool temTomada = ramal.ConnectorManager.Connectors.Cast<Connector>().Any(c => c.ConnectorType == ConnectorType.Curve);
            var plano = EncontroDeRamais.Calcular(p0, p1, r0, r1, cliquePrincipal.EmMm(), cliqueRamal.EmMm(),
                comDeclividade, alvo, temTomada ? tolerancia : 0);
            XYZ centro = plano.Encontro.EmPes(), mantida = plano.PontaMantidaRamal.EmPes();

            // Capturar as ligações dos dois tubos antes da primeira alteração. A divisão verifica as
            // duas metades após inserir a peça. O recorte verifica novamente o lado escolhido do ramal.
            var divisao = new MontadorRamal.PrincipalDividida(principal, centro, mantida, alvo, tolerancia);
            var documentos = new DocumentacaoDasTomadas(doc, divisao.Tomadas);
            ElementId principalId = principal.Id, redeOriginal = principal.MEPSystem?.Id;
            ElementId ramalId = ramal.Id;
            bool mesmoSistema = LeituraDeTubo.Sistema(ramal)?.Id == LeituraDeTubo.Sistema(principal).Id;
            if (TentarMontagem(false) || TentarMontagem(true)) return;
            throw new InvalidOperationException("O Revit substituiria uma tomada ou alteraria sua documentação. O Tê foi desfeito.");

            bool TentarMontagem(bool manterHospedeiro)
            {
                using (var grupo = new TransactionGroup(doc, titulo))
                {
                    if (grupo.Start() != TransactionStatus.Started)
                        throw new InvalidOperationException("O Revit não iniciou a montagem do Tê.");
                    // Após reverter uma tentativa, o Revit pode invalidar referências da API.
                    var lateralAtual = (Pipe)doc.GetElement(ramalId);
                    var trecho = new TrechoParaEncaixe(lateralAtual, plano.IndiceMantidoRamal, mantida, centro,
                        levarPontaLigada: true, giroMaximoGraus: tolerancia);
                    try
                    {
                        OperacoesMep.EmTransacao(doc, titulo, () =>
                        {
                            trecho.Ajustar();
                            doc.Regenerate();
                            divisao.Ligar(lateralAtual, manterHospedeiro);
                            foreach (var id in divisao.Pecas)
                                OperacoesMep.AplicarFaseDaVista(doc, doc.GetElement(id));
                        });
                    }
                    catch (MontadorRamal.TomadaPerdidaNoCorte) when (!manterHospedeiro)
                    {
                        return ReverterTentativa(grupo);
                    }
                    if (!documentos.Preservada(doc)) return ReverterTentativa(grupo);
                    if (redeOriginal != null)
                        PreservarRede(doc, principalId, redeOriginal, mesmoSistema, divisao, documentos, titulo);
                    divisao.Conferir(trecho.Boca);
                    trecho.Conferir();
                    if (grupo.Assimilate() != TransactionStatus.Committed)
                        throw new InvalidOperationException("O Revit não confirmou a montagem do Tê.");
                    return true;
                }
            }
        }

        private static bool ReverterTentativa(TransactionGroup grupo)
        {
            if (grupo.RollBack() != TransactionStatus.RolledBack)
                throw new InvalidOperationException("O Revit não reverteu a montagem do Tê.");
            return false;
        }

        internal static void PreservarRede(Document doc, ElementId principalId, ElementId redeOriginal, bool mesmoSistema,
            MontadorRamal.PrincipalDividida divisao, DocumentacaoDasTomadas documentos, string titulo)
        {
            const string falha = "O Revit não manteve as duas metades na rede original da principal. O Tê foi desfeito.";
            // Mesmo tipo de sistema: o Revit funde as redes e o id que fica pode ser o do ramal (sonda de 16/12); vale a rede da metade mantida.
            var rede = mesmoSistema ? ((Pipe)doc.GetElement(principalId)).MEPSystem?.Id ?? redeOriginal : redeOriginal;
            if (((Pipe)doc.GetElement(principalId)).MEPSystem?.Id != rede)
                throw new InvalidOperationException(falha);
            if (divisao.NovaMetade.MEPSystem?.Id == rede) return;

            // A cópia que mantém a tomada hospedada pode receber uma rede independente no commit.
            // Religamos as mesmas duas bocas após o Revit processar a desconexão. O grupo mantém um único Desfazer.
            var juncao = divisao.Juncao;
            var ponta = ConectoresRevit.Pontas(divisao.NovaMetade).Single(c =>
                c.AllRefs.Cast<Connector>().Any(r => r.Owner.Id == juncao.Id && c.IsConnectedTo(r)));
            var boca = ConectoresRevit.Pontas(juncao).Single(c => c.IsConnectedTo(ponta));
            int idPonta = ponta.Id, idBoca = boca.Id;
            OperacoesMep.EmTransacao(doc, titulo, () => ponta.DisconnectFrom(boca));
            OperacoesMep.EmTransacao(doc, titulo, () =>
            {
                var atual = ConectoresRevit.DoRevit(divisao.NovaMetade, idPonta);
                var entrada = ConectoresRevit.DoRevit(divisao.Juncao, idBoca);
                if (atual.IsConnected || entrada.IsConnected || !atual.Origin.IsAlmostEqualTo(entrada.Origin))
                    throw new InvalidOperationException(falha);
                entrada.ConnectTo(atual);
            });
            if (divisao.NovaMetade.MEPSystem?.Id != rede || ((Pipe)doc.GetElement(principalId)).MEPSystem?.Id != rede)
                throw new InvalidOperationException(falha);
            if (!documentos.Preservada(doc))
                throw new InvalidOperationException("A religação alterou a documentação da tomada. O Tê foi desfeito.");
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
            if ((!especificos || ajustes.GetSpecificFittingAngleStatus(22.5)) && Math.Abs(medido - 22.5) <= tolerancia &&
                MontagemLateralMedida.Exemplares(principal, dn).Any(f =>
                    CatalogoJuncaoPrevia.NoReferencial(f, dn, dnRamal, 22.5) != null))
                candidatos.Add(22.5);
            if (candidatos.Count == 0)
                throw new InvalidOperationException("As configurações de tubulação não oferecem um ângulo de tê ou junção para estes tubos.");
            return candidatos.OrderBy(a => Math.Abs(a - medido)).First();
        }
    }
}
