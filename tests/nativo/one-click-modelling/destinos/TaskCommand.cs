using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

public class TaskCommand
{
    public static string Run(UIApplication app,string root)
    {
        var builds=File.ReadAllLines(Path.Combine(root,"binarios.txt")).Select(l=>{
            var dados=l.Split('|');var file=Path.Combine(root,dados[0]);var nome=AssemblyName.GetAssemblyName(file);
            var all=AppDomain.CurrentDomain.GetAssemblies().Where(a=>!a.IsDynamic && a.FullName==nome.FullName).ToArray();
            if(all.Any(a=>a.ManifestModule.ModuleVersionId!=Guid.Parse(dados[1])))throw new Exception("Revisão em memória divergente.");
            return all.FirstOrDefault()??Assembly.Load(File.ReadAllBytes(file));
        }).ToArray();
        ResolveEventHandler resolver=(s,e)=>builds.FirstOrDefault(a=>a.FullName==e.Name);
        AppDomain.CurrentDomain.AssemblyResolve+=resolver;
        try{return new JavaScriptSerializer{MaxJsonLength=8000000}.Serialize(Bancada.Executar(app,root,builds));}
        finally{AppDomain.CurrentDomain.AssemblyResolve-=resolver;}
    }
}

public sealed class Caso
{
    public string nome {get;set;}
    public string documento {get;set;}
    public int[] aparelhos {get;set;}
    public int[][] destinos {get;set;}
    public int[][] origens {get;set;}
    public string copia {get;set;}
    public double elevarMm {get;set;}
    public bool liberarGruposNoControle {get;set;}
    public bool delimitarRecintoDeControle {get;set;}
    public int minimoDeOpcoesCompletas {get;set;}
    public string motivoEsperado {get;set;}
}

