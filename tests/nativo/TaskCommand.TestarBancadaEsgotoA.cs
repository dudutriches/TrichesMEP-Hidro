using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

// Compilar separadamente, com QaCommon.cs e Local.Execucao. Um posto por pedido.
// Usa as APIs reais do plugin instalado; nao simula mouse, hook, barra ou captura sob cursor.
// A montagem confirma suas transacoes internas, mas o grupo externo SEMPRE reverte o ensaio.
public static class TaskCommand
{
    private const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string Pasta = Path.Combine(QaCommon.Root, Local.BancadaPasta);
    private static readonly string Arquivo = Path.Combine(Pasta, Local.BancadaArquivo);

    public static string Run(UIApplication app, string root)
    {
        var r = new Dictionary<string, object> { { "ok", false }, { "aprovado", false },
            { "utc", DateTime.UtcNow.ToString("o") }, { "project_saved", false },
            { "escopo", "API instalada: TracadoRamal, CapturaRamal.Avaliar e MontadorRamal. Sem prova de UI/hook." } };
        try
        {
            QaCommon.Guard(app, QaCommon.Root);
            QaCommon.Require(String.Equals(Path.GetFullPath(root).TrimEnd('\\'), Pasta, StringComparison.OrdinalIgnoreCase), "Raiz inesperada.");
            QaCommon.Require(Directory.Exists(Pasta) && (new DirectoryInfo(Pasta).Attributes & FileAttributes.ReparsePoint) == 0,
                "Pasta QA ausente ou redirecionada.");
            var pedido = Ler("pedido.json");
            QaCommon.Require(QaCommon.Text(pedido["modo"]) == "ensaiar", "Modo permitido: ensaiar.");
            int numero = Convert.ToInt32(pedido["posto"]);
            QaCommon.Require(numero >= 1 && numero <= 10, "Somente postos 01 a 10. Postos 11/12 sao preparacao futura.");
            var manifesto = Ler("bancada-manifest.json");
            QaCommon.Require(String.Equals(QaCommon.Text(manifesto["documento"]), Arquivo, StringComparison.OrdinalIgnoreCase), "Manifesto de outra QA.");
            var posto = QaCommon.Array(manifesto["postos"]).Select(QaCommon.Object)
                .Single(p => Convert.ToInt32(p["posto"]) == numero);
            UIDocument ui = app.ActiveUIDocument;
            Document doc = ui == null ? null : ui.Document;
            QaCommon.Require(doc != null && String.Equals(doc.PathName, Arquivo, StringComparison.OrdinalIgnoreCase)
                && !doc.IsReadOnly && !doc.IsLinked && !doc.IsFamilyDocument && !doc.IsModifiable, "Ative a QA esperada, editavel e sem transacao.");
            QaCommon.Require(ui.ActiveGraphicalView != null && ui.ActiveGraphicalView.Id.IntegerValue == Convert.ToInt32(manifesto["vistaId"]),
                "Ative a vista de ensaio do manifesto.");
            string pastaPlugin;
            Assembly plugin = QaCommon.InstalledPlugin(out pastaPlugin);
            Type sessao = plugin.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.SessaoTracadoRamal", true);
            QaCommon.Require(sessao.GetField("_atual", S).GetValue(null) == null, "Encerre a sessao interativa antes do ensaio API.");
            Type montador = plugin.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.MontadorRamal", true);
            MethodInfo montar = montador.GetMethod("Montar", S);
            Assembly core = montar.GetParameters()[4].ParameterType.Assembly;
            r["posto"] = numero; r["manifestoSha256"] = Sha(File.ReadAllBytes(Path.Combine(Pasta, "bancada-manifest.json")));
            r["plugin"] = new { pasta = pastaPlugin, nome = plugin.FullName, mvid = plugin.ManifestModule.ModuleVersionId.ToString(),
                coreMvid = core.ManifestModule.ModuleVersionId.ToString() };
            int[] antesIds = Ids(doc);
            string antesRede = Rede(doc);
            bool antesModificado = doc.IsModified;
            r["antes"] = new { elementos = antesIds.Length, idsSha256 = Sha(Encoding.UTF8.GetBytes(String.Join(",", antesIds))),
                redeSha256 = antesRede, modificado = antesModificado };
            bool passou = false;
            using (var grupo = new TransactionGroup(doc, "QA bancada: ensaio reversivel " + numero))
            {
                QaCommon.Require(grupo.Start() == TransactionStatus.Started, "Grupo externo nao iniciou.");
                try { passou = Ensaiar(doc, posto, numero, core, montador, montar, antesIds, r); }
                catch (Exception ex) { r["erroEnsaio"] = Erro(ex); }
                finally
                {
                    QaCommon.Require(grupo.GetStatus() == TransactionStatus.Started, "Grupo externo perdeu a protecao de rollback.");
                    r["rollback"] = grupo.RollBack().ToString();
                }
            }
            int[] depoisIds = Ids(doc);
            string depoisRede = Rede(doc);
            bool preservado = antesIds.SequenceEqual(depoisIds) && antesRede == depoisRede && antesModificado == doc.IsModified;
            r["depois"] = new { elementos = depoisIds.Length, idsSha256 = Sha(Encoding.UTF8.GetBytes(String.Join(",", depoisIds))),
                redeSha256 = depoisRede, modificado = doc.IsModified };
            r["qaPreservada"] = preservado;
            QaCommon.Require(QaCommon.Text(r["rollback"]) == "RolledBack" && preservado, "Rollback nao preservou IDs, rede ou estado modificado.");
            r["ok"] = true; r["aprovado"] = passou;
        }
        catch (Exception ex) { r["erroHarness"] = Erro(ex); }
        return QaCommon.Json.Serialize(r);
    }

