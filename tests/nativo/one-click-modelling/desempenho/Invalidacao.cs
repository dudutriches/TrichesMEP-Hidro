using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

public static class TaskCommand
{
    public sealed class Caso {
        public string documento { get; set; }
        public int[] aparelhos { get; set; }
        public int[][] destinos { get; set; }
    }
    static void Exigir(bool condicao,string mensagem) { if(!condicao) throw new Exception(mensagem); }
    public static string Run(UIApplication app,string pasta) {
        var json=new JavaScriptSerializer();
        var caso=json.Deserialize<Caso>(File.ReadAllText(Path.Combine(pasta,"config.json")));
        var ui=app.ActiveUIDocument;
        var doc=ui.Document;
        var vista=ui.ActiveGraphicalView as ViewPlan;
        Exigir(vista!=null && doc.Title==caso.documento && doc.Title.Contains("QA"),"Abra a planta da cópia de QA indicada.");
        var bins=File.ReadAllLines(Path.Combine(pasta,"binarios.txt")).Select(l=>{
            var s=l.Split('|'); var mvid=Guid.Parse(s[1]); var caminho=Path.Combine(pasta,s[0]);
            return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a=>!a.IsDynamic && a.ManifestModule.ModuleVersionId==mvid) ??
                Assembly.Load(File.ReadAllBytes(caminho));
        }).ToArray();
        ResolveEventHandler resolver=(s,e)=>bins.FirstOrDefault(a=>a.FullName==e.Name);
        AppDomain.CurrentDomain.AssemblyResolve+=resolver;
        var janela=ui.GetOpenUIViews().Single(v=>v.ViewId==vista.Id);
        var janelasIniciais=new HashSet<ElementId>(ui.GetOpenUIViews().Select(v=>v.ViewId));
        var zoom=janela.GetZoomCorners();
        var inicial=ui.Selection.GetElementIds().ToArray();
        string numero=doc.ProjectInformation.Number;
        bool modificado=doc.IsModified;
        var ids=caso.aparelhos.Concat(caso.destinos.Select(d=>d[0])).Select(i=>new ElementId(i)).ToArray();
        var validacoes=new List<string>();
        string erro=null;
        try {
            var tipo=bins[1].GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.AparelhosDaUltimaPrevia",true);
            var metodo=tipo.GetMethod("Capturar",BindingFlags.NonPublic|BindingFlags.Static);
            var receptores=new int[0];
            Func<object> capturar=()=>metodo.Invoke(null,metodo.GetParameters().Length==4?
                new object[]{app,vista,caso.aparelhos,receptores}:new object[]{app,vista,caso.aparelhos});
            ui.Selection.SetElementIds(ids);
            object original=capturar();
            Exigir(ReferenceEquals(original,capturar()),"A seleção intacta perdeu as famílias capturadas.");
            validacoes.Add("repetição da mesma seleção");
            using(var grupo=new TransactionGroup(doc,"QA · invalidar capturas")) {
                grupo.Start();
                try {
                    using(var tx=new Transaction(doc,"QA · edição fora da ferramenta")) {
                        tx.Start();doc.ProjectInformation.Number=Guid.NewGuid().ToString("N");tx.Commit();
                    }
                    object editada=capturar();
                    Exigir(!ReferenceEquals(original,editada) && ReferenceEquals(editada,capturar()),"A edição manteve uma captura obsoleta.");
                    validacoes.Add("edição externa sem alterar a vista");
                    grupo.RollBack();
                    object revertida=capturar();
                    Exigir(!ReferenceEquals(editada,revertida) && doc.ProjectInformation.Number==numero,"O rollback manteve a captura da edição.");
                    validacoes.Add("reversão da edição");
                    original=revertida;
                } finally { if(grupo.GetStatus()==TransactionStatus.Started)grupo.RollBack(); }
            }
            janela.Zoom(1.2);
            object aproximada=capturar();
            Exigir(!ReferenceEquals(aproximada,original) && ReferenceEquals(aproximada,capturar()),"O zoom reutilizou a geometria anterior.");
            validacoes.Add("mudança de zoom");
            janela.ZoomAndCenterRectangle(zoom[0],zoom[1]);
            original=capturar();
            Exigir(!ReferenceEquals(aproximada,original),"O retorno da câmera reutilizou a captura do zoom.");
            validacoes.Add("retorno ao zoom inicial");
            ui.Selection.SetElementIds(caso.aparelhos.Select(i=>new ElementId(i)).ToArray());
            object outraSelecao=capturar();
            Exigir(!ReferenceEquals(outraSelecao,original),"A troca do destino selecionado manteve a entrada anterior.");
            validacoes.Add("mudança de seleção");
            using(var grupo=new TransactionGroup(doc,"QA · visibilidade da planta")) {
                grupo.Start();
                try {
                    using(var tx=new Transaction(doc,"QA · isolar aparelhos")) {
                        tx.Start();vista.IsolateElementsTemporary(ui.Selection.GetElementIds());tx.Commit();
                    }
                    Exigir(vista.IsTemporaryHideIsolateActive() && !ReferenceEquals(capturar(),capturar()),
                        "A representação foi reutilizada com isolamento temporário ativo.");
                    validacoes.Add("isolamento temporário");
                } finally { grupo.RollBack(); }
            }
            var tridimensional=new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>()
                .Where(v=>!v.IsTemplate && !v.IsPerspective).OrderByDescending(v=>janelasIniciais.Contains(v.Id)).ThenBy(v=>v.Id.IntegerValue).First();
            object emPlanta=capturar();
            try {
                ui.ActiveView=tridimensional;
                var entrada=tipo.GetField("_ultima",BindingFlags.Static|BindingFlags.NonPublic);
                Exigir(entrada.GetValue(null)==null,"A ativação de uma vista 3D manteve a captura da planta.");
                validacoes.Add("ativação de vista 3D");
            } finally {
                ui.ActiveView=vista;
                if(!janelasIniciais.Contains(tridimensional.Id)) {
                    var aberta=ui.GetOpenUIViews().FirstOrDefault(v=>v.ViewId==tridimensional.Id);
                    if(aberta!=null)aberta.Close();
                }
            }
            Exigir(!ReferenceEquals(emPlanta,capturar()),"A volta à planta recuperou uma captura anterior à mudança de vista.");
            validacoes.Add("retorno à planta");
        } catch(Exception ex) { erro=ex.ToString(); }
        finally {
            janela.ZoomAndCenterRectangle(zoom[0],zoom[1]);
            ui.Selection.SetElementIds(inicial);
            AppDomain.CurrentDomain.AssemblyResolve-=resolver;
        }
        var final=janela.GetZoomCorners();
        bool restaurado=final.Count==zoom.Count && final.Zip(zoom,(a,b)=>a.DistanceTo(b)).All(d=>d<1e-6) &&
            doc.IsModified==modificado && doc.ProjectInformation.Number==numero && !vista.IsTemporaryHideIsolateActive() &&
            new HashSet<ElementId>(inicial).SetEquals(ui.Selection.GetElementIds());
        return json.Serialize(new{doc.Title,restaurado,erro,validacoes});
    }
}
