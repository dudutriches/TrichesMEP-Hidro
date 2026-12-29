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
            if(lado!=1 || dc < DnVentilacao(cargaBacia, comBacia: true) || dc < DnVentilacao(cargaCaixa, comBacia: false)) yield break;
            // As tomadas e os choques só são conferidos na rede pronta: vale a primeira que passa nos dois. Se nenhuma passar, a melhor das que
            // falham segue para o Avaliar registrar o motivo.
            List<TrechoSanitario> melhor=null;bool melhorTemTomadas=false;
            foreach(var lugar in LugaresDaJuncaoLateral.Achar(bacia,caixa,destino,db,dc,qb,qc))
            {
                var rede=RedeDaJuncaoLateral(lugar,bacia,caixa,cargaBacia,cargaCaixa,db,dc,destino.PontoMm);
                bool temTomadas=ConferirTomadas(rede,new[]{bacia,caixa})==null;
                if(temTomadas && !InterferenciaSanitaria.TemChoque(rede)){yield return rede;yield break;}
                if(melhor==null || temTomadas && !melhorTemTomadas){melhor=rede;melhorTemTomadas=temTomadas;}
            }
            if(melhor!=null)yield return melhor;
        }

        private static List<TrechoSanitario> RedeDaJuncaoLateral(LugarDaJuncaoLateral lugar,PecaSanitaria bacia,PecaSanitaria caixa,
            double cargaBacia,double cargaCaixa,int db,int dc,Ponto boca)
        {
            var C=caixa.SaidaMm;var W=bacia.SaidaMm;var F=lugar.PeDaBacia;var J=lugar.Plano.Centro;var z=new Ponto(0,0,1);
            Ponto A(Ponto a,Ponto b,double l)=>new Ponto(a.X+b.X*l,a.Y+b.Y*l,a.Z+b.Z*l);
            double h=Medida.Horizontal(W,F), espaco=W.Z-F.Z-h;
            double inferior=Math.Min(1.22*db,espaco-.46*db);
            var B=A(F,z,inferior);var T=new Ponto(W.X,W.Y,B.Z+h);
            // A tomada da caixa fica no meio do tubo até a face da junção, ou a 2 DN da boca (NBR 8160) quando o meio fica
            // mais perto. A da bacia segue no meio da perna a 45°.
            var ateFace=Diferenca(lugar.Plano.FaceLateral,C);double comprimento=Medida.Comprimento(C,lugar.Plano.FaceLateral);
            var VC=A(C,ateFace,Math.Max(comprimento/2,2*dc)/comprimento);var VW=A(B,Diferenca(T,B),.5);
            var rede=new List<TrechoSanitario>();
            void Tubo(Ponto a,Ponto b,int dn,double carga,int? id)=>rede.Add(new TrechoSanitario(a,b,dn,carga,TipoTrechoSanitario.Esgoto,id));
            Tubo(W,T,db,cargaBacia,bacia.Id);Tubo(T,VW,db,cargaBacia,bacia.Id);
            Tubo(VW,B,db,cargaBacia,bacia.Id);Tubo(B,F,db,cargaBacia,bacia.Id);Tubo(F,J,db,cargaBacia,bacia.Id);
            Tubo(C,VC,dc,cargaCaixa,caixa.Id);
            rede.Add(new TrechoSanitario(VC,J,dc,cargaCaixa,TipoTrechoSanitario.Esgoto,caixa.Id){JuncaoMedida=lugar.Plano});
            Tubo(J,lugar.Cotovelo,db,cargaBacia+cargaCaixa,null);Tubo(lugar.Cotovelo,boca,db,cargaBacia+cargaCaixa,null);
            foreach(var vent in new[]{(VC,caixa.Id,cargaCaixa),(VW,bacia.Id,cargaBacia)})
                rede.Add(new TrechoSanitario(vent.Item1,A(vent.Item1,z,400),dc,vent.Item3,TipoTrechoSanitario.Ventilacao,vent.Item2));
            return rede;
        }
    }
}
