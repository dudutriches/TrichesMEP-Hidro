using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.PosicionarConexaoDaPrevia;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class MontagemLateralMedida
    {
        const double Mm=304.8;
        private static XYZ Normal(Connector c)=>c.CoordinateSystem.BasisZ.Normalize();
        // Encontro do eixo da boca lateral com o da passagem, em pés desde a bolsa de entrada, no sentido do escoamento.
        private static double NoDaTomada(FamilyInstance f,int entrada,int lateral,XYZ jusante)
        {
            var w=Porta(f,lateral).Origin-Porta(f,entrada).Origin;var n=Normal(Porta(f,lateral));double c=n.DotProduct(jusante);
            return (w.DotProduct(jusante)-c*w.DotProduct(n))/(1-c*c);
        }
        internal static (Connector Entrada,Connector Saida,Connector Lateral)? Perfil(FamilyInstance f,bool tomada)
        {
            var p=ConexoesDaPrevia.PortasFisicas(f).ToArray();
            if(p.Length!=3||p.Any(c=>!DestinosDeDescarga.PortaRedonda(c)))return null;
            var par=(from a in p from b in p where a.Id<b.Id orderby Normal(a).DotProduct(Normal(b)) select (a,b)).First();
            if(Normal(par.a).DotProduct(Normal(par.b))>-.9999||Math.Abs(par.a.Radius-par.b.Radius)*Mm>.25)return null;
            var lado=p.Single(c=>c.Id!=par.a.Id&&c.Id!=par.b.Id);
            var entrada=Normal(par.a).DotProduct(Normal(lado))>Normal(par.b).DotProduct(Normal(lado))?par.a:par.b;
            double cos=Normal(entrada).DotProduct(Normal(lado));
            if(tomada?Math.Abs(cos)>.025:Math.Abs(cos-Math.Sqrt(.5))>.015)return null;
            return (entrada,entrada.Id==par.a.Id?par.b:par.a,lado);
        }
        internal static IEnumerable<FamilyInstance> Exemplares(Pipe p,double dn)
        {
            var doc=p.Document;var tipo=(PipeType)doc.GetElement(p.GetTypeId());var rpm=tipo.RoutingPreferenceManager;
            var grupo=RoutingPreferenceRuleGroupType.Junctions;var tipos=new HashSet<int>();
            for(int i=0;i<rpm.GetNumberOfRules(grupo);i++)
                using(var r=rpm.GetRule(grupo,i))
                {
                    bool serve=true;
                    for(int j=0;j<r.NumberOfCriteria;j++)using(var c=r.GetCriterion(j))
                        if(!(c is PrimarySizeCriterion sz)||dn/Mm<sz.MinimumSize-1e-8||dn/Mm>sz.MaximumSize+1e-8)serve=false;
                    if(serve&&doc.GetElement(r.MEPPartId) is FamilySymbol)tipos.Add(r.MEPPartId.IntegerValue);
                }
            foreach(var id in tipos)using(var filtro=new FamilyInstanceFilter(doc,new ElementId(id)))
            using(var col=new FilteredElementCollector(doc))
                foreach(var f in col.OfCategory(BuiltInCategory.OST_PipeFitting).WherePasses(filtro).OfType<FamilyInstance>())
                    if(f.MEPModel is MechanicalFitting)yield return f;
        }
        internal static PerfilJuncaoLateral Medir(Pipe receptor,IReadOnlyList<PecaSanitaria> pecas)
        {
            if(pecas.Count!=2)return null;
            var cx=pecas.FirstOrDefault(p=>p.Tipo==TipoPecaSanitaria.CaixaSifonada);
            if(cx==null||!(cx.DnMm>0)||!cx.DirecaoSaida.HasValue)return null;
            var eixo=((LocationCurve)receptor.Location).Curve.GetEndPoint(1)-((LocationCurve)receptor.Location).Curve.GetEndPoint(0);
            var saida=cx.DirecaoSaida.Value;
            var norma=eixo.X*eixo.X+eixo.Y*eixo.Y;
            if(norma<1e-8||Math.Abs(eixo.X*saida.Y-eixo.Y*saida.X)>Math.Sqrt(norma)*.018)return null;
            double db=receptor.Diameter*Mm,dc=cx.DnMm;
            var perfil=new PerfilJuncaoLateral{DnTronco=db,DnLateral=dc};
            foreach(bool vent in new[]{false,true})
            {
                foreach(var f in Exemplares(receptor,vent?dc:db))
                {
                    var portas=Perfil(f,vent);if(!portas.HasValue)continue;
                    var (entrada,coletor,lateral)=portas.Value;
                    if(Math.Abs(MontadorRamal.DnMm(entrada)-(vent?dc:db))>.5||Math.Abs(MontadorRamal.DnMm(lateral)-dc)>.5)continue;
                    var x=-Normal(coletor);var normal=Normal(lateral);var cos=x.DotProduct(normal);
                    var y=(normal-x*cos).Normalize();double corpo=(entrada.Origin-coletor.Origin).DotProduct(x)*Mm;
                    if(corpo<=0)continue;
                    if(vent){perfil.ComprimentoTomada=corpo;perfil.ExemplarVentCaixa=f.Id.IntegerValue;}
                    else
                    {
                        var rel=(lateral.Origin-coletor.Origin)*Mm;
                        perfil.FaceLateral=new Ponto(rel.DotProduct(x),rel.DotProduct(y),rel.DotProduct(x.CrossProduct(y)));
                        perfil.CossenoLateral=cos;perfil.ComprimentoTronco=corpo;perfil.ExemplarJuncao=f.Id.IntegerValue;
                    }
                    break;
                }
            }
            return perfil.ExemplarVentCaixa>0&&perfil.ExemplarJuncao>0?perfil:null;
        }

        internal static Dictionary<NoConexaoSanitaria,List<int>> Preparar(Document doc,ImplantacaoSanitaria opcao,
            TopologiaConexoesSanitarias topologia,Pipe[] tubos,out HashSet<int> curvasDeVentilacao)
        {
            curvasDeVentilacao=new HashSet<int>();
            var plano=opcao.Rede.Trechos.Select(t=>t.JuncaoMedida).FirstOrDefault(g=>g!=null);
            if(plano==null)return null;
            var destino=opcao.Rede.DestinosAtendidos.Single();var perfil=destino.PerfilLateral;
            var no=topologia.Nos.Single(n=>n.PontoMm.Equals(plano.Centro));
            var nos=topologia.Nos.Where(n=>n.Ventilacao).ToArray();
            if(perfil==null||nos.Length!=2||tubos.Any(t=>t==null))throw new InvalidOperationException("A junção medida exige tubos e tomadas para as duas peças.");
            var caixa=opcao.Pecas.Single(p=>p.Id==plano.IdCaixa);var centro=plano.Centro.EmPes();
            var direcaoTronco=(centro-plano.Saida.EmPes()).Normalize();
            var cx=caixa.SaidaMm.EmPes();var lateral=plano.FaceLateral.EmPes();
            var direcaoCx=(lateral-cx).Normalize();
            var pecas=new Dictionary<NoConexaoSanitaria,List<int>>();
            var encontros=new List<(int Segmento,bool Inicio,FamilyInstance F,int Boca)>();
            var saidasDeAr=new Dictionary<int,NoConexaoSanitaria>();
            FamilyInstance copiaDe(int id)
            {
                if(!(doc.GetElement(new ElementId(id)) is FamilyInstance fonte))throw new InvalidOperationException("O exemplar medido deixou de estar disponível.");
                var ids=ElementTransformUtils.CopyElement(doc,fonte.Id,centro+100*XYZ.BasisZ-fonte.GetTransform().Origin);
                doc.Regenerate();return ids.Select(doc.GetElement).OfType<FamilyInstance>().Single(f=>f.GetTypeId()==fonte.GetTypeId());
            }
            FamilyInstance jun=copiaDe(perfil.ExemplarJuncao);
            var (entrada,saida,braco)=Perfil(jun,false)??throw new InvalidOperationException("O perfil copiado perdeu a junção de redução.");
            int ej=entrada.Id,sj=saida.Id,lj=braco.Id;
            Alinhar(doc,jun,sj,-direcaoTronco);
            GirarAoRedorDaBoca(doc,jun,sj,Normal(Porta(jun,lj)),plano.NormalLateral.SemEscala());
            LevarBoca(doc,jun,sj,plano.Saida.EmPes());
            var real=Porta(jun,lj);var jusante=Porta(jun,sj);
            if(real.Origin.DistanceTo(lateral)*Mm>.5 || real.Origin.Z-real.Radius<jusante.Origin.Z-jusante.Radius-1e-7)
                throw new InvalidOperationException("As bolsas da junção mudaram ou a geratriz inferior sobe até a saída.");
            foreach(var p in no.Portas)
            {
                var t=topologia.Segmentos[p.IndiceSegmento].Trecho;
                encontros.Add((p.IndiceSegmento,p.NoInicio,jun,t.PecaId==caixa.Id?lj:p.NoInicio?sj:ej));
            }
            pecas[no]=new List<int>{jun.Id.IntegerValue};
            foreach(var v in nos)
            {
                var ramo=v.Portas.Single(p=>topologia.Segmentos[p.IndiceSegmento].Trecho.Tipo==TipoTrechoSanitario.Ventilacao);
                saidasDeAr.Add(ramo.IndiceSegmento,v);
                var ar = topologia.Segmentos[ramo.IndiceSegmento].Trecho;
                bool naCaixa=ar.PecaId==caixa.Id;
                var f=copiaDe(naCaixa?perfil.ExemplarVentCaixa:perfil.ExemplarJuncao);
                var (en,sa,la)=Perfil(f,naCaixa)??throw new InvalidOperationException("O exemplar não comporta a tomada de ventilação.");
                int e=en.Id,s=sa.Id,l=la.Id;
                var montante=v.Portas.Single(p=>!p.NoInicio&&p.IndiceSegmento!=ramo.IndiceSegmento);
                var prox=topologia.Segmentos[montante.IndiceSegmento].Trecho;
                var entradaDeAr=naCaixa?-direcaoCx:(prox.InicioMm.EmPes()-prox.FimMm.EmPes()).Normalize();
                var direcaoDaSaida = ar.SaidaVentilacao == SaidaDeVentilacao.Original ? XYZ.BasisZ :
                    (ar.FimMm.EmPes()-ar.InicioMm.EmPes()).Normalize();
                Alinhar(doc,f,s,-entradaDeAr);GirarAoRedorDaBoca(doc,f,s,Normal(Porta(f,l)),direcaoDaSaida);
                double tamanho=(Porta(f,e).Origin-Porta(f,s).Origin).DotProduct(entradaDeAr);
                // 2 DN (NBR 8160) e o máximo adotado da tabela 1, até o nó real do tê, ao longo do tubo desde a boca da peça.
                double ateNo=NoDaTomada(f,e,l,-entradaDeAr);
                double planejada=PlanejadorSanitario.AoLongoDoRamal(opcao.Rede.Trechos,ar.PecaId.GetValueOrDefault(),v.PontoMm,out double dnRamal)
                    ?? throw new InvalidOperationException("A tomada de ventilação não está no ramal da peça.");
                if(naCaixa)
                {
                    double disponivel = cx.DistanceTo(real.Origin) - tamanho;
                    PosicionarTomadaNaCaixa(doc, caixa, jun, f, (e, s, l), (cx, direcaoCx, disponivel),
                        ar, direcaoDaSaida, dnRamal, ateNo);
                }
                else
                {
                    LevarBoca(doc,f,s,v.PontoMm.EmPes()-entradaDeAr*tamanho/2);
                    // O corpo fica centrado no nó planejado; numa junção a 45° o encontro dos eixos cai fora do centro.
                    var encontro=Porta(f,e).Origin-entradaDeAr*ateNo;
                    var regra=PlanejadorSanitario.ConferirTomada(ar.PecaId.GetValueOrDefault(),dnRamal,
                        planejada-(encontro-v.PontoMm.EmPes()).DotProduct(entradaDeAr)*Mm);
                    if(regra!=null)throw new InvalidOperationException(regra);
                }
                foreach(var p in v.Portas)
                    encontros.Add((p.IndiceSegmento,p.NoInicio,f,p==ramo?l:p.NoInicio?s:e));
                pecas[v]=new List<int>{f.Id.IntegerValue};
            }
            LigarTubosAsBocas(doc, topologia, tubos, encontros);
            LigarEsperasDeVentilacao(doc, topologia, tubos, saidasDeAr, pecas, curvasDeVentilacao);
            return pecas;
        }

        private static void PosicionarTomadaNaCaixa(Document doc, PecaSanitaria caixa, FamilyInstance jun,
            FamilyInstance f, (int Entrada, int Saida, int Lateral) bocas, (XYZ Origem, XYZ Direcao, double Disponivel) ramal,
            TrechoSanitario ar, XYZ direcaoDaSaida, double dnRamal, double ateNo)
        {
            var (e, s, l) = bocas;
            var (cx, direcaoCx, disponivel) = ramal;
            string foraDaNorma=null;bool naNorma=false;
            if(disponivel<=2*doc.Application.ShortCurveTolerance)throw new InvalidOperationException("Falta comprimento de corte entre a tomada e a junção.");
            using(var tocaCaixa=new ElementIntersectsElementFilter(doc.GetElement(new ElementId(caixa.Id))))
            using(var tocaJuncao=new ElementIntersectsElementFilter(jun))
            using(var geometria=f.get_Geometry(new Options{DetailLevel=ViewDetailLevel.Fine}))
            {
                bool cabe=false;
                var corpos=CorpoImplantacao.Solidos(geometria,Transform.Identity).Where(p=>p.Item1.Volume>1e-10).ToArray();
                if(corpos.Length==0)throw new InvalidOperationException("A tomada de ventilação não possui sólidos para conferir a montagem.");
                var origem=Porta(f,e).Origin;
                var antes=Normal(Porta(f,l));var eixo=Normal(Porta(f,s));
                var radial=(antes-eixo*antes.DotProduct(eixo)).Normalize();
                var lateralDaTomada=direcaoCx.CrossProduct(XYZ.BasisZ).Normalize();
                var direcoes = ar.SaidaVentilacao == SaidaDeVentilacao.Original
                    ? new[]{0d,22.5,-22.5,45,-45}.Select(g => g*Math.PI/180)
                        .Select(rad => XYZ.BasisZ*Math.Cos(rad)+lateralDaTomada*Math.Sin(rad))
                    : new[]{direcaoDaSaida};
                // As frações, em todas as direções, vêm antes do corte que põe o nó a exatamente 2 DN da boca:
                // o Core aceita o tê encostado na face da junção.
                var fracoes=new[]{.5,.4,.6,.33,.67,.25,.75,.16,.84}.Select(fracao=>disponivel*fracao).ToArray();
                foreach(var (cortes,proposta) in new[]{fracoes,new[]{2*dnRamal/Mm-ateNo}}.SelectMany(c=>direcoes.Select(p=>(c,p))))
                {
                    var proj=(proposta-eixo*proposta.DotProduct(eixo)).Normalize();
                    double ang=Math.Atan2(eixo.DotProduct(radial.CrossProduct(proj)),radial.DotProduct(proj));
                    var giro=Transform.CreateRotationAtPoint(eixo,ang,origem);
                    var vAr=giro.OfVector(antes);
                    if(vAr.Z<.01*Math.Sqrt(vAr.X*vAr.X+vAr.Y*vAr.Y))continue;
                    foreach(double corte in cortes)
                    {
                        if(Math.Min(corte,disponivel-corte)<=doc.Application.ShortCurveTolerance)continue;
                        // O tubo da caixa é reto até a bolsa de entrada: o nó fica a corte + ateNo da boca.
                        var regra=PlanejadorSanitario.ConferirTomada(caixa.Id,dnRamal,(corte+ateNo)*Mm);
                        if(regra!=null){foraDaNorma=regra;continue;}
                        naNorma=true;
                        var ponto=cx+direcaoCx*corte;
                        var mover=Transform.CreateTranslation(ponto-origem).Multiply(giro);
                        if (InterfereComCaixaOuJuncao(doc, caixa, jun, corpos, mover)) continue;
                        GirarAoRedorDaBoca(doc,f,s,Normal(Porta(f,l)),proposta);
                        LevarBoca(doc,f,e,ponto);
                        if(tocaCaixa.PassesFilter(f)||tocaJuncao.PassesFilter(f))
                            throw new InvalidOperationException("A tomada montada interfere na caixa ou na junção.");
                        cabe=true;break;
                    }
                    if(cabe)break;
                }
                if(!cabe)throw new InvalidOperationException(foraDaNorma!=null && !naNorma ? foraDaNorma :
                    "O corpo da tomada de ventilação sobrepõe a caixa ou a junção nas posições que comportam os tubos.");
            }
        }

        private static bool InterfereComCaixaOuJuncao(Document doc, PecaSanitaria caixa, FamilyInstance jun,
            Tuple<Solid, Transform>[] corpos, Transform mover)
        {
            foreach(var corpo in corpos)
            {
                using(var solido=SolidUtils.CreateTransformed(corpo.Item1,mover.Multiply(corpo.Item2)))
                using(var filtro=new ElementIntersectsSolidFilter(solido))
                    if (filtro.PassesFilter(doc, new ElementId(caixa.Id)) || filtro.PassesFilter(jun)) return true;
            }
            return false;
        }

        private static void LigarTubosAsBocas(Document doc, TopologiaConexoesSanitarias topologia, Pipe[] tubos,
            IReadOnlyList<(int Segmento, bool Inicio, FamilyInstance F, int Boca)> encontros)
        {
            foreach(var g in encontros.GroupBy(p=>p.Segmento))
            {
                var segmento=topologia.Segmentos[g.Key];var t=segmento.Trecho;
                var a=t.InicioMm.EmPes();var b=t.FimMm.EmPes();
                foreach(var e in g)
                {
                    var boca=Porta(e.F,e.Boca);
                    if(e.Inicio)a=boca.Origin;else b=boca.Origin;
                    if(t.Tipo==TipoTrechoSanitario.Ventilacao && e.Inicio && !topologia.Nos.Any(n=>n.PontoMm.Equals(t.FimMm)))
                        b=a+Normal(boca)*t.InicioMm.EmPes().DistanceTo(t.FimMm.EmPes());
                }
                if((b-a).DotProduct(t.FimMm.EmPes()-t.InicioMm.EmPes())<=0||b.DistanceTo(a)<=doc.Application.ShortCurveTolerance)
                    throw new InvalidOperationException("O comprimento de corte não comporta as bolsas.");
                ((LocationCurve)tubos[g.Key].Location).Curve=Line.CreateBound(a,b);
            }
            doc.Regenerate();
            foreach(var e in encontros)
            {
                var b=Porta(e.F,e.Boca);var a=ConexoesDaPrevia.Ponta(tubos[e.Segmento],b.Origin);
                if(a.Origin.DistanceTo(b.Origin)*Mm>.01||Normal(a).AngleTo(-Normal(b))>1.2*Math.PI/180)
                    throw new InvalidOperationException("O tubo excede o alinhamento admitido para esta bolsa.");
                a.ConnectTo(b);
            }
            doc.Regenerate();
            foreach(var e in encontros)
            {
                var b=Porta(e.F,e.Boca);var a=ConexoesDaPrevia.Ponta(tubos[e.Segmento],b.Origin);
                if(!a.IsConnectedTo(b)||a.Origin.DistanceTo(b.Origin)*Mm>.01)throw new InvalidOperationException("A bolsa não manteve a ligação após a montagem.");
                ConexoesDaPrevia.ConferirDeclividade(tubos[e.Segmento],topologia.Segmentos[e.Segmento]);
            }
        }

        private static void LigarEsperasDeVentilacao(Document doc, TopologiaConexoesSanitarias topologia, Pipe[] tubos,
            Dictionary<int, NoConexaoSanitaria> saidasDeAr, Dictionary<NoConexaoSanitaria, List<int>> pecas,
            HashSet<int> curvasDeVentilacao)
        {
            foreach(var origem in saidasDeAr)
            {
                int i=origem.Key;
                var visitados=new HashSet<int>();
                while(visitados.Add(i))
                {
                    var trecho=topologia.Segmentos[i].Trecho;
                    if(topologia.Nos.Any(n=>n.PontoMm.Equals(trecho.FimMm)))break;
                    var seguir=Enumerable.Range(0,tubos.Length).Where(j=>topologia.Segmentos[j].Trecho.Tipo==TipoTrechoSanitario.Ventilacao &&
                        topologia.Segmentos[j].Trecho.InicioMm.Equals(trecho.FimMm)).ToArray();
                    if(seguir.Length==0)break;
                    if(seguir.Length!=1)throw new InvalidOperationException("A derivação da ventilação não tem uma junção definida.");
                    int jx=seguir[0];var abaixo=tubos[i];var acima=tubos[jx];
                    var livre=MontadorRamal.Pontas(abaixo).Single(p=>!p.IsConnected);
                    var fim=topologia.Segmentos[jx].Trecho.FimMm.EmPes();
                    if((fim-livre.Origin).Z<=0||livre.Origin.DistanceTo(fim)<=doc.Application.ShortCurveTolerance)
                        throw new InvalidOperationException("A espera de ventilação não tem subida e comprimento até o trecho seguinte.");
                    ((LocationCurve)acima.Location).Curve=Line.CreateBound(livre.Origin,fim);doc.Regenerate();
                    livre=MontadorRamal.Pontas(abaixo).Single(p=>!p.IsConnected);
                    var entradaSuperior=ConexoesDaPrevia.Ponta(acima,livre.Origin);
                    if(Normal(livre).AngleTo(-Normal(entradaSuperior))<=1.2*Math.PI/180)
                    {
                        livre.ConnectTo(entradaSuperior);doc.Regenerate();
                        if(!livre.IsConnectedTo(entradaSuperior)||livre.Origin.DistanceTo(entradaSuperior.Origin)*Mm>.01)
                            throw new InvalidOperationException("As pontas da emenda de ventilação não coincidem.");
                    }
                    else
                    {
                        var curva=doc.Create.NewElbowFitting(livre,entradaSuperior);doc.Regenerate();
                        if(curva==null || !new[]{abaixo,acima}.All(p=>MontadorRamal.Pontas(p).Any(a=>
                            ConexoesDaPrevia.PortasFisicas(curva).Any(b=>a.IsConnectedTo(b)&&a.Origin.DistanceTo(b.Origin)*Mm<.01))))
                            throw new InvalidOperationException("O joelho não ligou os dois tubos da espera de ventilação.");
                        pecas[origem.Value].Add(curva.Id.IntegerValue);
                        curvasDeVentilacao.Add(curva.Id.IntegerValue);
                    }
                    ConexoesDaPrevia.ConferirDeclividade(abaixo,topologia.Segmentos[i]);
                    ConexoesDaPrevia.ConferirDeclividade(acima,topologia.Segmentos[jx]);i=jx;
                }
            }
        }

        private static XYZ SemEscala(this Ponto p)=>new XYZ(p.X,p.Y,p.Z);
    }
}