    private static bool Ensaiar(Document doc, Dictionary<string, object> posto, int numero, Assembly core, Type montador,
        MethodInfo montar, int[] antesIds, Dictionary<string, object> r)
    {
        Type pontoTipo = core.GetType("TrichesMEP.Hidro.Core.Geometria.Ponto", true);
        Type tracado = core.GetType("TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TracadoRamal", true);
        var origemDados = QaCommon.Object(posto["origem"]);
        Pipe origem = doc.GetElement(new ElementId(Convert.ToInt32(origemDados["tuboId"]))) as Pipe;
        QaCommon.Require(origem != null, "Tubo de origem do manifesto ausente.");
        QaCommon.Require(origem.GetTypeId().IntegerValue == Convert.ToInt32(posto["tipoTuboId"])
            && SistemaId(origem) == Convert.ToInt32(posto["sistemaTipoId"]), "Tipo ou sistema da origem difere do manifesto.");
        int portaId = Convert.ToInt32(origemDados["conectorId"]);
        Connector porta = origem.ConnectorManager.Lookup(portaId);
        QaCommon.Require(porta != null, "Porta de origem ausente.");
        Connector conferida = (Connector)Chamar(montador.GetMethod("EscolherOrigem", S), null, new object[] { origem, porta.Origin });
        QaCommon.Require(conferida.Id == portaId, "Origem ambigua.");
        double dn = Convert.ToDouble(posto["dnMm"]), declividade = Convert.ToDouble(posto["declividadePercentual"]);
        QaCommon.Require(Math.Abs(porta.Radius * 609.6 - dn) <= 0.1 && declividade > 0, "DN ou declividade do manifesto divergente.");
        XYZ inicio = porta.Origin, eixo = porta.CoordinateSystem.BasisZ;
        double minimo = Math.Max(2 * dn, doc.Application.ShortCurveTolerance * 304.8);
        object ponto = Ponto(pontoTipo, inicio, 304.8);
        object[] alinhamento = { eixo.X, eixo.Y, eixo.Z, declividade, 0.0 };
        QaCommon.Require((bool)Chamar(tracado.GetMethod("SaidaAlinhada", S), null, alinhamento), "Origem incompativel com a declividade pedida.");
        r["origemAntes"] = Medir(origem);
        r["parametros"] = new { dnMm = dn, declividadePercentual = declividade, minimoMm = minimo, quedaOrigemPercentual = alinhamento[4] };
        object alvo = null;
        object[] alternativas;
        string esperado = QaCommon.Text(posto["esperado"]);
        string contrato = numero <= 7 ? "montar" : numero == 8 ? "recusar_dn" : numero == 9 ? "recusar_sistema" : "recusar_curto";
        QaCommon.Require(esperado == contrato, "Resultado esperado do manifesto difere do contrato deste posto.");
        if (numero >= 7 && numero <= 9)
        {
            var dados = QaCommon.Object(posto["alvo"]);
            Pipe tuboAlvo = doc.GetElement(new ElementId(Convert.ToInt32(dados["tuboId"]))) as Pipe;
            QaCommon.Require(tuboAlvo != null, "Alvo ausente.");
            Connector destino = tuboAlvo.ConnectorManager.Lookup(Convert.ToInt32(dados["conectorId"]));
            QaCommon.Require(destino != null && !destino.IsConnected && (tuboAlvo.Location as LocationCurve).Curve is Line, "Alvo nao e ponta livre reta.");
            alvo = Activator.CreateInstance(core.GetType("TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.PontaLivreRamal", true),
                new object[] { tuboAlvo.Id.IntegerValue, destino.Id, Ponto(pontoTipo, destino.Origin, 304.8),
                    Ponto(pontoTipo, destino.CoordinateSystem.BasisZ, 1), destino.Radius * 609.6, SistemaId(tuboAlvo) });
            object captura = Chamar(core.GetType("TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.CapturaRamal", true).GetMethod("Avaliar", S), null,
                new object[] { ponto, eixo.X, eixo.Y, SistemaId(origem), dn, declividade, minimo, alvo });
            string recusa = (string)P(captura, "Recusa");
            r["captura"] = new { alvo = Medir(tuboAlvo), recusa = recusa, aviso = P(captura, "Aviso") };
            alternativas = Itens(P(captura, "Alternativas"));
            if (numero == 8) return recusa != null && recusa.Contains("O traçado não insere redução") && alternativas.Length == 0;
            if (numero == 9) return recusa != null && recusa.Contains("outro sistema") && alternativas.Length == 0;
            QaCommon.Require(recusa == null, "Captura compativel recusada: " + recusa);
        }
        else
        {
            object[] destino = QaCommon.Array(posto["destinoMm"]);
            // Sobrecarga com o motivo: sem rota, ele vem pelo ultimo argumento (out).
            MethodInfo calcular = tracado.GetMethods(S).Single(m => m.Name == "CalcularAlternativas" && m.GetParameters().Length == 10);
            object[] argumentos = { ponto, eixo.X, eixo.Y, Convert.ToDouble(destino[0]), Convert.ToDouble(destino[1]), dn, declividade, minimo, false, null };
            alternativas = Itens(Chamar(calcular, null, argumentos));
            if (numero == 10)
            {
                r["recusa"] = argumentos[9];
                r["alternativas"] = alternativas.Length;
                return alternativas.Length == 0 && r["recusa"] != null && QaCommon.Text(r["recusa"]).Contains("mínimo");
            }
        }
        string alternativaId = numero == 1 || numero == 7 ? "reta" : "45-final";
        r["alternativasDisponiveis"] = alternativas.Select(a => P(a, "Id")).ToArray();
        object alternativa = alternativas.Single(a => (string)P(a, "Id") == alternativaId);
        object rota = P(alternativa, "Rota");
        XYZ[] pontos = Itens(P(rota, "PontosMm")).Select(p => new XYZ(D(p, "X") / 304.8, D(p, "Y") / 304.8, D(p, "Z") / 304.8)).ToArray();
        r["rota"] = new { alternativa = alternativaId, pontosMm = pontos.Select(Mm).ToArray(),
            comprimentoHorizontalMm = P(rota, "ComprimentoHorizontalMm"), quedaMm = P(rota, "QuedaMm") };
        r["etapa"] = "MontadorRamal.Montar";
        object montagem = Chamar(montar, null, new object[] { doc, origem.Id, portaId, pontos, rota, alvo });
        r["etapa"] = "medicao apos commit interno";
        int[] novosIds = Ids(doc).Except(antesIds).ToArray();
        Element[] novos = novosIds.Select(id => doc.GetElement(new ElementId(id))).ToArray();
        Pipe[] tubos = novos.OfType<Pipe>().ToArray();
        FamilyInstance[] conexoes = novos.OfType<FamilyInstance>().Where(f => Portas(f).Length > 0).ToArray();
        r["novosIds"] = novosIds;
        r["tubosGerados"] = tubos.Select(Medir).ToArray();
        r["familiasGeradas"] = conexoes.Select(Medir).ToArray();
        r["origemDepois"] = Medir((Pipe)doc.GetElement(origem.Id));
        QaCommon.Require(tubos.Length == pontos.Length - 1, "Numero de tubos criados difere da rota.");
        QaCommon.Require(conexoes.Length == tubos.Length + (alvo == null ? 0 : 1), "Numero de conexoes difere da montagem esperada.");
        QaCommon.Require(conexoes.All(f => f.Symbol.FamilyName.StartsWith(Local.BancadaFabricante, StringComparison.OrdinalIgnoreCase)), "Montagem gerou conexao fora das familias do fabricante.");
        foreach (Pipe tubo in tubos)
        {
            QaCommon.Require(tubo.GetTypeId() == origem.GetTypeId() && SistemaId(tubo) == SistemaId(origem), "Tipo ou sistema alterado.");
            Connector[] pontas = Portas(tubo);
            QaCommon.Require(pontas.Length == 2 && pontas.All(c => Math.Abs(c.Radius * 609.6 - dn) <= 0.1), "DN dos tubos alterado.");
            XYZ delta = pontas[1].Origin - pontas[0].Origin;
            double horizontal = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            QaCommon.Require(horizontal > 0 && Math.Abs(Math.Abs(delta.Z) / horizontal * 100 - declividade) <= 0.05, "Declividade real divergente.");
            QaCommon.Require(Enumerable.Range(0, pontos.Length - 1).Any(i => pontas.All(c =>
                (c.Origin - pontos[i]).CrossProduct((pontos[i + 1] - pontos[i]).Normalize()).GetLength() * 304.8 <= 1)), "Tubo saiu dos eixos previstos.");
        }
        var permitidos = new HashSet<int>(tubos.Select(t => t.Id.IntegerValue).Concat(conexoes.Select(f => f.Id.IntegerValue)));
        permitidos.Add(origem.Id.IntegerValue);
        if (alvo != null) permitidos.Add((int)P(alvo, "TuboId"));
        foreach (FamilyInstance f in conexoes)
        {
            Connector[] portas = Portas(f);
            QaCommon.Require(portas.Length == 2 && portas.All(c => c.Shape == ConnectorProfileType.Round && Math.Abs(c.Radius * 609.6 - dn) <= 0.1),
                "Conexao fora do contrato de duas portas e DN constante.");
            foreach (Connector c in portas)
            {
                Connector[] refs = Ligadas(c);
                QaCommon.Require(refs.Length == 1 && permitidos.Contains(refs[0].Owner.Id.IntegerValue)
                    && refs[0].IsConnectedTo(c) && refs[0].Origin.DistanceTo(c.Origin) * 304.8 <= 1, "Conexao fisica divergente.");
            }
        }
        var vistos = new HashSet<int>(); var fila = new Queue<int>(); fila.Enqueue(origem.Id.IntegerValue);
        while (fila.Count != 0)
        {
            int id = fila.Dequeue(); if (!vistos.Add(id)) continue;
            foreach (Connector c in Portas(doc.GetElement(new ElementId(id))))
                foreach (Connector q in Ligadas(c)) if (permitidos.Contains(q.Owner.Id.IntegerValue)) fila.Enqueue(q.Owner.Id.IntegerValue);
        }
        QaCommon.Require(permitidos.All(vistos.Contains), "Rede criada nao forma um conjunto conectado a origem.");
        Pipe final = (Pipe)doc.GetElement((ElementId)P(montagem, "TuboFinalId"));
        Connector pontaFinal = final.ConnectorManager.Lookup((int)P(montagem, "ConectorFinalId"));
        bool conectado = (bool)P(montagem, "Conectado");
        r["resultadoMontagem"] = new { tuboFinalId = final.Id.IntegerValue, conectorFinalId = pontaFinal.Id,
            conectado = conectado, distanciaDestinoMm = pontaFinal.Origin.DistanceTo(pontos.Last()) * 304.8 };
        QaCommon.Require(conectado == (alvo != null) && pontaFinal.IsConnected == conectado, "Estado da ponta final divergente.");
        if (alvo == null) QaCommon.Require(pontaFinal.Origin.DistanceTo(pontos.Last()) * 304.8 <= 1, "Ponta final longe do destino.");
        r["etapa"] = "medicoes aprovadas";
        return true;
    }

