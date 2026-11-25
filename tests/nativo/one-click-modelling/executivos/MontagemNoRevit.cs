using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

public static class TaskCommand
{
    public static string Run(UIApplication app, string pasta)
    {
        var binarios = File.ReadAllLines(Path.Combine(pasta, "binarios.txt")).Select(linha =>
        {
            var campos = linha.Split('|');
            var id = Guid.Parse(campos[1]);
            var caminho = Path.Combine(pasta, campos[0]);
            var nome = AssemblyName.GetAssemblyName(caminho).FullName;
            var dll = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => !a.IsDynamic && a.FullName == nome)
                ?? Assembly.Load(File.ReadAllBytes(caminho));
            if (dll.ManifestModule.ModuleVersionId != id) throw new InvalidDataException("DLL divergente do manifesto.");
            return dll;
        }).ToArray();
        ResolveEventHandler resolver = (s, e) => binarios.FirstOrDefault(a => a.FullName == e.Name);
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try { return Ensaio.Executar(app, pasta, binarios[1]); }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
    }
}

internal static class Ensaio
{
    const double Mm = 304.8;
    const string Espaco = "TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.";
    const BindingFlags Estatico = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instancia = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16000000 };

    public class Caso
    {
        public string chave { get; set; }
        public int[] caixa { get; set; }
        public int[] bacia { get; set; }
        public int destino { get; set; }
        public int? bocaEsperada { get; set; }
        public int? tuboCriticoEsperado { get; set; }
        public int? montagensMinimas { get; set; }
        public bool verificarSolidosReducao { get; set; }
    }

    public class Configuracao
    {
        public string modelo { get; set; }
        public Caso[] casos { get; set; }
    }

    static Element Obter(Document d, int id)
    {
        var e = d.GetElement(new ElementId(id));
        if (e == null) throw new InvalidDataException("Elemento de referência ausente: " + id);
        return e;
    }

    static Connector[] Portas(Element e)
    {
        var tubo = e as Pipe;
        var familia = e as FamilyInstance;
        var cm = tubo != null ? tubo.ConnectorManager : familia != null && familia.MEPModel != null ? familia.MEPModel.ConnectorManager : null;
        if (cm == null) throw new InvalidDataException("Elemento sem conectores: " + e.Id);
        return cm.Connectors.Cast<Connector>().Where(p => p.Domain == Domain.DomainPiping && p.ConnectorType == ConnectorType.End).ToArray();
    }

    static Connector[] Ligacoes(Connector p)
    {
        return p.AllRefs.Cast<Connector>().Where(q => q.Owner.Id != p.Owner.Id && q.ConnectorType == ConnectorType.End &&
            q.Domain == Domain.DomainPiping && p.IsConnectedTo(q) && q.IsConnectedTo(p)).ToArray();
    }

    static Connector Ligada(Element e, int vizinho)
    {
        return Portas(e).Single(p => Ligacoes(p).Any(q => q.Owner.Id.IntegerValue == vizinho));
    }

    // O executivo pode ter uma luva ou redução entre a junção e a ponta do tubo receptor.
    static bool ChegaNaJuncao(Connector p, int juncao)
    {
        var vistos = new HashSet<int> { p.Owner.Id.IntegerValue };
        var vizinhas = Ligacoes(p);
        while (vizinhas.Length == 1)
        {
            var entrada = vizinhas[0];
            var e = entrada.Owner;
            if (e.Id.IntegerValue == juncao) return true;
            if (e.Category == null || e.Category.Id.IntegerValue != (int)BuiltInCategory.OST_PipeFitting ||
                !vistos.Add(e.Id.IntegerValue)) break;
            var adiante = Portas(e).Where(q => q.Id != entrada.Id).ToArray();
            if (adiante.Length != 1) break;
            vizinhas = Ligacoes(adiante[0]);
        }
        return false;
    }

    static string Assinatura(Document d, IEnumerable<int> ids)
    {
        var elementos = ids.Distinct().OrderBy(i => i).Select(i => Obter(d, i));
        return string.Join("|", elementos.SelectMany(e => Portas(e).OrderBy(p => p.Id).Select(p =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}@{1}:{2:R},{3:R},{4:R}/",
                e.Id, p.Id, p.Origin.X, p.Origin.Y, p.Origin.Z) +
            string.Join(",", Ligacoes(p).Select(q => q.Owner.Id + "@" + q.Id).OrderBy(s => s)))));
    }

    static IEnumerable<object> Eixos(Document d, int[] ids)
    {
        for (int i = 1; i < ids.Length; i++)
        {
            var e = Obter(d, ids[i]);
            var entrada = Ligada(e, ids[i-1]);
            if (i == ids.Length - 1) continue;
            var saida = Ligada(e, ids[i+1]);
            var tubo = e as Pipe;
            if (tubo == null) continue;
            var delta = (entrada.Origin - saida.Origin) * Mm;
            double h = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            yield return new {id = ids[i], dn = tubo.Diameter * Mm, h, queda = delta.Z,
                percentual = h > .001 ? (double?)(100 * delta.Z / h) : null};
        }
    }

    static object Campo(object o, string nome) { return o.GetType().GetProperty(nome, Instancia).GetValue(o, null); }
    static string[] Itens(object o, string nome) { return ((IEnumerable<string>)Campo(o, nome)).ToArray(); }

    sealed class AuditoriaReducao : IDisposable
    {
        readonly Document doc;
        ElementId[] raizes;
        public int Pares { get; private set; }
        public int ComparacoesDeSolidos { get; private set; }
        public double MaiorVolumeMm3 { get; private set; }
        public string Falha { get; private set; }

        public AuditoriaReducao(Document d) { doc=d; doc.Application.DocumentChanged+=Medir; }
        public void Dispose() { doc.Application.DocumentChanged-=Medir; }

        static IEnumerable<Solid> Solidos(GeometryElement ge,Transform t)
        {
            if(ge==null) yield break;
            foreach(var g in ge)
            {
                var s=g as Solid; var i=g as GeometryInstance;
                if(s!=null && Math.Abs(s.Volume)>1e-10) yield return SolidUtils.CreateTransformed(s,t);
                if(i!=null) foreach(var sub in Solidos(i.GetSymbolGeometry(),t.Multiply(i.Transform))) yield return sub;
            }
        }

        IEnumerable<Solid> Conjunto(FamilyInstance f, Options op)
        {
            foreach(var s in Solidos(f.get_Geometry(op),Transform.Identity)) yield return s;
            foreach(var filho in f.GetSubComponentIds().Select(doc.GetElement).OfType<FamilyInstance>())
                foreach(var s in Conjunto(filho,op)) yield return s;
        }

        void Medir(object origem,DocumentChangedEventArgs ev)
        {
            if(ev.Operation!=UndoOperation.TransactionCommitted || !ev.GetDocument().Equals(doc)) return;
            var nomes=ev.GetTransactionNames();
            if(nomes.Contains("Orientar a redução excêntrica e montar o ramal da caixa"))
                raizes=ev.GetAddedElementIds().Select(doc.GetElement).OfType<FamilyInstance>()
                    .Where(f=>f.SuperComponent==null).Select(f=>f.Id).ToArray();
            if(!nomes.Contains("Ensaiar chegada ao destino") || raizes==null) return;
            var conjuntos=new List<Solid[]>();
            try
            {
                using(var op=new Options{DetailLevel=ViewDetailLevel.Fine})
                    foreach(var f in raizes.Select(doc.GetElement).OfType<FamilyInstance>()) conjuntos.Add(Conjunto(f,op).ToArray());
                if(conjuntos.Count<3 || conjuntos.Any(c=>c.Length==0)) throw new InvalidDataException("Faltam corpos das três famílias da redução medida.");
                for(int i=0;i<conjuntos.Count;i++) for(int j=i+1;j<conjuntos.Count;j++)
                {
                    foreach(var a in conjuntos[i]) foreach(var b in conjuntos[j])
                        using(var comum=BooleanOperationsUtils.ExecuteBooleanOperation(a,b,BooleanOperationsType.Intersect))
                        {
                            MaiorVolumeMm3=Math.Max(MaiorVolumeMm3,Math.Abs(comum.Volume)*Mm*Mm*Mm);
                            ComparacoesDeSolidos++;
                        }
                    Pares++;
                }
            }
            catch(Exception e) { Falha=e.Message; }
            finally { foreach(var conjunto in conjuntos) foreach(var s in conjunto) s.Dispose(); }
        }
    }

    sealed class AuditoriaDeEmendas : IDisposable
    {
        sealed class Boca
        {
            public XYZ Origem;
            public HashSet<int> Tubos;
        }

        readonly Document doc;
        readonly HashSet<int> criados = new HashSet<int>();
        readonly Dictionary<int,Boca[]> medidos = new Dictionary<int,Boca[]>();
        string erro;

        public AuditoriaDeEmendas(Document documento)
        {
            doc = documento;
            doc.Application.DocumentChanged += Capturar;
        }

        public void Dispose() { doc.Application.DocumentChanged -= Capturar; }

        static IEnumerable<Connector> Encaixes(Connector boca)
        {
            return Ligacoes(boca).Where(q => q.Origin.DistanceTo(boca.Origin)*Mm <= .5);
        }

        static Boca Vizinhos(Connector boca)
        {
            var tubos = new HashSet<int>();
            var visitados = new HashSet<int>();
            var fila = new Queue<Element>(Encaixes(boca).Select(q => q.Owner));
            while (fila.Count > 0)
            {
                var e = fila.Dequeue();
                int id = e.Id.IntegerValue;
                if (!visitados.Add(id) || id == boca.Owner.Id.IntegerValue) continue;
                if (e is Pipe) tubos.Add(id);
                else if (e is FamilyInstance && e.Category != null && e.Category.Id.IntegerValue == (int)BuiltInCategory.OST_PipeFitting)
                    foreach (var outra in Portas(e).SelectMany(Encaixes)) fila.Enqueue(outra.Owner);
            }
            return new Boca { Origem = boca.Origin, Tubos = tubos };
        }

        void Capturar(object sender, DocumentChangedEventArgs ev)
        {
            if (ev.Operation != UndoOperation.TransactionCommitted || !doc.Equals(ev.GetDocument())) return;
            var nomes = ev.GetTransactionNames();
            if (nomes.Contains("Criar tubos temporários"))
                foreach (var id in ev.GetAddedElementIds())
                    if (doc.GetElement(id) is Pipe) criados.Add(id.IntegerValue);
            if (!nomes.Contains("Ensaiar chegada ao destino") && !nomes.Contains("Ensaiar joelho na boca do coletor") &&
                !nomes.Contains("Ensaiar emendas retas")) return;
            medidos.Clear();
            erro = null;
            try
            {
                foreach (int id in criados)
                {
                    var tubo = doc.GetElement(new ElementId(id)) as Pipe;
                    if (tubo != null) medidos[id] = Portas(tubo).Select(Vizinhos).ToArray();
                }
            }
            catch (Exception e) { erro = e.Message; }
        }

        public object Conferir(ImplantacaoSanitaria op, object[] eixos, List<string> falhas)
        {
            if (erro != null) falhas.Add("Erro ao medir as portas no Revit: " + erro);
            var segmentos = TopologiaConexoesSanitarias.Analisar(op.Rede.Trechos).Segmentos;
            if (segmentos.Count != eixos.Length) throw new InvalidDataException("Os eixos não correspondem à topologia do ensaio.");
            var ids = eixos.Select(e => (int)Campo(e,"InstanciaTemporariaId")).ToArray();
            var pares = new List<object>();
            var tomadas = new List<object>();
            Func<int,string,Boca> ponta = (i, nome) =>
            {
                Boca[] bocas;
                if (!medidos.TryGetValue(ids[i],out bocas)) return null;
                var previsto = (XYZ)Campo(eixos[i],nome);
                return bocas.OrderBy(p => p.Origem.DistanceTo(previsto)).FirstOrDefault();
            };
            for (int j = 0; j < segmentos.Count; j++)
            {
                if (ids[j] < 0) continue; // Inclui o eixo terminal ocupado integralmente pelo joelho.
                var atual = segmentos[j].Trecho;
                var entrada = ponta(j,"Inicio");
                var anteriores = Enumerable.Range(0,segmentos.Count).Where(i => i != j && ids[i] > 0 &&
                    segmentos[i].Trecho.FimMm.Equals(atual.InicioMm)).ToArray();
                var ramo = anteriores.Where(i => segmentos[i].Trecho.PecaId == atual.PecaId &&
                    segmentos[i].Trecho.Tipo == atual.Tipo).ToArray();
                foreach (int i in ramo)
                {
                    var saida = ponta(i,"Fim");
                    bool ligada = saida != null && entrada != null && saida.Tubos.Contains(ids[j]) && entrada.Tubos.Contains(ids[i]);
                    pares.Add(new { atual.PecaId, tipo=atual.Tipo.ToString(), de=i, para=j, ligada });
                    if (!ligada) falhas.Add("Descontinuidade física de "+atual.Tipo+" entre os segmentos "+i+" e "+j+".");
                }
                if (atual.Tipo == TipoTrechoSanitario.Ventilacao && ramo.Length == 0)
                {
                    var esgoto = anteriores.Where(i => segmentos[i].Trecho.Tipo != TipoTrechoSanitario.Ventilacao);
                    bool ligada = esgoto.Any(i => entrada != null && entrada.Tubos.Contains(ids[i]) &&
                        ponta(i,"Fim") != null && ponta(i,"Fim").Tubos.Contains(ids[j]));
                    tomadas.Add(new { atual.PecaId, segmento=j, ligada });
                    if (!ligada) falhas.Add("Tomada de ventilação sem ligação física ao ramal no segmento "+j+".");
                }
            }
            return new { pares, tomadas, falhas };
        }
    }

    static object MedirMontagem(object m, ImplantacaoSanitaria op, int receptor, int boca, AuditoriaReducao auditoria,
        AuditoriaDeEmendas emendas, out bool completa)
    {
        var eixos = ((IEnumerable)Campo(m, "Tubos")).Cast<object>().ToArray();
        var tubos = eixos.Where(t => (int)Campo(t, "InstanciaTemporariaId") > 0).ToArray();
        int eixosCobertosPorCurva = eixos.Count(e => (bool)Campo(e, "CobertoPelaCurva"));
        if (tubos.Any(e => (bool)Campo(e, "CobertoPelaCurva")))
            throw new InvalidDataException("O recuo do joelho contém também um tubo físico.");
        var aparados = new List<object>();
        var margens = new List<double>();
        var margensVent = new List<double>();
        bool sentidosCorretos = true;
        foreach (var tubo in tubos)
        {
            var t = op.Rede.Trechos[(int)Campo(tubo, "IndiceTrecho")];
            var delta = ((XYZ)Campo(tubo, "Inicio") - (XYZ)Campo(tubo, "Fim")) * Mm;
            double h = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            bool vent = t.Tipo == TipoTrechoSanitario.Ventilacao;
            double desnivel = vent ? -delta.Z : delta.Z;
            if (desnivel <= 0) sentidosCorretos = false;
            double minimo = vent ? 1 : DeclividadeRamal.MinimoUsual(t.DnMm);
            (vent ? margensVent : margens).Add(desnivel - h * minimo / 100);
            aparados.Add(new {tipo = t.Tipo.ToString(), t.DnMm, t.PecaId, h, desnivel,
                incl = h > .001 ? (double?)(100 * desnivel / h) : null});
        }
        var pend = Itens(m, "Pendencias");
        var impedimentos = Itens(m, "ImpedimentosDosDestinos");
        var choques = Itens(m, "InterferenciasEstruturais");
        var ligacoes = Itens(m, "DestinosConferidos");
        var pecas = ((IEnumerable)Campo(m, "Conexoes")).Cast<object>().Select(f => new {
            familia = Campo(f, "Familia"), classe = Campo(f, "Classe").ToString(),
            rede = Campo(f, "Sistema").ToString(), pecaDoRamal = Campo(f,"PecaDoRamal"), angulo = Campo(f, "AnguloGraus")}).ToArray();
        var alvo = op.Rede.DestinosAtendidos.SingleOrDefault(d => d.ElementoId == receptor && d.ConectorId == boca && d.Rede == TipoTrechoSanitario.Esgoto);
        completa = sentidosCorretos && alvo != null && ligacoes.Length == op.Rede.DestinosAtendidos.Count &&
            pend.Length + impedimentos.Length + choques.Length == 0 && margens.Count != 0 && margens.Min() >= -.001 &&
            margensVent.Count != 0 && margensVent.Min() >= -.001;
        var falhasEmendas = new List<string>();
        var continuidade = completa ? emendas.Conferir(op,eixos,falhasEmendas) : null;
        if (falhasEmendas.Count > 0) { completa = false; pend = pend.Concat(falhasEmendas).ToArray(); }
        if (completa && auditoria!=null && (auditoria.Pares<3 || auditoria.Falha!=null || auditoria.MaiorVolumeMm3>1e-9*Mm*Mm*Mm))
            throw new InvalidDataException("Conjuntos da redução sem separação física comprovada após a chegada. " + auditoria.Falha + " Volume mm³: " + auditoria.MaiorVolumeMm3);
        var desviosEsperasVentMm=new List<double>();
        if(completa && auditoria!=null && !op.Rede.DestinosAtendidos.Any(d=>d.Rede==TipoTrechoSanitario.Ventilacao))
        {
            for(int i=0;i<op.Rede.Trechos.Count;i++)
            {
                var t=op.Rede.Trechos[i];
                if(t.Tipo!=TipoTrechoSanitario.Ventilacao || op.Rede.Trechos.Any(outro=>outro.Tipo==t.Tipo && outro.InicioMm.Equals(t.FimMm))) continue;
                var esperado=new XYZ(t.FimMm.X/Mm,t.FimMm.Y/Mm,t.FimMm.Z/Mm);
                var fisicos=tubos.Where(tubo=>(int)Campo(tubo,"IndiceTrecho")==i).ToArray();
                if(fisicos.Length==0) throw new InvalidDataException("Espera de ventilação sem tubo materializado.");
                double desvio=fisicos.Min(tubo=>((XYZ)Campo(tubo,"Fim")).DistanceTo(esperado)*Mm);
                if(desvio>.5) throw new InvalidDataException("A espera de ventilação mudou de posição na montagem.");
                desviosEsperasVentMm.Add(desvio);
            }
        }
        return new {op.Nome, op.JoelhosSaidaCaixas, eixosMm = op.ComprimentoEsgotoMm, tubos = tubos.Length,
            conexoes = pecas.Length, pecasMontadas = pecas, aparados, ligacoes, pend, impedimentos, choques, completa, continuidade, eixosCobertosPorCurva, solidosReducao = auditoria, desviosEsperasVentMm,
            recuoCurvaMm = alvo == null ? null : alvo.RecuoCurva45Mm, notas = Itens(m, "NotasDeCatalogo"),
            margemQuedaMm = margens.Count == 0 ? (double?)null : margens.Min(),
            margemVentMm = margensVent.Count == 0 ? (double?)null : margensVent.Min(),
            estruturaParcial = Itens(m, "PendenciasEstruturais")};
    }

    static object Testar(Document d, View vista, Assembly addin, Caso c)
    {
        var cx = Obter(d, c.caixa.First());
        var bc = Obter(d, c.bacia.First());
        var alvo = Obter(d, c.destino);
        int juncao = c.caixa.Last();
        if (juncao != c.bacia.Last() || !(alvo is Pipe)) throw new InvalidDataException("A referência não aponta para a mesma junção e tubo.");
        var destino = Portas(alvo).Single(p => ChegaNaJuncao(p, juncao));
        int boca = destino.Id;
        if (c.bocaEsperada.HasValue && c.bocaEsperada != boca) throw new InvalidDataException("Boca do executivo divergente.");
        var ids = c.caixa.Concat(c.bacia).Concat(new[] { c.destino });
        string antes = Assinatura(d, ids);
        string selecaoIntacta;
        var selecao = new[] {cx.Id, bc.Id};
        try { selecaoIntacta = ColetorPecasSanitarias.LerSelecaoComBocas(d, selecao, null, null).Contexto.Motivo ?? ""; }
        catch (ArgumentException e) { selecaoIntacta = e.Message; }
        if (c.tuboCriticoEsperado.HasValue && !selecaoIntacta.Contains("tubo " + c.tuboCriticoEsperado + " (DN "))
            throw new InvalidDataException("A seleção intacta não identificou o tubo de referência: " + c.tuboCriticoEsperado);
        var eixosCaixa = Eixos(d, c.caixa).ToArray();
        var eixosBacia = Eixos(d, c.bacia).ToArray();
        var opcoes = new List<object>();
        int completas = 0;
        string motivo = null;
        using (var g = new TransactionGroup(d, "QA · comparar montagem com o executivo"))
        {
            g.Start();
            try
            {
                using (var t = new Transaction(d, "QA · liberar temporariamente as bocas do executivo"))
                {
                    t.Start();
                    foreach (var p in Portas(cx).Concat(Portas(bc)).Concat(new[] {destino}))
                        foreach (var vizinha in Ligacoes(p)) p.DisconnectFrom(vizinha);
                    if (t.Commit() != TransactionStatus.Committed) throw new InvalidDataException("Falha ao liberar as bocas.");
                }
                var lida = ColetorPecasSanitarias.LerSelecaoComBocas(d, selecao, null, null);
                foreach (var geo in lida.Contexto.Geometrias.Where(s => s.Id == cx.Id.IntegerValue || s.Id == bc.Id.IntegerValue)) geo.Fixa = true;
                Func<string, string[], int> escolher = (rotulo, nomes) => Array.FindIndex(nomes, s => s.Contains("boca " + boca + " "));
                var ler = addin.GetType(Espaco + "DestinosDeDescarga", true).GetMethod("Ler", Estatico);
                lida.Contexto.Destinos = (IReadOnlyList<DestinoSanitario>)ler.Invoke(null, new object[] {d, new[] {alvo}, lida.Descargas, escolher});
                var unico = lida.Contexto.Destinos.Single();
                if (unico.ElementoId != c.destino || unico.ConectorId != boca) throw new InvalidDataException("O comando interpretou uma boca diferente da executiva.");
                var gerar = addin.GetType(Espaco + "DestinosVentilacao", true).GetMethods(Estatico).Single(m => m.Name == "NoModelo" && m.GetParameters().Length == 3);
                var montar = addin.GetType(Espaco + "ConexoesDaPrevia", true).GetMethod("Capturar", Estatico);
                var propostas = (IReadOnlyList<ImplantacaoSanitaria>)gerar.Invoke(null, new object[] {d, lida.Descargas, lida.Contexto});
                foreach (var proposta in propostas.Where(p => p.Existente))
                {
                    bool completa;
                    using(var emendas = new AuditoriaDeEmendas(d))
                    using(var auditoria = c.verificarSolidosReducao && proposta.Rede.Trechos.Any(t=>t.ReducaoExcentricaMedida) ? new AuditoriaReducao(d) : null)
                    {
                        var montagem = montar.Invoke(null, new object[] {d, vista, proposta});
                        opcoes.Add(MedirMontagem(montagem, proposta, c.destino, boca, auditoria, emendas, out completa));
                    }
                    if (completa) completas++;
                }
            }
            catch (TargetInvocationException e)
            {
                if (!(e.InnerException is ArgumentException) && !(e.InnerException is InvalidOperationException)) throw;
                motivo = e.InnerException.Message;
            }
            finally { if (g.RollBack() != TransactionStatus.RolledBack) throw new InvalidDataException("Falha no rollback."); }
        }
        if (antes != Assinatura(d, ids)) throw new InvalidDataException("Conexões ou posições alteradas no caso " + c.chave);
        if (c.montagensMinimas.HasValue && completas < c.montagensMinimas) throw new InvalidDataException("Menos montagens que o controle em " + c.chave);
        return new {c.chave, c.destino, boca, eixosCaixa, eixosBacia, selecaoIntacta, opcoes, completas, motivo};
    }

    public static string Executar(UIApplication app, string pasta, Assembly addin)
    {
        var cfg = Json.Deserialize<Configuracao>(File.ReadAllText(Path.Combine(pasta, "config.json")));
        var ativa = app.ActiveUIDocument;
        var vistaAtiva = ativa.ActiveGraphicalView.Id;
        var selecionados = ativa.Selection.GetElementIds().Select(id => id.IntegerValue).OrderBy(i => i).ToArray();
        var op = new OpenOptions();
        using (var meta = BasicFileInfo.Extract(cfg.modelo))
            if (meta.IsWorkshared) op.DetachFromCentralOption = DetachFromCentralOption.DetachAndPreserveWorksets;
        var d = app.Application.OpenDocumentFile(ModelPathUtils.ConvertUserVisiblePathToModelPath(cfg.modelo), op);
        object resultado;
        try
        {
            var vista = new FilteredElementCollector(d).OfClass(typeof(View3D)).Cast<View3D>()
                .Where(v => !v.IsTemplate && !v.IsPerspective).OrderByDescending(v => v.Name == "{3D}").First();
            int antes = new FilteredElementCollector(d).WhereElementIsNotElementType().GetElementCount();
            bool modificado = d.IsModified;
            var registros = cfg.casos.Select(c => Testar(d, vista, addin, c)).ToArray();
            int depois = new FilteredElementCollector(d).WhereElementIsNotElementType().GetElementCount();
            if (antes != depois || modificado != d.IsModified) throw new InvalidDataException("Inventário ou estado do modelo alterado.");
            resultado = new {d.Title, antes, depois, build = addin.FullName, mvid = addin.ManifestModule.ModuleVersionId, registros, restaurado = true};
        }
        finally { d.Close(false); }
        if (!app.ActiveUIDocument.Document.Equals(ativa.Document) || ativa.ActiveGraphicalView.Id != vistaAtiva ||
            !selecionados.SequenceEqual(ativa.Selection.GetElementIds().Select(id => id.IntegerValue).OrderBy(i => i)))
            throw new InvalidDataException("Documento ativo, seleção ou vista mudou durante o ensaio.");
        return Json.Serialize(resultado);
    }
}
