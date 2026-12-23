using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static partial class PlanejadorSanitario
    {
        // Da última curva ao centro da junção com o DN 100 têm de caber o joelho UnMEP, a porta lateral e 1 cm de tubo: 16+99 mm no DN 50 e
        // 21,5+109 no 75. Com o joelho de 90° da queda vertical, 31+99 e 43,6+109. No DN 100, os 2 DN já cobrem.
        // O DN 40 entra pela junção 100×50 com a bucha 50×40 de 51,3 mm, porque o Urbitá não tem exemplar de junção 100×40 a 45° para copiar:
        // 11,5+51,3+98,9 e, na queda vertical, 23,4+51,3+98,9. No Revit, em 02/12/2026, 125 mm montou no DN 50 e 112,5 mm não. Em
        // 08/12/2026, os mínimos do DN 40, 50 e 75 montaram todos, com 10 a 19 mm de tubo entre as peças.
        private static double MinimoAteJuncao(int dn,bool quedaVertical=false) =>
            dn==40 ? (quedaVertical ? 184 : 172) : dn==50 ? (quedaVertical ? 140 : 125) : dn==75 && quedaVertical ? 165 : 2*dn;

        // Do tê de ventilação da caixa ao centro da junção têm de caber o lado do Te_Juncao UnMEP, a porta lateral e 1 cm de tubo. No Revit, em
        // 08/12/2026, com a ventilação DN 40, o tê mediu 21,2 mm do centro a cada porta do ramal no DN 50, 33,4 no 75 e 23 no 40: 21,2+98,9,
        // 33,4+109,4 e 23+150,1 (com a bucha 50×40). No DN 100, os 2 DN já cobrem.
        // Com a ventilação no DN do ramal, o lado curto do tê mediu 27,4 mm no DN 50 e 39,6 no 75 em 22/12/2026: 140 e 165 mm.
        // No DN 40, os 184 mm de hoje já passam dos dois.
        private static double MinimoDoTeAteJuncao(int dn,int dnVentilacao) =>
            dn==40 ? 184 : dn==50 ? (dnVentilacao>40 ? 140 : 130) : dn==75 ? (dnVentilacao>40 ? 165 : 153) : 2*dn;

        // Porta lateral (com a bucha no DN 40) até o centro da junção 100×DN, que desce com o tronco × cos 45°. São as medidas do Revit
        // (150,15, 98,85 e 109,35 mm) menos meio milímetro: o tubo aparado na face real fica acima da declividade mínima. Com a medida
        // cheia, o DN 50 do Urbitá #39 parou em 1,999% em 22/12/2026.
        private static double PortaLateralDaJuncao(int dnCaixa) => dnCaixa==40 ? 149.6 : dnCaixa==50 ? 98.3 : dnCaixa==75 ? 108.8 : 0;

        // Queda que a porta devolve ao centro da junção, frente ao ramal da caixa a q% até ele.
        private static double CreditoDaPortaLateral(double porta,double qCaixa,double qTronco) =>
            porta*(qCaixa-qTronco*Math.Sqrt(.5))/100;

        // Depois de reunir a caixa e a bacia, o DN 100 pode seguir com menor queda que o DN 50.
        // Aproximar a junção da caixa permite aproveitar essa diferença sem mover o receptor.
        private static IEnumerable<(Ponto[] Braco,Ponto Tronco,Ponto? EixoBacia)> JuncoesAntecipadas(
            Ponto bacia,Ponto caixa,Ponto saida,Ponto chegada,Ponto destino,int db,int dc,double qb,double qc,int lado,bool compacto,double? recuoCurva)
        {
            double Cruz(Ponto p,Ponto q) => p.X*q.Y-p.Y*q.X;
            double Intersecao(Ponto origem,Ponto vetor,Ponto ponto,Ponto eixo)
            {
                double det=Cruz(vetor,eixo);
                return Math.Abs(det)<1e-6 ? double.NaN : Cruz(new Ponto(ponto.X-origem.X,ponto.Y-origem.Y,0),eixo)/det;
            }
            bool Cabe(Ponto p) => p.Z-destino.Z >= Medida.Horizontal(p,destino)*qb/100-1e-6;
            if(!Cabe(Avancar(caixa,saida.X,saida.Y,2*dc,qc))) yield break;
            foreach(int dobra in new[]{0,1,-1})
            foreach(bool caixaEmLinha in new[]{false,true})
            {
                double a=Math.Atan2(saida.Y,saida.X)+dobra*Math.PI/4;
                var fimDoBraco=new Ponto(Math.Cos(a),Math.Sin(a),0);
                var lateral=new Ponto(Math.Cos(a+lado*Math.PI/4),Math.Sin(a+lado*Math.PI/4),0);
                var tronco=caixaEmLinha ? fimDoBraco : lateral;
                var eixoBacia=caixaEmLinha ? lateral : tronco;
                // Se houver uma curva, cada extremo do coletor reserva ao menos 1,25 DN.
                // A reta entre as extremidades internas desses dois trechos limita o percurso
                // por baixo, antes de gerar os pés de bacia e as quatro orientações das tomadas.
                double reserva=LigacaoCaixaSanitaria.ReservaCompactaEmDn * db, azimute=Math.Atan2(tronco.Y,tronco.X);
                double passos=Math.Round((Math.Atan2(chegada.Y,chegada.X)-azimute)/(Math.PI/4));
                double ultimo=azimute+passos*Math.PI/4;
                double reservaFinal=compacto ? ReservaNaBocaMm(db, recuoCurva) : reserva;
                var antesDoDestino=Avancar(destino,-Math.Cos(ultimo),-Math.Sin(ultimo),reservaFinal,0);
                bool CabeColetor(Ponto j)
                {
                    double dx=destino.X-j.X,dy=destino.Y-j.Y;
                    if(Math.Abs(dx*tronco.Y-dy*tronco.X)<.011 && dx*tronco.X+dy*tronco.Y>0 &&
                        tronco.X*chegada.X+tronco.Y*chegada.Y>=Math.Cos(Math.PI/720)) return Cabe(j);
                    var depoisDaJuncao=Avancar(j,tronco.X,tronco.Y,reserva,0);
                    double percurso=reserva+reservaFinal+Medida.Horizontal(depoisDaJuncao,antesDoDestino);
                    return j.Z-destino.Z>=percurso*qb/100-1e-6;
                }
                var iniciais=Enumerable.Range(8,27).Select(i=>i*dc/4d).ToList();
                if(compacto && !caixaEmLinha && dobra==0 && recuoCurva.HasValue)
                {
                    var curva=Avancar(destino,-chegada.X,-chegada.Y,recuoCurva.Value,0);
                    iniciais.Insert(0,Intersecao(caixa,saida,curva,tronco));
                }
                if(dobra==0) iniciais.Add(Intersecao(caixa,saida,destino,chegada));
                else
                    foreach(double distancia in new[]{2d*db,3d*db,4d*db})
                    {
                        var juncao=Avancar(bacia,eixoBacia.X,eixoBacia.Y,distancia,0);
                        iniciais.Add(Intersecao(caixa,saida,juncao,fimDoBraco));
                    }
                foreach(double l in iniciais.Where(mm=>mm>=2*dc-1e-6).Distinct())
                {
                    var inicio=Avancar(caixa,saida.X,saida.Y,l,qc);
                    if(!Cabe(inicio)) continue;
                    var finais=dobra==0 ? new[]{0d} : Enumerable.Range(8,27).Select(i=>i*dc/4d).Concat(new[]{
                        Intersecao(inicio,fimDoBraco,bacia,eixoBacia),Intersecao(inicio,fimDoBraco,destino,chegada)}).ToArray();
                    foreach(double s in finais.Distinct())
                    {
                        if(dobra!=0 && (!Medida.Finito(s) || s<MinimoAteJuncao(dc)-1e-6)) continue;
                        var juncao=Avancar(inicio,fimDoBraco.X,fimDoBraco.Y,s,qc);
                        if(!caixaEmLinha) juncao=new Ponto(juncao.X,juncao.Y,juncao.Z+CreditoDaPortaLateral(PortaLateralDaJuncao(dc),qc,qb));
                        if(!CabeColetor(juncao)) continue;
                        var braco=dobra==0 ? new[]{caixa,juncao} : new[]{caixa,inicio,juncao};
                        yield return (braco,tronco,caixaEmLinha ? (Ponto?)eixoBacia : null);
                    }
                }
            }
        }
    }
}
