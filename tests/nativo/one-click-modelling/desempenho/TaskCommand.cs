using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

public static class TaskCommand
{
    const BindingFlags Instancia = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    const BindingFlags Estatico = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
    public sealed class Caso {
        public string documento { get; set; }
        public int[] aparelhos { get; set; }
        public int[][] destinos { get; set; }
        public int rodadas { get; set; }
    }
    private sealed class Medicao : IExternalEventHandler {
        internal Action Proxima;
        public void Execute(UIApplication app) { Proxima(); }
        public string GetName() { return "QA · observar quadro da prévia"; }
    }
    static object Ler(object o,string nome) { return o.GetType().GetProperty(nome,Instancia).GetValue(o,null); }
    static IEnumerable<object> Lista(object o,string nome) { return ((IEnumerable)Ler(o,nome)).Cast<object>(); }
    static object UltimosAparelhos(Assembly addin) {
        var t=addin.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.AparelhosDaUltimaPrevia");
        if(t==null)return null;
        var ultima=t.GetField("_ultima",Estatico).GetValue(null);
        return ultima==null?null:t.GetField("_geometrias",Instancia).GetValue(ultima);
    }
    static string Diagnosticar(UIDocument ui,object sessao,PropertyInfo atual) {
        var previa=sessao.GetType().GetField("_previa",Instancia).GetValue(sessao);
        var montagem=Ler(sessao,"MontagemDesenhada");
        var vista=ui.ActiveGraphicalView;
        string quadro=Ler(sessao,"RevisaoDesenhada")+"/"+Ler(sessao,"RevisaoPreparada");
        var erros=Lista(montagem,"Pendencias").Concat(Lista(montagem,"ImpedimentosDosDestinos"));
        var servidor=(Autodesk.Revit.DB.DirectContext3D.IDirectContext3DServer)previa;
        var servico=(Autodesk.Revit.DB.ExternalService.MultiServerService)previa.GetType().GetField("_servico",Instancia).GetValue(previa);
        var janela=ui.GetOpenUIViews().SingleOrDefault(v=>v.ViewId==vista.Id);
        var caixa=servidor.GetBoundingBox(vista);
        return string.Format("sessão ativa={0}, vista={1}, quadro={2}, passes={3}, famílias={4}, conexões={5}, chegadas={6}, pendências=[{7}], erro gráfico={8}, servidor ativo={9}, elegível={10}, zoom={11}, limites={12}",
            ReferenceEquals(atual.GetValue(null,null),sessao),vista.Id,quadro,Ler(sessao,"PassesTransparentes"),
            Ler(sessao,"FamiliasDesenhadas"),Ler(sessao,"ConexoesDesenhadas"),Lista(montagem,"DestinosConferidos").Count(),
            string.Join(" | ",erros),Ler(previa,"Falha"),servico.GetActiveServerIds(vista.Document).Concat(servico.GetActiveServerIds()).Contains(servidor.GetServerId()),
            servidor.CanExecute(vista),janela==null?"sem janela":string.Join("/",janela.GetZoomCorners().Select(Ponto)),
            caixa==null?"sem limites":Ponto(caixa.MinimumPoint)+"/"+Ponto(caixa.MaximumPoint));
    }
    static string Ponto(XYZ p) {
        return string.Join(",", new[]{p.X,p.Y,p.Z}.Select(x=>Math.Round(x*304.8,3).ToString("F3",CultureInfo.InvariantCulture)));
    }
    static string Assinatura(object montagem) {
        var tubos = Lista(montagem,"Tubos").Select(t=>string.Join("|",Ler(t,"TipoId"),Ler(t,"SistemaId"),
            Ponto((XYZ)Ler(t,"Inicio")),Ponto((XYZ)Ler(t,"Fim"))));
        var conexoes = Lista(montagem,"Conexoes").Select(c=>string.Join("|",Ler(c,"SimboloId"),Ler(c,"Sistema"),
            string.Join(";",((IEnumerable<XYZ>)Ler(c,"Portas")).Select(Ponto))));
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",tubos.Concat(conexoes).OrderBy(x=>x,StringComparer.Ordinal))))).Replace("-","");
    }
    static string AssinaturaVisual(object sessao,object montagem) {
        var previa=sessao.GetType().GetField("_previa",Instancia).GetValue(sessao);
        var originais=(IEnumerable)previa.GetType().GetField("_familias",Instancia).GetValue(previa);
        var corpos=originais.Cast<object>().Select(x=>Ler(x,"Value")).Concat(Lista(montagem,"Conexoes").Select(c=>Ler(c,"Geometria")));
        var partes=new List<string>();
        foreach(var corpo in corpos)
            foreach(var tipo in new[]{"Arestas","Faces"}) {
                int n=tipo=="Arestas"?2:3;
                var pontos=((IEnumerable<XYZ>)Ler(corpo,tipo)).Select(Ponto).ToArray();
                for(int i=0;i<pontos.Length;i+=n) {
                    Array.Sort(pontos,i,n,StringComparer.Ordinal);
                    partes.Add(tipo+":"+string.Join(";",pontos,i,n));
                }
            }
        partes.Sort(StringComparer.Ordinal);
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",partes)))).Replace("-","");
    }
    public static string Run(UIApplication app,string pasta) {
        var json = new JavaScriptSerializer();
        var caso = json.Deserialize<Caso>(File.ReadAllText(Path.Combine(pasta,"config.json")));
        var ui = app.ActiveUIDocument;
        var doc = ui.Document;
        if(caso.documento!=doc.Title || !doc.Title.Contains("QA"))throw new Exception("Abra a cópia de QA indicada.");
        var builds = File.ReadAllLines(Path.Combine(pasta,"binarios.txt")).Select(l=>{
            var item=l.Split('|');var mvid=Guid.Parse(item[1]);var caminho=Path.Combine(pasta,item[0]);
            var nome=AssemblyName.GetAssemblyName(caminho).FullName;
            var carregados=AppDomain.CurrentDomain.GetAssemblies().Where(a=>!a.IsDynamic && a.FullName==nome).ToArray();
            if(carregados.Any(a=>a.ManifestModule.ModuleVersionId!=mvid))throw new Exception("Há outra compilação da mesma versão em memória.");
            return carregados.FirstOrDefault()??Assembly.Load(File.ReadAllBytes(caminho));
        }).ToArray();
        ResolveEventHandler resolver=(s,e)=>builds.FirstOrDefault(a=>a.FullName==e.Name);
        AppDomain.CurrentDomain.AssemblyResolve+=resolver;
        try { return Agendar(app,pasta,caso,ui,doc,builds,resolver,json); }
        catch { AppDomain.CurrentDomain.AssemblyResolve-=resolver; throw; }
    }
    static string Agendar(UIApplication app,string pasta,Caso caso,UIDocument ui,Document doc,Assembly[] builds,
        ResolveEventHandler resolver,JavaScriptSerializer json) {
        var marcados=ui.Selection.GetElementIds().ToArray();
        var vista=ui.ActiveGraphicalView.Id;
        var camera=ui.GetOpenUIViews().Single(v=>v.ViewId==vista).GetZoomCorners().ToArray();
        var antes=new FilteredElementCollector(doc).WhereElementIsNotElementType().GetElementCount();
        bool modificado=doc.IsModified;
        var amostras=new List<object>();
        var ids=caso.aparelhos.Concat(caso.destinos.Select(d=>d[0])).Select(i=>new ElementId(i)).ToArray();
        var executar=builds[1].GetType("TrichesMEP.Hidro.Comandos.OneClickModelling",true).GetMethod("Executar",Estatico);
        var tipo=builds[1].GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.SessaoImplantacao",true);
        var atual=tipo.GetProperty("Atual",Estatico);
        var pedir=tipo.GetMethod("Pedir",Instancia);
        var alternar=Enum.Parse(pedir.GetParameters()[0].ParameterType,"Alternar");
        if(atual.GetValue(null,null)!=null)throw new Exception("Encerre a prévia antes de medir.");
        int rodada=1,passo=0,n=0;
        object sessao=null,aparelhosAntes=null;
        bool reaproveitou=false;
        long anterior=0;
        var tempo=new Stopwatch();
        var medicao=new Medicao();
        var evento=ExternalEvent.Create(medicao);
        EventHandler<IdlingEventArgs> emIdle=(sender,e)=>{ e.SetRaiseWithoutDelay(); evento.Raise(); };
        medicao.Proxima=()=>{
            string erro=null;
            try {
                if(ui.ActiveGraphicalView.Id!=vista || !doc.Equals(app.ActiveUIDocument.Document))
                    throw new Exception("O documento ou a vista ativa mudou durante a medição.");
                if(sessao==null) {
                    ui.Selection.SetElementIds(ids);ui.RefreshActiveView();
                    aparelhosAntes=UltimosAparelhos(builds[1]);
                    tempo.Restart();executar.Invoke(null,new object[]{app});
                    sessao=atual.GetValue(null,null);
                    if(sessao==null)throw new Exception("Comando não abriu a prévia.");
                    n=Lista(sessao,"Opcoes").Count();
                    var previa=sessao.GetType().GetField("_previa",Instancia).GetValue(sessao);
                    reaproveitou=ReferenceEquals(aparelhosAntes,previa.GetType().GetField("_familias",Instancia).GetValue(previa));
                    if(n<2)throw new Exception("Escolha uma seleção com pelo menos duas configurações.");
                    anterior=0;
                }
                else if(!tempo.IsRunning) {
                    anterior=(long)Ler(sessao,"RevisaoDesenhada");
                    tempo.Restart();pedir.Invoke(sessao,new[]{alternar});
                }
                if(!ReferenceEquals(atual.GetValue(null,null),sessao) || tempo.Elapsed.TotalSeconds>45) {
                    var antesDoRefresh=Diagnosticar(ui,sessao,atual);
                    // Restaurar o desenho só como diagnóstico após reprovar a medição.
                    ui.RefreshActiveView();
                    throw new Exception("O quadro "+passo+" não chegou. "+antesDoRefresh+
                        ". Após atualizar a vista: "+Diagnosticar(ui,sessao,atual));
                }
                long desenhada=(long)Ler(sessao,"RevisaoDesenhada");
                if(desenhada<=anterior || desenhada!=(long)Ler(sessao,"RevisaoPreparada"))return;
                tempo.Stop();
                int indice=(int)Ler(sessao,"Indice"),familias=(int)Ler(sessao,"FamiliasDesenhadas");
                int conexoes=(int)Ler(sessao,"ConexoesDesenhadas");
                var montagem=Ler(sessao,"MontagemDesenhada");
                var destinos=Lista(montagem,"DestinosConferidos").Cast<string>().ToArray();
                if(indice!=passo%n || familias!=caso.aparelhos.Length || conexoes==0 || destinos.Length!=caso.destinos.Length ||
                    !caso.destinos.All(d=>destinos.Any(x=>x.Split('·').Any(parte=>parte.Trim()=="destino "+d[0]+", boca "+d[1]))) ||
                    Lista(montagem,"Pendencias").Any() || Lista(montagem,"ImpedimentosDosDestinos").Any())
                    throw new Exception("Quadro incompleto na configuração "+indice+".");
                amostras.Add(new{rodada,passo,indice,etapa=passo==0?"abertura":passo<n?"primeira troca":"revisita",
                    ms=tempo.Elapsed.TotalMilliseconds,reaproveitou,familias,conexoes,destinos,assinatura=Assinatura(montagem),
                    geometria=AssinaturaVisual(sessao,montagem)});
                if(++passo<n+2)return;
                ((IDisposable)sessao).Dispose();sessao=null;
                if(!new HashSet<ElementId>(ids).SetEquals(ui.Selection.GetElementIds()))
                    throw new Exception("A prévia não devolveu a seleção.");
                passo=0;
                if(++rodada<=Math.Max(caso.rodadas,1))return;
            } catch(Exception ex) { erro=ex.ToString(); }
            app.Idling-=emIdle;
            evento.Dispose();
            AppDomain.CurrentDomain.AssemblyResolve-=resolver;
            bool mesmaCamera=false,restaurado=false;
            try {
                if(sessao!=null)((IDisposable)sessao).Dispose();
                if(doc.IsValidObject && app.ActiveUIDocument!=null && doc.Equals(app.ActiveUIDocument.Document)) {
                    ui.Selection.SetElementIds(marcados);
                    var uiFinal=ui.GetOpenUIViews().SingleOrDefault(v=>v.ViewId==vista);
                    var cameraFinal=uiFinal==null ? null : uiFinal.GetZoomCorners();
                    mesmaCamera=cameraFinal!=null && camera.Length==cameraFinal.Count && camera.Zip(cameraFinal,(a,b)=>a.DistanceTo(b)).All(d=>d<1e-6);
                    restaurado=mesmaCamera && modificado==doc.IsModified && antes==new FilteredElementCollector(doc).WhereElementIsNotElementType().GetElementCount() &&
                        vista==ui.ActiveGraphicalView.Id && new HashSet<ElementId>(marcados).SetEquals(ui.Selection.GetElementIds());
                }
            } catch(Exception ex) {erro=(erro==null?"":erro+"\n")+ex;}
            var resultado=json.Serialize(new{Title=caso.documento,vista=vista.IntegerValue,restaurado,mesmaCamera,erro,mvid=builds[1].ManifestModule.ModuleVersionId,amostras});
            string tmp=Path.Combine(pasta,"resultado.tmp");
            File.WriteAllText(tmp,resultado);File.Move(tmp,Path.Combine(pasta,"resultado.json"));
        };
        app.Idling+=emIdle;
        return "agendado";
    }
}
