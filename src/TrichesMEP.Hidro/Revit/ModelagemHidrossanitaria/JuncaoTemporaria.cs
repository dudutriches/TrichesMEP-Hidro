using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class TentativaJuncao
    {
        internal int Regra = -1;
        internal bool Inverter, Reduzir, UsarExemplar;
    }

    internal static class JuncaoTemporaria
    {
        private const RoutingPreferenceRuleGroupType Grupo = RoutingPreferenceRuleGroupType.Junctions;

        internal static IEnumerable<TentativaJuncao> Tentativas(Document doc, NoConexaoSanitaria no, Pipe[] tubos)
        {
            bool inverter = tubos[1].Diameter > tubos[0].Diameter;
            bool diferente = tubos.Any(t => Math.Abs(t.Diameter-tubos[0].Diameter)*Medida.MmPorPe > 0.5);
            var tipo = (PipeType)doc.GetElement(tubos[inverter ? 1 : 0].GetTypeId());
            var rp = tipo.RoutingPreferenceManager;
            // A porta marcada já traz a Direcao no plano do tronco (q_tronco·cos 45°): o exemplar a segue e o tubo aparado fica
            // a 2%. O NewTeeFitting gira a peça pelo eixo do tubo (abaixo de 2% com o crédito) e ConferirDeclividade o recusaria.
            bool pelaPeca = no.Portas.Any(p => p.EntradaLateralPelaPeca);
            if (pelaPeca) yield return new TentativaJuncao { UsarExemplar=true };
            var regras = new List<int> { -1 };
            // O primeiro ensaio usa a configuração intacta. Nos demais só são elegíveis famílias
            // já listadas como junções deste PipeType e com função de tê/junção simples.
            for (int i=1; i<rp.GetNumberOfRules(Grupo); i++)
                using (var regra=rp.GetRule(Grupo,i))
                {
                    var simbolo=doc.GetElement(regra.MEPPartId) as FamilySymbol;
                    if (simbolo == null) continue;
                    string nome=(simbolo.FamilyName+" "+simbolo.Name).ToLowerInvariant();
                    if (nome.Contains("dupl") || nome.Contains("inspe") || nome.Contains("invert") || nome.Contains("double")) continue;
                    bool juncao=nome.Contains("jun") || nome.Contains("wye");
                    bool te=nome.Contains("tê") || nome.Contains("_te") || nome.Contains("tee");
                    if (no.Tipo == TipoConexaoSanitaria.Juncao ? juncao : te) regras.Add(i);
                }
            foreach (int r in regras)
            {
                yield return new TentativaJuncao { Regra=r, Inverter=inverter };
                yield return new TentativaJuncao { Regra=r, Inverter=!inverter };
                if (r==-1 && !pelaPeca) yield return new TentativaJuncao { UsarExemplar=true };
                if (r==-1 && diferente) yield return new TentativaJuncao { UsarExemplar=true, Reduzir=true };
                if (diferente)
                {
                    yield return new TentativaJuncao { Regra=r, Inverter=inverter, Reduzir=true };
                    yield return new TentativaJuncao { Regra=r, Inverter=!inverter, Reduzir=true };
                }
            }
        }

        internal static FamilyInstance Criar(Document doc, Pipe[] tubos, NoConexaoSanitaria no, TentativaJuncao tentativa)
        {
            if (tentativa.UsarExemplar) return ExemplarDeJuncao.Montar(doc,tubos,no,tentativa.Reduzir);
            XYZ ponto=no.PontoMm.EmPes();
            var tipos=tubos.Select(t => t.GetTypeId()).ToArray();
            int maiorTronco=tubos[1].Diameter > tubos[0].Diameter ? 1 : 0;
            if (tentativa.Regra >= 0)
            {
                var tipo=(PipeType)doc.GetElement(tipos[maiorTronco]);
                var copia=(PipeType)tipo.Duplicate("One Click - ensaio "+Guid.NewGuid().ToString("N"));
                using (var regra=tipo.RoutingPreferenceManager.GetRule(Grupo,tentativa.Regra))
                    copia.RoutingPreferenceManager.AddRule(Grupo,regra,0);
                for (int i=0; i<tubos.Length; i++)
                    if (tipos[i] == tipo.Id) tubos[i].ChangeTypeId(copia.Id);
                doc.Regenerate();
            }
            double dn=tubos.Max(t => t.Diameter);
            var trabalho=(Pipe[])tubos.Clone();
            if (tentativa.Reduzir)
                for (int i=0;i<tubos.Length;i++)
                {
                    if (Math.Abs(tubos[i].Diameter-dn)*Medida.MmPorPe<0.5) continue;
                    var eixo=((LocationCurve)tubos[i].Location).Curve;
                    trabalho[i]=Pipe.Create(doc,LeituraDeTubo.Sistema(tubos[i]).Id,tubos[i].GetTypeId(),
                        tubos[i].ReferenceLevel.Id,eixo.GetEndPoint(0),eixo.GetEndPoint(1));
                    trabalho[i].get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(dn);
                }
            if (tentativa.Reduzir) doc.Regenerate();
            var portas=trabalho.Select(t => ConexoesDaPrevia.Ponta(t,ponto)).ToArray();
            int a=tentativa.Inverter ? 1 : 0;
            var junta=doc.Create.NewTeeFitting(portas[a],portas[1-a],portas[2]);
            // Sem tubos de ensaio maiores, o chamador regenera a junta antes de conferir as bocas.
            if (tentativa.Reduzir) doc.Regenerate();
            for (int i=0;i<tubos.Length;i++)
            {
                if (trabalho[i].Id==tubos[i].Id) continue;
                var sonda=ConexoesDaPrevia.Ponta(trabalho[i],ponto);
                var boca=sonda.AllRefs.Cast<Connector>().Single(c=>c.ConnectorType==ConnectorType.End &&
                    c.Owner is FamilyInstance && sonda.IsConnectedTo(c));
                var idDono=boca.Owner.Id;
                int idPorta=boca.Id;
                sonda.DisconnectFrom(boca);
                doc.Delete(trabalho[i].Id);
                doc.Regenerate();
                boca=((FamilyInstance)doc.GetElement(idDono)).MEPModel.ConnectorManager.Lookup(idPorta);
                var linha=((LocationCurve)tubos[i].Location).Curve;
                var inicio=linha.GetEndPoint(0); var fim=linha.GetEndPoint(1);
                bool noInicio=inicio.DistanceTo(ponto)<fim.DistanceTo(ponto);
                var fixo=noInicio ? fim : inicio;
                if (fixo.DistanceTo(boca.Origin)<doc.Application.ShortCurveTolerance)
                    throw new InvalidOperationException("O ramo não tem comprimento para acomodar a redução.");
                ((LocationCurve)tubos[i].Location).Curve=noInicio ? Line.CreateBound(boca.Origin,fixo) : Line.CreateBound(fixo,boca.Origin);
                doc.Regenerate();
                var redutor=doc.Create.NewTransitionFitting(ConexoesDaPrevia.Ponta(tubos[i],boca.Origin),boca);
                if (redutor==null) throw new InvalidOperationException("Falta uma redução real para a boca da junção.");
                doc.Regenerate();
            }
            if (tentativa.Regra>=0)
            {
                for (int i=0;i<tubos.Length;i++)
                    if (tubos[i].GetTypeId()!=tipos[i]) tubos[i].ChangeTypeId(tipos[i]);
                doc.Regenerate();
            }
            return junta;
        }
    }
}