    private static Dictionary<string, object> Ler(string nome) { return QaCommon.Object(QaCommon.Json.DeserializeObject(File.ReadAllText(Path.Combine(Pasta, nome)))); }
    private static object P(object obj, string nome) { return obj.GetType().GetProperty(nome, I).GetValue(obj, null); }
    private static double D(object obj, string nome) { return Convert.ToDouble(P(obj, nome)); }
    private static object[] Itens(object obj) { return ((IEnumerable)obj).Cast<object>().ToArray(); }
    private static object Ponto(Type tipo, XYZ p, double fator) { return Activator.CreateInstance(tipo, new object[] { p.X * fator, p.Y * fator, p.Z * fator }); }
    private static object Chamar(MethodInfo metodo, object obj, object[] args) { return metodo.Invoke(obj, args); }
    private static string Erro(Exception ex) { while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException; return ex.GetType().Name + ": " + ex.Message; }
    private static string Sha(byte[] bytes) { using (var sha = SHA256.Create()) return QaCommon.Hex(sha.ComputeHash(bytes)); }
    private static double[] Mm(XYZ p) { return new[] { p.X * 304.8, p.Y * 304.8, p.Z * 304.8 }; }
    private static int SistemaId(Pipe tubo) { return tubo.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId().IntegerValue; }
    private static int[] Ids(Document doc) { return new FilteredElementCollector(doc).WherePasses(new LogicalOrFilter(new ElementIsElementTypeFilter(false),
        new ElementIsElementTypeFilter(true))).ToElementIds().Select(id => id.IntegerValue).OrderBy(id => id).ToArray(); }
    private static Connector[] Portas(Element e)
    {
        Pipe p = e as Pipe; FamilyInstance f = e as FamilyInstance;
        ConnectorManager cm = p != null ? p.ConnectorManager : f != null && f.MEPModel != null ? f.MEPModel.ConnectorManager : null;
        return cm == null ? new Connector[0] : cm.Connectors.Cast<Connector>().Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End).OrderBy(c => c.Id).ToArray();
    }
    private static Connector[] Ligadas(Connector c) { return c.AllRefs.Cast<Connector>().Where(q => q.Owner.Id != c.Owner.Id && q.ConnectorType == ConnectorType.End && c.IsConnectedTo(q)).OrderBy(q => q.Owner.Id.IntegerValue).ThenBy(q => q.Id).ToArray(); }
    private static object Medir(Element e)
    {
        Pipe p = e as Pipe; FamilyInstance f = e as FamilyInstance;
        Connector[] portas = Portas(e);
        double? declive = null;
        if (p != null && portas.Length == 2) { XYZ d = portas[1].Origin - portas[0].Origin; double h = Math.Sqrt(d.X * d.X + d.Y * d.Y); if (h > 0) declive = Math.Abs(d.Z) / h * 100; }
        return new { id = e.Id.IntegerValue, tipoId = e.GetTypeId().IntegerValue, tipo = p != null ? p.PipeType.Name : f != null ? f.Symbol.Name : e.Name,
            familia = f == null ? null : f.Symbol.FamilyName, sistemaId = p == null ? (int?)null : SistemaId(p), declividadePercentual = declive,
            portas = portas.Select(c => new { id = c.Id, xyzMm = Mm(c.Origin), direcao = new[] { c.CoordinateSystem.BasisZ.X, c.CoordinateSystem.BasisZ.Y, c.CoordinateSystem.BasisZ.Z },
                dnMm = c.Shape == ConnectorProfileType.Round ? (double?)(c.Radius * 609.6) : null, conectada = c.IsConnected,
                refs = Ligadas(c).Select(q => new { dono = q.Owner.Id.IntegerValue, porta = q.Id }).ToArray() }).ToArray() };
    }
    private static string Rede(Document doc)
    {
        Element[] rede = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Element>()
            .Concat(new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().Where(f => Portas(f).Length > 0))
            .OrderBy(e => e.Id.IntegerValue).ToArray();
        return Sha(Encoding.UTF8.GetBytes(QaCommon.Json.Serialize(rede.Select(Medir).ToArray())));
    }
}
