using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class CurvaNaBocaDoColetor
    {
        internal static double? MedirRecuo(Pipe receptor)
        {
            var doc = receptor.Document;
            var tipo = (PipeType)doc.GetElement(receptor.GetTypeId());
            using (var condicoes = new RoutingConditions(RoutingPreferenceErrorLevel.None))
            using (var dn = new RoutingCondition(receptor.Diameter))
            {
                condicoes.AppendCondition(dn);
                ElementId id;
                try { id = tipo.RoutingPreferenceManager.GetMEPPartId(RoutingPreferenceRuleGroupType.Elbows,condicoes); }
                catch (Autodesk.Revit.Exceptions.ApplicationException) { return null; }
                if (id == null || !(doc.GetElement(id) is FamilySymbol)) return null;
                using (var filtro = new FamilyInstanceFilter(doc,id))
                using (var coletor = new FilteredElementCollector(doc))
                {
                    foreach (var f in coletor.OfCategory(BuiltInCategory.OST_PipeFitting).WherePasses(filtro).OfType<FamilyInstance>())
                    {
                        if (!(f.MEPModel is MechanicalFitting mf) || mf.PartType != PartType.Elbow) continue;
                        var p = ConexoesDaPrevia.PortasFisicas(f).ToArray();
                        if (p.Length != 2 || p.Any(b => !DestinosDeDescarga.PortaRedonda(b) ||
                            Math.Abs(b.Radius*2-receptor.Diameter)*Medida.MmPorPe > 0.5)) continue;
                        var u = p[0].CoordinateSystem.BasisZ.Normalize();
                        var v = p[1].CoordinateSystem.BasisZ.Normalize();
                        if (Math.Abs(u.AngleTo(v)*180/Math.PI-135) > 0.5) continue;
                        var n = u.CrossProduct(v);
                        double distancia = (p[1].Origin-p[0].Origin).CrossProduct(v).DotProduct(n)/n.DotProduct(n);
                        var centro = p[0].Origin+u*distancia;
                        var segunda = p[1].Origin-centro;
                        if (distancia >= 0 || segunda.DotProduct(v) <= 0 || segunda.CrossProduct(v).GetLength()*Medida.MmPorPe > .5) continue;
                        // Uma dimensão única só representa um joelho com recuos iguais em ambas as bocas.
                        if (Math.Abs(segunda.GetLength()+distancia)*Medida.MmPorPe <= .5) return -distancia*Medida.MmPorPe;
                    }
                }
            }
            return null;
        }

        internal static Dictionary<NoConexaoSanitaria,(DestinoSanitario Destino,int Fim,int Montante,Pipe Receptor)> Candidatas(
            Document doc, IReadOnlyList<DestinoSanitario> destinos, TopologiaConexoesSanitarias topologia)
        {
            var terminais = new Dictionary<NoConexaoSanitaria,(DestinoSanitario Destino,int Fim,int Montante,Pipe Receptor)>();
            foreach (var d in destinos.Where(d => d.RecuoCurva45Mm.HasValue))
            {
                if (!(doc.GetElement(new ElementId(d.ElementoId)) is Pipe receptor) || DerivacaoNaPrumada.Consultar(d,out _)) continue;
                foreach (var no in topologia.Nos.Where(n => n.Tipo == TipoConexaoSanitaria.Joelho && Math.Abs(n.AnguloGraus-45)<1))
                {
                    foreach (var p in no.Portas.Where(p => p.NoInicio))
                    {
                        var t = topologia.Segmentos[p.IndiceSegmento].Trecho;
                        if (t.Tipo != d.Rede || t.FimMm.EmPes().DistanceTo(d.PontoMm.EmPes())*Medida.MmPorPe>.5) continue;
                        var eixo = t.FimMm.EmPes()-t.InicioMm.EmPes();
                        if (Math.Abs(eixo.GetLength()*Medida.MmPorPe-d.RecuoCurva45Mm.Value)>.5) continue;
                        int montante = no.Portas.Single(o => o.IndiceSegmento!=p.IndiceSegmento).IndiceSegmento;
                        terminais[no] = (d,p.IndiceSegmento,montante,receptor);
                    }
                }
            }
            return terminais;
        }

        internal static FamilyInstance Ligar(Document doc, Pipe montante, Pipe receptor, DestinoSanitario destino, XYZ vertice)
        {
            const double tolerancia = 0.5/Medida.MmPorPe;
            var alvo = receptor.ConnectorManager.Lookup(destino.ConectorId);
            var sistema = LeituraDeTubo.Sistema(receptor);
            var normal = destino.DirecaoExterna;
            if (alvo == null || !DestinosDeDescarga.PortaRedonda(alvo) || sistema == null ||
                TiposDeTuboDaPrevia.RedeDoSistema(sistema.SystemClassification,sistema.Name)!=destino.Rede ||
                Math.Abs(Unidades.DnMm(alvo)-destino.DnMm)>.5 ||
                alvo.CoordinateSystem.BasisZ.AngleTo(new XYZ(normal.X,normal.Y,normal.Z))>.001)
                throw new InvalidOperationException("A boca escolhida mudou desde o planejamento.");
            var entrada = ConexoesDaPrevia.Ponta(montante,vertice);
            var demais = LeituraDeTubo.Pontas(receptor).Single(p => p.Id != alvo.Id);
            var pontoFixo = demais.Origin;
            int idFixo = demais.Id;
            var externos = demais.AllRefs.Cast<Connector>().Where(c => c.Owner.Id != receptor.Id && c.ConnectorType == ConnectorType.End &&
                demais.IsConnectedTo(c)).Select(c => (c.Owner.Id,c.Id)).ToArray();
            var origem = destino.PontoMm.EmPes();
            var eixo = alvo.CoordinateSystem.BasisZ;
            if (alvo.IsConnected || entrada.IsConnected || alvo.Origin.DistanceTo(origem)>tolerancia ||
                Math.Abs(Unidades.DnMm(alvo)-Unidades.DnMm(entrada))>.5 ||
                sistema.Id != LeituraDeTubo.Sistema(montante)?.Id)
                throw new InvalidOperationException("As bocas do joelho terminal não estão disponíveis para o encaixe.");
            var curva = doc.Create.NewElbowFitting(entrada,alvo);
            doc.Regenerate();
            if (curva == null || !(curva.MEPModel is MechanicalFitting mf) || mf.PartType != PartType.Elbow)
                throw new InvalidOperationException("O Revit não gerou o joelho na boca escolhida.");
            alvo = receptor.ConnectorManager.Lookup(destino.ConectorId);
            var fixo = receptor.ConnectorManager.Lookup(idFixo);
            var novasLigacoes = fixo.AllRefs.Cast<Connector>().Where(c => c.Owner.Id!=receptor.Id && c.ConnectorType==ConnectorType.End &&
                fixo.IsConnectedTo(c) && c.IsConnectedTo(fixo)).ToArray();
            var antes = (origem-pontoFixo)*Medida.MmPorPe;
            var depois = (alvo.Origin-fixo.Origin)*Medida.MmPorPe;
            double projecao = Math.Sqrt(antes.X*antes.X+antes.Y*antes.Y);
            double projecaoFinal = Math.Sqrt(depois.X*depois.X+depois.Y*depois.Y);
            if (alvo.Origin.DistanceTo(origem)>tolerancia || fixo.Origin.DistanceTo(pontoFixo)>tolerancia ||
                alvo.CoordinateSystem.BasisZ.AngleTo(eixo)>.001 || (projecao>.001 && depois.Z+.001 < antes.Z/projecao*projecaoFinal) ||
                novasLigacoes.Length!=externos.Length || externos.Any(par => !novasLigacoes.Any(c => c.Owner.Id==par.Item1 && c.Id==par.Item2)))
                throw new InvalidOperationException("O joelho deslocaria a boca ou alteraria o tubo receptor: " +
                    $"boca {alvo.Origin.DistanceTo(origem)*Medida.MmPorPe:0.###} mm, outra ponta {fixo.Origin.DistanceTo(pontoFixo)*Medida.MmPorPe:0.###} mm, " +
                    $"eixo {alvo.CoordinateSystem.BasisZ.AngleTo(eixo)*180/Math.PI:0.###}°, queda de {antes.Z:0.####} para {depois.Z:0.####} mm, " +
                    $"ligações {novasLigacoes.Length} de {externos.Length}.");
            var bocas = ConexoesDaPrevia.PortasFisicas(curva).ToArray();
            entrada = ConexoesDaPrevia.Ponta(montante,vertice);
            bool Ligada(Connector p,Connector q) => p.IsConnectedTo(q) && q.IsConnectedTo(p) &&
                p.Origin.DistanceTo(q.Origin)<=tolerancia && p.CoordinateSystem.BasisZ.AngleTo(-q.CoordinateSystem.BasisZ)<Math.PI/90 &&
                Math.Abs(Unidades.DnMm(p)-Unidades.DnMm(q))<=.5;
            if (bocas.Length!=2 || !bocas.Any(p => Ligada(p,alvo)) || !bocas.Any(p => Ligada(p,entrada)))
                throw new InvalidOperationException("As duas bocas do joelho precisam estar ligadas aos tubos.");
            double angulo = 180-bocas[0].CoordinateSystem.BasisZ.AngleTo(bocas[1].CoordinateSystem.BasisZ)*180/Math.PI;
            if (Math.Abs(angulo-45)>1) throw new InvalidOperationException($"O joelho terminal montado tem {angulo:0.##}°.");
            return curva;
        }
    }
}
