using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public static partial class PlanejadorSanitario
    {
        internal static (int Desvios,int CurvasCaixa,int CurvasTotais,double Comprimento) CustoDeRota(IReadOnlyList<TrechoSanitario> trechos,IReadOnlyList<PecaSanitaria> pecas)
        {
            var caixas=pecas.Where(p=>p.Tipo==TipoPecaSanitaria.CaixaSifonada).ToArray();
            var topologia=TopologiaConexoesSanitarias.Analisar(trechos);
            var joelhos=topologia.Nos.Where(n=>n.Tipo==TipoConexaoSanitaria.Joelho).ToArray();
            int nasCaixas=joelhos.Count(n=>n.Portas.Any(p=>
            {
                var t=topologia.Segmentos[p.IndiceSegmento].Trecho;
                return t.Tipo==TipoTrechoSanitario.Esgoto && caixas.Any(c=>c.Id==t.PecaId);
            }));
            int afastamentos=0;
            foreach (var caixa in caixas)
            {
                double comprimento=trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto && t.PecaId==caixa.Id)
                    .Sum(t=>Comprimento(t.InicioMm,t.FimMm));
                double vao=pecas.Where(p=>p!=caixa).Select(p=>RotaRamal.Horizontal(p.SaidaMm,caixa.SaidaMm)).DefaultIfEmpty(0).Min();
                // Faixa de comparação, sem efeito no dimensionamento. Sair muito além do vão
                // entre aparelhos para economizar uma curva também é um desvio de traçado.
                double faixa=Math.Max(600,vao);
                afastamentos+=(int)Math.Min(1000000,Math.Ceiling(Math.Max(0,comprimento-faixa)/Math.Max(600,faixa/2)));
            }
            return (nasCaixas+afastamentos,nasCaixas,joelhos.Length,Math.Round(trechos.Sum(t=>Comprimento(t.InicioMm,t.FimMm)),1));
        }

        internal static Dictionary<(int Caixa,int Fonte),(int Curvas,double Comprimento)> RamaisDeEntrada(ImplantacaoSanitaria opcao)
        {
            var resultado=new Dictionary<(int,int),(int,double)>();
            foreach(var caixa in opcao.Pecas.Where(p=>p.Tipo==TipoPecaSanitaria.CaixaSifonada))
            {
                var entradas=new HashSet<Ponto>(caixa.Entradas.Select(e=>e.PontoMm));
                var ramais=opcao.Rede.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Esgoto && t.PecaId.HasValue && t.PecaId!=caixa.Id)
                    .GroupBy(t=>t.PecaId.Value);
                foreach(var ramal in ramais.Where(g=>g.Any(t=>entradas.Contains(t.FimMm))))
                {
                    var curvas=TopologiaConexoesSanitarias.Analisar(ramal.ToArray()).Nos.Count(n=>n.Tipo==TipoConexaoSanitaria.Joelho);
                    resultado[(caixa.Id,ramal.Key)]=(curvas,ramal.Sum(t=>Comprimento(t.InicioMm,t.FimMm)));
                }
            }
            return resultado;
        }

        // Localiza a junção sobre a semirreta da boca, em vez de obrigar a caixa a dar a
        // volta até uma linha paralela ao projeto. A outra fonte fornece o tronco por gravidade.
        private static IEnumerable<List<TrechoSanitario>> RotasDaCaixa(PecaSanitaria[] grupo,Dictionary<PecaSanitaria,double> cargas,int lado)
        {
            if (grupo.Length!=2) yield break;
            var caixa=grupo.FirstOrDefault(p=>p.Tipo==TipoPecaSanitaria.CaixaSifonada && p.DirecaoSaida.HasValue &&
                Math.Abs(p.DirecaoSaida.Value.Z)<0.03);
            if (caixa==null) yield break;
            var principal=grupo.First(p=>p!=caixa);
            if (principal.Tipo!=TipoPecaSanitaria.Bacia || !(principal.DirecaoSaida?.Z < -0.999999)) yield break;
            var b=principal.SaidaMm; var c=caixa.SaidaMm;
            var db=DnRamal(cargas[principal],Diametro(principal)); var dc=DnRamal(cargas[caixa],Diametro(caixa));
            int dnColetor=DnRamal(cargas[principal]+cargas[caixa],Math.Max(db,dc));
            if (dnColetor!=db || cargas[principal]>60 || cargas[caixa]>36) yield break;
            double qb=DeclividadeRamal.MinimoUsual(db), qc=DeclividadeRamal.MinimoUsual(dc);
            var saida=caixa.DirecaoSaida.Value;
            double rumo=Math.Atan2(saida.Y,saida.X);
            // A boca pode ter queda de fábrica um pouco maior que o mínimo usual.
            qc=Math.Max(qc,-100*saida.Z/Math.Sqrt(saida.X*saida.X+saida.Y*saida.Y));
            Ponto Rumo(double a) => new Ponto(Math.Cos(a),Math.Sin(a),0);
            double Cross(Ponto p,Ponto q) => p.X*q.Y-p.Y*q.X;
            Ponto Av(Ponto p,Ponto u,double l,double q) => Avancar(p,u.X,u.Y,l,q);
            var eixo=Rumo(rumo);
            foreach (int desvio in new[]{0,1,-1})
            {
                var d=Rumo(rumo+desvio*Math.PI/4);
                var u=Rumo(rumo+(desvio+lado)*Math.PI/4);
                // Tomada e eventual primeira curva preservam folga para as bolsas diametrais.
                double prefixo=desvio==0?0:6*dc;
                var baseCaixa=Av(c,eixo,prefixo,qc);
                var delta=new Ponto(baseCaixa.X-b.X,baseCaixa.Y-b.Y,0);
                foreach (int dobra in new[]{0,1,-1})
                {
                    var q=Rumo(rumo+(desvio+lado+dobra)*Math.PI/4);
                    double tMin=desvio==0?3*dc+2*db:2*db+dc;
                    double tMax=Math.Max(1000,RotaRamal.Horizontal(b,c)+8*db);
                    double t, l1, l2;
                    if (dobra==0)
                    {
                        t=-Cross(delta,u)/Cross(d,u);
                        l1=(delta.X+t*d.X)*u.X+(delta.Y+t*d.Y)*u.Y;
                        if(t<tMin || t>tMax || l1<5.5*db) continue;
                        l2=0;
                    }
                    else
                    {
                        // b + q*l1 + u*l2 = baseCaixa + d*t. Cada comprimento é afim em t;
                        // o menor t que satisfaz as folgas fornece o menor caminho dessa família.
                        double det=Cross(q,u);
                        double a1=Cross(delta,u)/det, x1=Cross(d,u)/det;
                        double a2=Cross(q,delta)/det, x2=Cross(q,d)/det;
                        bool Limitar(double a,double x,double minimo)
                        {
                            if(Math.Abs(x)<1e-9) return a>=minimo-1e-6;
                            if(x>0) tMin=Math.Max(tMin,(minimo-a)/x); else tMax=Math.Min(tMax,(minimo-a)/x);
                            return tMin<=tMax+1e-6;
                        }
                        if (!Limitar(a1,x1,5.5*db) || !Limitar(a2,x2,3*db)) continue;
                        t=tMin; l1=a1+x1*t; l2=a2+x2*t;
                    }
                    var j=Av(baseCaixa,d,t,qc);
                    double zInicio=j.Z+(l1+l2)*qb/100;
                    double descida=b.Z-zInicio;
                    if (descida<2*db || descida+3*db*Math.Sqrt(1+qb*qb/10000)>DistanciaVentilada[Array.IndexOf(Diametros,db)]) continue;
                    var inicio=new Ponto(b.X,b.Y,zInicio);
                    var tomadaB=Av(inicio,q,3*db,qb);
                    var inicioComum=Av(inicio,q,4.5*db,qb);
                    var tomadaC=Av(c,eixo,3*dc,qc);
                    var trechos=new List<TrechoSanitario>();
                    void Tubo(Ponto a,Ponto fim,int dn,double carga,int? id) =>
                        trechos.Add(new TrechoSanitario(a,fim,dn,carga,TipoTrechoSanitario.Esgoto,id));
                    double cb=cargas[principal], cc=cargas[caixa];
                    Tubo(b,inicio,db,cb,principal.Id);
                    Tubo(inicio,tomadaB,db,cb,principal.Id);
                    Tubo(tomadaB,inicioComum,db,cb,principal.Id);
                    if(dobra!=0)
                    {
                        var joelho=Av(inicio,q,l1,qb);
                        Tubo(inicioComum,joelho,db,cb,null);
                        inicioComum=joelho;
                    }
                    Tubo(inicioComum,j,db,cb,null);
                    Tubo(c,tomadaC,dc,cc,caixa.Id);
                    if(desvio!=0) Tubo(tomadaC,baseCaixa,dc,cc,caixa.Id);
                    Tubo(desvio==0?tomadaC:baseCaixa,j,dc,cc,caixa.Id);
                    Tubo(j,Av(j,u,600,qb),dnColetor,cb+cc,null);
                    foreach(int vb in new[]{1,-1}) foreach(int vc in new[]{1,-1})
                    {
                        var rede=new List<TrechoSanitario>(trechos);
                        Ventilar(tomadaB,-vb*q.Y,vb*q.X,cb<=17?50:75,cb,principal.Id,rede);
                        Ventilar(tomadaC,-vc*eixo.Y,vc*eixo.X,cc<=12?40:cc<=18?50:75,cc,caixa.Id,rede);
                        yield return rede;
                    }
                }
            }
        }
    }
}
