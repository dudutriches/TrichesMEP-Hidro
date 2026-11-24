using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

internal static partial class Bancada
{
    const double UmMilimetro = 1.0 / 304.8;

    sealed class PortaObservada
    {
        public int Id;
        public XYZ Ponto, Eixo;
        public double Dn;
        public int[] Vizinhos;
        public bool Coincide;
    }
    sealed class FittingObservado
    {
        public int Id, Simbolo, Nivel;
        public string Familia, Tipo, Classe;
        public PortaObservada[] Portas;
        public XYZ CaixaMin, CaixaMax;
    }
    sealed class TuboObservado
    {
        public int Id, Tipo, Nivel, Sistema;
        public double Dn;
        public XYZ Inicio, Fim;
    }

    // O evento permite ler as instâncias físicas confirmadas pelo Revit antes que o grupo de prévia seja revertido.
    sealed class ObservadorDeMontagem : IDisposable
    {
        readonly Document doc;
        readonly HashSet<int> adicionados = new HashSet<int>();
        readonly HashSet<string> temporarios = new HashSet<string>();
        public readonly List<FittingObservado> Fittings = new List<FittingObservado>();
        public readonly List<TuboObservado> Tubos = new List<TuboObservado>();
        public readonly List<string> Erros = new List<string>();
        public int Transacoes;
        public ObservadorDeMontagem(Document documento)
        {
            doc = documento;
            doc.Application.DocumentChanged += Alterado;
        }
        public void Dispose() { doc.Application.DocumentChanged -= Alterado; }
        public bool TodosRevertidos() { return temporarios.All(uid => doc.GetElement(uid) == null); }

        void Alterado(object sender, DocumentChangedEventArgs e)
        {
            if (!e.GetDocument().Equals(doc) || e.Operation != UndoOperation.TransactionCommitted) return;
            try
            {
                var novos = e.GetAddedElementIds();
                adicionados.UnionWith(novos.Select(id => id.IntegerValue));
                var ids = novos.Concat(e.GetModifiedElementIds().Where(id => adicionados.Contains(id.IntegerValue))).Distinct();
                foreach (var id in ids)
                {
                    var elemento = doc.GetElement(id);
                    var tubo = elemento as Pipe;
                    if (tubo != null)
                    {
                        var curva = ((LocationCurve)tubo.Location).Curve;
                        var sist = tubo.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
                        Tubos.Add(new TuboObservado { Id = id.IntegerValue, Tipo = tubo.GetTypeId().IntegerValue,
                            Nivel = tubo.ReferenceLevel == null ? -1 : tubo.ReferenceLevel.Id.IntegerValue,
                            Sistema = sist == null ? -1 : sist.AsElementId().IntegerValue,
                            Dn=tubo.Diameter*304.8, Inicio = curva.GetEndPoint(0), Fim = curva.GetEndPoint(1) });
                        temporarios.Add(tubo.UniqueId);
                    }
                    var f = elemento as FamilyInstance;
                    if (f == null || f.Category == null || f.Category.Id.IntegerValue != (int)BuiltInCategory.OST_PipeFitting) continue;
                    var mecanica = f.MEPModel as MechanicalFitting;
                    if (mecanica == null || mecanica.ConnectorManager == null) continue;
                    int nivel = f.LevelId.IntegerValue;
                    var portas = new List<PortaObservada>();
                    foreach (var c in mecanica.ConnectorManager.Connectors.Cast<Connector>().Where(c =>
                        c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping && c.Shape == ConnectorProfileType.Round).OrderBy(c => c.Id))
                    {
                        var vizinhas = c.AllRefs.Cast<Connector>().Where(r => r.Owner.Id != id && r.ConnectorType == ConnectorType.End &&
                            r.Domain == Domain.DomainPiping && c.IsConnectedTo(r)).ToList();
                        foreach (var vizinha in vizinhas)
                        {
                            var vizinho = vizinha.Owner as Pipe;
                            if (nivel < 0 && vizinho != null && vizinho.ReferenceLevel != null) nivel = vizinho.ReferenceLevel.Id.IntegerValue;
                        }
                        portas.Add(new PortaObservada { Id=c.Id, Ponto=c.Origin, Eixo=c.CoordinateSystem.BasisZ.Normalize(), Dn=c.Radius*609.6,
                            Vizinhos=vizinhas.Select(r => r.Owner.Id.IntegerValue).ToArray(), Coincide=vizinhas.Count > 0 && vizinhas.All(r =>
                                c.Origin.DistanceTo(r.Origin) <= UmMilimetro && r.Shape == ConnectorProfileType.Round &&
                                Math.Abs(c.Radius-r.Radius)*609.6 < 0.25) });
                    }
                    if (portas.Count < 2) continue;
                    var caixa=f.get_BoundingBox(null);
                    Fittings.Add(new FittingObservado { Id=id.IntegerValue, Simbolo=f.GetTypeId().IntegerValue,
                        Familia=f.Symbol.FamilyName, Tipo=f.Symbol.Name, Classe=mecanica.PartType.ToString(), Nivel=nivel,
                        Portas=portas.ToArray(),CaixaMin=caixa.Min,CaixaMax=caixa.Max });
                    temporarios.Add(f.UniqueId);
                }
                Transacoes++;
            }
            catch (Exception ex) { Erros.Add(ex.ToString()); }
        }
    }

