using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

public static class TaskCommand
{
    public static string Run(UIApplication app, string pasta)
    {
        var dlls = File.ReadAllLines(Path.Combine(pasta,"binarios.txt")).Select(linha =>
        {
            var partes = linha.Split('|');
            var caminho = Path.Combine(pasta,partes[0]);
            var nome = AssemblyName.GetAssemblyName(caminho).FullName;
            var alvo = Guid.Parse(partes[1]);
            var dll = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => !a.IsDynamic && a.FullName==nome)
                ?? Assembly.Load(File.ReadAllBytes(caminho));
            if (dll.ManifestModule.ModuleVersionId != alvo) throw new InvalidDataException("Binário divergente do manifesto.");
            return dll;
        }).ToArray();
        ResolveEventHandler resolver = (s,e) => dlls.FirstOrDefault(d => d.FullName==e.Name);
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try { return AlcasNoRevit.Executar(app,pasta,dlls[1]); }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
    }
}

internal static class AlcasNoRevit
{
    public class Config
    {
        public string modelo {get;set;}
        public string planta {get;set;}
        public int[] aparelhos {get;set;}
        public int coluna {get;set;}
        public int receptor {get;set;}
        public int boca {get;set;}
    }

    const double Mm = 304.8;
    const double Graus = 180/Math.PI;
    const BindingFlags Instancia=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags Estatico=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    const string Espaco="TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.";
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=32000000};
    static object Campo(object o,string nome) { return o.GetType().GetProperty(nome,Instancia).GetValue(o,null); }
    static object[] Lista(object o,string campo) { return ((IEnumerable)Campo(o,campo)).Cast<object>().ToArray(); }
    static double[] Coordenadas(XYZ p) { return new[]{p.X*Mm,p.Y*Mm,p.Z*Mm}; }
    static XYZ Ponto(TrichesMEP.Hidro.Core.Geometria.Ponto p) { return new XYZ(p.X/Mm,p.Y/Mm,p.Z/Mm); }
    static double Elevacao(XYZ eixo) { return Math.Asin(Math.Max(-1,Math.Min(1,eixo.Normalize().Z)))*Graus; }
    static string Mensagem(Exception e) { return (e.InnerException??e).Message; }

    static Connector[] Portas(Element e)
    {
        var t=e as Pipe; var f=e as FamilyInstance;
        var cm=t!=null?t.ConnectorManager:(f!=null&&f.MEPModel!=null?f.MEPModel.ConnectorManager:null);
        if(cm==null) return new Connector[0];
        return cm.Connectors.Cast<Connector>().Where(p=>p.Domain==Domain.DomainPiping && p.ConnectorType==ConnectorType.End).ToArray();
    }
    static IEnumerable<Connector> Ligadas(Connector p)
    {
        return p.AllRefs.Cast<Connector>().Where(q=>q.Owner.Id!=p.Owner.Id && q.Domain==Domain.DomainPiping &&
            q.ConnectorType==ConnectorType.End && p.IsConnectedTo(q) && q.IsConnectedTo(p) && p.Origin.DistanceTo(q.Origin)*Mm<=.5);
    }
    static string Assinatura(Document doc,IEnumerable<int> ids)
    {
        return string.Join("|",ids.OrderBy(i=>i).SelectMany(i=>Portas(doc.GetElement(new ElementId(i))).OrderBy(p=>p.Id)
            .Select(p=>string.Format(CultureInfo.InvariantCulture,"{0}/{1}:{2:R}/{3:R}/{4:R}=",i,p.Id,p.Origin.X,p.Origin.Y,p.Origin.Z)+
                string.Join(",",Ligadas(p).Select(q=>q.Owner.Id+"/"+q.Id).OrderBy(s=>s)))));
    }

    // Uma extremidade fica alcançável somente por conectores físicos recíprocos. Parametrização,
    // proximidade em planta ou um sistema MEP em comum não contam como ligação.
    sealed class Boca
    {
        public XYZ posicao;
        public readonly HashSet<int> tubos=new HashSet<int>();
        public readonly List<Familia> familias=new List<Familia>();
    }
    sealed class Familia
    {
        public int id,simbolo;
        public string nome,classe;
        public double? elevacaoDaLateral,alturaSobreEixoMm,anguloEntrePassagemELateral,anguloCurva;
    }
    static Familia LerFamilia(FamilyInstance f)
    {
        var portas=Portas(f);
        var mec=f.MEPModel as MechanicalFitting;
        var ret=new Familia{id=f.Id.IntegerValue,simbolo=f.Symbol.Id.IntegerValue,nome=f.Symbol.FamilyName,
            classe=mec==null?"":mec.PartType.ToString()};
        if(portas.Length==2 && mec!=null && mec.PartType==PartType.Elbow)
            ret.anguloCurva=180-portas[0].CoordinateSystem.BasisZ.AngleTo(portas[1].CoordinateSystem.BasisZ)*Graus;
        if(portas.Length==3)
        {
            var par=(from i in Enumerable.Range(0,3) from j in Enumerable.Range(i+1,2-i)
                     let ang=portas[i].CoordinateSystem.BasisZ.AngleTo(portas[j].CoordinateSystem.BasisZ)
                     orderby ang descending select new{i,j,ang}).First();
            if(par.ang*Graus>175)
            {
                var lado=portas[3-par.i-par.j];
                var normal=lado.CoordinateSystem.BasisZ;
                var direta=(portas[par.j].Origin-portas[par.i].Origin).Normalize();
                var dist=(lado.Origin-portas[par.i].Origin).DotProduct(direta);
                var centro=portas[par.i].Origin+dist*direta;
                ret.alturaSobreEixoMm=(lado.Origin.Z-centro.Z)*Mm;
                ret.elevacaoDaLateral=Elevacao(normal);
                ret.anguloEntrePassagemELateral=Math.Min(direta.AngleTo(normal),direta.AngleTo(-normal))*Graus;
            }
        }
        return ret;
    }
    static void Explorar(Connector p,Boca boca,HashSet<int> visitadas,int origem)
    {
        foreach(var q in Ligadas(p))
        {
            int id=q.Owner.Id.IntegerValue;
            if(id==origem)continue;
            if(q.Owner is Pipe){boca.tubos.Add(id);continue;}
            var f=q.Owner as FamilyInstance;
            if(f==null || !visitadas.Add(id) || f.Category==null || f.Category.Id.IntegerValue!=(int)BuiltInCategory.OST_PipeFitting)continue;
            boca.familias.Add(LerFamilia(f));
            foreach(var outra in Portas(f).Where(r=>r.Id!=q.Id)) Explorar(outra,boca,visitadas,origem);
        }
    }
    sealed class Montagem : IDisposable
    {
        readonly Document doc;
        readonly HashSet<int> temporarios=new HashSet<int>();
        public Dictionary<int,Boca[]> tubos=new Dictionary<int,Boca[]>();
        public string erro;
        public Montagem(Document d){doc=d;doc.Application.DocumentChanged+=Capturar;}
        public void Dispose(){doc.Application.DocumentChanged-=Capturar;}
        void Capturar(object s,DocumentChangedEventArgs ev)
        {
            if(ev.Operation!=UndoOperation.TransactionCommitted||!doc.Equals(ev.GetDocument()))return;
            var nomes=ev.GetTransactionNames();
            if(nomes.Contains("Criar tubos temporários"))
                foreach(var id in ev.GetAddedElementIds()) if(doc.GetElement(id) is Pipe)temporarios.Add(id.IntegerValue);
            if(!nomes.Contains("Ensaiar chegada ao destino"))return;
            try
            {
                var dados=new Dictionary<int,Boca[]>();
                foreach(var id in temporarios)
                {
                    var t=doc.GetElement(new ElementId(id)) as Pipe;
                    if(t==null)continue;
                    dados[id]=Portas(t).Select(p=>{
                        var boca=new Boca{posicao=p.Origin};
                        Explorar(p,boca,new HashSet<int>(),id);
                        return boca;
                    }).ToArray();
                }
                tubos=dados;
            }
            catch(Exception ex){erro=Mensagem(ex);}
        }
    }

    static object Medir(Document doc,View vista,ImplantacaoSanitaria opcao,MethodInfo montar,Config c)
    {
        var topo=TopologiaConexoesSanitarias.Analisar(opcao.Rede.Trechos);
        var cron=Stopwatch.StartNew();
        using(var auditoria=new Montagem(doc))
        {
            var m=montar.Invoke(null,new object[]{doc,vista,opcao});
            cron.Stop();
            var eixos=Lista(m,"Tubos");
            var geometria=Lista(m,"Conexoes");
            var falhas=Lista(m,"Pendencias").Concat(Lista(m,"ImpedimentosDosDestinos")).Concat(Lista(m,"InterferenciasEstruturais"))
                .Select(x=>x.ToString()).ToList();
            if(auditoria.erro!=null)falhas.Add(auditoria.erro);
            var chegada=Lista(m,"DestinosConferidos").Select(x=>x.ToString()).ToArray();
            var estacaoReal=string.Format("destino {0}, boca {1}",c.receptor,c.boca);
            if(!chegada.Any(x=>x.Contains(estacaoReal)))falhas.Add("A chegada à boca escolhida não foi provada.");
            var eixosMedidos=new List<object>();
            for(int i=0;i<eixos.Length;i++)
            {
                var eixo=eixos[i];var segmento=topo.Segmentos[i].Trecho;
                var a=(XYZ)Campo(eixo,"Inicio");var b=(XYZ)Campo(eixo,"Fim");
                var dif=(b-a)*Mm; double h=Math.Sqrt(dif.X*dif.X+dif.Y*dif.Y);
                var ar=segmento.Tipo==TipoTrechoSanitario.Ventilacao;
                var queda=ar?dif.Z:-dif.Z; var minimo=ar||segmento.DnMm>=100?.01:.02;
                if(!(bool)Campo(eixo,"CobertoPelaCurva") && ((int)Campo(eixo,"InstanciaTemporariaId")<0 || queda-h*minimo<-.001))
                    falhas.Add("Falta de tubo ou queda insuficiente no segmento "+i+".");
                eixosMedidos.Add(new{i,segmento.PecaId,rede=segmento.Tipo.ToString(),segmento.DnMm,inicioMm=Coordenadas(a),fimMm=Coordenadas(b),
                    minimoPct=minimo*100,quedaMm=queda,projecaoMm=h});
            }
            var tomadas=new List<object>();
            foreach(var no in topo.Nos.Where(n=>n.Ventilacao))
            {
                var ar=no.Portas.Single(p=>topo.Segmentos[p.IndiceSegmento].Trecho.Tipo==TipoTrechoSanitario.Ventilacao);
                var idx=ar.IndiceSegmento;var seg=topo.Segmentos[idx].Trecho;
                var eixo=eixos[idx];var id=(int)Campo(eixo,"InstanciaTemporariaId");
                var ini=(XYZ)Campo(eixo,"Inicio");var fim=(XYZ)Campo(eixo,"Fim");
                Boca[] bocas;
                if(!auditoria.tubos.TryGetValue(id,out bocas)){falhas.Add("Tomada sem medição física: "+idx);continue;}
                var entrada=bocas.OrderBy(p=>p.posicao.DistanceTo(ini)).First();
                var saida=bocas.OrderBy(p=>p.posicao.DistanceTo(fim)).First();
                var teso=entrada.familias.FirstOrDefault(f=>f.elevacaoDaLateral.HasValue);
                bool ligada=no.Portas.Where(p=>p.IndiceSegmento!=idx).All(p=>entrada.tubos.Contains((int)Campo(eixos[p.IndiceSegmento],"InstanciaTemporariaId")));
                var joelho=saida.familias.FirstOrDefault(f=>f.anguloCurva.HasValue);
                var inclinacao=Elevacao(fim-ini);
                var fisico=teso==null?"sem tê":teso.elevacaoDaLateral>87&&inclinacao>87?"topo":
                    teso.elevacaoDaLateral>=43 && teso.elevacaoDaLateral<=47 && inclinacao>=43 && inclinacao<=47 &&
                    joelho!=null && Math.Abs(joelho.anguloCurva.Value-45)<=1.2 && saida.tubos.Count>0?"inclinado+45":"outra";
                var prop=seg.GetType().GetProperty("SaidaVentilacao");
                string solicitado=prop==null?"Original":prop.GetValue(seg,null).ToString();
                if(!ligada || teso==null || !(teso.alturaSobreEixoMm>0))falhas.Add("Tomada sem saída superior fisicamente ligada à passagem.");
                if((solicitado=="PeloTopo" && fisico!="topo") || (solicitado=="TeInclinadoComJoelho45" && fisico!="inclinado+45"))
                    falhas.Add("A geometria real da tomada difere da alternativa pedida.");
                if(teso!=null && !geometria.Any(f=>(int)Campo(f,"InstanciaTemporariaId")==teso.id && Campo(f,"Geometria")!=null))
                    falhas.Add("A família da tomada não consta na geometria da prévia.");
                if(fisico=="inclinado+45" && !geometria.Any(f=>(int)Campo(f,"InstanciaTemporariaId")==joelho.id && Campo(f,"Geometria")!=null))
                    falhas.Add("A família do joelho não consta na prévia.");
                tomadas.Add(new{seg.PecaId,segmento=idx,solicitado,fisico,ligada,elevacaoTuboGraus=inclinacao,te=teso,curva=joelho,
                    tuboSeguinte=saida.tubos.ToArray(),inicioMm=Coordenadas(ini),fimMm=Coordenadas(fim)});
            }
            return new{opcao.Nome,completa=falhas.Count==0&&tomadas.Count>0,chegada,temposMontagemMs=cron.Elapsed.TotalMilliseconds,
                tomadas,falhas,eixos=eixosMedidos,terminaisAr=opcao.Rede.Trechos.Where(t=>t.Tipo==TipoTrechoSanitario.Ventilacao&&
                    !opcao.Rede.Trechos.Any(outro=>outro.Tipo==t.Tipo&&outro.InicioMm.Equals(t.FimMm))).Select(t=>new{t.PecaId,p=Coordenadas(Ponto(t.FimMm))}).ToArray()};
        }
    }

    public static string Executar(UIApplication app,string pasta,Assembly addin)
    {
        var c=Json.Deserialize<Config>(File.ReadAllText(Path.Combine(pasta,"config.json")));
        var ativa=app.ActiveUIDocument;var vistaAnterior=ativa.ActiveGraphicalView.Id;
        var selecaoAnterior=ativa.Selection.GetElementIds().OrderBy(i=>i.IntegerValue).ToArray();
        var doc=app.Application.OpenDocumentFile(c.modelo);
        try
        {
            var ids=c.aparelhos.Concat(new[]{c.coluna,c.receptor}).Distinct().ToArray();
            var antes=Assinatura(doc,ids);var n0=new FilteredElementCollector(doc).WhereElementIsNotElementType().GetElementCount();
            var vista=new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Single(v=>!v.IsTemplate&&v.Name==c.planta);
            var peca=ColetorPecasSanitarias.LerSelecaoComBocas(doc,c.aparelhos.Select(i=>new ElementId(i)),null,null);
            var coluna=(Pipe)doc.GetElement(new ElementId(c.coluna));
            var ponto=((LocationCurve)coluna.Location).Curve.Evaluate(.5,true);
            var indicar=addin.GetType(Espaco+"DestinosDeDescarga").GetMethod("LerIndicacao",Estatico);
            Func<string,string[],int> escolher=(titulo,nomes)=>Array.FindIndex(nomes,x=>x.Contains("ID "+c.receptor+" "));
            var destino=(IReadOnlyList<DestinoSanitario>)indicar.Invoke(null,new object[]{doc,coluna,ponto,peca.Descargas,escolher});
            if(destino.Count!=1 || destino[0].ElementoId!=c.receptor || destino[0].ConectorId!=c.boca)
                throw new InvalidDataException("O clique na coluna resolveu outro destino.");
            peca.Contexto.Destinos=destino;
            var gerar=addin.GetType(Espaco+"DestinosVentilacao").GetMethods(Estatico).Single(m=>m.Name=="NoModelo"&&m.GetParameters().Length==3);
            var montar=addin.GetType(Espaco+"ConexoesDaPrevia").GetMethod("Capturar",Estatico);
            var opcoes=(IReadOnlyList<ImplantacaoSanitaria>)gerar.Invoke(null,new object[]{doc,peca.Descargas,peca.Contexto});
            var opcoesMedidas=opcoes.Select(op=>Medir(doc,vista,op,montar,c)).ToArray();
            var n1=new FilteredElementCollector(doc).WhereElementIsNotElementType().GetElementCount();
            var recebido=Assinatura(doc,ids);
            return Json.Serialize(new{build=addin.GetName().Version.ToString(),mvid=addin.ManifestModule.ModuleVersionId,doc.Title,
                c.aparelhos,c.coluna,c.receptor,c.boca,antes=n0,depois=n1,restaurado=n0==n1&&recebido==antes,
                vistaAtivaPreservada=app.ActiveUIDocument.Document.Equals(ativa.Document)&&ativa.ActiveGraphicalView.Id==vistaAnterior,
                selecaoPreservada=selecaoAnterior.SequenceEqual(ativa.Selection.GetElementIds().OrderBy(i=>i.IntegerValue)),opcoes=opcoesMedidas});
        }
        finally{doc.Close(false);}
    }
}
