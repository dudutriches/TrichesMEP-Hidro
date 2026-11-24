using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

public class TaskCommand
{
    const double MmPorPe = 304.8;
    const BindingFlags Instancia = BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static int[] Inventario(Document doc)
    {
        return new FilteredElementCollector(doc).WhereElementIsNotElementType().ToElementIds()
            .Select(id => id.IntegerValue).OrderBy(id => id).ToArray();
    }
    static void Tx(Document d,string nome,Action a){
        using(var t=new Transaction(d,nome)){t.Start();a();if(t.Commit()!=TransactionStatus.Committed)throw new Exception(nome);}
    }
    static DirectShape Viga(Document d,XYZ min,XYZ max){
        var pontos=new[]{min,new XYZ(max.X,min.Y,min.Z),new XYZ(max.X,max.Y,min.Z),new XYZ(min.X,max.Y,min.Z)};
        var perfil=new CurveLoop();for(int i=0;i<4;i++)perfil.Append(Line.CreateBound(pontos[i],pontos[(i+1)%4]));
        using(var volume=GeometryCreationUtilities.CreateExtrusionGeometry(new[]{perfil},XYZ.BasisZ,max.Z-min.Z)){
            var ds=DirectShape.CreateElement(d,new ElementId(BuiltInCategory.OST_StructuralFraming));
            ds.SetShape(new GeometryObject[]{volume});return ds;
        }
    }
    static IEnumerable<XYZ> Extremos(GeometryElement g){
        foreach(var item in g){
            var gi=item as GeometryInstance;
            if(gi!=null){foreach(var x in Extremos(gi.GetInstanceGeometry()))yield return x;continue;}
            var s=item as Solid;if(s==null||s.Volume<=1e-10)continue;
            using(var box=s.GetBoundingBox())
                foreach(double x in new[]{box.Min.X,box.Max.X})foreach(double y in new[]{box.Min.Y,box.Max.Y})foreach(double z in new[]{box.Min.Z,box.Max.Z})
                    yield return box.Transform.OfPoint(new XYZ(x,y,z));
        }
    }
    class Medida {public string caso{get;set;} public string[] interferencias{get;set;} public string[] pendencias{get;set;}
        public bool completa{get;set;}public double? folgaMm{get;set;}}
    static Medida Medir(Type tipo,Document d,View v,IEnumerable<Element> elementos,string caso,bool montagemCompleta=true){
        var objeto=Activator.CreateInstance(tipo,true);
        tipo.GetMethod("Conferir",Instancia).Invoke(objeto,new object[]{d,elementos.ToArray(),new int[0],v,montagemCompleta});
        return new Medida{caso=caso,interferencias=((IEnumerable<string>)tipo.GetField("Interferencias",Instancia).GetValue(objeto)).ToArray(),
            pendencias=((IEnumerable<string>)tipo.GetField("Pendencias",Instancia).GetValue(objeto)).ToArray(),
            completa=(bool)tipo.GetProperty("Concluida",Instancia).GetValue(objeto,null),folgaMm=(double?)tipo.GetProperty("FolgaMm",Instancia).GetValue(objeto,null)};
    }
    public static string Run(UIApplication app,string root){
        var builds=File.ReadAllLines(Path.Combine(root,"binarios.txt")).Select(l=>{
            var a=l.Split('|');var p=Path.Combine(root,a[0]);var m=Guid.Parse(a[1]);
            var carregada=AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(c=>!c.IsDynamic && c.ManifestModule.ModuleVersionId==m);
            var dll=carregada??Assembly.Load(File.ReadAllBytes(p));
            if(dll.ManifestModule.ModuleVersionId!=m)throw new Exception("Build divergente do manifesto.");
            return dll;
        }).ToArray();
        var tipo=builds[1].GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.VigasDaPrevia",true);
        var d=app.ActiveUIDocument.Document;var v=d.ActiveView;
        var alvo=File.ReadAllText(Path.Combine(root,"documento.txt")).Trim();
        if(string.IsNullOrWhiteSpace(alvo)||!string.Equals(d.Title,alvo,StringComparison.Ordinal))
            throw new Exception("O documento ativo deve ser a cópia de QA indicada ao iniciar o teste.");
        var antes=Inventario(d);
        bool modificado=d.IsModified;
        var selecao=app.ActiveUIDocument.Selection.GetElementIds().Select(i=>i.IntegerValue).OrderBy(i=>i).ToArray();
        var cotovelo=new FilteredElementCollector(d).OfCategory(BuiltInCategory.OST_PipeFitting).WhereElementIsNotElementType().OfType<FamilyInstance>()
            .Where(f=>f.GroupId==ElementId.InvalidElementId && f.MEPModel is MechanicalFitting && ((MechanicalFitting)f.MEPModel).PartType==PartType.Elbow)
            .Select(f=>new{f,pipe=f.MEPModel.ConnectorManager.Connectors.Cast<Connector>().SelectMany(c=>c.AllRefs.Cast<Connector>()).Select(c=>c.Owner as Pipe)
                .FirstOrDefault(p=>p!=null && p.GroupId==ElementId.InvalidElementId && p.get_BoundingBox(null)!=null && ((LocationCurve)p.Location).Curve.Length>1)})
            .FirstOrDefault(par=>par.pipe!=null);
        if(cotovelo==null)throw new Exception("A bancada requer um joelho real ligado a um tubo de mais de 305 mm, ambos fora de grupos.");
        var linksApagados=new List<int>();var lista=new List<Medida>();
        string modeloLink=Path.Combine(root,"Viga_QA_"+Guid.NewGuid().ToString("N")+".rvt");
        int fonteId;
        using(var fonte=app.Application.NewProjectDocument(UnitSystem.Metric)){
            DirectShape ds=null;Tx(fonte,"Viga para QA",()=>ds=Viga(fonte,new XYZ(2,-.2,-.3),new XYZ(10,.2,.3)));fonteId=ds.Id.IntegerValue;
            fonte.SaveAs(modeloLink);fonte.Close(false);
        }
        var grupo=new TransactionGroup(d,"QA · viga host e vínculo transformado");
        int idViga=0,idLink=0; XYZ pontoTeste=null; double zMontado=0;
        Medida incompleta=null;
        try{
            grupo.Start();
            var mover=new XYZ(500,500,200);Pipe tubo=null;FamilyInstance joelho=null;
            Tx(d,"Copiar joelho e tubo de projeto",()=>{
                var ids=ElementTransformUtils.CopyElements(d,new[]{cotovelo.pipe.Id,cotovelo.f.Id},mover);
                tubo=ids.Select(d.GetElement).OfType<Pipe>().First(p=>p.GetTypeId()==cotovelo.pipe.GetTypeId());
                joelho=ids.Select(d.GetElement).OfType<FamilyInstance>().First(f=>f.GetTypeId()==cotovelo.f.GetTypeId());
            });
            var elementos=new Element[]{tubo,joelho};
            lista.Add(Medir(tipo,d,v,elementos,"estado original dos vínculos"));
            incompleta=Medir(tipo,d,v,elementos,"montagem marcada incompleta",false);
            Tx(d,"Isolar controle de geometria",()=>{
                foreach(var id in new FilteredElementCollector(d).OfClass(typeof(RevitLinkInstance)).OfType<RevitLinkInstance>()
                    .Where(link=>link.GetLinkDocument()==null).Select(link=>link.Id).ToArray()){linksApagados.Add(id.IntegerValue);d.Delete(id);}
            });
            var pontos=elementos.SelectMany(e=>Extremos(e.get_Geometry(new Options{DetailLevel=ViewDetailLevel.Fine}))).ToArray();
            var min=new XYZ(pontos.Min(p=>p.X)-.03,pontos.Min(p=>p.Y)-.03,pontos.Min(p=>p.Z)-.03);
            var max=new XYZ(pontos.Max(p=>p.X)+.03,pontos.Max(p=>p.Y)+.03,pontos.Max(p=>p.Z)+.03);
            zMontado=pontos.Max(p=>p.Z);
            DirectShape bloqueio=null;Tx(d,"Criar viga no hospedeiro",()=>bloqueio=Viga(d,min,max));idViga=bloqueio.Id.IntegerValue;
            lista.Add(Medir(tipo,d,v,elementos,"bloqueio no hospedeiro"));
            double deslocar=zMontado+7/MmPorPe-min.Z;
            Tx(d,"Erguer viga para folga de sete milímetros",()=>ElementTransformUtils.MoveElement(d,bloqueio.Id,XYZ.BasisZ*deslocar));
            lista.Add(Medir(tipo,d,v,elementos,"cruzamento apenas em planta · 7 mm"));
            Tx(d,"Elevar além de trezentos milímetros",()=>ElementTransformUtils.MoveElement(d,bloqueio.Id,XYZ.BasisZ*(500/MmPorPe)));
            lista.Add(Medir(tipo,d,v,elementos,"cruzamento apenas em planta · 507 mm"));
            var eixo=((LocationCurve)tubo.Location).Curve;
            pontoTeste=eixo.Evaluate(.5,true);
            Tx(d,"Inserir vínculo a noventa graus",()=>{
                var caminho=ModelPathUtils.ConvertUserVisiblePathToModelPath(modeloLink);
                using(var opts=new RevitLinkOptions(false)){
                    var result=RevitLinkType.Create(d,caminho,opts);
                    var link=RevitLinkInstance.Create(d,result.ElementId);idLink=link.Id.IntegerValue;
                    ElementTransformUtils.RotateElement(d,link.Id,Line.CreateBound(XYZ.Zero,XYZ.BasisZ),Math.PI/2);
                    ElementTransformUtils.MoveElement(d,link.Id,pontoTeste-link.GetTotalTransform().OfPoint(new XYZ(6,0,0)));
                }
            });
            lista.Add(Medir(tipo,d,v,elementos,"vínculo transladado e girado 90°"));
            var rumo=eixo.GetEndPoint(1)-eixo.GetEndPoint(0);
            var lado=new XYZ(-rumo.Y,rumo.X,0);
            var deslocamento=(lado.GetLength()>1e-6?lado.Normalize():XYZ.BasisX)*(3000/MmPorPe);
            Tx(d,"Mover vínculo a 3 metros",()=>ElementTransformUtils.MoveElement(d,new ElementId(idLink),deslocamento));
            lista.Add(Medir(tipo,d,v,elementos,"vínculo deslocado mais 3 m"));
        }finally{if(grupo.GetStatus()==TransactionStatus.Started)grupo.RollBack();grupo.Dispose();}
        var depois=Inventario(d);
        var rest=antes.SequenceEqual(depois) && v.Id==d.ActiveView.Id && d.IsModified==modificado &&
            selecao.SequenceEqual(app.ActiveUIDocument.Selection.GetElementIds().Select(i=>i.IntegerValue).OrderBy(i=>i));
        string marcaViga="viga "+idViga+" (";
        bool passou=rest && !incompleta.completa && !incompleta.folgaMm.HasValue && incompleta.pendencias.Any(p=>p.Contains("montagem")) &&
            lista[1].interferencias.Any(t=>t.StartsWith("Tubo") && t.Contains(marcaViga)) &&
            lista[1].interferencias.Any(t=>t.StartsWith("Conexão") && t.Contains(marcaViga)) &&
            lista[2].completa && lista[2].interferencias.Length==0 && Math.Abs((lista[2].folgaMm??-99)-7)<.01 &&
            lista[3].completa && lista[3].interferencias.Length==0 && Math.Abs((lista[3].folgaMm??-99)-300)<.01 &&
            lista[4].interferencias.Any(t=>t.Contains("Tubo") && t.Contains("["+idLink+"]") && t.Contains("viga "+fonteId)) &&
            lista[5].completa && lista[5].interferencias.Length==0 && Math.Abs((lista[5].folgaMm??-99)-300)<.01;
        return new JavaScriptSerializer().Serialize(new{passou,restaurado=rest,modelo=d.Title,vista=v.Id.IntegerValue,elementosAntes=antes.Length,
            elementosDepois=depois.Length,tuboFonte=cotovelo.pipe.Id.IntegerValue,joelhoFonte=cotovelo.f.Id.IntegerValue,familia=cotovelo.f.Symbol.FamilyName,
            tipoViga="DirectShape · OST_StructuralFraming", vigaHost=idViga,link=idLink,vigaNoLink=fonteId,linksDescarregadosRestaurados=linksApagados,
            mvid=builds[1].ManifestModule.ModuleVersionId,casos=lista,controleIncompleto=incompleta});
    }
}
