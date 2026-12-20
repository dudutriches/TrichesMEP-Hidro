using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class EmendasRetasDaPrevia
    {
        internal static int? Ensaiar(Document doc, TopologiaConexoesSanitarias topologia, Pipe[] tubos,
            PortaConexaoSanitaria montante, PortaConexaoSanitaria jusante, bool ligar)
        {
            var primeiro=tubos[montante.IndiceSegmento]; var segundo=tubos[jusante.IndiceSegmento];
            if(primeiro==null || segundo==null) throw new InvalidOperationException("Falta um tubo para conferir a emenda.");
            var s1=topologia.Segmentos[montante.IndiceSegmento]; var s2=topologia.Segmentos[jusante.IndiceSegmento];
            var sistema=LeituraDeTubo.Sistema(primeiro);
            if(primeiro.Id==segundo.Id || Math.Abs(primeiro.Diameter-segundo.Diameter)*Medida.MmPorPe>.5 ||
                sistema==null || sistema.Id!=LeituraDeTubo.Sistema(segundo)?.Id)
                throw new InvalidOperationException("Tubos da emenda com DN ou sistema incompatível.");
            Connector A() => ConexoesDaPrevia.Ponta(primeiro,new EixoTuboDaPrevia(s1,primeiro).Fim);
            Connector B() => ConexoesDaPrevia.Ponta(segundo,new EixoTuboDaPrevia(s2,segundo).Inicio);
            Connector Oposta(Pipe p,Connector emenda) => LeituraDeTubo.Pontas(p).Single(c=>c.Id!=emenda.Id);
            bool Juntas(Connector a,Connector b) => a.IsConnectedTo(b) && b.IsConnectedTo(a) && a.Origin.DistanceTo(b.Origin)*Medida.MmPorPe<=.01;
            int? ConferirLigacao()
            {
                var a=A(); var b=B();
                if(Juntas(a,b) && a.CoordinateSystem.BasisZ.AngleTo(-b.CoordinateSystem.BasisZ)<=1.2*Math.PI/180) return null;
                foreach(var referencia in a.AllRefs.Cast<Connector>().Where(c=>c.Owner is FamilyInstance && c.ConnectorType==ConnectorType.End && Juntas(a,c)))
                {
                    var f=(FamilyInstance)referencia.Owner;
                    if(ConexoesDaPrevia.PortasFisicas(f).Any(c=>c.Id!=referencia.Id && Juntas(b,c))) return f.Id.IntegerValue;
                }
                throw new InvalidOperationException("As duas bocas da emenda não têm ligação física recíproca.");
            }
            var entrada=A(); var saida=B();
            if(!ligar || entrada.IsConnected || saida.IsConnected) return ConferirLigacao();
            if(entrada.Origin.DistanceTo(saida.Origin)*Medida.MmPorPe>.5)
                throw new InvalidOperationException("As bocas da emenda estão afastadas após o encaixe das famílias.");
            var fixa1=Oposta(primeiro,entrada).Origin; var fixa2=Oposta(segundo,saida).Origin;
            if(entrada.CoordinateSystem.BasisZ.AngleTo(-saida.CoordinateSystem.BasisZ)<=1.2*Math.PI/180)
                entrada.ConnectTo(saida);
            else if(doc.Create.NewElbowFitting(entrada,saida)==null)
                throw new InvalidOperationException("O catálogo não oferece curva para o desvio real da emenda.");
            doc.Regenerate();
            if(Oposta(primeiro,A()).Origin.DistanceTo(fixa1)*Medida.MmPorPe>.01 || Oposta(segundo,B()).Origin.DistanceTo(fixa2)*Medida.MmPorPe>.01)
                throw new InvalidOperationException("A emenda alterou uma extremidade fixa do ramal.");
            ConexoesDaPrevia.ConferirDeclividade(primeiro,s1);
            ConexoesDaPrevia.ConferirDeclividade(segundo,s2);
            return ConferirLigacao();
        }
    }
}
