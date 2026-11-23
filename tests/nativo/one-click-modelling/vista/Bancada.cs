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
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

public static class TaskCommand
{
    public static string Run(UIApplication app, string pasta)
    {
        var linhas = File.ReadAllLines(Path.Combine(pasta, "build.txt"));
        if (linhas.Length != 2) throw new InvalidDataException("O manifesto deve identificar o Core e o add-in.");
        var dlls = linhas.Select(l => Carregar(pasta, l)).ToArray();
        ResolveEventHandler resolver=(s,e)=>dlls.FirstOrDefault(a=>a.FullName==e.Name);
        AppDomain.CurrentDomain.AssemblyResolve+=resolver;
        try { return new JavaScriptSerializer {MaxJsonLength=8000000}.Serialize(Bancada.Run(app,pasta,dlls)); }
        catch(TargetInvocationException e){throw e.InnerException??e;}
        finally {AppDomain.CurrentDomain.AssemblyResolve-=resolver;}
    }

    private static Assembly Carregar(string pasta, string linha)
    {
        var campos = linha.Split('|');
        Guid mvid;
        if (campos.Length != 2 || Path.GetFileName(campos[0]) != campos[0] || !Guid.TryParse(campos[1], out mvid))
            throw new InvalidDataException("Entrada inválida no manifesto do build.");
        string arquivo = Path.Combine(pasta, campos[0]);
        string nome = AssemblyName.GetAssemblyName(arquivo).FullName;
        var residentes = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a.FullName == nome).ToArray();
        var exata = residentes.Where(a => a.ManifestModule.ModuleVersionId == mvid)
            .OrderByDescending(a => !String.IsNullOrEmpty(a.Location)).FirstOrDefault();
        if (exata != null) return exata;
        if (residentes.Length != 0)
            throw new InvalidOperationException("O Revit já carregou " + nome + " com outro MVID; use um build de identidade distinta.");
        var carregada = Assembly.Load(File.ReadAllBytes(arquivo));
        if (carregada.ManifestModule.ModuleVersionId != mvid)
            throw new InvalidDataException("A DLL carregada diverge do manifesto: " + nome);
        return carregada;
    }
}

internal static partial class Bancada
{
    const BindingFlags Inst=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags Stat=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static void Exigir(bool p,string msg){if(!p)throw new InvalidOperationException(msg);}
    static object Prop(object s,string nome){return s.GetType().GetProperty(nome,Inst).GetValue(s,null);}
    static double[] Coord(Ponto p){return new[]{p.X,p.Y,p.Z};}
    static XYZ Pe(Ponto p){return new XYZ(p.X/304.8,p.Y/304.8,p.Z/304.8);}
    static UIView UIView(UIDocument ui){return ui.GetOpenUIViews().First(v=>v.ViewId==ui.ActiveGraphicalView.Id);}
    static int Contar(Document d){using(var f=new FilteredElementCollector(d))return f.WhereElementIsNotElementType().GetElementCount();}
    static Connector Saida(FamilyInstance f){return f.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Single(c=>c.Domain==Domain.DomainPiping && c.ConnectorType==ConnectorType.End && c.PipeSystemType==PipeSystemType.Sanitary && c.AssignedFlowDirection==FlowDirectionType.Out);}