    static object[] Itens(object origem,string propriedade) { return ((IEnumerable)Prop(origem,propriedade)).Cast<object>().ToArray(); }
    static bool Perto(XYZ a, XYZ b) { return a.DistanceTo(b) <= UmMilimetro; }
    static double[] Mm(XYZ p) { return new[] {p.X*304.8,p.Y*304.8,p.Z*304.8}; }
    static int Inteiro(object origem, string nome) { return Convert.ToInt32(Prop(origem,nome)); }
    static XYZ[] PortasDe(object conexao) { return Itens(conexao,"Portas").Cast<XYZ>().ToArray(); }
    static bool Joelho(object c) { return String.Equals(Convert.ToString(Prop(c,"Classe")), "Elbow",StringComparison.OrdinalIgnoreCase); }
    static bool Derivacao(object c) { return PortasDe(c).Length >= 3; }

    // Comparar a cota sem arredondar o percentual: o encaixe de uma família pode ajustar
    // a extremidade do tubo no Revit. A tolerância altimétrica vale uma vez por tubo.
    const double ToleranciaCotaMm = 0.001;
    static object ConferirDeclividade(int indice, TrechoSanitario trecho, TuboObservado tubo, XYZ inicioDesenhado)
    {
        var projeto = trecho.FimMm;
        var origem = trecho.InicioMm;
        var direcao = new XYZ(projeto.X-origem.X, projeto.Y-origem.Y, projeto.Z-origem.Z);
        var montante = tubo.Inicio;
        var jusante = tubo.Fim;
        var vetor = jusante-montante;
        var horizontalProjeto = Math.Sqrt(direcao.X*direcao.X + direcao.Y*direcao.Y);
        // Uma LocationCurve não fornece sentido de escoamento. Usar a rota em planta
        // (ou o eixo vertical projetado) para identificar a extremidade de montante.
        var alinhamento = horizontalProjeto > ToleranciaCotaMm
            ? vetor.X*direcao.X + vetor.Y*direcao.Y : vetor.Z*direcao.Z;
        if (alinhamento < 0) { montante = tubo.Fim; jusante = tubo.Inicio; }
        vetor = (jusante-montante)*304.8;
        double comprimento = vetor.GetLength();
        double horizontal = Math.Sqrt(vetor.X*vetor.X + vetor.Y*vetor.Y);
        bool vertical = horizontal <= ToleranciaCotaMm;
        double queda = -vetor.Z;
        double? inclinacao = vertical ? (double?)null : 100*queda/horizontal;
        double? inclinacaoProjeto = horizontalProjeto <= ToleranciaCotaMm ? (double?)null : -100*direcao.Z/horizontalProjeto;
        bool gravidade = trecho.Tipo != TipoTrechoSanitario.Ventilacao;
        double? minimo = gravidade && !vertical ? DeclividadeRamal.MinimoUsual(trecho.DnMm) : (double?)null;
        double? folga = minimo.HasValue ? queda - horizontal*minimo.Value/100 : (double?)null;
        string contexto = String.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Trecho {0}, Pipe {1}, {2} DN {3}, projeto {4:G17}%, nativo {5:G17}%, horizontal {6:G17} mm, queda {7:G17} mm, mínimo {8:G17}%, margem {9:G17} mm, tolerância de cota {10} mm. ",
            indice,tubo.Id,trecho.Tipo,trecho.DnMm,inclinacaoProjeto,inclinacao,horizontal,queda,minimo,folga,ToleranciaCotaMm);
        Exigir(comprimento>0 && alinhamento!=0 && Perto(montante,inicioDesenhado),contexto+"Comprimento ou orientação incompatível com a rota desenhada.");
        Exigir(gravidade ? queda>0 : queda<0, contexto+"Sentido da queda/subida incompatível com o sistema.");
        Exigir(!folga.HasValue || folga.Value>=-ToleranciaCotaMm,contexto+"Queda física abaixo da mínima no comprimento aparado.");
        return new {sistema=trecho.Tipo.ToString(),montanteMm=Mm(montante),jusanteMm=Mm(jusante),
            comprimentoMm=comprimento,horizontalMm=horizontal,vertical,quedaMm=queda,
            declividadeProjetoPercentual=inclinacaoProjeto,declividadeNativaPercentual=inclinacao,
            minimaGravidadePercentual=minimo,margemSobreMinimaMm=folga,toleranciaCotaMm=ToleranciaCotaMm};
    }

    static object ConferirConexoes(UIDocument ui, object sessao, Dictionary<string,object> dados)
    {
        var montagem = Prop(sessao,"MontagemDesenhada");
        Exigir(montagem != null, "A prévia não forneceu a montagem da opção atual.");
        var registros = new List<object>();
        var observador = (ObservadorDeMontagem)dados["observadorDeMontagem"];
        Exigir(observador.Erros.Count==0, "A leitura independente do evento do Revit falhou: "+String.Join(" | ", observador.Erros));
        var tubos = Itens(montagem,"Tubos");
        var conexoes = Itens(montagem,"Conexoes");
        var pendencias = Itens(montagem,"Pendencias").Select(Convert.ToString).ToArray();
        var notasCatalogo = Itens(montagem,"NotasDeCatalogo").Select(Convert.ToString).ToArray();
        var indice = Inteiro(sessao,"Indice");
        var opcao = (ImplantacaoSanitaria)Prop(sessao,"Selecionada");
        var tubulacoes = new List<object>();
        var idsTemporarios = new HashSet<int>();
        int tubosConceituais=0;
        foreach (var t in tubos)
        {
            int i = Inteiro(t,"IndiceTrecho");
            Exigir(i >= 0 && i < opcao.Rede.Trechos.Count, "Índice inválido de tubo da montagem.");
            var inicio = (XYZ)Prop(t,"Inicio"); var fim = (XYZ)Prop(t,"Fim");
            int id = Inteiro(t,"InstanciaTemporariaId");
            if (id < 0)
            {
                Exigir(pendencias.Length>0,"Trecho sem Pipe nativo e sem pendência.");
                tubosConceituais++;
                continue;
            }
            int tipo = Inteiro(t,"TipoId"), sistema = Inteiro(t,"SistemaId"), nivel = Inteiro(t,"NivelId");
            var nativo = observador.Tubos.LastOrDefault(n => n.Id==id && n.Tipo == tipo && n.Sistema == sistema && n.Nivel == nivel &&
                ((Perto(inicio,n.Inicio)&&Perto(fim,n.Fim)) || (Perto(inicio,n.Fim)&&Perto(fim,n.Inicio))));
            Exigir(nativo != null, "O trecho "+i+" (Pipe "+id+") não corresponde a um tubo físico aparado pelo Revit. "+
                "Transações "+observador.Transacoes+", tubos observados "+observador.Tubos.Count+".");
            idsTemporarios.Add(nativo.Id);
            var eixo = opcao.Rede.Trechos[i];
            Exigir(Math.Abs(nativo.Dn-eixo.DnMm)<=0.5,"DN do Pipe "+id+" diverge do trecho de projeto.");
            tubulacoes.Add(new {indiceTrecho=i,id=nativo.Id,tipoId=tipo,sistemaId=sistema,nivelId=nivel,
                inicioMm=Mm(inicio),fimMm=Mm(fim),dnMm=eixo.DnMm,pecaId=eixo.PecaId,
                afericaoNativa=ConferirDeclividade(i,eixo,nativo,inicio)});
        }
        foreach (var c in conexoes) idsTemporarios.Add(Inteiro(c,"InstanciaTemporariaId"));
        int desenhos = 0;
        foreach (var c in conexoes)
        {
            int id=Inteiro(c,"InstanciaTemporariaId"), simbolo=Inteiro(c,"SimboloId"), nivel=Inteiro(c,"NivelId");
            var portas=PortasDe(c); var dns=Itens(c,"DiametrosMm").Select(Convert.ToDouble).ToArray();
            Exigir(portas.Length>=2 && portas.Length==dns.Length, "Portas e diâmetros incompatíveis na conexão "+id);
            string classe=Convert.ToString(Prop(c,"Classe"));
            var n=observador.Fittings.LastOrDefault(f => f.Id==id && f.Simbolo==simbolo && f.Classe==classe && f.Portas.Length==portas.Length &&
                f.Portas.All(p=>p.Coincide && p.Vizinhos.All(idsTemporarios.Contains)) &&
                Enumerable.Range(0,portas.Length).All(i=>Perto(f.Portas[i].Ponto,portas[i]) && Math.Abs(f.Portas[i].Dn-dns[i])<0.25));
            Exigir(n!=null, "Conexão "+id+" ("+classe+") sem correspondente nativo fisicamente ligado nos tubos/fittings da opção.");
            var familia=Convert.ToString(Prop(c,"Familia")); var tipo=Convert.ToString(Prop(c,"Tipo"));
            Exigir(n.Familia==familia && n.Tipo==tipo && n.Nivel==nivel, "Símbolo, tipo ou nível divergente na conexão "+id+".");
            string nomeNivel = ((Level)ui.Document.GetElement(new ElementId(nivel))).Name;
            double? angulo=Prop(c,"AnguloGraus")==null ? (double?)null : Convert.ToDouble(Prop(c,"AnguloGraus"));
            double? real=null;
            if (Joelho(c))
            {
                Exigir(portas.Length==2 && angulo.HasValue, "Um joelho nativo exige duas portas e o ângulo.");
                real=180-n.Portas[0].Eixo.AngleTo(n.Portas[1].Eixo)*180/Math.PI;
                Exigir(Math.Abs(real.Value-angulo.Value)<=0.5, "O ângulo do joelho não confere com os eixos do Revit.");
            }
            else if(n.Portas.Length==3)
            {
                var separacoes=new[] {n.Portas[0].Eixo.AngleTo(n.Portas[1].Eixo),n.Portas[0].Eixo.AngleTo(n.Portas[2].Eixo),
                    n.Portas[1].Eixo.AngleTo(n.Portas[2].Eixo)}.Select(rad=>rad*180/Math.PI).OrderBy(g=>g).ToArray();
                // O maior ângulo identifica as duas bocas do tronco. Restam as duas
                // leituras entre o ramal e o tronco, das quais se usa o ângulo agudo.
                real=Math.Min(separacoes[0],180-separacoes[1]);
                Exigir(angulo.HasValue && Math.Abs(real.Value-angulo.Value)<=0.5,
                    "Ângulo da derivação "+id+" diverge dos três eixos medidos: "+real+"°.");
            }
            var corpo=Prop(c,"Geometria");
            int linhas=corpo==null?0:Itens(corpo,"Arestas").Length/2;
            int faces=corpo==null?0:Itens(corpo,"Faces").Length/3;
            if(linhas+faces>0)
            {
                var vertices=Itens(corpo,"Faces").Concat(Itens(corpo,"Arestas")).Cast<XYZ>().ToArray();
                bool sobrepoeXY=vertices.Min(v=>v.X)<=n.CaixaMax.X+UmMilimetro && vertices.Max(v=>v.X)>=n.CaixaMin.X-UmMilimetro &&
                    vertices.Min(v=>v.Y)<=n.CaixaMax.Y+UmMilimetro && vertices.Max(v=>v.Y)>=n.CaixaMin.Y-UmMilimetro;
                Exigir(sobrepoeXY && (!(ui.ActiveGraphicalView is View3D) || (vertices.Min(v=>v.Z)<=n.CaixaMax.Z+UmMilimetro &&
                    vertices.Max(v=>v.Z)>=n.CaixaMin.Z-UmMilimetro)), "A representação da conexão "+id+" não coincide com o corpo real.");
                desenhos++;
            }
            registros.Add(new {id,simboloId=simbolo,familia,tipo,classe,sistema=Convert.ToString(Prop(c,"Sistema")),nivelId=nivel,nivel=nomeNivel,anguloGraus=angulo,anguloNativoGraus=real,
                origemGeometria=corpo==null?null:Prop(corpo,"Origem"),caixaMinMm=Mm(n.CaixaMin),caixaMaxMm=Mm(n.CaixaMax),
                portas=n.Portas.Select(p=>new {p.Id,posicaoMm=Mm(p.Ponto),eixo=new[]{p.Eixo.X,p.Eixo.Y,p.Eixo.Z},dnMm=p.Dn,ligacoes=p.Vizinhos}),segmentos=linhas,triangulos=faces});
        }
        Exigir(desenhos==Inteiro(sessao,"ConexoesDesenhadas") && (desenhos>0 || pendencias.Length>0), "A vista não confirmou o desenho das conexões reais. "+String.Join(" | ",pendencias));
        Exigir(observador.TodosRevertidos(), "Instâncias de montagem temporárias ainda existem no modelo.");
        var aparelhos=opcao.Pecas.Select(p=>{
            var pos=opcao.Posicoes.Single(x=>x.Id==p.Id);
            return new {id=p.Id,tipo=p.Tipo.ToString(),dnMm=p.DnMm,saidaMm=Coord(p.SaidaMm),eixo=p.DirecaoSaida.HasValue?Coord(p.DirecaoSaida.Value):null,
                centroOriginalMm=Coord(pos.CentroOriginalMm),centroPropostoMm=Coord(pos.CentroPropostoMm),rotacaoGraus=pos.RotacaoGraus,
                entradas=p.Entradas.Select(e=>new {posicaoMm=Coord(e.PontoMm),dnMm=e.DnMm})};
        }).ToArray();
        var eixos=opcao.Rede.Trechos.Select((t,i)=>new {indice=i,tipo=t.Tipo.ToString(),pecaId=t.PecaId,dnMm=t.DnMm,
            inicioMm=Coord(t.InicioMm),fimMm=Coord(t.FimMm)}).ToArray();
        return new {indice, vista=ui.ActiveGraphicalView.Name, transacoesObservadas=observador.Transacoes,aparelhos,eixos,
            conexoes=registros, tubos=tubulacoes, tubosConceituais, joelhos=conexoes.Count(Joelho), derivacoes=conexoes.Count(Derivacao),desenhadas=desenhos,
            pendencias,notasCatalogo,temporariosRevertidos=true};
    }

    static XYZ CentroConexao(object c)
    {
        var ps=PortasDe(c);
        return new XYZ(ps.Average(p=>p.X),ps.Average(p=>p.Y),ps.Average(p=>p.Z));
    }

    static XYZ[] VerticesConexao(object c)
    {
        var g=Prop(c,"Geometria");
        return g==null?PortasDe(c):Itens(g,"Faces").Concat(Itens(g,"Arestas")).Cast<XYZ>().Concat(PortasDe(c)).ToArray();
    }

    static object[] AmostrasConexoes(object montagem)
    {
        var cs=Itens(montagem,"Conexoes").Where(c=>Prop(c,"Geometria")!=null).ToArray();
        Exigir(cs.Length>0,"Nenhuma conexão com geometria disponível para enquadramento.");
        if(cs.Length==1)return cs;
        var pares=from i in Enumerable.Range(0,cs.Length)
                  from j in Enumerable.Range(i+1,cs.Length-i-1)
                  let a=cs[i] let b=cs[j]
                  let mista=(Derivacao(a)&&Joelho(b))||(Joelho(a)&&Derivacao(b))
                  orderby mista descending, (Derivacao(a)||Derivacao(b)) descending, (Joelho(a)||Joelho(b)) descending,
                      CentroConexao(a).DistanceTo(CentroConexao(b))
                  select new[]{a,b};
        return pares.First();
    }
}