internal static class Bancada
{
    const double Mm=304.8;
    const BindingFlags Estatico=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    static Connector[] Portas(Element e)
    {
        var p=e as Pipe;var f=e as FamilyInstance;
        var m=p!=null?p.ConnectorManager:f.MEPModel.ConnectorManager;
        return m.Connectors.Cast<Connector>().Where(c=>c.Domain==Domain.DomainPiping && c.ConnectorType==ConnectorType.End).ToArray();
    }
    static XYZ Posicao(Element e,int boca){return Portas(e).Single(c=>c.Id==boca).Origin;}
    static Element Obter(Document d,int i){return d.GetElement(new ElementId(i));}
    static object Propriedade(object obj,string nome){return obj.GetType().GetProperty(nome,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(obj,null);}
    static int Total(Document d){return new FilteredElementCollector(d).WhereElementIsNotElementType().GetElementCount();}
    static void Desligar(Connector c)
    {
        if(!c.IsConnected)return;
        foreach(var v in c.AllRefs.Cast<Connector>().Where(v=>v.Owner.Id!=c.Owner.Id&&v.ConnectorType==ConnectorType.End&&c.IsConnectedTo(v)).ToArray())c.DisconnectFrom(v);
    }
    static string Topologia(Document d,IEnumerable<int> ids)
    {
        return string.Join("|",ids.Distinct().OrderBy(i=>i).SelectMany(i=>Portas(Obter(d,i)).OrderBy(c=>c.Id).Select(c=>i+"/"+c.Id+"="+
            string.Join(",",c.AllRefs.Cast<Connector>().Where(v=>v.Owner.Id!=c.Owner.Id&&v.ConnectorType==ConnectorType.End&&c.IsConnectedTo(v)).Select(v=>v.Owner.Id.IntegerValue+"/"+v.Id).OrderBy(v=>v))+"@"+c.Origin.ToString())));
    }
    sealed class UsarTipos : IDuplicateTypeNamesHandler
    {
        public DuplicateTypeAction OnDuplicateTypeNamesFound(DuplicateTypeNamesHandlerArgs args){return DuplicateTypeAction.UseDestinationTypes;}
    }
    static Element CopiarPonto(Document origem,int id,Document d,XYZ chegada)
    {
        var f=(FamilyInstance)Obter(origem,id);
        using(var opt=new CopyPasteOptions()){
            opt.SetDuplicateTypeNamesHandler(new UsarTipos());
            var ids=ElementTransformUtils.CopyElements(origem,new[]{f.Id},d,Transform.Identity,opt);
            d.Regenerate();
            var novo=ids.Select(d.GetElement).OfType<FamilyInstance>().Single(x=>x.Symbol.FamilyName==f.Symbol.FamilyName&&x.Name==f.Name);
            if(novo.Name.IndexOf("tanquinho",StringComparison.OrdinalIgnoreCase)>=0){
                novo.Symbol=(FamilySymbol)novo.Symbol.Duplicate("Ponto QA · Máquina de lavar roupa DN 50");
                d.Regenerate();
            }
            var con=Portas(novo).Single(c=>c.Shape==ConnectorProfileType.Round&&c.Radius*609.6>=39&&c.AssignedFlowDirection==FlowDirectionType.Out);
            ElementTransformUtils.MoveElement(d,novo.Id,chegada-con.Origin);d.Regenerate();
            return novo;
        }
    }
    public static object Executar(UIApplication app,string root,Assembly[] builds)
    {
        var ativa=app.ActiveUIDocument.Document; var caso=Json.Deserialize<Caso>(File.ReadAllText(Path.Combine(root,"config.json")));
        if(ativa.Title!=caso.documento||!ativa.Title.Contains("QA"))throw new Exception("Modelo ativo diferente da cópia de QA.");
        var idsMarcados=app.ActiveUIDocument.Selection.GetElementIds().ToArray();
        var d=ativa;
        if(!string.IsNullOrEmpty(caso.copia)){
            if(!Path.GetFileName(caso.copia).StartsWith("Leitura-"))throw new Exception("A bancada exige cópia de leitura.");
            var opt=new OpenOptions();
            using(var info=BasicFileInfo.Extract(caso.copia))if(info.IsWorkshared)opt.DetachFromCentralOption=DetachFromCentralOption.DetachAndPreserveWorksets;
            d=app.Application.OpenDocumentFile(ModelPathUtils.ConvertUserVisiblePathToModelPath(caso.copia),opt);
        }
        try{
            var idsCaso=caso.destinos.Select(x=>x[0]).Concat(d==ativa?caso.aparelhos:caso.origens.Select(x=>x[0])).ToArray();
            var antes=Topologia(d,idsCaso);int quantidade=Total(d);bool modificado=d.IsModified;
            var dados=new Dictionary<string,object>();dados["nome"]=caso.nome;dados["modelo"]=d.Title;
            dados["origensReferencia"]=caso.origens;dados["elevacaoDeControleMm"]=caso.elevarMm;
            dados["desagruparNoControle"]=caso.liberarGruposNoControle;
            dados["recintoDeControle"]=caso.delimitarRecintoDeControle;
            dados["build"]=builds.Select(a=>new{a.FullName,mvid=a.ManifestModule.ModuleVersionId}).ToArray();
            using(var grupo=new TransactionGroup(d,"QA · verificar destinos e reverter")){
                grupo.Start();
                try{
                    var pontos=new List<Element>();var terminais=new List<Element>();
                    using(var tx=new Transaction(d,"QA · liberar bocas para o estudo")){
                        tx.Start();
                        var grupos=caso.destinos.Select(p=>Obter(d,p[0]).GroupId).Where(id=>id!=ElementId.InvalidElementId).Distinct().ToArray();
                        dados["gruposDosDestinos"]=grupos.Select(id=>id.IntegerValue).ToArray();
                        if(caso.liberarGruposNoControle){
                            foreach(var id in grupos)((Group)d.GetElement(id)).UngroupMembers();
                            d.Regenerate();
                        }
                        for(int i=0;i<caso.aparelhos.Length;i++){
                            if(d==ativa){var f=Obter(d,caso.aparelhos[i]);foreach(var c in Portas(f))Desligar(c);pontos.Add(f);}
                            else{var s=caso.origens[i];pontos.Add(CopiarPonto(ativa,caso.aparelhos[i],d,Posicao(Obter(d,s[0]),s[1])));}
                        }
                        if(caso.delimitarRecintoDeControle){
                            var nivel=(Level)d.GetElement(pontos[0].LevelId);
                            var limite=pontos.Select(p=>((LocationPoint)p.Location).Point).ToArray();
                            var centro=new XYZ(limite.Average(p=>p.X),limite.Average(p=>p.Y),nivel.ProjectElevation);
                            var cantos=new[]{new XYZ(-7,-7,0),new XYZ(7,-7,0),new XYZ(7,7,0),new XYZ(-7,7,0)}.Select(p=>centro+p).ToArray();
                            var tipo=new FilteredElementCollector(d).OfClass(typeof(WallType)).Cast<WallType>().First(w=>w.Kind==WallKind.Basic);
                            for(int j=0;j<4;j++)Wall.Create(d,Line.CreateBound(cantos[j],cantos[(j+1)%4]),tipo.Id,nivel.Id,10,0,false,false);
                            d.Regenerate();
                        }
                        foreach(var par in caso.destinos){
                            var e=Obter(d,par[0]);Desligar(Portas(e).Single(c=>c.Id==par[1]));
                            if(caso.elevarMm!=0){foreach(var c in Portas(e))Desligar(c);ElementTransformUtils.MoveElement(d,e.Id,new XYZ(0,0,caso.elevarMm/Mm));}
                            terminais.Add(e);
                        }
                        if(tx.Commit()!=TransactionStatus.Committed)throw new Exception("Preparação recusada pelo Revit.");
                    }
                    var selecao=ColetorPecasSanitarias.LerSelecaoComBocas(d,pontos.Select(p=>p.Id),null,null);
                    dados["recintosIdentificados"]=selecao.Contexto.Ambientes.Count;
                    var ns="TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.";
                    Func<string,string[],int> escolher=(nome,rotulos)=>{
                        var par=caso.destinos.Single(x=>nome.Contains("ID "+x[0]+" "));
                        return Array.FindIndex(rotulos,r=>r.Contains("boca "+par[1]+" "));
                    };
                    selecao.Contexto.Destinos=(IReadOnlyList<DestinoSanitario>)builds[1].GetType(ns+"DestinosDeDescarga").GetMethod("Ler",Estatico)
                        .Invoke(null,new object[]{d,terminais,selecao.Descargas,escolher});
                    dados["origens"]=selecao.Descargas.Select(p=>new{p.Id,uso=p.Tipo.ToString(),p.DnMm,p.SaidaMm,p.DirecaoSaida}).ToArray();
                    dados["destinos"]=selecao.Contexto.Destinos.Select(t=>new{t.ElementoId,t.ConectorId,rede=t.Rede.ToString(),t.DnMm,t.PontoMm,t.DirecaoExterna}).ToArray();
                    dados["distanciasEmPlantaMm"]=selecao.Descargas.SelectMany(p=>selecao.Contexto.Destinos.Select(t=>new{p.Id,uso=p.Tipo.ToString(),t.ElementoId,rede=t.Rede.ToString(),mm=Math.Sqrt(Math.Pow(p.SaidaMm.X-t.PontoMm.X,2)+Math.Pow(p.SaidaMm.Y-t.PontoMm.Y,2))})).ToArray();
                    var metodo=builds[1].GetType(ns+"DestinosVentilacao").GetMethods(Estatico).Single(m=>m.Name=="NoModelo"&&m.GetParameters().Length==3);
                    try{
                        var opcoes=(IReadOnlyList<ImplantacaoSanitaria>)metodo.Invoke(null,new object[]{d,selecao.Descargas,selecao.Contexto});
                        View vista=d==ativa?app.ActiveUIDocument.ActiveGraphicalView:null;
                        if(!(vista is ViewPlan) && !(vista is View3D) && !(vista is ViewSection))
                            vista=new FilteredElementCollector(d).OfClass(typeof(View3D)).Cast<View3D>().First(v=>!v.IsTemplate&&!v.IsPerspective);
                        var capturar=builds[1].GetType(ns+"ConexoesDaPrevia").GetMethod("Capturar",Estatico);
                        var resultados=new List<object>();
                        int completas=0;
                        foreach(var o in opcoes){
                            var montagem=capturar.Invoke(null,new object[]{d,vista,o});
                            var destinos=(IReadOnlyList<string>)Propriedade(montagem,"DestinosConferidos");
                            var impedimentos=(IReadOnlyList<string>)Propriedade(montagem,"ImpedimentosDosDestinos");
                            var pendencias=(IReadOnlyList<string>)Propriedade(montagem,"Pendencias");
                            var tubos=((IEnumerable)Propriedade(montagem,"Tubos")).Cast<object>().ToArray();
                            var margens=new List<double>();
                            foreach(var tubo in tubos){
                                if((int)Propriedade(tubo,"InstanciaTemporariaId")<=0)continue;
                                var trecho=o.Rede.Trechos[(int)Propriedade(tubo,"IndiceTrecho")];
                                if(trecho.Tipo==TipoTrechoSanitario.Ventilacao)continue;
                                var delta=(XYZ)Propriedade(tubo,"Inicio")-(XYZ)Propriedade(tubo,"Fim");
                                var horizontal=Math.Sqrt(delta.X*delta.X+delta.Y*delta.Y)*Mm;
                                if(horizontal>0.001)margens.Add(delta.Z*Mm-horizontal*(trecho.DnMm>=100?.01:.02));
                            }
                            if(margens.Count>0 && margens.Min() < -0.001)throw new InvalidOperationException("Queda nativa insuficiente em "+o.Nome+": "+margens.Min()+" mm");
                            if(destinos.Count==caso.destinos.Length && impedimentos.Count==0 && pendencias.Count==0)completas++;
                            resultados.Add(new{o.Nome,o.JoelhosSaidaCaixas,esgotoM=o.ComprimentoEsgotoMm/1000,trechos=o.Rede.Trechos.Count,
                                gorduraM=o.ComprimentoDaRedeMm(TipoTrechoSanitario.Gordura)/1000,servicoM=o.ComprimentoDaRedeMm(TipoTrechoSanitario.Servico)/1000,
                                tubosConferidos=margens.Count,menorMargemQuedaMm=margens.Count==0?(double?)null:margens.Min(),
                                destinos,impedimentos,pendencias,conexoes=((IEnumerable)Propriedade(montagem,"Conexoes")).Cast<object>().Count(),
                                estrutura=Propriedade(montagem,"PendenciasEstruturais"),
                                choques=Propriedade(montagem,"InterferenciasEstruturais")});
                        }
                        dados["opcoes"]=resultados;
                        dados["opcoesCompletas"]=completas;
                    }catch(TargetInvocationException ex){if(!(ex.InnerException is ArgumentException))throw;dados["recusa"]=ex.InnerException.Message;}
                }finally{grupo.RollBack();}
            }
            dados["elementosAntes"]=quantidade;dados["elementosDepois"]=Total(d);
            bool preservado=antes==Topologia(d,idsCaso) && d.IsModified==modificado && quantidade==Total(d) &&
                new HashSet<ElementId>(idsMarcados).SetEquals(app.ActiveUIDocument.Selection.GetElementIds());
            if(!preservado)throw new Exception("O grupo de QA não restaurou o estado inicial.");
            if(caso.minimoDeOpcoesCompletas>0 && (!dados.ContainsKey("opcoesCompletas")||(int)dados["opcoesCompletas"]<caso.minimoDeOpcoesCompletas))throw new Exception("Faltam montagens completas. "+Json.Serialize(dados));
            if(!string.IsNullOrEmpty(caso.motivoEsperado) && (!dados.ContainsKey("recusa")||!(dados["recusa"] as string).Contains(caso.motivoEsperado)))throw new Exception("Motivo de recusa divergente. "+Json.Serialize(dados));
            dados["restaurado"]=true;return dados;
        }finally{if(d!=ativa)d.Close(false);}
    }
}