    internal static object Run(UIApplication app,string pasta,Assembly[] dll)
    {
        var ui=app.ActiveUIDocument;
        Exigir(app.Application.VersionNumber=="2023" && ui!=null,"Abra a cópia QA no Revit 2023.");
        var d=ui.Document;
        Exigir(d.Title=="Urbita-Botao-R54-QA" && !d.IsLinked && !d.IsFamilyDocument &&
            d.PathName.Split(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar).Any(p=>p.StartsWith("qa-hidro-",StringComparison.OrdinalIgnoreCase)),
            "Abra a cópia QA correta do Urbitá.");
        Exigir(typeof(ContextoImplantacao).Assembly==dll[0] && typeof(ColetorPecasSanitarias).Assembly==dll[1],"A bancada resolveu outra instância do Core ou do add-in.");
        var tipo=dll[1].GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.SessaoImplantacao",true);
        bool ralo = File.ReadAllText(Path.Combine(pasta,"sonda.txt")).Trim()=="ralo";
        var chave=(ralo?"TrichesMEP.QA.Ralo.":"TrichesMEP.QA.Lados.")+dll[1].ManifestModule.ModuleVersionId.ToString();
        var dados=AppDomain.CurrentDomain.GetData(chave) as Dictionary<string,object>;
        var acao=File.ReadAllText(Path.Combine(pasta,"acao.txt")).Trim();
        object sess=tipo.GetProperty("Atual",Stat).GetValue(null,null);
        if(acao=="abrir")
        {
            Exigir(sess==null && dados==null,"Feche a bancada ou a sessão anterior.");
            Exigir(ui.ActiveGraphicalView is ViewPlan,"Inicie a bancada em uma planta.");
            dados=new Dictionary<string,object>{{"documento",d},{"pasta",Path.GetFullPath(pasta)},{"vista",d.ActiveView.Id},{"selecao",ui.Selection.GetElementIds().ToList()},{"camera",UIView(ui).GetZoomCorners().ToList()},{"mod",d.IsModified},{"quantidade",Contar(d)},{"vistasOriginais",ui.GetOpenUIViews().Select(v=>v.ViewId.IntegerValue).ToArray()}};
            AppDomain.CurrentDomain.SetData(chave,dados);
            try{
                object matriz=ralo?PrepararRalo(app,dados,dll[1],pasta):Preparar(d,dados,dll[1]);
                Mostrar(app,tipo,dados);
                return new {matriz,estado=Estado(tipo,ralo),mvid=dll.Select(a=>a.ManifestModule.ModuleVersionId.ToString()).ToArray(),rollback=Contar(d)==(int)dados["quantidade"] && d.IsModified==(bool)dados["mod"]};
            }catch{Restaurar(app,tipo,dados);AppDomain.CurrentDomain.SetData(chave,null);throw;}
        }
        if(dados!=null && !String.Equals((string)dados["pasta"],Path.GetFullPath(pasta),StringComparison.OrdinalIgnoreCase))dados=null;
        if(dados==null && (acao=="fechar" || acao=="voltar"))return new{ativa=false,bancadaIniciada=false};
        Exigir(dados!=null && d.Equals(dados["documento"]),"Nenhuma bancada deste build está em andamento no documento ativo.");
        if(acao=="estado")return Estado(tipo,ralo);
        if(acao=="proxima")
        {
            Exigir(sess!=null,"A sessão de prévia foi encerrada.");
            var pedir=tipo.GetMethod("Pedir",Inst);
            pedir.Invoke(sess,new object[]{Enum.Parse(pedir.GetParameters()[0].ParameterType,"Alternar")});
            return new{solicitada=true,estadoAnterior=Estado(tipo,ralo)};
        }
        if(acao=="abrir3d")
        {
            Exigir(ui.ActiveGraphicalView.Id==(ElementId)dados["vista"],"Abra a planta inicial antes da etapa 3D.");
            var abertas=ui.GetOpenUIViews().Select(v=>v.ViewId.IntegerValue).ToArray();
            var vista=new FilteredElementCollector(d).OfClass(typeof(View3D)).Cast<View3D>()
                .Where(v=>!v.IsTemplate && !v.IsPerspective && !v.IsSectionBoxActive).OrderByDescending(v=>abertas.Contains(v.Id.IntegerValue)).ThenByDescending(v=>v.Name=="{3D}").FirstOrDefault();
            Exigir(vista!=null,"Não há vista 3D ortográfica sem caixa de corte disponível.");
            if(sess!=null)((IDisposable)sess).Dispose();
            try{
                ui.ActiveView=vista;
                dados["vista3d"]=vista.Id; dados["camera3d"]=UIView(ui).GetZoomCorners().ToList();
                Mostrar(app,tipo,dados);
            }catch{Restaurar(app,tipo,dados);AppDomain.CurrentDomain.SetData(chave,null);throw;}
            return new {vista=ui.ActiveGraphicalView.Name,estado=Estado(tipo,ralo)};
        }
        if(acao=="fechar"||acao=="voltar")
        {
            Restaurar(app,tipo,dados);AppDomain.CurrentDomain.SetData(chave,null);
            var camera=UIView(ui).GetZoomCorners(); var orig=(List<XYZ>)dados["camera"];
            return new {vista=d.ActiveView.Name,vistaRestaurada=d.ActiveView.Id==(ElementId)dados["vista"],cameraErroPes=camera.Zip(orig,(a,b)=>a.DistanceTo(b)).Max(),
                selecaoRestaurada=new HashSet<ElementId>(ui.Selection.GetElementIds()).SetEquals((List<ElementId>)dados["selecao"]),
                mesmoModelo=Contar(d)==(int)dados["quantidade"] && d.IsModified==(bool)dados["mod"]};
        }
        throw new ArgumentException(acao);
    }

