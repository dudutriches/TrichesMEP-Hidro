using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Comandos;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

public static class TaskCommand
{
    public static string Run(UIApplication app,string root)
    {
        var builds=File.ReadAllLines(Path.Combine(root,"build.txt")).Select(s=>{
            var p=s.Split('|');var id=Guid.Parse(p[1]);var nome=AssemblyName.GetAssemblyName(Path.Combine(root,p[0]));
            var presentes=AppDomain.CurrentDomain.GetAssemblies().Where(a=>!a.IsDynamic && a.FullName==nome.FullName).ToArray();
            if(presentes.Any(a=>a.ManifestModule.ModuleVersionId!=id))throw new Exception("Build residente divergente: "+nome);
            return presentes.FirstOrDefault()??Assembly.Load(File.ReadAllBytes(Path.Combine(root,p[0])));
        }).ToArray();
        ResolveEventHandler resolver=(s,e)=>builds.FirstOrDefault(a=>a.FullName==e.Name);
        AppDomain.CurrentDomain.AssemblyResolve+=resolver;
        try {return new JavaScriptSerializer{MaxJsonLength=8000000}.Serialize(Comercial.Run(app,root,builds));}
        finally {AppDomain.CurrentDomain.AssemblyResolve-=resolver;}
    }
}

internal static class Comercial
{
    const double Mm=304.8;
    const BindingFlags Stat=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    const BindingFlags Inst=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static object Get(object x,string k){return x.GetType().GetProperty(k,Inst).GetValue(x,null);}
    static void Ver(bool ok,string mensagem){if(!ok)throw new InvalidOperationException(mensagem);}
    static double[] P(XYZ p){return new[]{p.X*Mm,p.Y*Mm,p.Z*Mm};}
    static XYZ Pes(Ponto p){return new XYZ(p.X/Mm,p.Y/Mm,p.Z/Mm);}
    static Connector[] Portas(FamilyInstance f){return f.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Where(c=>c.Domain==Domain.DomainPiping && c.ConnectorType==ConnectorType.End).ToArray();}
    static Connector Saida(FamilyInstance f){return Portas(f).Single(c=>c.PipeSystemType==PipeSystemType.Sanitary && c.AssignedFlowDirection==FlowDirectionType.Out);}
    static FamilyInstance Copiar(Document d,FamilyInstance f,XYZ ponto)
    {
        var ids=ElementTransformUtils.CopyElement(d,f.Id,ponto-Saida(f).Origin);d.Regenerate();
        return ids.Select(d.GetElement).OfType<FamilyInstance>().Single(x=>x.GetTypeId()==f.GetTypeId());
    }
    static FamilyInstance Lavatorio(Document d,FamilyInstance original,Connector entrada,double distancia,double altura)
    {
        var u=entrada.CoordinateSystem.BasisZ;var horizontal=new XYZ(u.X,u.Y,0).Normalize();
        var ponto=entrada.Origin+horizontal*(distancia/Mm)+XYZ.BasisZ*(altura/Mm);
        var f=Copiar(d,original,ponto);
        var dir=Saida(f).CoordinateSystem.BasisZ;
        if(Math.Abs(dir.Z)<0.9){
            var giro=Math.Atan2(-horizontal.Y,-horizontal.X)-Math.Atan2(dir.Y,dir.X);
            ElementTransformUtils.RotateElement(d,f.Id,Line.CreateBound(ponto,ponto+XYZ.BasisZ),giro);d.Regenerate();
        }
        Ver(Saida(f).Origin.DistanceTo(ponto)<1/Mm,"A boca do lavatório deslocou na rotação.");
        return f;
    }
    static int Total(Document d){using(var f=new FilteredElementCollector(d))return f.WhereElementIsNotElementType().GetElementCount();}
    static string Assinatura(IEnumerable<FamilyInstance> originais)
    {
        return String.Join("|",originais.SelectMany(f=>Portas(f).OrderBy(c=>c.Id).Select(c=>f.Id+"/"+c.Id+"@"+
            String.Join(",",P(c.Origin).Select(v=>v.ToString("R",CultureInfo.InvariantCulture)))+"="+
            String.Join(",",c.AllRefs.Cast<Connector>().Where(n=>n.Owner.Id!=f.Id && n.ConnectorType==ConnectorType.End &&
                n.Domain==Domain.DomainPiping && c.IsConnectedTo(n)).Select(n=>n.Owner.Id+"/"+n.Id).OrderBy(s=>s)))));
    }
    static Pipe Tubo(Document d,Pipe modelo,ElementId sistema,ElementId nivel,XYZ a,XYZ b,double dn)
    {
        var tubo=Pipe.Create(d,sistema,modelo.GetTypeId(),nivel,a,b);
        tubo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(dn/Mm);d.Regenerate();return tubo;
    }
    static bool Ligado(Connector porta,Pipe tubo){return porta.AllRefs.Cast<Connector>().Any(c=>c.Owner.Id==tubo.Id && c.ConnectorType==ConnectorType.End && porta.IsConnectedTo(c));}
    static object Sess(Type sess){return sess.GetProperty("Atual",Stat).GetValue(null,null);}
    sealed class Falhas : IFailuresPreprocessor
    {
        internal readonly List<string> Registro=new List<string>();
        public FailureProcessingResult PreprocessFailures(FailuresAccessor a)
        {
            bool erro=false;
            foreach(var f in a.GetFailureMessages()){
                var grau=f.GetSeverity();Registro.Add(grau+" "+f.GetFailureDefinitionId().Guid+" "+f.GetDescriptionText());
                if(grau==FailureSeverity.Warning)a.DeleteWarning(f);else erro=true;
            }
            return erro?FailureProcessingResult.ProceedWithRollBack:FailureProcessingResult.Continue;
        }
    }
    static void Confirmar(Transaction tx,List<string> registro)
    {
        var f=new Falhas();
        using(var o=tx.GetFailureHandlingOptions())tx.SetFailureHandlingOptions(o.SetFailuresPreprocessor(f).SetClearAfterRollback(true));
        var status=tx.Commit();registro.AddRange(f.Registro);
        Ver(status==TransactionStatus.Committed,tx.GetName()+": "+status+" "+String.Join(" | ",f.Registro));
    }
    static void Fechar(Type sess){var s=Sess(sess) as IDisposable;if(s!=null)s.Dispose();}
    static UIView U(UIDocument ui){return ui.GetOpenUIViews().Single(v=>v.ViewId==ui.ActiveGraphicalView.Id);}
    static void Enquadrar(UIDocument ui,IEnumerable<XYZ> pontos,double margem)
    {
        var vista=ui.ActiveGraphicalView;
        var x=vista.RightDirection.Normalize();var y=vista.UpDirection.Normalize();var z=vista.ViewDirection.Normalize();
        var p=pontos.ToArray();var u=p.Select(x.DotProduct).ToArray();var v=p.Select(y.DotProduct).ToArray();
        var plano=z*z.DotProduct(p[0]);
        U(ui).ZoomAndCenterRectangle(plano+x*(u.Min()-margem)+y*(v.Min()-margem),plano+x*(u.Max()+margem)+y*(v.Max()+margem));
        ui.RefreshActiveView();
    }
    static XYZ CentroLivre(Document d,XYZ preferencia)
    {
        var vista=d.ActiveView;var crop=vista.CropBox;bool recortar=vista.CropBoxActive && crop!=null;
        var categorias=new[]{BuiltInCategory.OST_PlumbingFixtures,BuiltInCategory.OST_MechanicalEquipment,BuiltInCategory.OST_PipeAccessory};
        var ocupadas=new FilteredElementCollector(d).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
            .Where(f=>f.Category!=null && categorias.Contains((BuiltInCategory)f.Category.Id.IntegerValue))
            .Select(f=>f.Location as LocationPoint).Where(f=>f!=null).Select(f=>f.Point).ToArray();
        var origens=new List<XYZ>{preferencia};
        if(recortar)origens.Add(crop.Transform.OfPoint((crop.Min+crop.Max)*0.5));
        foreach(var o in origens)
        foreach(double raio in new[]{0d,8,16,24,32,48,64,96})
        foreach(int dx in new[]{1,-1,0})foreach(int dy in new[]{1,-1,0})
        {
            var p=new XYZ(o.X+dx*raio,o.Y+dy*raio,preferencia.Z);
            if(recortar && new[]{new XYZ(-9,-9,0),new XYZ(-9,9,0),new XYZ(9,-9,0),new XYZ(9,9,0)}
                .Select(delta=>crop.Transform.Inverse.OfPoint(p+delta)).Any(q=>q.X<crop.Min.X||q.X>crop.Max.X||q.Y<crop.Min.Y||q.Y>crop.Max.Y))continue;
            if(ocupadas.All(q=>Math.Abs(q.Z-p.Z)>10 || Math.Abs(q.X-p.X)>9 || Math.Abs(q.Y-p.Y)>9))return p;
        }
        throw new InvalidOperationException("A planta não comporta a bancada de aproximadamente 5 m dentro do recorte.");
    }
    internal static object Run(UIApplication app,string root,Assembly[] dll)
    {
        var ui=app.ActiveUIDocument;var d=ui.Document;
        Ver(app.Application.VersionNumber=="2023" && d.Title=="Urbita-Botao-R54-QA" && d.PathName.IndexOf("qa-hidro-",StringComparison.OrdinalIgnoreCase)>=0 &&
            !d.IsFamilyDocument && !d.IsLinked && ui.ActiveGraphicalView is ViewPlan,"Bancada restrita à planta da cópia QA do Urbitá.");
        Ver(typeof(ColetorPecasSanitarias).Assembly==dll[1] && typeof(PlanejadorSanitario).Assembly==dll[0],"Identidade de build incorreta.");
        var sess=dll[1].GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.SessaoImplantacao",true);
        var chave="TrichesMEP.QA.Comercial62."+dll[1].ManifestModule.ModuleVersionId;
        var dados=AppDomain.CurrentDomain.GetData(chave) as Dictionary<string,object>;
        var acao=File.ReadAllText(Path.Combine(root,"acao.txt")).Trim();
        if(acao=="abrir"){
            Ver(Sess(sess)==null && dados==null,"Já há uma prévia aberta.");
            dados=new Dictionary<string,object>{{"doc",d},{"selecao",ui.Selection.GetElementIds().ToList()},
                {"camera",U(ui).GetZoomCorners().ToList()},{"n",Total(d)},{"mod",d.IsModified},{"pasta",root}};
            AppDomain.CurrentDomain.SetData(chave,dados);
            try{return Abrir(app,dados,dll[1],sess);}catch{Restaurar(ui,sess,dados);AppDomain.CurrentDomain.SetData(chave,null);throw;}
        }
        if(acao=="fechar" && dados==null)return new{ativa=false};
        Ver(dados!=null && d.Equals(dados["doc"]) && (string)dados["pasta"]==root,"Bancada não identificada.");
        if(acao=="fechar"){Restaurar(ui,sess,dados);AppDomain.CurrentDomain.SetData(chave,null);
            return new{rollback=Total(d)==(int)dados["n"] && d.IsModified==(bool)dados["mod"],
                selecao=new HashSet<ElementId>(ui.Selection.GetElementIds()).SetEquals((List<ElementId>)dados["selecao"]),
                cameraErroPes=U(ui).GetZoomCorners().Zip((List<XYZ>)dados["camera"],(a,b)=>a.DistanceTo(b)).Max()};}
        var atual=Sess(sess);Ver(atual!=null,"Sessão de prévia ausente.");
        if(acao=="alternar"){var m=sess.GetMethod("Pedir",Inst);m.Invoke(atual,new[]{Enum.Parse(m.GetParameters()[0].ParameterType,"Alternar")});return new{pedido=true};}
        var op=(ImplantacaoSanitaria)Get(atual,"Selecionada");
        var previa=sess.GetField("_previa",Inst).GetValue(atual);
        return new{indice=Get(atual,"Indice"),nome=op.Nome,revisao=Get(atual,"RevisaoDesenhada"),preparada=Get(atual,"RevisaoPreparada"),
            triangulos=Get(atual,"TriangulosDesenhados"),familias=Get(atual,"FamiliasDesenhadas"),arestasFamilias=Get(atual,"ArestasDeFamilias"),
            passes=Get(atual,"PassesTransparentes"),falha=Get(previa,"Falha"),avisoVisibilidade=Get(previa,"AvisoDeVisibilidade"),
            conexoes=Get(atual,"ConexoesDesenhadas"),vista=Get(atual,"VistaDesenhada"),vistaAtiva=ui.ActiveGraphicalView.Id.IntegerValue,
            centroMm=dados["centroMm"],geometrias=dados["geometrias"],cameraMm=U(ui).GetZoomCorners().Select(P).ToArray(),recorte=ui.ActiveGraphicalView.CropBoxActive};
    }
    static void Restaurar(UIDocument ui,Type s,Dictionary<string,object> dados)
    {
        try{Fechar(s);}finally{ui.Selection.SetElementIds((List<ElementId>)dados["selecao"]);var c=(List<XYZ>)dados["camera"];U(ui).ZoomAndCenterRectangle(c[0],c[1]);ui.RefreshActiveView();}
    }
    static object Abrir(UIApplication app,Dictionary<string,object> dados,Assembly produto,Type sess)
    {
        var ui=app.ActiveUIDocument;var d=ui.Document;
        var originais=new[]{14207197,14129775,14129732}.Select(i=>(FamilyInstance)d.GetElement(new ElementId(i))).ToArray();
        var assinatura=Assinatura(originais);
        XYZ centro=CentroLivre(d,Saida(originais[1]).Origin);dados["centroMm"]=P(centro);
        var ids=new List<ElementId>();
        IReadOnlyList<ImplantacaoSanitaria> opcoes=null;object desenhos=null;object resultado=null;
        var avisos=new List<string>();
        using(var grupo=new TransactionGroup(d,"QA comercial: duas contribuições e ventilação")){
            Ver(grupo.Start()==TransactionStatus.Started,"Falha ao iniciar o grupo.");
            try{
                FamilyInstance caixa,bacia,ligado,livre;Pipe ramal,coluna;int portaId;XYZ entrada;ElementId nivel=originais[1].LevelId;
                var tubos=new FilteredElementCollector(d).OfClass(typeof(Pipe)).Cast<Pipe>().ToList();
                Func<Pipe,MEPSystemClassification,bool> sistema=(p,c)=>{var t=d.GetElement(p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId()) as PipingSystemType;return t!=null && t.SystemClassification==c;};
                var esgoto=tubos.Where(p=>sistema(p,MEPSystemClassification.Sanitary)).OrderBy(p=>Math.Abs(p.Diameter*Mm-40)).First();
                var vent=tubos.FirstOrDefault(p=>sistema(p,MEPSystemClassification.Vent))??esgoto;
                using(var tx=new Transaction(d,"Copiar aparelhos e ligar lavatório comercial à caixa")){
                    tx.Start();caixa=Copiar(d,originais[1],centro);bacia=Copiar(d,originais[0],centro+new XYZ(5,5,0.6));
                    var entradas=Portas(caixa).Where(c=>c.AssignedFlowDirection==FlowDirectionType.In && !c.IsConnected && Math.Abs(c.Radius*609.6-40)<1).OrderByDescending(c=>c.CoordinateSystem.BasisZ.X).ToArray();
                    Ver(entradas.Length>=2,"Sem duas entradas DN40 na caixa.");
                    var boca=entradas[0];var segunda=entradas.OrderBy(c=>c.CoordinateSystem.BasisZ.DotProduct(boca.CoordinateSystem.BasisZ)).First();
                    portaId=boca.Id;entrada=boca.Origin;ligado=Lavatorio(d,originais[2],boca,850,35);livre=Lavatorio(d,originais[2],segunda,1040,160);
                    var porta=Saida(ligado);boca=Portas(caixa).Single(c=>c.Id==portaId);
                    ramal=Tubo(d,esgoto,esgoto.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId(),nivel,porta.Origin,boca.Origin,40);
                    var extremos=ramal.ConnectorManager.Connectors.Cast<Connector>().OrderBy(c=>c.Origin.DistanceTo(porta.Origin)).ToArray();
                    extremos[0].ConnectTo(porta);extremos[1].ConnectTo(boca);d.Regenerate();
                    Confirmar(tx,avisos);
                }
                Ver(Ligado(Saida(ligado),ramal)&&Ligado(Portas(caixa).Single(c=>c.Id==portaId),ramal),"O tubo real não ficou conectado nas duas bocas.");
                ids.AddRange(new[]{caixa.Id,bacia.Id,ligado.Id,livre.Id});
                ui.Selection.SetElementIds(ids.Where(id=>id!=ligado.Id).ToList());
                string externa="";
                try{ColetorPecasSanitarias.LerSelecao(d,ui.Selection.GetElementIds());}catch(ArgumentException ex){externa=ex.Message;}
                Ver(externa.IndexOf("entrada",StringComparison.OrdinalIgnoreCase)>=0,"A contribuição externa não foi detectada.");
                ui.Selection.SetElementIds(ids);var selecao=ColetorPecasSanitarias.LerSelecao(d,ui.Selection.GetElementIds());
                var pc=selecao.Descargas.Single(p=>p.Id==caixa.Id.IntegerValue);var bocaPc=pc.Entradas.Single(e=>Pes(e.PontoMm).DistanceTo(entrada)<1/Mm);
                var prop=bocaPc.GetType().GetProperty("FontesLigadas");var fontes=prop==null?new int[0]:((IEnumerable)prop.GetValue(bocaPc,null)).Cast<int>().ToArray();
                if(prop!=null)Ver(fontes.SequenceEqual(new[]{ligado.Id.IntegerValue}),"A porta não preservou o ID da contribuição física.");
                var inicial=PlanejadorSanitario.Gerar(selecao.Descargas);
                var tomada=inicial[0].Trechos.Last(t=>t.PecaId==pc.Id&&t.Tipo==TipoTrechoSanitario.Ventilacao).FimMm;
                XYZ eixo=Pes(tomada)+new XYZ(1287/Mm,-963/Mm,-3);
                using(var tx=new Transaction(d,"Inserir coluna nativa fora do eixo da espera")){
                    tx.Start();
                    var sistemaVent=new FilteredElementCollector(d).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>()
                        .FirstOrDefault(tipo=>tipo.SystemClassification==MEPSystemClassification.Vent)??
                        PipingSystemType.Create(d,MEPSystemClassification.Vent,"Ventilação QA comercial");
                    coluna=Tubo(d,vent,sistemaVent.Id,nivel,eixo,eixo+36*XYZ.BasisZ,100);
                    Confirmar(tx,avisos);}
                Enquadrar(ui,ids.SelectMany(id=>Portas((FamilyInstance)d.GetElement(id))).Select(c=>c.Origin),2.5);
                var geo=produto.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.GeometriaVisualFamilia",true);
                desenhos=geo.GetMethod("Capturar",Stat).Invoke(null,new object[]{d,ui.ActiveGraphicalView,ids.Select(x=>x.IntegerValue).ToArray()});
                var capturas=(IDictionary)desenhos;
                dados["geometrias"]=ids.Select(id=>{var g=capturas[id.IntegerValue];return new{id=id.IntegerValue,
                    familia=((FamilyInstance)d.GetElement(id)).Symbol.FamilyName,
                    arestas=g==null?0:((IEnumerable<XYZ>)Get(g,"Arestas")).Count()/2,
                    triangulos=g==null?0:((IEnumerable<XYZ>)Get(g,"Faces")).Count()/3};}).ToArray();
                Ver(OneClickModelling.Executar(app)==Result.Succeeded,"O comando com as quatro peças pré-selecionadas não iniciou.");
                var s=Sess(sess);opcoes=(IReadOnlyList<ImplantacaoSanitaria>)Get(s,"Opcoes");
                var analises=opcoes.Select(o=>{
                    var t=o.Rede.Trechos;var finalLig=t.LastOrDefault(a=>a.Tipo==TipoTrechoSanitario.Esgoto && a.PecaId==ligado.Id.IntegerValue);
                    var finalLivre=t.LastOrDefault(a=>a.Tipo==TipoTrechoSanitario.Esgoto && a.PecaId==livre.Id.IntegerValue);
                    Ver(finalLig!=null && finalLivre!=null,"Um lavatório desapareceu.");
                    double erro=Pes(finalLig.FimMm).DistanceTo(entrada)*Mm;
                    int outra=pc.Entradas.Count(e=>Pes(e.PontoMm).DistanceTo(Pes(finalLivre.FimMm))<1/Mm && Pes(e.PontoMm).DistanceTo(entrada)>1/Mm);
                    if(prop!=null)Ver(erro<1 && outra==1,"O estudo trocou a porta física ou duplicou a reserva: "+erro+" mm; livres="+outra);
                    var destinos=t.Where(a=>a.Tipo==TipoTrechoSanitario.Ventilacao && Math.Abs(a.FimMm.X-eixo.X*Mm)<1 && Math.Abs(a.FimMm.Y-eixo.Y*Mm)<1).ToArray();
                    if(destinos.Length>0){
                        Ver(o.Rede.Pendencias.Any(p=>p.Contains(coluna.Id.IntegerValue.ToString(CultureInfo.InvariantCulture))),
                            "O Revit não identificou a prumada real da bancada na proposta de chegada.");
                        Ver(destinos.All(a=>a.FimMm.Z>=eixo.Z*Mm && a.FimMm.Z<=(eixo.Z+36)*Mm && a.DnMm<=100.001),
                            "A chegada ultrapassou a altura ou o DN da coluna.");
                    }
                    Ver(t.All(a=>a.Tipo==TipoTrechoSanitario.Ventilacao ? a.FimMm.Z>a.InicioMm.Z :
                        a.FimMm.Z<a.InicioMm.Z && (!a.DeclividadePercentual.HasValue || a.DeclividadePercentual.Value+1e-7>=DeclividadeRamal.MinimoUsual(a.DnMm))),
                        "Sentido ou declividade da tubulação de estudo incompatível.");
                    var outraPorta=Portas(caixa).SingleOrDefault(p=>p.AssignedFlowDirection==FlowDirectionType.In && p.Origin.DistanceTo(Pes(finalLivre.FimMm))<1/Mm);
                    return new{nome=o.Nome,erroEntradaMm=erro,finalAfluenteMm=P(Pes(finalLig.FimMm)),finalConcorrenteMm=P(Pes(finalLivre.FimMm)),
                        portaDoConcorrente=outraPorta==null?(int?)null:outraPorta.Id,segundaUsaOutraEntrada=outra==1,colunaAtendida=destinos.Length>0,chegadasColuna=destinos.Length,
                        dnVents=destinos.Select(a=>a.DnMm).ToArray(),cotasLigacaoMm=destinos.Select(a=>a.FimMm.Z).ToArray(),trechos=t.Count,pendencias=o.Rede.Pendencias};
                }).ToArray();
                Ver(analises.Any(a=>a.colunaAtendida),"Nenhuma alternativa alcançou a coluna de ventilação do ensaio.");
                resultado=new{fontesLigadasDisponivel=prop!=null,fontesLigadas=fontes,idLavatorioLigado=ligado.Id.IntegerValue,idSegundoLavatorio=livre.Id.IntegerValue,
                    portaCaixa=portaId,entradaMm=P(entrada),pipeAfluente=ramal.Id.IntegerValue,dnTuboFisicoMm=ramal.Diameter*Mm,saidaAfluenteMm=P(Saida(ligado).Origin),
                    saidaConcorrenteMm=P(Saida(livre).Origin),ligacaoFisica=true,entradaExternaRecusada=externa,
                    colunaId=coluna.Id.IntegerValue,colunaXYmm=P(eixo).Take(2),deslocamentoColunaXYmm=new[]{1287,-963},opcoes=analises,selecionadas=ids.Select(id=>id.IntegerValue).ToArray()};
                ids.Add(ramal.Id);ids.Add(coluna.Id);
            }finally{try{Fechar(sess);}finally{Ver(grupo.RollBack()==TransactionStatus.RolledBack,"O Revit não confirmou o rollback.");}}
        }
        Ver(Assinatura(originais)==assinatura && ids.All(id=>d.GetElement(id)==null) && Total(d)==(int)dados["n"] && d.IsModified==(bool)dados["mod"],"A montagem não foi revertida integralmente.");
        ui.Selection.SetElementIds((List<ElementId>)dados["selecao"]);
        var pontos=opcoes.SelectMany(o=>o.Posicoes.SelectMany(p=>p.ContornoPropostoMm)
            .Concat(o.Rede.Trechos.SelectMany(t=>new[]{t.InicioMm,t.FimMm}))).Select(Pes);
        Enquadrar(ui,pontos,0.8);
        sess.GetMethod("IniciarComFamilias",Stat).Invoke(null,new object[]{app,opcoes,desenhos});
        ui.RefreshActiveView();ui.UpdateAllOpenViews();
        return new{registro=resultado,revisao=produto.GetName().Version.ToString(),quantidadeAntes=dados["n"],quantidadeDepois=Total(d),
            rollback=true,originaisPreservados=true,alternativas=opcoes.Count,avisosRevit=avisos,geometrias=dados["geometrias"],
            centroMm=dados["centroMm"],recorte=ui.ActiveGraphicalView.CropBoxActive,cameraMm=U(ui).GetZoomCorners().Select(P).ToArray()};
    }
}
