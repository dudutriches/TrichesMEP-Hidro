using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    // Referencial da família medida: X aponta para montante do tronco e Y para a boca lateral.
    public sealed class PerfilJuncaoLateral
    {
        public int ExemplarJuncao { get; set; }
        public int ExemplarVentCaixa { get; set; }
        public double DnTronco { get; set; }
        public double DnLateral { get; set; }
        public double ComprimentoTronco { get; set; }
        public double ComprimentoTomada { get; set; }
        public Ponto FaceLateral { get; set; }
        public double CossenoLateral { get; set; }
    }

    public sealed class PlanoDaJuncaoLateral
    {
        public Ponto Centro { get; internal set; }
        public Ponto Saida { get; internal set; }
        public Ponto FaceLateral { get; internal set; }
        public Ponto NormalLateral { get; internal set; }
        public int IdCaixa { get; internal set; }
        public int IdBacia { get; internal set; }
        public double DesvioGraus { get; internal set; }
    }

    public static partial class PlanejadorSanitario
    {
        private static IEnumerable<List<TrechoSanitario>> RamalLateralMedido(PecaSanitaria bacia,PecaSanitaria caixa,
            double cargaBacia,double cargaCaixa,int db,int dc,double qb,double qc,int lado,DestinoSanitario destino)
        {
            var perfil=destino.PerfilLateral;
            if(perfil==null || !destino.RecuoCurva45Mm.HasValue || Math.Abs(perfil.DnTronco-db)>.5 ||
                Math.Abs(perfil.DnLateral-dc)>.5 || Math.Abs(perfil.DnTronco-destino.DnMm)>.5 ||
                !(perfil.CossenoLateral>.69 && perfil.CossenoLateral<.73) ||
                !Medida.Finito(perfil.FaceLateral) || !Medida.Positivo(perfil.ComprimentoTomada) ||
                !Medida.Positivo(perfil.ComprimentoTronco) || !caixa.DirecaoSaida.HasValue || lado!=1 ||
                dc < DnVentilacao(cargaBacia, comBacia: true) || dc < DnVentilacao(cargaCaixa, comBacia: false)) yield break;
            var O=destino.PontoMm;var C=caixa.SaidaMm;var W=bacia.SaidaMm;var z=new Ponto(0,0,1);
            Ponto A(Ponto a,Ponto b,double l)=>new Ponto(a.X+b.X*l,a.Y+b.Y*l,a.Z+b.Z*l);
            Ponto Cruz(Ponto a,Ponto b)=>new Ponto(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
            Ponto U(Ponto a)=>A(default,a,1/Math.Sqrt(ProdutoEscalar(a,a)));
            Ponto H(Ponto a)=>U(new Ponto(a.X,a.Y,0));
            var D=destino.DirecaoExterna;
            if(Math.Abs(D.Z)>.12 || D.Z+1e-7<qb/Math.Sqrt(10000+qb*qb)) yield break;
            var X=H(D);var Y=Cruz(z,X);var saida=H(caixa.DirecaoSaida.Value);
            // A caixa sai paralela ao coletor. A mudança de alinhamento é feita no DN maior.
            if (ProdutoEscalar(saida,X)>-Math.Cos(Math.PI/180)) yield break;
            int sinal=Math.Sign(ProdutoEscalar(Diferenca(C,O),Y));if(sinal==0)yield break;
            var M=U(A(H(A(X,Y,sinal)),z,(qb+.01)/100));
            double cos=perfil.CossenoLateral,seno=Math.Sqrt(1-cos*cos),recuo=destino.RecuoCurva45Mm.Value;
            double centroX=perfil.FaceLateral.X-perfil.FaceLateral.Y*cos/seno;
            if(centroX<=0 || centroX>=perfil.ComprimentoTronco) yield break;
            var projeto=new List<(List<TrechoSanitario> Rede,double Folga,double Desvio)>();
            foreach(double sobra in new[]{.65,.9,1.1,1.2,1.3,2,3,4})
            foreach(double inclin in new[]{1.5,1.25,1,.75,.5,.4,.35,.25,0,-.25,-.5,-.75,-1})
            {
                var desejado=U(A(A(default,saida,-1),z,inclin/100));
                var radial=U(A(desejado,M,-ProdutoEscalar(desejado,M)));
                var normal=U(A(A(default,M,cos),radial,seno));
                var rel=A(A(A(default,M,perfil.FaceLateral.X),radial,perfil.FaceLateral.Y),Cruz(M,radial),perfil.FaceLateral.Z);
                var e0=A(A(O,D,recuo),M,recuo);
                var delta=Diferenca(A(C,saida,perfil.ComprimentoTomada+sobra*dc),A(e0,rel,1));
                double det=Cruz(D,M).Z, s=Cruz(delta,M).Z/det,t=Cruz(D,delta).Z/det;
                if(s<.4*db || t<.5*db)continue;
                var cot=A(O,D,s+recuo);var outY=A(A(cot,M,recuo),M,t);
                var lat=A(outY,rel,1);var cxAteFace=Diferenca(C,lat);
                double incl=100*cxAteFace.Z/Medida.Horizontal(C,lat);
                double desvio=Math.Acos(Math.Max(-1,Math.Min(1,ProdutoEscalar(U(cxAteFace),normal))))*180/Math.PI;
                if(incl<qc+.002 || desvio>1.2 || lat.Z-dc/2<outY.Z-db/2)continue;
                var J=A(outY,M,centroX);var inY=A(outY,M,perfil.ComprimentoTronco);
                var F=A(inY,M,.85*db);var Bxy=new Ponto(F.X,F.Y,0);
                double h=Medida.Horizontal(W,Bxy), espaco=W.Z-F.Z-h;
                if(h<perfil.ComprimentoTronco/Math.Sqrt(2)+.6*db || espaco<1.35*db)continue;
                double inferior=Math.Min(1.22*db,espaco-.46*db);
                var B=A(F,z,inferior);var T=new Ponto(W.X,W.Y,B.Z+h);
                // A tomada da caixa fica no meio do tubo até a face da junção, ou a 2 DN da boca (NBR 8160) quando o meio fica
                // mais perto, desde que o corpo do tê ainda caiba antes da face. A da bacia segue no meio da perna a 45°.
                double ateFace=Medida.Comprimento(C,lat),ateVC=Math.Max(ateFace/2,2*dc);
                if(ateVC>ateFace-perfil.ComprimentoTomada/2)continue;
                var VC=A(C,Diferenca(lat,C),ateVC/ateFace);var VW=A(B,Diferenca(T,B),.5);
                var plano=new PlanoDaJuncaoLateral{Centro=J,Saida=outY,FaceLateral=lat,NormalLateral=normal,
                    IdCaixa=caixa.Id,IdBacia=bacia.Id,DesvioGraus=desvio};
                var rede=new List<TrechoSanitario>();
                void Tubo(Ponto a,Ponto b,int dn,double carga,int? id)=>rede.Add(new TrechoSanitario(a,b,dn,carga,TipoTrechoSanitario.Esgoto,id));
                Tubo(W,T,db,cargaBacia,bacia.Id);Tubo(T,VW,db,cargaBacia,bacia.Id);
                Tubo(VW,B,db,cargaBacia,bacia.Id);Tubo(B,F,db,cargaBacia,bacia.Id);Tubo(F,J,db,cargaBacia,bacia.Id);
                Tubo(C,VC,dc,cargaCaixa,caixa.Id);
                rede.Add(new TrechoSanitario(VC,J,dc,cargaCaixa,TipoTrechoSanitario.Esgoto,caixa.Id){JuncaoMedida=plano});
                Tubo(J,cot,db,cargaBacia+cargaCaixa,null);Tubo(cot,O,db,cargaBacia+cargaCaixa,null);
                foreach(var vent in new[]{(VC,caixa.Id,cargaCaixa),(VW,bacia.Id,cargaBacia)})
                    rede.Add(new TrechoSanitario(vent.Item1,A(vent.Item1,z,400),dc,vent.Item3,TipoTrechoSanitario.Ventilacao,vent.Item2));
                projeto.Add((rede,sobra,desvio));
            }
            // A tomada da bacia (VW) só é conferida na rede pronta: vale a de maior sobra entre as que atendem às tomadas.
            // Se nenhuma atender, a melhor das que violam segue para o Avaliar registrar o motivo.
            var melhor=projeto.OrderBy(p=>ConferirTomadas(p.Rede)!=null).ThenByDescending(p=>p.Folga).ThenBy(p=>p.Desvio).FirstOrDefault();
            if(melhor.Rede!=null)yield return melhor.Rede;
        }
    }
}
