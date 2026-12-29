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
            var topologia = TopologiaConexoesSanitarias.Analisar(trechos);
            int total = ContarJoelhosDaTopologia(topologia, pecas, out int nasCaixas);
            int desvios = nasCaixas + CalcularAfastamentosDasCaixas(trechos, pecas);
            double comprimento = 0;
            for (int i = 0; i < trechos.Count; i++) comprimento += Medida.Comprimento(trechos[i].InicioMm, trechos[i].FimMm);
            return (desvios, nasCaixas, total, Math.Round(comprimento, 1));
        }

        private static int ContarJoelhosDaTopologia(TopologiaConexoesSanitarias topologia,
            IReadOnlyList<PecaSanitaria> pecas, out int nasCaixas)
        {
            nasCaixas = 0;
            int total = 0;
            for (int i = 0; i < topologia.Nos.Count; i++)
            {
                var no = topologia.Nos[i];
                if (no.Tipo != TipoConexaoSanitaria.Joelho) continue;
                total++;
                if (JoelhoPertenceACaixa(no, topologia, pecas)) nasCaixas++;
            }
            return total;
        }

        private static bool JoelhoPertenceACaixa(NoConexaoSanitaria no, TopologiaConexoesSanitarias topologia,
            IReadOnlyList<PecaSanitaria> pecas)
        {
            for (int i = 0; i < no.Portas.Count; i++)
            {
                var t = topologia.Segmentos[no.Portas[i].IndiceSegmento].Trecho;
                if (t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId.HasValue && EhCaixaSifonada(pecas, t.PecaId.Value))
                    return true;
            }
            return false;
        }

        private static bool EhCaixaSifonada(IReadOnlyList<PecaSanitaria> pecas, int id)
        {
            for (int i = 0; i < pecas.Count; i++)
                if (pecas[i].Id == id && pecas[i].Tipo == TipoPecaSanitaria.CaixaSifonada) return true;
            return false;
        }

        private static int CalcularAfastamentosDasCaixas(IReadOnlyList<TrechoSanitario> trechos, IReadOnlyList<PecaSanitaria> pecas)
        {
            int afastamentos = 0;
            for (int i = 0; i < pecas.Count; i++)
            {
                var caixa = pecas[i];
                if (caixa.Tipo != TipoPecaSanitaria.CaixaSifonada) continue;
                double comprimento = ComprimentoDoRamalDaCaixa(trechos, caixa.Id);
                // Faixa de comparação, sem efeito no dimensionamento. Sair muito além do vão
                // entre aparelhos para economizar uma curva também é um desvio de traçado.
                double faixa = Math.Max(600, MenorVaoAteOutraPeca(pecas, caixa));
                afastamentos += (int)Math.Min(1000000, Math.Ceiling(Math.Max(0, comprimento - faixa) / Math.Max(600, faixa / 2)));
            }
            return afastamentos;
        }

        private static double ComprimentoDoRamalDaCaixa(IReadOnlyList<TrechoSanitario> trechos, int id)
        {
            double comprimento = 0;
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId == id)
                    comprimento += Medida.Comprimento(t.InicioMm, t.FimMm);
            }
            return comprimento;
        }

        private static double MenorVaoAteOutraPeca(IReadOnlyList<PecaSanitaria> pecas, PecaSanitaria caixa)
        {
            double vao = double.PositiveInfinity;
            for (int i = 0; i < pecas.Count; i++)
                if (pecas[i] != caixa) vao = Math.Min(vao, Medida.Horizontal(pecas[i].SaidaMm, caixa.SaidaMm));
            return double.IsPositiveInfinity(vao) ? 0 : vao;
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
                    resultado[(caixa.Id,ramal.Key)]=(curvas,ramal.Sum(t=>Medida.Comprimento(t.InicioMm,t.FimMm)));
                }
            }
            return resultado;
        }

        // Localiza a junção sobre a semirreta da boca, em vez de obrigar a caixa a dar a
        // volta até uma linha paralela ao projeto. A outra fonte fornece o tronco por gravidade.
        private static IEnumerable<List<TrechoSanitario>> RotasDaCaixa(PecaSanitaria[] grupo,Dictionary<PecaSanitaria,double> cargas,int lado,
            DestinoSanitario destino,bool antecipar=false,bool compacto=false,bool teAposJoelho=false)
        {
            if (grupo.Length!=2) yield break;
            var caixa=grupo.FirstOrDefault(p=>p.Tipo==TipoPecaSanitaria.CaixaSifonada && p.DirecaoSaida.HasValue &&
                Math.Abs(p.DirecaoSaida.Value.Z)<0.03);
            if (caixa==null) yield break;
            var principal=grupo.First(p=>p!=caixa);
            if (principal.Tipo!=TipoPecaSanitaria.Bacia || !principal.SaidaVertical) yield break;
            var b=principal.SaidaMm; var c=caixa.SaidaMm;
            var db=DnRamal(cargas[principal],Diametro(principal)); var dc=DnRamal(cargas[caixa],Diametro(caixa));
            int dnColetor=DnRamal(cargas[principal]+cargas[caixa],Math.Max(db,dc));
            if (dnColetor!=db || cargas[principal]>MaximoUhcComBacia || cargas[caixa]>MaximoUhcSemBacia) yield break;
            double qb=DeclividadeRamal.MinimoUsual(db), qc=DeclividadeRamal.MinimoUsual(dc);
            var saida=caixa.DirecaoSaida.Value;
            double rumo=Math.Atan2(saida.Y,saida.X);
            // A boca pode ter queda de fábrica um pouco maior que o mínimo usual.
            qc=Math.Max(qc,-100*saida.Z/Math.Sqrt(saida.X*saida.X+saida.Y*saida.Y));
            Ponto Rumo(double a) => new Ponto(Math.Cos(a),Math.Sin(a),0);
            double Cross(Ponto p,Ponto q) => p.X*q.Y-p.Y*q.X;
            Ponto Av(Ponto p,Ponto u,double l,double q) => Avancar(p,u.X,u.Y,l,q);
            var eixo=Rumo(rumo);
            if (destino!=null)
                foreach (var direta in CaixaAoDestino(principal,caixa,cargas[principal],cargas[caixa],
                    db,dc,qb,qc,lado,destino,antecipar:antecipar,compacto:compacto,teAposJoelho:teAposJoelho))
                    yield return direta;
            if(antecipar) yield break;
            foreach (int desvio in new[]{0,1,-1})
            {
                var d=Rumo(rumo+desvio*Math.PI/4);
                var u=Rumo(rumo+(desvio+lado)*Math.PI/4);
                // Tomada e eventual primeira curva preservam folga para as bolsas diametrais.
                double prefixo=desvio==0?0:6*dc;
                var baseCaixa=Av(c,eixo,prefixo,qc);
                var delta=new Ponto(baseCaixa.X-b.X,baseCaixa.Y-b.Y,0);
                foreach (int dobra in new[]{0,1,-1})
                foreach (bool alinharAoDestino in destino!=null && dobra!=0 ? new[]{false,true} : new[]{false})
                {
                    var q=Rumo(rumo+(desvio+lado+dobra)*Math.PI/4);
                    double tMin=desvio==0?3*dc+2*db:2*db+dc;
                    double tMax=Math.Max(1000,Medida.Horizontal(b,c)+8*db);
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
                        t=tMin;
                        if (alinharAoDestino)
                        {
                            var ateBoca=new Ponto(destino.PontoMm.X-baseCaixa.X,destino.PontoMm.Y-baseCaixa.Y,0);
                            t=Cross(ateBoca,u)/Cross(d,u);
                            if(t < tMin-0.01 || t > tMax+0.01) continue;
                        }
                        l1=a1+x1*t; l2=a2+x2*t;
                    }
                    var j=Av(baseCaixa,d,t,qc);
                    double zInicio=j.Z+(l1+l2)*qb/100;
                    double descida=b.Z-zInicio;
                    if (descida<2*db || descida+3*db*Math.Sqrt(1+qb*qb/10000)>DistanciaVentilada(db)) continue;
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
                        Ventilar(tomadaB,-vb*q.Y,vb*q.X,DnVentilacao(cb, comBacia: true),cb,principal.Id,rede);
                        Ventilar(tomadaC,-vc*eixo.Y,vc*eixo.X,DnVentilacao(cc, comBacia: false),cc,caixa.Id,rede);
                        yield return rede;
                    }
                }
            }
        }

        // A boca a jusante de uma junção existente pode estar a apenas uma bolsa do centro
        // dos eixos. Resolve primeiro essa junção em planta e aproxima a bacia por montante.
        private static IEnumerable<List<TrechoSanitario>> CaixaAoDestino(PecaSanitaria bacia, PecaSanitaria caixa,
            double cargaBacia,double cargaCaixa,int db,int dc,double qb,double qc,int lado,DestinoSanitario destino,
            Ponto? eixoDeAproximacao=null,bool antecipar=false,bool compacto=false,bool teAposJoelho=false)
        {
            var dir=caixa.DirecaoSaida.Value;
            var n=eixoDeAproximacao ?? destino.DirecaoExterna;
            if(antecipar && (n.Z>0.1 || Medida.Horizontal(caixa.SaidaMm,destino.PontoMm)*qb/100 >
                caixa.SaidaMm.Z-destino.PontoMm.Z)) yield break;
            if(n.Z>=TracadoRamal.CossenoDeAlinhamento)
            {
                // Uma boca vertical aceita a queda vinda de qualquer azimute. O último
                // cotovelo fica acima da boca e o ramal comum ainda precisa alcançá-lo.
                for(int k=0;k<8;k++)
                {
                    double a=Math.Atan2(dir.Y,dir.X)+k*Math.PI/4;
                    var eixo=new Ponto(Math.Cos(a),Math.Sin(a),0);
                    foreach(var rede in CaixaAoDestino(bacia,caixa,cargaBacia,cargaCaixa,db,dc,qb,qc,lado,destino,eixo))
                        yield return rede;
                }
                yield break;
            }
            if(Math.Abs(n.Z)>0.1) yield break;
            double hc=Math.Sqrt(dir.X*dir.X+dir.Y*dir.Y), hn=Math.Sqrt(n.X*n.X+n.Y*n.Y);
            var c=new Ponto(dir.X/hc,dir.Y/hc,0);
            var u=new Ponto(-n.X/hn,-n.Y/hn,0);
            var xy=new Ponto(destino.PontoMm.X-caixa.SaidaMm.X,destino.PontoMm.Y-caixa.SaidaMm.Y,0);
            double quedaFinal=Math.Max(qb/100,n.Z/hn);
            double Cross(Ponto a,Ponto b) => a.X*b.Y-a.Y*b.X;
            Ponto Centro(double s) => Avancar(destino.PontoMm,-u.X,-u.Y,s,0);
            if(antecipar)
            {
                // Na volta do tê depois do joelho só o Tracar muda: estas já foram avaliadas.
                if(compacto && !teAposJoelho)
                {
                    foreach(var rede in RamalLateralMedido(bacia,caixa,cargaBacia,cargaCaixa,db,dc,qb,qc,lado,destino)) yield return rede;
                    foreach(var rede in BaciaSobreOColetor()) yield return rede;
                }
                // A bacia sem tê próprio, ventilada pelo tê da caixa, é opção ao lado da com tê (decisão do usuário de 18/12).
                foreach(var alternativa in JuncoesAntecipadas(bacia.SaidaMm,caixa.SaidaMm,c,u,destino.PontoMm,db,dc,qb,qc,lado,compacto,destino.RecuoCurva45Mm))
                foreach(bool baciaPelaCaixa in new[]{false,true})
                    foreach(var rede in Tracar(alternativa.Braco,2*db,false,alternativa.Tronco,alternativa.EixoBacia,baciaPelaCaixa))
                        yield return rede;
                yield break;
            }
            // Com a bacia sobre o coletor, a lateral da junção pode apontar para cima.
            // A descida entra a 45° e a caixa segue no tronco. Não há desvio em planta do DN maior.
            IEnumerable<List<TrechoSanitario>> BaciaSobreOColetor()
            {
                var b=bacia.SaidaMm;
                double det=Cross(c,u);
                if(Math.Abs(Math.Atan2(det,c.X*u.X+c.Y*u.Y)-lado*Math.PI/4)>Math.PI/360) yield break;
                double inicial=Cross(xy,u)/det, reta=Cross(c,xy)/det;
                double ateBacia=(destino.PontoMm.X-b.X)*u.X+(destino.PontoMm.Y-b.Y)*u.Y;
                if(inicial<dc || reta<=0 || ateBacia<=0 ||
                    Math.Abs((b.X-destino.PontoMm.X)*u.Y-(b.Y-destino.PontoMm.Y)*u.X)>2) yield break;
                // Reservas em eixo para o joelho, a tomada sem bucha e as bolsas da junção elevada.
                double braco=4.45*dc;
                if(reta-braco<3*db) yield break;
                // Preserve a inclinação do coletor e dê o saldo ao tubo DN menor, que
                // fica mais curto quando o Revit apara a tomada e a redução.
                double q=Math.Max((qb+.01)/100,quedaFinal);
                double qCaixa=100*(caixa.SaidaMm.Z-destino.PontoMm.Z-(reta-braco)*q)/(inicial+braco);
                if(qCaixa<qc || Math.Abs(Math.Atan(qCaixa/100)-Math.Atan(q))>TracadoRamal.LimiteDeAlinhamentoGraus*Math.PI/180) yield break;
                var curva=Avancar(caixa.SaidaMm,c.X,c.Y,inicial,qCaixa);
                var reducao=Avancar(curva,u.X,u.Y,braco,qCaixa);
                double inclinada=LigacaoCaixaSanitaria.InclinacaoA45(q);
                var tomadoC=Avancar(curva,u.X,u.Y,.42*braco,qCaixa);
                double nipleVertical=.4*db;
                double avancar=(b.Z-nipleVertical-destino.PontoMm.Z-ateBacia*q)/(inclinada-q);
                double final=ateBacia-avancar;
                if(avancar<=0 || final<2*db || reta-braco-final<1.5*db) yield break;
                var j=Avancar(destino.PontoMm,-u.X,-u.Y,final,-100*q);
                var joelho=new Ponto(b.X,b.Y,b.Z-nipleVertical);
                double compr=Medida.Comprimento(joelho,j);
                // A tomada fica a 2 DN da boca (NBR 8160), ao longo do tubo (niple e diagonal), com 1,65 DN até a junção.
                double ateTomada=2*db-nipleVertical;
                if(compr<ateTomada+1.65*db || nipleVertical+compr>DistanciaVentilada(db)) yield break;
                double f=ateTomada/compr;
                var tomadoB=new Ponto(joelho.X+(j.X-joelho.X)*f,joelho.Y+(j.Y-joelho.Y)*f,joelho.Z+(j.Z-joelho.Z)*f);
                foreach(int vento in new[]{1,-1})
                {
                    var rede=new List<TrechoSanitario>();
                    void Tubo(Ponto a,Ponto p,int dn,double uhc,int? id) =>
                        rede.Add(new TrechoSanitario(a,p,dn,uhc,TipoTrechoSanitario.Esgoto,id));
                    Tubo(b,joelho,db,cargaBacia,bacia.Id);
                    Tubo(joelho,tomadoB,db,cargaBacia,bacia.Id);
                    Tubo(tomadoB,j,db,cargaBacia,null);
                    Tubo(caixa.SaidaMm,curva,dc,cargaCaixa,caixa.Id);
                    Tubo(curva,tomadoC,dc,cargaCaixa,caixa.Id);
                    Tubo(tomadoC,reducao,dc,cargaCaixa,caixa.Id);
                    rede.Add(new TrechoSanitario(reducao,j,db,cargaCaixa,TipoTrechoSanitario.Esgoto,caixa.Id)
                        { ReducaoExcentricaMedida=true });
                    Tubo(j,destino.PontoMm,db,cargaBacia+cargaCaixa,null);
                    rede.Add(new TrechoSanitario(tomadoB,new Ponto(tomadoB.X,tomadoB.Y,tomadoB.Z+500),
                        DnVentilacao(cargaBacia, comBacia: true),cargaBacia,TipoTrechoSanitario.Ventilacao,bacia.Id));
                    Ventilar(tomadoC,-vento*u.Y,vento*u.X,Math.Max(50, DnVentilacao(cargaCaixa, comBacia: false)),cargaCaixa,caixa.Id,rede);
                    yield return rede;
                }
            }
            foreach(int dobra in new[]{0,1,-1})
            {
                double angulo=Math.Atan2(c.Y,c.X)+dobra*Math.PI/4;
                var v=new Ponto(Math.Cos(angulo),Math.Sin(angulo),0);
                double det=Cross(v,u),giro=Math.Atan2(det,v.X*u.X+v.Y*u.Y);
                if(Math.Abs(giro-lado*Math.PI/4)>Math.PI/360) continue;
                if(dobra==0)
                {
                    double l=Cross(xy,u)/det, fim=Cross(c,xy)/det;
                    if (l>=4*dc && fim>Medida.Epsilon)
                        foreach(var rede in Montar(new[]{caixa.SaidaMm,Centro(fim)},fim)) yield return rede;
                    continue;
                }
                // Com um joelho, a estação da junção no coletor fica livre. Ensaiar também
                // a estação que satisfaz exatamente a cota para os declives de referência.
                double detBraco=Cross(c,v);
                double a0=Cross(xy,v)/detBraco, b0=Cross(c,xy)/detBraco;
                double da=-Cross(u,v)/detBraco, dbeta=-Cross(c,u)/detBraco;
                double derivada=quedaFinal+qc/100*(da+dbeta);
                var estacoes=new List<double>{db/2d,db,2*db,4*db};
                if(Math.Abs(derivada)>1e-8)
                    estacoes.Add((caixa.SaidaMm.Z-destino.PontoMm.Z-qc/100*(a0+b0))/derivada);
                foreach(double fim in estacoes.Distinct())
                {
                    double inicial=a0+da*fim, final=b0+dbeta*fim;
                    if(fim<=Medida.Epsilon || inicial<4*dc || final<MinimoAteJuncao(dc)-1e-6) continue;
                    var curva=Avancar(caixa.SaidaMm,c.X,c.Y,inicial,0);
                    foreach(var rede in Montar(new[]{caixa.SaidaMm,curva,Centro(fim)},fim)) yield return rede;
                }
            }

            // Quando a direção inicial não chega à derivação por um único joelho, usa as mesmas
            // curvas de 45° das entradas de caixa, terminando no eixo correto da perna da junção.
            double anguloDoRamo=Math.Atan2(u.Y,u.X)-lado*Math.PI/4;
            var eixoDaPorta=new Ponto(-Math.Cos(anguloDoRamo),-Math.Sin(anguloDoRamo),0);
            double estacaoBacia=(destino.PontoMm.X-bacia.SaidaMm.X)*u.X+(destino.PontoMm.Y-bacia.SaidaMm.Y)*u.Y;
            foreach(double fim in new[]{db/2d,db,2d*db,4d*db,estacaoBacia-3*db}.Where(s=>s>Medida.Epsilon).Distinct())
            foreach(double reserva in new[]{2d*dc,3d*dc})
            {
                // Com o 1º trecho de pelo menos 4 DN, a tomada da caixa (mín(3 DN; metade dele)) fica a pelo menos 2 DN da boca (NBR 8160).
                // Na reserva de 3 DN, o último trecho recebe o que faltar para o mínimo até a junção: só falta no DN 40 (120 mm para 172).
                var braco=LigacaoCaixaSanitaria.CaminhoDe45(caixa.SaidaMm,Centro(fim),c,eixoDaPorta,dc,reserva,minimoInicial:4*dc,
                    minimoFinal:reserva>2*dc ? MinimoAteJuncao(dc) : 0);
                if(braco!=null && braco.Count>=4 && Medida.Horizontal(braco[braco.Count-2],braco.Last())>=MinimoAteJuncao(dc)-1e-6)
                    foreach(var rede in Montar(braco,fim)) yield return rede;
            }

            IEnumerable<List<TrechoSanitario>> Montar(IReadOnlyList<Ponto> bracoCaixa,double fim)
            {
                foreach(bool quedaNoBraco in new[]{false,true})
                    foreach(var rede in Tracar(bracoCaixa,fim,quedaNoBraco)) yield return rede;
            }

            IEnumerable<List<TrechoSanitario>> Tracar(IReadOnlyList<Ponto> bracoCaixa,double fim,bool quedaNoBraco,Ponto? eixoDaJuncao=null,Ponto? eixoDaBacia=null,
                bool baciaPelaCaixa=false)
            {
                // Servindo também a bacia, o ramal de ventilação da caixa vai a DN 50, ou 75 acima de 17 UHC (tabela 8).
                double cargaVentCaixa = baciaPelaCaixa ? cargaBacia + cargaCaixa : cargaCaixa;
                int dnVentCaixa = DnVentilacao(cargaVentCaixa, comBacia: baciaPelaCaixa);
                // A derivação do tê não passa do DN do ramal da caixa: o catálogo UnMEP não tem tê com ela maior.
                if(baciaPelaCaixa && dnVentCaixa>dc) yield break;
                double l=Enumerable.Range(1,bracoCaixa.Count-1).Sum(i=>Medida.Horizontal(bracoCaixa[i-1],bracoCaixa[i]));
                var tronco=eixoDaJuncao ?? u;
                var rumoBacia=eixoDaBacia ?? tronco;
                var montante=eixoDaJuncao.HasValue ? new Ponto(-rumoBacia.X,-rumoBacia.Y,0) : n;
                double cotaJuncao=eixoDaJuncao.HasValue ? bracoCaixa.Last().Z :
                    destino.PontoMm.Z+fim*quedaFinal+(eixoDeAproximacao.HasValue ? 2*destino.DnMm : 0);
                // Na porta lateral, a queda da peça já está na conta: o braço a declive vai só até a face dela.
                double Pretendida(double p) => (caixa.SaidaMm.Z-cotaJuncao-p*qb*Math.Sqrt(.5)/100)/(l-p);
                // O braço sai uniforme: a quebra fica na boca da caixa, não entre tubos, e não segue o limite da luva.
                bool Uniforme(double q) => q>=qc/100 && Math.Atan(q)-Math.Atan(qc/100)<=Math.PI/144;
                double porta=eixoDaBacia.HasValue ? 0 : PortaLateralDaJuncao(dc);
                // Se o braço inteiro até o centro sai uniforme, fica como antes: sem crédito, a junção gira até a declividade dele. O crédito
                // pede a junção copiada do exemplar já lançado (sem ele, o NewTeeFitting deixa o DN 50 a cerca de 1,5%).
                if(Uniforme(Pretendida(0))) porta=0;
                double declive=Uniforme(Pretendida(porta)) ? 100*Pretendida(porta) : qc;
                double primeiroCaixa=Medida.Horizontal(bracoCaixa[0],bracoCaixa[1]);
                double ateTomadaCaixa=Math.Min(3*dc,primeiroCaixa/2);
                var tomadaC=Avancar(caixa.SaidaMm,c.X,c.Y,ateTomadaCaixa,declive);
                var rumoDaTomada=c;
                int trechoDaTomada=1;
                if(teAposJoelho)
                {
                    // Só quando o tê centrado no 1º trecho não dá os 2 DN da NBR 8160. Com o tê de 27/86 mm, o joelho de 45° de 16 mm e a
                    // porta lateral de 99 mm, fica 1 cm de tubo entre as peças. Com 3,1 DN até o joelho, o tê fica no 1º trecho a 2 DN da
                    // boca: o lado longo para a caixa deixa 14 mm, e 2 DN, o lado curto e o joelho somam 143 mm (12 mm de tubo). Senão, fica
                    // a 2,25 DN do joelho e a pelo menos 2,75 DN (a reserva das bolsas da caixa) da junção. A montagem não move o tê.
                    double segundoCaixa=bracoCaixa.Count>2 ? Medida.Horizontal(bracoCaixa[1],bracoCaixa[2]) : 0;
                    if(Medida.Comprimento(caixa.SaidaMm,tomadaC)>=2*dc-1e-6) yield break;
                    if(bracoCaixa.Count>2 && primeiroCaixa>=3.1*dc-1e-6)
                    {
                        // O 2º trecho já comporta o joelho e a porta lateral: JuncoesAntecipadas não gera braço mais curto.
                        ateTomadaCaixa=2*dc;
                        tomadaC=Avancar(caixa.SaidaMm,c.X,c.Y,ateTomadaCaixa,declive);
                    }
                    else
                    {
                        ateTomadaCaixa=2.25*dc;
                        if(segundoCaixa<ateTomadaCaixa+ReservaLateralMm(dc)-1e-6) yield break;
                        rumoDaTomada=new Ponto((bracoCaixa[2].X-bracoCaixa[1].X)/segundoCaixa,(bracoCaixa[2].Y-bracoCaixa[1].Y)/segundoCaixa,0);
                        trechoDaTomada=2;
                        tomadaC=Avancar(new Ponto(bracoCaixa[1].X,bracoCaixa[1].Y,caixa.SaidaMm.Z-primeiroCaixa*declive/100),
                            rumoDaTomada.X,rumoDaTomada.Y,ateTomadaCaixa,declive);
                    }
                }
                // Com o tê como último nó antes da junção e a caixa na porta lateral, até o centro dela tem de caber o mínimo das peças. No 1º
                // trecho, o tê recua para a boca sem passar dos 2 DN da NBR 8160. Depois do joelho, ele já está no mínimo até o joelho, e a rota sai.
                // O tê que já está a menos de 2 DN da boca fica onde está: ConferirTomadas recusa a rota e dá a distância na mensagem.
                if(!quedaNoBraco && !eixoDaBacia.HasValue && trechoDaTomada==bracoCaixa.Count-1 &&
                    (trechoDaTomada>1 || Medida.Comprimento(caixa.SaidaMm,tomadaC)>=2*dc-1e-6))
                {
                    double falta=MinimoDoTeAteJuncao(dc,dnVentCaixa)-Medida.Horizontal(bracoCaixa[trechoDaTomada-1],bracoCaixa.Last())+ateTomadaCaixa;
                    if(falta>1e-6)
                    {
                        if(trechoDaTomada>1 || ateTomadaCaixa-falta<2*dc-1e-6) yield break;
                        ateTomadaCaixa-=falta;
                        tomadaC=Avancar(caixa.SaidaMm,c.X,c.Y,ateTomadaCaixa,declive);
                    }
                }
                // O eixo do último trecho, até o centro, desce menos que o anterior. Se essa quebra passar do que a luva monta, fica sem
                // crédito: a junção gira até a declividade do braço, como antes.
                double marcado=Medida.Horizontal(trechoDaTomada==bracoCaixa.Count-1 ? tomadaC : bracoCaixa[bracoCaixa.Count-2],bracoCaixa.Last());
                // A porta tem de caber no trecho marcado: senão, não há tubo até a face dela.
                if(marcado<=porta) porta=0;
                if(porta>0 && Math.Atan(declive/100)-Math.Atan(declive/100-CreditoDaPortaLateral(porta,declive,qb)/marcado) >
                    TracadoRamal.LimiteDeAlinhamentoGraus*Math.PI/180)
                {
                    double comCredito=declive;
                    porta=0;
                    declive=Uniforme(Pretendida(0)) ? 100*Pretendida(0) : qc;
                    tomadaC=new Ponto(tomadaC.X,tomadaC.Y,caixa.SaidaMm.Z-(caixa.SaidaMm.Z-tomadaC.Z)*declive/comCredito);
                }
                double excesso=caixa.SaidaMm.Z-l*declive/100-cotaJuncao;
                int trechoDeQueda=0;
                // A queda deixa pelo menos 2 DN de cada lado. No último trecho, o que vem depois dela tem de dar o mínimo até a junção.
                double DepoisDaQueda(int i,bool vertical) => i<bracoCaixa.Count-1 ? 2*dc : MinimoAteJuncao(dc,vertical);
                // A queda fica no ramal já ventilado, depois do tê.
                if(quedaNoBraco && excesso>=2*dc)
                    trechoDeQueda=Enumerable.Range(trechoDaTomada,bracoCaixa.Count-trechoDaTomada).FirstOrDefault(i=>
                        Medida.Horizontal(bracoCaixa[i-1],bracoCaixa[i]) >= 2*dc+DepoisDaQueda(i,true)+(i==trechoDaTomada ? ateTomadaCaixa : 0));
                if(quedaNoBraco && trechoDeQueda==0) yield break;
                var centro=bracoCaixa.Last();
                // Com a caixa na porta lateral, o ramal a declive vai só até a face da porta; dela ao centro, a queda é a da peça.
                double credito=trechoDeQueda==0 ? CreditoDaPortaLateral(porta,declive,qb) : 0;
                var j=new Ponto(centro.X,centro.Y,trechoDeQueda>0 ? cotaJuncao : caixa.SaidaMm.Z-l*declive/100+credito);
                var pes=new List<Ponto>{bacia.SaidaMm};
                if(eixoDaJuncao.HasValue)
                    foreach(double distancia in new[]{3d*db,3.5*db,4d*db,4.5*db,5d*db,5.5*db,6d*db})
                        pes.Add(Avancar(j,-rumoBacia.X,-rumoBacia.Y,distancia,0));
                foreach(var pe in pes)
                {
                    double desvioVertical=Medida.Horizontal(bacia.SaidaMm,pe);
                    if(bacia.SaidaMm.Z-j.Z-desvioVertical<(desvioVertical>0 ? 1.55 : 2)*db) continue;
                    double dx=j.X-pe.X, dy=j.Y-pe.Y;
                    double longitudinal=dx*rumoBacia.X+dy*rumoBacia.Y, transversal=Math.Abs(dx*rumoBacia.Y-dy*rumoBacia.X);
                    bool alinhada=longitudinal>=2*db && transversal<=2 &&
                        Math.Atan2(transversal,longitudinal)<=Math.PI/720;
                    foreach(int desvioBacia in alinhada ? new[]{0} : new[]{1,-1})
                    {
                        var planta=alinhada ? new List<Ponto>{pe,j} :
                            LigacaoCaixaSanitaria.CaminhoDe45(pe,j,null,montante,db,0,desvioBacia,resguardarFace:!eixoDaJuncao.HasValue,compacto:eixoDaJuncao.HasValue);
                        if(planta==null) continue;
                        double comprimento=Enumerable.Range(1,planta.Count-1).Sum(i=>Medida.Horizontal(planta[i-1],planta[i]));
                        double z=j.Z+comprimento*qb/100;
                        var inicio=new Ponto(pe.X,pe.Y,z);
                        double primeiro=Medida.Horizontal(inicio,planta[1]);
                        bool bracoReto=planta.Count==2;
                        double ateVent=Math.Min(3*db,!eixoDaJuncao.HasValue && bracoReto && primeiro<3*db ? db : primeiro/2);
                        // Sem tê na perna, não há reserva para ele: a distância ao tê da caixa fica para ConferirTomadas.
                        if(baciaPelaCaixa) ateVent=0;
                        else if(eixoDaJuncao.HasValue)
                        {
                            ateVent=Math.Min(ateVent,1.4*db);
                            if(Math.Min(ateVent,primeiro-ateVent)<1.4*db-1e-6) continue;
                        }
                        double descida=bacia.SaidaMm.Z-z;
                        // A conexão da bacia admite um primeiro niple vertical curto. A perna
                        // inferior entre joelho de 45 graus e curva de pé mantém pelo menos um DN.
                        double minimoVertical=desvioVertical>0 ? 1.55*db : 2*db;
                        if(descida-desvioVertical<minimoVertical || (desvioVertical>0 && desvioVertical < db) ||
                            descida+desvioVertical*(Math.Sqrt(2)-1)+ateVent*Math.Sqrt(1+qb*qb/10000)>DistanciaVentilada(db))
                            continue;
                        double ux=(planta[1].X-inicio.X)/primeiro, uy=(planta[1].Y-inicio.Y)/primeiro;
                        var tomadaB=Avancar(inicio,ux,uy,ateVent,qb);
                        var trechos=new List<TrechoSanitario>();
                        void Tubo(Ponto a,Ponto b,int dn,double carga,int? id) =>
                            trechos.Add(new TrechoSanitario(a,b,dn,carga,TipoTrechoSanitario.Esgoto,id));
                        if(desvioVertical>0)
                        {
                            double sobra=(descida-desvioVertical)/2;
                            double inferior=Math.Max(db,sobra);
                            var baixo=new Ponto(pe.X,pe.Y,inicio.Z+inferior);
                            var alto=new Ponto(bacia.SaidaMm.X,bacia.SaidaMm.Y,baixo.Z+desvioVertical);
                            Tubo(bacia.SaidaMm,alto,db,cargaBacia,bacia.Id);
                            Tubo(alto,baixo,db,cargaBacia,bacia.Id);
                            Tubo(baixo,inicio,db,cargaBacia,bacia.Id);
                        }
                        else Tubo(bacia.SaidaMm,inicio,db,cargaBacia,bacia.Id);
                        if(!baciaPelaCaixa) Tubo(inicio,tomadaB,db,cargaBacia,bacia.Id);
                        var anterior=baciaPelaCaixa ? inicio : tomadaB;
                        for (int i=1;i<planta.Count;i++)
                        {
                            z-=Medida.Horizontal(planta[i-1],planta[i])*qb/100;
                            var proximo=i==planta.Count-1 ? j : new Ponto(planta[i].X,planta[i].Y,z);
                            Tubo(anterior,proximo,db,cargaBacia,!bracoReto && i==1 ? (int?)bacia.Id : null);
                            anterior=proximo;
                        }
                        anterior=caixa.SaidaMm;
                        z=caixa.SaidaMm.Z;
                        for(int i=1;i<bracoCaixa.Count;i++)
                        {
                            if(i==trechoDaTomada)
                            {
                                Tubo(anterior,tomadaC,dc,cargaCaixa,caixa.Id);
                                anterior=tomadaC;
                            }
                            // Prumada baixa e pouco tubo após a junção: reservar a queda no ramal
                            // já ventilado e preservar as direções das bocas da caixa e do coletor.
                            if(i==trechoDeQueda)
                            {
                                var baseReta=bracoCaixa[i];
                                double ateFim=Medida.Horizontal(anterior,baseReta);
                                double uxReta=(baseReta.X-anterior.X)/ateFim, uyReta=(baseReta.Y-anterior.Y)/ateFim;
                                double diagonal=excesso/(1-declive/100);
                                if(ateFim < diagonal+2*dc+DepoisDaQueda(i,false)) diagonal=0;
                                // A queda fica no meio do trecho, ou antes do meio quando falta tubo depois dela.
                                double antes=Math.Min((ateFim-diagonal)/2,ateFim-diagonal-DepoisDaQueda(i,diagonal==0));
                                var alto=Avancar(anterior,uxReta,uyReta,antes,declive);
                                var baixo=diagonal>0 ? Avancar(alto,uxReta,uyReta,diagonal,100) :
                                    new Ponto(alto.X,alto.Y,alto.Z-excesso);
                                Tubo(anterior,alto,dc,cargaCaixa,caixa.Id);
                                Tubo(alto,baixo,dc,cargaCaixa,caixa.Id);
                                anterior=baixo;
                                z-=excesso;
                            }
                            z-=Medida.Horizontal(bracoCaixa[i-1],bracoCaixa[i])*declive/100;
                            var ponto=i==bracoCaixa.Count-1 ? j : new Ponto(bracoCaixa[i].X,bracoCaixa[i].Y,z);
                            if(eixoDaBacia.HasValue && i==bracoCaixa.Count-1)
                            {
                                double final=Medida.Horizontal(anterior,ponto);
                                if(final<3.2*db-1e-6) break;
                                var transicao=Avancar(ponto,-tronco.X,-tronco.Y,2.2*db,-declive);
                                Tubo(anterior,transicao,dc,cargaCaixa,caixa.Id);
                                Tubo(transicao,ponto,db,cargaCaixa,caixa.Id);
                            }
                            else
                            {
                                Tubo(anterior,ponto,dc,cargaCaixa,caixa.Id);
                                if(i==bracoCaixa.Count-1 && credito>0) trechos.Last().PortaLateralMm=porta;
                            }
                            anterior=ponto;
                        }
                        if(!anterior.Equals(j)) continue;
                        Tubo(j,Avancar(j,tronco.X,tronco.Y,fim,qb),db,cargaBacia+cargaCaixa,null);
                        foreach(int vb in baciaPelaCaixa ? new[]{0} : new[]{1,-1}) foreach(int vc in new[]{1,-1})
                        {
                            var rede=new List<TrechoSanitario>(trechos);
                            if(!baciaPelaCaixa) Ventilar(tomadaB,-vb*uy,vb*ux,DnVentilacao(cargaBacia, comBacia: true),cargaBacia,bacia.Id,rede);
                            var saidaDoTe = Ventilar(tomadaC, -vc*rumoDaTomada.Y, vc*rumoDaTomada.X, dnVentCaixa,
                                cargaVentCaixa, caixa.Id, rede);
                            // A marca da bacia vai no trecho que sai do tê da caixa.
                            if (baciaPelaCaixa) saidaDoTe.VentilaPecaId = bacia.Id;
                            yield return rede;
                        }
                    }
                }
            }
        }
    }
}
