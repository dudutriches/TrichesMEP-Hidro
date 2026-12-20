using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class InflexaoDaVentilacao
    {
        internal static void ConferirCorpos(Document doc,Pipe diagonal,SegmentoConexaoSanitaria segmento,IEnumerable<int> tomada)
        {
            var topo=ConexoesDaPrevia.Ponta(diagonal,new EixoTuboDaPrevia(segmento,diagonal).Fim);
            var curva=topo.AllRefs.Cast<Connector>().Where(c=>c.ConnectorType==ConnectorType.End && topo.IsConnectedTo(c) && c.IsConnectedTo(topo))
                .Select(c=>c.Owner).OfType<FamilyInstance>().SingleOrDefault();
            if(curva==null) throw new InvalidOperationException("A inflexão de ventilação não possui joelho fisicamente ligado.");
            ConferirConjuntos(doc,tomada.Concat(new[]{curva.Id.IntegerValue}));
        }

        internal static void ConferirConjuntos(Document doc,IEnumerable<int> ids)
        {
            var conjunto=ids.Distinct().Select(i=>(FamilyInstance)doc.GetElement(new ElementId(i))).ToArray();
            for(int i=1;i<conjunto.Length;i++) ReducaoExcentricaDaCaixa.ConferirCorpos(conjunto[i],conjunto.Take(i));
        }

        internal static bool Ajustar(Document doc,TopologiaConexoesSanitarias topologia,Pipe[] tubos,
            PortaConexaoSanitaria ar,NoConexaoSanitaria curva,IEnumerable<Pipe> adjacentes)
        {
            var seguinte=curva.Portas.Single(p=>p.IndiceSegmento!=ar.IndiceSegmento);
            if (!ar.NoInicio || !seguinte.NoInicio || curva.AnguloGraus<=1 || curva.AnguloGraus>=89) return false;
            var s1=topologia.Segmentos[ar.IndiceSegmento]; var s2=topologia.Segmentos[seguinte.IndiceSegmento];
            if (s2.Trecho.Tipo!=TipoTrechoSanitario.Ventilacao) return false;
            var diagonal=tubos[ar.IndiceSegmento]; var vertical=tubos[seguinte.IndiceSegmento];
            EixoTuboDaPrevia Diagonal() => new EixoTuboDaPrevia(s1,diagonal);
            EixoTuboDaPrevia Vertical() => new EixoTuboDaPrevia(s2,vertical);
            var baixo=Diagonal().Inicio; var encontro=Vertical().Inicio; var teto=Vertical().Fim;
            if ((teto-encontro).Normalize().DotProduct(XYZ.BasisZ)<.99999 ||
                ConexoesDaPrevia.Ponta(diagonal,Diagonal().Fim).IsConnected || ConexoesDaPrevia.Ponta(vertical,encontro).IsConnected) return false;
            var origem=ConexoesDaPrevia.Ponta(diagonal,baixo);
            var bolsa=origem.AllRefs.Cast<Connector>().SingleOrDefault(c=>c.Owner is FamilyInstance && c.ConnectorType==ConnectorType.End && origem.IsConnectedTo(c));
            if (bolsa==null) return false;
            int porta=bolsa.Id; var familia=bolsa.Owner.Id;
            double h=Math.Sqrt(Math.Pow(encontro.X-baixo.X,2)+Math.Pow(encontro.Y-baixo.Y,2));
            var vertice=new XYZ(encontro.X,encontro.Y,baixo.Z+h/Math.Tan(curva.AnguloGraus*Math.PI/180));
            if (h<doc.Application.ShortCurveTolerance || teto.Z-vertice.Z<=doc.Application.ShortCurveTolerance) return false;
            var fixos=adjacentes.Where(p=>p.Id!=diagonal.Id).ToDictionary(p=>p,p=>LeituraDeTubo.Pontas(p).ToDictionary(c=>c.Id,c=>c.Origin));
            ((LocationCurve)diagonal.Location).Curve=Line.CreateBound(baixo,vertice);
            ((LocationCurve)vertical.Location).Curve=Line.CreateBound(vertice,teto);
            doc.Regenerate();
            origem=ConexoesDaPrevia.Ponta(diagonal,baixo);
            bolsa=((FamilyInstance)doc.GetElement(familia)).MEPModel.ConnectorManager.Lookup(porta);
            const double tolerancia=.01/Medida.MmPorPe;
            if (bolsa==null || !origem.IsConnectedTo(bolsa) || !bolsa.IsConnectedTo(origem))
                throw new InvalidOperationException("A correção da inflexão abriu a ligação com a tomada de ventilação.");
            double articulacao=origem.CoordinateSystem.BasisZ.AngleTo(-bolsa.CoordinateSystem.BasisZ)*180/Math.PI;
            if(articulacao>2)
                throw new InvalidOperationException($"A correção da inflexão exigiria {articulacao:0.#}° de articulação na bolsa da tomada de ventilação.");
            var deslocamentos=new[]{bolsa.Origin.DistanceTo(baixo),origem.Origin.DistanceTo(baixo),Diagonal().Fim.DistanceTo(vertice),
                Vertical().Inicio.DistanceTo(vertice),Vertical().Fim.DistanceTo(teto)}
                .Concat(fixos.SelectMany(par=>LeituraDeTubo.Pontas(par.Key).Select(c=>c.Origin.DistanceTo(par.Value[c.Id]))));
            double maior=deslocamentos.Max();
            if(maior>tolerancia) throw new InvalidOperationException($"A correção da inflexão deslocou uma extremidade em {maior*Medida.MmPorPe:0.###} mm.");
            ConexoesDaPrevia.ConferirDeclividade(diagonal,s1);
            ConexoesDaPrevia.ConferirDeclividade(vertical,s2);
            return true;
        }
    }
}