    static void Restaurar(UIApplication app,Type tipo,Dictionary<string,object> dados)
    {
        var ui=app.ActiveUIDocument;var d=ui.Document;
        var sess=tipo.GetProperty("Atual",Stat).GetValue(null,null) as IDisposable;if(sess!=null)sess.Dispose();
        if(dados.ContainsKey("camera3d") && ((int[])dados["vistasOriginais"]).Contains(((ElementId)dados["vista3d"]).IntegerValue)
           && ui.ActiveGraphicalView.Id==(ElementId)dados["vista3d"]){var c3=(List<XYZ>)dados["camera3d"];try{UIView(ui).ZoomAndCenterRectangle(c3[0],c3[1]);}catch(Autodesk.Revit.Exceptions.ArgumentsInconsistentException){ UIView(ui).ZoomToFit(); }}
        var vista=(ElementId)dados["vista"]; if(ui.ActiveGraphicalView.Id!=vista)ui.ActiveView=(View)d.GetElement(vista);
        if(dados.ContainsKey("vista3d")&&!((int[])dados["vistasOriginais"]).Contains(((ElementId)dados["vista3d"]).IntegerValue)){
            var v=ui.GetOpenUIViews().FirstOrDefault(w=>w.ViewId==(ElementId)dados["vista3d"]);if(v!=null)v.Close();}
        var c=(List<XYZ>)dados["camera"];UIView(ui).ZoomAndCenterRectangle(c[0],c[1]);
        ui.Selection.SetElementIds((List<ElementId>)dados["selecao"]);ui.RefreshActiveView();
    }
    static object Estado(Type tipo,bool ralo)
    {
        var s=tipo.GetProperty("Atual",Stat).GetValue(null,null);if(s==null)return new {ativa=false};
        var a=(ImplantacaoSanitaria)Prop(s,"Selecionada");
        var corpo=a.Pecas.Single(p=>p.Tipo==(ralo?TipoPecaSanitaria.RaloSifonado:TipoPecaSanitaria.CaixaSifonada));
        var centro=Coord(a.Posicoes.Single(p=>p.Id==corpo.Id).CentroPropostoMm);
        return new{ativa=true,nome=a.Nome,indice=Prop(s,"Indice"),revisao=Prop(s,"RevisaoDesenhada"),triangulos=Prop(s,"TriangulosDesenhados"),passes=Prop(s,"PassesTransparentes"),vista=Prop(s,"VistaDesenhada"),transparencia=Prop(s,"Transparencia"),tipoCorpo=corpo.Tipo.ToString(),posicaoCorpo=centro,caixa=ralo?null:centro,ralo=ralo?centro:null};
    }
    static void Mostrar(UIApplication app,Type tipo,Dictionary<string,object> dados)
    {
        var ui=app.ActiveUIDocument;var vista=ui.ActiveGraphicalView;
        var op=(IReadOnlyList<ImplantacaoSanitaria>)dados["opcoes"];
        var pontos=op.SelectMany(o=>o.Posicoes.SelectMany(p=>p.ContornoPropostoMm).Concat(o.Rede.Trechos.SelectMany(t=>new[]{t.InicioMm,t.FimMm}))).Select(Pe).ToArray();
        XYZ x=vista.RightDirection.Normalize(),y=vista.UpDirection.Normalize(),z=vista.ViewDirection.Normalize();
        var u=pontos.Select(x.DotProduct).ToArray();var v=pontos.Select(y.DotProduct).ToArray();
        var h=z*z.DotProduct(pontos[0]);double m=0.8;
        UIView(ui).ZoomAndCenterRectangle(h+x*(u.Min()-m)+y*(v.Min()-m),h+x*(u.Max()+m)+y*(v.Max()+m));
        tipo.GetMethod("Iniciar",Stat).Invoke(null,new object[]{app,op});
    }
    static XYZ CentroLivre(Document d,XYZ preferencia)
    {
        var vista=d.ActiveView; var crop=vista.CropBox;bool usar= vista.CropBoxActive && crop!=null;
        var ocupadas=new FilteredElementCollector(d).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
            .Where(f=>f.Category!=null && new[]{BuiltInCategory.OST_PlumbingFixtures,BuiltInCategory.OST_MechanicalEquipment,BuiltInCategory.OST_PipeAccessory}.Contains((BuiltInCategory)f.Category.Id.IntegerValue))
            .Select(f=>f.Location as LocationPoint).Where(f=>f!=null).Select(f=>f.Point).ToArray();
        var origens=new List<XYZ>{preferencia};
        if(usar)origens.Add(crop.Transform.OfPoint((crop.Min+crop.Max)*0.5));
        foreach(var o in origens)
        foreach(double r in new[]{0d,8,16,24,32,48,64,96})
        foreach(int xx in new[]{1,-1,0})foreach(int yy in new[]{1,-1,0})
        {
            var p=new XYZ(o.X+xx*r,o.Y+yy*r,preferencia.Z);
            if(usar && new[]{new XYZ(-9,-9,0),new XYZ(-9,9,0),new XYZ(9,-9,0),new XYZ(9,9,0)}.Any(delta=>{
                var q=crop.Transform.Inverse.OfPoint(p+delta); return q.X<crop.Min.X||q.X>crop.Max.X||q.Y<crop.Min.Y||q.Y>crop.Max.Y;}))continue;
            if(ocupadas.All(q=>Math.Abs(q.Z-p.Z)>10||Math.Abs(q.X-p.X)>9||Math.Abs(q.Y-p.Y)>9))return p;
        }
        throw new InvalidOperationException("A planta não comporta uma bancada QA de 5 m livre de aparelhos.");
    }
    static object Preparar(Document d,Dictionary<string,object> dados,Assembly produto)
    {
        var vaso=(FamilyInstance)d.GetElement(new ElementId(14207197));var caixa=(FamilyInstance)d.GetElement(new ElementId(14129775));
        Exigir(vaso!=null && caixa!=null && vaso.LevelId==caixa.LevelId,"Famílias reais da bancada ou pavimento divergentes.");
        var nivel=(Level)d.GetElement(caixa.LevelId);
        var baseQa=CentroLivre(d,Saida(caixa).Origin);
        var esquinas=new[]{new XYZ(-8,-8,0),new XYZ(8,-8,0),new XYZ(8,8,0),new XYZ(-8,8,0)}
            .Select(delta=>new XYZ(baseQa.X,baseQa.Y,nivel.ProjectElevation)+delta).ToArray();
        var ids=new List<ElementId>();var paredes=new List<ElementId>();string ambiente=null,metodo=null;object registro=null;
        using(var grupo=new TransactionGroup(d,"QA One Click · comparação de lados"))
        {
            Exigir(grupo.Start()==TransactionStatus.Started,"Transação de QA indisponível.");
            try{
                using(var tx=new Transaction(d,"Bancada QA temporária: quatro paredes e duas peças"))
                {
                    tx.Start();
                    var tipo=new FilteredElementCollector(d).OfClass(typeof(WallType)).Cast<WallType>().First(w=>w.Kind==WallKind.Basic);
                    for(int i=0;i<4;i++) paredes.Add(Wall.Create(d,Line.CreateBound(esquinas[i],esquinas[(i+1)%4]),tipo.Id,nivel.Id,10,0,false,false).Id);
                    var fontes=new[]{vaso,caixa};var destinos=new[]{baseQa+new XYZ(0,0,0.5),baseQa+new XYZ(3,3,0)};
                    for(int i=0;i<2;i++){var f=fontes[i];ids.Add(ElementTransformUtils.CopyElement(d,f.Id,destinos[i]-Saida(f).Origin).Single(id=>d.GetElement(id).GetTypeId()==f.GetTypeId()));}
                    Exigir(tx.Commit()==TransactionStatus.Committed,"A bancada não pôde ser criada.");
                }
                var selecao=ColetorPecasSanitarias.LerSelecao(d,ids);
                if(selecao.Contexto.Ambientes.Count!=1 || selecao.Contexto.Ambientes[0].Paredes.Count<4)
                {
                    using(var tx=new Transaction(d,"Delimitar ambiente de QA nas quatro paredes físicas"))
                    {tx.Start();var room=d.Create.NewRoom(nivel,new UV(baseQa.X,baseQa.Y));Exigir(room!=null,"O Revit não criou o Room provisório.");room.Name="Banheiro QA";Exigir(tx.Commit()==TransactionStatus.Committed,"O Room temporário não foi aceito.");}
                    selecao=ColetorPecasSanitarias.LerSelecao(d,ids);metodo="Room e quatro paredes físicas";
                }else metodo="Quatro paredes físicas";
                var recinto=selecao.Contexto.Ambientes.SingleOrDefault();Exigir(recinto!=null && paredes.All(id=>recinto.Paredes.Any(p=>p.Id==id.IntegerValue)),"O perímetro não identificou as quatro paredes: "+selecao.Contexto.Motivo);
                ambiente=recinto.Id;
                var inf=produto.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.DestinosVentilacao",true);
                var opcoes=(IReadOnlyList<ImplantacaoSanitaria>)inf.GetMethods(Stat).Single(m=>m.Name=="NoModelo"&&m.GetParameters().Length==3).Invoke(null,new object[]{d,selecao.Descargas,selecao.Contexto});
                var g=selecao.Contexto.Geometrias.Single(p=>p.Id==ids[0].IntegerValue);var frente=g.Frente.Value;
                var mov=opcoes.Where(o=>!o.Existente).ToArray();
                var resumo=new List<object>();
                foreach(string lado in new[]{"direita","esquerda"})
                {
                    var o=mov.FirstOrDefault(v=>v.Nome.Contains(lado));Exigir(o!=null,"O produto não gerou "+lado+" — "+String.Join(" | ",opcoes.First().Pendencias));
                    var p=o.Posicoes.Single(t=>t.Id==ids[1].IntegerValue);var pc=o.Pecas.Single(t=>t.Id==p.Id);
                    double lateral=(p.CentroPropostoMm.X-g.CentroMm.X)*frente.Y-(p.CentroPropostoMm.Y-g.CentroMm.Y)*frente.X;
                    Exigir(p.Movida && lateral*(lado=="direita"?1:-1)>0 && p.ContornoPropostoMm.Count>=3 && pc.Entradas.Count==7,"Deslocamento do corpo ou bocas não confere: "+lado);
                    var t0=o.Rede.Trechos.FirstOrDefault(t=>t.PecaId==pc.Id && t.Tipo==TipoTrechoSanitario.Esgoto && t.InicioMm.Equals(pc.SaidaMm));
                    Exigir(t0!=null && o.Rede.Trechos.Any(t=>t.PecaId==pc.Id&&t.Tipo==TipoTrechoSanitario.Ventilacao),"Falta ligação ou ventilação no lado "+lado);
                    resumo.Add(new{lado,nome=o.Nome,indice=opcoes.ToList().IndexOf(o),centroOriginal=Coord(p.CentroOriginalMm),centroProposto=Coord(p.CentroPropostoMm),lateralMm=lateral,saida=Coord(pc.SaidaMm),inicioRede=Coord(t0.InicioMm),entradas=pc.Entradas.Count,vertices=p.ContornoPropostoMm.Count,trechos=o.Rede.Trechos.Count});
                }
                dados["opcoes"]=opcoes;
                registro=new{metodo,ambiente,idsDasParedes=paredes.Select(p=>p.IntegerValue).ToArray(),idsFontes=new[]{vaso.Id.IntegerValue,caixa.Id.IntegerValue},idsCopias=ids.Select(p=>p.IntegerValue).ToArray(),contornos=recinto.ContornosMm.Count,total=opcoes.Count,lados=resumo,origem=Coord(g.CentroMm),frente=Coord(frente)};
            }
            finally{Exigir(grupo.RollBack()==TransactionStatus.RolledBack,"O grupo da bancada não desfez.");}
        }
        Exigir(paredes.Concat(ids).All(id=>d.GetElement(id)==null)&&Contar(d)==(int)dados["quantidade"]&&d.IsModified==(bool)dados["mod"],"A bancada não restaurou a cópia do modelo.");
        return registro;
    }
}
