using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExternalService;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

// Harness de observacao do Tracar Ramal. Le pedido.json na raiz e devolve JSON.
// Nunca salva documentos nem fecha os existentes. "editar" e "tipoSemCurva" alteram a QA propria; "pedir", "tecla" e
// "faixa" podem fazer a sessao, ou o comando postado, altera-la. Os modos que agem na sessao exigem que ela seja de uma copia QA.
// "abrir" de um modelo com a copia fechada grava a TransmissionData no arquivo da copia (vinculos descarregados, transmitido).
// "doc":"qa2" dirige o pedido a segunda copia propria (QA2), usada para ensaiar troca e fechamento de documento.
// "doc":"<nome>" dirige o pedido a um modelo de local.json (Local.Modelos): copia QA de outro projeto, dentro da raiz.
public static class TaskCommand
{
    private const string Chave = "HidroQa.Robustez.Sessao";
    // Planta de ensaio e tubo de amostra da copia do pedido: IDs de local.json (classe Local, gerada por compilar.ps1).
    // Definidos no inicio de cada pedido; os pedidos da Ponte chegam um de cada vez.
    private static int ViewId, ReferencePipe;
    private const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    // Raiz de execucao: pasta da Ponte (so de la ela aceita DLL e pedido). Os logs do plugin vao para a pasta
    // local dos registros, junto dos recibos.
    private static readonly string Raiz = Path.Combine(QaCommon.Root, "robustez");
    private const string Logs = Local.Logs;
    private static readonly string PathQa1 = Path.Combine(QaCommon.Root, @"tracado-interativo\Hidro-Tracado-Interativo-QA.rvt");
    private static readonly string PathQa2 = Path.Combine(QaCommon.Root, @"robustez\Hidro-Robustez-QA2.rvt");

    // O harness edita a copia: um modelo fora da raiz poderia ser um projeto do usuario.
    private static string PathModelo(object[] modelo)
    {
        string caminho = Path.GetFullPath(Path.Combine(QaCommon.Root, (string)modelo[1]));
        QaCommon.Require(caminho.StartsWith(QaCommon.Root + "\\", StringComparison.OrdinalIgnoreCase), "Modelo fora da raiz de execucao.");
        return caminho;
    }

    public static string Run(UIApplication app, string root)
    {
        var r = new Dictionary<string, object>();
        r["ok"] = false; r["utc"] = DateTime.UtcNow.ToString("o");
        try
        {
            QaCommon.Guard(app, QaCommon.Root);
            QaCommon.Require(String.Equals(Path.GetFullPath(root).TrimEnd('\\'), Raiz, StringComparison.OrdinalIgnoreCase), "Raiz inesperada.");
            var pedido = QaCommon.Object(QaCommon.Json.DeserializeObject(File.ReadAllText(Path.Combine(Raiz, "pedido.json"))));
            string modo = QaCommon.Text(pedido["modo"]);
            string doc = pedido.ContainsKey("doc") ? QaCommon.Text(pedido["doc"]) : "";
            object[] modelo = Local.Modelos.SingleOrDefault(m => (string)m[0] == doc);
            QaCommon.Require(doc == "" || doc == "qa2" || modelo != null, "doc desconhecido: " + doc);
            string PathQa = doc == "qa2" ? PathQa2 : modelo != null ? PathModelo(modelo) : PathQa1;
            ViewId = modelo != null ? (int)modelo[2] : Local.VistaId;
            ReferencePipe = modelo != null ? (int)modelo[3] : Local.TuboDeReferencia;
            r["modo"] = modo;
            string pasta;
            Assembly plugin = QaCommon.InstalledPlugin(out pasta);
            r["plugin"] = plugin.FullName; r["versao"] = Path.GetFileName(pasta); r["logs"] = Logs;
            Type tipo = plugin.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.SessaoTracadoRamal", true);
            Document qa = app.Application.Documents.Cast<Document>()
                .SingleOrDefault(d => String.Equals(d.PathName, PathQa, StringComparison.OrdinalIgnoreCase));
            if (modo == "abrir")
            {
                // Abre (ou ativa) somente a copia QA propria e sua planta de teste. Nao salva nem fecha nada.
                // Modelo ainda fechado: vinculos descarregados no arquivo da copia antes de abrir (os caminhos sao do
                // projeto original). Copia ja aberta, inclusive a mao, segue como esta.
                if (modelo != null && qa == null) r["vinculos"] = DescarregarVinculos(PathQa);
                UIDocument aberto = qa != null && app.ActiveUIDocument != null && app.ActiveUIDocument.Document.Equals(qa)
                    ? app.ActiveUIDocument : app.OpenAndActivateDocument(PathQa);
                // Planta ainda nao escolhida (vistaId 0 em local.json): lista as plantas para escolher.
                if (ViewId != 0) aberto.ActiveView = (View)aberto.Document.GetElement(new ElementId(ViewId));
                else r["plantas"] = new FilteredElementCollector(aberto.Document).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                    .Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan)
                    .Select(v => new { id = v.Id.IntegerValue, nome = v.Name, nivel = v.GenLevel == null ? null : v.GenLevel.Name }).ToArray();
                qa = aberto.Document;
                r["documentos"] = app.Application.Documents.Cast<Document>()
                    .Select(d => new { titulo = d.Title, modificado = d.IsModified, caminho = d.PathName }).ToArray();
            }
            QaCommon.Require(qa != null && !qa.IsReadOnly && !qa.IsLinked, "QA propria nao esta aberta.");
            UIDocument ui = app.ActiveUIDocument;
            bool ativa = ui != null && ui.Document.Equals(qa) && ui.ActiveGraphicalView != null
                && ui.ActiveGraphicalView.Id.IntegerValue == ViewId;
            r["qaAtiva"] = ativa;
            r["ativo"] = ui == null ? null : ui.Document.Title + " | " + (ui.ActiveGraphicalView == null ? "" : ui.ActiveGraphicalView.Name);
            object atual = tipo.GetField("_atual", S).GetValue(null);

            if (modo == "estado")
            {
                object guardada = AppDomain.CurrentDomain.GetData(Chave);
                r["sessao"] = QaCommon.Json.DeserializeObject(tipo.GetMethod("Diagnostico", S).Invoke(null, null).ToString());
                r["atualPresente"] = atual != null;
                r["guardadaPresente"] = guardada != null;
                r["guardadaEhAtual"] = atual != null && Object.ReferenceEquals(atual, guardada);
                object alvo = atual ?? guardada;
                r["detalhe"] = Tentar(delegate { return Detalhe(alvo); });
                r["previa"] = Tentar(delegate { return Previa(alvo); });
                r["entrada"] = Tentar(delegate { return Entrada(alvo); });
                r["barra"] = Tentar(delegate { return Barra(alvo); });
                if (ativa) r["vista"] = Tentar(delegate { return Vista(ui, pedido); });
                r["contagem"] = Contagem(qa);
                if (pedido.ContainsKey("desdeId"))
                {
                    int desde = Convert.ToInt32(pedido["desdeId"]);
                    r["tubosDesde"] = new FilteredElementCollector(qa).OfClass(typeof(Pipe)).Cast<Pipe>()
                        .Where(p => p.Id.IntegerValue > desde).OrderBy(p => p.Id.IntegerValue).Select(Medir).ToArray();
                    r["elementosDesde"] = Ids(qa).Where(id => id > desde).OrderBy(id => id).Select(id => Info(qa, id)).ToArray();
                }
            }
            else if (modo == "levantamento")
            {
                QaCommon.Require(ativa, "Ative a planta de ensaio da QA.");
                r["vista"] = Vista(ui, pedido);
                r["contagem"] = Contagem(qa);
                r["pontasLivres"] = new FilteredElementCollector(qa, new ElementId(ViewId)).OfClass(typeof(Pipe)).Cast<Pipe>()
                    .OrderBy(p => p.Id.IntegerValue).SelectMany(p => Portas(p).Where(c => !c.IsConnected).Select(c => Ponta(p, c))).ToArray();
                int desde = pedido.ContainsKey("desdeId") ? Convert.ToInt32(pedido["desdeId"]) : int.MaxValue;
                r["elementosDesde"] = Ids(qa).Where(id => id > desde).OrderBy(id => id).Select(id => Info(qa, id)).ToArray();
                r["dpi"] = new { sistema = GetDpiForSystem(), janela = GetDpiForWindow(app.MainWindowHandle) };
            }
            else if (modo == "enquadrar")
            {
                QaCommon.Require(ativa && atual == null, "Ative a QA sem sessao aberta.");
                object[] a = QaCommon.Array(pedido["retanguloMm"]);
                UIView v = ui.GetOpenUIViews().Single(x => x.ViewId.IntegerValue == ViewId);
                double z = ui.ActiveGraphicalView.GenLevel == null ? 0 : ui.ActiveGraphicalView.GenLevel.ProjectElevation;
                v.ZoomAndCenterRectangle(new XYZ(Pe(a[0]), Pe(a[1]), z), new XYZ(Pe(a[2]), Pe(a[3]), z));
                r["vista"] = Vista(ui, pedido);
            }
            else if (modo == "iniciar")
            {
                QaCommon.Require(ativa && atual == null, "Ative a QA sem sessao aberta.");
                // O harness nao passa pelo comando: liga o log do plugin numa pasta propria para ler falhas so registradas.
                string core = plugin.GetReferencedAssemblies().First(x => x.Name == "TrichesMEP.Hidro.Core").FullName;
                AppDomain.CurrentDomain.GetAssemblies().First(x => x.FullName == core)
                    .GetType("TrichesMEP.Hidro.Core.Infra.Log", true).GetMethod("Configurar")
                    .Invoke(null, new object[] { Logs });
                tipo.GetMethod("Iniciar", S).Invoke(null, new object[] { app, new ElementId(Convert.ToInt32(pedido["tubo"])),
                    Convert.ToInt32(pedido["porta"]), Convert.ToDouble(pedido["declividade"]) });
                AppDomain.CurrentDomain.SetData(Chave, tipo.GetField("_atual", S).GetValue(null));
                r["sessao"] = QaCommon.Json.DeserializeObject(tipo.GetMethod("Diagnostico", S).Invoke(null, null).ToString());
            }
            else if (modo == "faixa")
            {
                QaCommon.Require(ativa, "Ative a planta de ensaio da QA.");
                app.PostCommand(RevitCommandId.LookupCommandId(QaCommon.Text(pedido["comando"])));
            }
            else if (modo == "guardar")
            {
                QaCommon.Require(atual != null, "Sem sessao ativa para guardar.");
                AppDomain.CurrentDomain.SetData(Chave, atual);
            }
            else if (modo == "marcar")
            {
                // Prova de desinscricao: em sessao ja descartada, um evento ainda inscrito reescreveria estes campos.
                object guardada = AppDomain.CurrentDomain.GetData(Chave);
                QaCommon.Require(guardada != null && atual == null && (bool)F(guardada, "_descartada"), "Requer sessao guardada e ja encerrada.");
                guardada.GetType().GetField("_erro", I).SetValue(guardada, "QA-MARCA");
                guardada.GetType().GetField("_invalidada", I).SetValue(guardada, false);
                r["detalhe"] = Detalhe(guardada);
            }
            else if (modo == "editar")
            {
                // Edicao externa na QA propria: cria tubos sanitarios de teste (origens e alvos).
                Pipe amostra = qa.GetElement(new ElementId(ReferencePipe)) as Pipe;
                ViewPlan planta = qa.GetElement(new ElementId(ViewId)) as ViewPlan;
                QaCommon.Require(amostra != null && planta != null && planta.GenLevel != null, "Referencias da amostra ausentes.");
                ElementId sistema = pedido.ContainsKey("sistemaDe")
                    ? ((Pipe)qa.GetElement(new ElementId(Convert.ToInt32(pedido["sistemaDe"])))).get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId()
                    : amostra.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId();
                var criados = new List<object>();
                using (var tx = new Transaction(qa, "QA robustez: tubos de teste"))
                {
                    QaCommon.Require(tx.Start() == TransactionStatus.Started, "Transacao nao iniciou.");
                    foreach (object item in QaCommon.Array(pedido["tubos"]))
                    {
                        object[] t = QaCommon.Array(item);
                        ElementId tipoTubo = pedido.ContainsKey("tipo") ? new ElementId(Convert.ToInt32(pedido["tipo"])) : amostra.GetTypeId();
                        Pipe novo = Pipe.Create(qa, sistema, tipoTubo, planta.GenLevel.Id,
                            new XYZ(Pe(t[0]), Pe(t[1]), Pe(t[2])), new XYZ(Pe(t[3]), Pe(t[4]), Pe(t[5])));
                        QaCommon.Require(novo.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(Pe(t[6])), "DN recusado.");
                        criados.Add(novo);
                    }
                    qa.Regenerate();
                    QaCommon.Require(tx.Commit() == TransactionStatus.Committed, "Transacao nao confirmou.");
                }
                r["criados"] = criados.Cast<Pipe>().Select(Medir).ToArray();
                r["contagem"] = Contagem(qa);
            }
            else if (modo == "abrir") r["contagem"] = Contagem(qa);
            else if (modo == "fecharAtivo")
            {
                // Fechamento nativo (Arquivo > Fechar) do documento ativo, somente quando ele e a copia QA2 propria.
                // Serve para ensaiar DocumentClosing com a sessao aberta nesse documento.
                QaCommon.Require(String.Equals(app.ActiveUIDocument.Document.PathName, PathQa2, StringComparison.OrdinalIgnoreCase), "O documento ativo nao e a QA2.");
                r["modificado"] = app.ActiveUIDocument.Document.IsModified;
                QaCommon.Require(!app.ActiveUIDocument.Document.IsModified, "QA2 modificada: o Fechar nativo pediria para salvar.");
                app.PostCommand(RevitCommandId.LookupPostableCommandId(PostableCommand.Close));
            }
            else if (modo == "fechar2")
            {
                // Fecha sem salvar somente a copia QA2 propria, e so quando ela nao e o documento ativo.
                Document qa2 = app.Application.Documents.Cast<Document>()
                    .SingleOrDefault(d => String.Equals(d.PathName, PathQa2, StringComparison.OrdinalIgnoreCase));
                QaCommon.Require(qa2 != null && !qa2.Equals(app.ActiveUIDocument.Document), "QA2 fechada ou ativa.");
                r["fechou"] = qa2.Close(false);
            }
            else if (modo == "vista")
            {
                // Troca a vista ativa da QA (para ensaiar o encerramento da sessao por mudanca de vista) ou volta a planta.
                View destino = pedido.ContainsKey("nome")
                    ? new FilteredElementCollector(qa).OfClass(typeof(View)).Cast<View>()
                        .First(v => !v.IsTemplate && v.Name == QaCommon.Text(pedido["nome"]) && v.ViewType.ToString() == QaCommon.Text(pedido["tipo"]))
                    : (View)qa.GetElement(new ElementId(ViewId));
                app.ActiveUIDocument.ActiveView = destino;
                r["vistaAtiva"] = destino.Name + " (" + destino.ViewType + ")";
            }
            else if (modo == "redesenhar")
            {
                // Experimento: o que faz o Revit redesenhar a previa quando a moldura da vista ficou inativa.
                QaCommon.Require(atual != null && ativa, "Sem sessao ativa na planta QA.");
                IntPtr vista = (IntPtr)F(F(atual, "_entrada"), "_vista");
                string como = QaCommon.Text(pedido["como"]);
                if (como == "refresh") ui.RefreshActiveView();
                else if (como == "invalidar") r["retorno"] = RedrawWindow(vista, IntPtr.Zero, IntPtr.Zero, 0x0185); // INVALIDATE|ERASE|ALLCHILDREN|UPDATENOW
                else if (como == "abertas") ui.UpdateAllOpenViews();
                else if (como == "ativar") { SetActiveWindow(app.MainWindowHandle); SendMessage(GetParent(vista), 0x0006, new IntPtr(1), IntPtr.Zero); }
                else if (como == "medir")
                {
                    // Custo de cada chamada (media de 10) e se o desenho acontece dentro da propria chamada.
                    object previa = F(atual, "_previa");
                    FieldInfo desenhada = previa.GetType().GetField("_desenhada", I);
                    desenhada.SetValue(previa, false);
                    ui.RefreshActiveView(); r["refreshSincrono"] = desenhada.GetValue(previa);
                    var relogio = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 10; i++) ui.RefreshActiveView();
                    r["refreshMs"] = relogio.Elapsed.TotalMilliseconds / 10;
                    desenhada.SetValue(previa, false);
                    ui.UpdateAllOpenViews(); r["abertasSincrono"] = desenhada.GetValue(previa);
                    relogio.Restart();
                    for (int i = 0; i < 10; i++) ui.UpdateAllOpenViews();
                    r["abertasMs"] = relogio.Elapsed.TotalMilliseconds / 10;
                    r["vistasAbertas"] = ui.GetOpenUIViews().Count;
                }
                r["previa"] = Previa(atual);
            }
            else if (modo == "sistemas")
            {
                r["sistemas"] = new FilteredElementCollector(qa).OfClass(typeof(Pipe)).Cast<Pipe>()
                    .GroupBy(t => t.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId().IntegerValue)
                    .Select(g =>
                    {
                        PipingSystemType st = qa.GetElement(new ElementId(g.Key)) as PipingSystemType;
                        return new { id = g.Key, nome = st == null ? null : st.Name, classe = st == null ? null : st.SystemClassification.ToString(),
                            tubos = g.Count(), amostra = g.Min(t => t.Id.IntegerValue) };
                    }).OrderBy(x => x.nome).ToArray();
            }
            else if (modo == "angulos")
            {
                // Angulo real de cada conexao de tubo com ID maior que depoisDe: pelos conectores e pelos parametros
                // de angulo da instancia. So leitura.
                int depoisDe = Convert.ToInt32(pedido["depoisDe"]);
                r["conexoes"] = new FilteredElementCollector(qa).OfCategory(BuiltInCategory.OST_PipeFitting)
                    .OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                    .Where(f => f.Id.IntegerValue > depoisDe).OrderBy(f => f.Id.IntegerValue)
                    .Select(f =>
                    {
                        Connector[] portas = f.MEPModel == null || f.MEPModel.ConnectorManager == null ? new Connector[0]
                            : f.MEPModel.ConnectorManager.Connectors.Cast<Connector>()
                                .Where(c => c.ConnectorType == ConnectorType.End).ToArray();
                        object dobra = null;
                        if (portas.Length == 2)
                            dobra = (Math.PI - portas[0].CoordinateSystem.BasisZ.AngleTo(portas[1].CoordinateSystem.BasisZ)) * 180 / Math.PI;
                        return new
                        {
                            id = f.Id.IntegerValue, familia = f.Symbol.FamilyName, tipo = f.Symbol.Name, dobraGraus = dobra,
                            parametrosDeAngulo = f.Parameters.Cast<Parameter>()
                                .Where(p => p.StorageType == StorageType.Double && p.Definition.GetDataType() == SpecTypeId.Angle)
                                .Select(p => new { nome = p.Definition.Name, graus = p.AsDouble() * 180 / Math.PI })
                                .OrderBy(p => p.nome).ToArray()
                        };
                    }).ToArray();
            }
            else if (modo == "tipos")
            {
                // Tipos de tubo da QA e a conexao que cada um usa em curvas (preferencias de roteamento).
                r["tipos"] = new FilteredElementCollector(qa).OfClass(typeof(PipeType)).Cast<PipeType>().OrderBy(t => t.Name)
                    .Select(t =>
                    {
                        RoutingPreferenceManager m = t.RoutingPreferenceManager;
                        var curvas = new List<string>();
                        for (int i = 0; i < m.GetNumberOfRules(RoutingPreferenceRuleGroupType.Elbows); i++)
                        {
                            Element parte = qa.GetElement(m.GetRule(RoutingPreferenceRuleGroupType.Elbows, i).MEPPartId);
                            FamilySymbol simbolo = parte as FamilySymbol;
                            curvas.Add(simbolo == null ? "?" : simbolo.FamilyName + " : " + simbolo.Name);
                        }
                        return new { id = t.Id.IntegerValue, nome = t.Name, curvas };
                    }).ToArray();
            }
            else if (modo == "tipoSemCurva")
            {
                // Tipo de tubo proprio da QA sem regra de curva: o ensaio da curva real da sessao falha com ele.
                PipeType novo = new FilteredElementCollector(qa).OfClass(typeof(PipeType)).Cast<PipeType>()
                    .FirstOrDefault(t => t.Name == "QA sem curva");
                if (novo == null)
                {
                    using (var tx = new Transaction(qa, "QA robustez: tipo sem curva"))
                    {
                        QaCommon.Require(tx.Start() == TransactionStatus.Started, "Transacao nao iniciou.");
                        PipeType amostra = (PipeType)qa.GetElement(((Pipe)qa.GetElement(new ElementId(ReferencePipe))).GetTypeId());
                        novo = (PipeType)amostra.Duplicate("QA sem curva");
                        RoutingPreferenceManager m = novo.RoutingPreferenceManager;
                        while (m.GetNumberOfRules(RoutingPreferenceRuleGroupType.Elbows) > 0)
                            m.RemoveRule(RoutingPreferenceRuleGroupType.Elbows, 0);
                        QaCommon.Require(tx.Commit() == TransactionStatus.Committed, "Transacao nao confirmou.");
                    }
                }
                r["tipo"] = novo.Id.IntegerValue;
            }
            else if (modo == "tecla")
            {
                // Tecla por mensagem na fila da thread do Revit: passa pelo hook da sessao como uma tecla real,
                // sem teclado global (o app do Claude trata Esc global como parada).
                QaCommon.Require(atual != null, "Sem sessao ativa.");
                SessaoNaQa(atual);
                object entrada = F(atual, "_entrada");
                IntPtr alvo = QaCommon.Text(pedido["alvo"]) == "barra" ? (IntPtr)F(entrada, "_barra") : (IntPtr)F(entrada, "_vista");
                int vk = Convert.ToInt32(pedido["vk"]);
                if (pedido.ContainsKey("antes"))
                    foreach (object nome in QaCommon.Array(pedido["antes"]))
                    {
                        MethodInfo pedir = tipo.GetMethod("PedirPelaBarra", I);
                        pedir.Invoke(atual, new object[] { Enum.Parse(pedir.GetParameters()[0].ParameterType, QaCommon.Text(nome)) });
                    }
                r["postou"] = PostMessage(alvo, 0x100, new IntPtr(vk), new IntPtr(1)) && PostMessage(alvo, 0x101, new IntPtr(vk), new IntPtr(unchecked((int)0xC0000001)));
                r["alvo"] = Janela(alvo);
            }
            else if (modo == "primeiroCliqueSemFrame")
            {
                // Inicia e entrega o primeiro clique no mesmo contexto, antes de qualquer Idling/frame intermediario.
                // Habilita pelo metodo de producao; nao escreve camera, cursor ou estado para fabricar a falha.
                QaCommon.Require(ativa && atual == null, "Ative a QA sem sessao aberta.");
                int[] xy = Pixels(ui, pedido, 2);
                QaCommon.Require(pedido.ContainsKey("fixadoEsperado"), "Informe fixadoEsperado para distinguir reproducao e regressao.");
                r["prova"] = "API sincrona: inicio e primeira pressao na politica real, sem frame intermediario ou mouse fisico";
                r["antes"] = Contagem(qa);
                tipo.GetMethod("Iniciar", S).Invoke(null, new object[] { app, new ElementId(Convert.ToInt32(pedido["tubo"])),
                    Convert.ToInt32(pedido["porta"]), Convert.ToDouble(pedido["declividade"]) });
                atual = tipo.GetField("_atual", S).GetValue(null);
                AppDomain.CurrentDomain.SetData(Chave, atual);
                var mensagens = new List<object>();
                r["mensagens"] = mensagens;
                try
                {
                    object estado = F(atual, "_estado"), entrada = F(atual, "_entrada");
                    QaCommon.Require(P(estado, "Destino") == null && F(atual, "_cursor") == null, "Um quadro de destino ja foi calculado.");
                    r["antesClique"] = Detalhe(atual);
                    entrada.GetType().GetMethod("HabilitarSeDisponivel", I).Invoke(entrada, null);
                    QaCommon.Require((bool)P(F(entrada, "_entrada"), "Habilitada"), "Entrada indisponivel na QA.");
                    MensagemPolitica(atual, 0x201, 0, xy[0], xy[1], mensagens);
                    MensagemPolitica(atual, 0x202, 0, xy[0], xy[1], mensagens);
                    r["pedidoAntesProcessar"] = Detalhe(atual);
                    tipo.GetMethod("ProcessarAcao", I).Invoke(atual, null);
                    r["depoisClique"] = Detalhe(atual);
                    r["fixou"] = P(estado, "Fixado"); r["fixadoEsperado"] = Convert.ToBoolean(pedido["fixadoEsperado"]);
                    QaCommon.Require((bool)r["fixou"] == (bool)r["fixadoEsperado"] && Convert.ToInt32(F(atual, "_montagens")) == 0,
                        "Resultado do primeiro clique divergiu do esperado ou criou montagem.");
                }
                finally { CancelarEnsaio(atual); r["depois"] = Contagem(qa); r["encerrada"] = tipo.GetField("_atual", S).GetValue(null) == null; }
                QaCommon.Require((bool)r["encerrada"] && QaCommon.Json.Serialize(r["antes"]) == QaCommon.Json.Serialize(r["depois"]),
                    "Ensaio deixou sessao ou alterou inventario/rede.");
            }
            else if (modo == "pedidoDuploMensagens" || modo == "controlePedidoProcessado" || modo == "escDuranteMontagem")
            {
                // Mensagens sinteticas entregues a politica real; nao injeta entrada Windows nem altera campos do produto.
                QaCommon.Require(atual != null && ativa, "Sem sessao ativa na planta QA.");
                SessaoNaQa(atual);
                object estado = F(atual, "_estado"), entrada = F(atual, "_entrada");
                QaCommon.Require(!(bool)F(atual, "_ocupada") && !(bool)F(atual, "_invalidada") &&
                    !Cancelamento(atual) && Pendente(atual) == "Nenhuma", "Sessao ocupada ou com pedido pendente.");
                entrada.GetType().GetMethod("HabilitarSeDisponivel", I).Invoke(entrada, null);
                QaCommon.Require((bool)P(F(entrada, "_entrada"), "Habilitada"), "Entrada indisponivel; deixe a QA em primeiro plano.");
                var mensagens = new List<object>();
                r["prova"] = "API: politica de mensagens e sessao reais, sem entrada fisica Windows";
                r["mensagens"] = mensagens;
                r["antes"] = Contagem(qa);
                MethodInfo processar = tipo.GetMethod("ProcessarAcao", I);
                int montagens = Convert.ToInt32(F(atual, "_montagens"));
                if (modo == "pedidoDuploMensagens")
                {
                    QaCommon.Require(!(bool)P(estado, "Fixado"), "Requer destino movel.");
                    int[] xy = Pixels(ui, pedido, 4);
                    QaCommon.Require(xy[0] != xy[2] || xy[1] != xy[3], "Use pixels distintos nos dois pedidos.");
                    try
                    {
                        QaCommon.Require((bool)tipo.GetMethod("AtualizarDestino", I).Invoke(atual, new object[] { xy[0], xy[1], false }), "Primeiro ponto sem rota.");
                        QaCommon.Require(F(atual, "_captura") == null, "Use destino livre para o controle continuar apos montar.");
                        MensagemPolitica(atual, 0x201, 0, xy[0], xy[1], mensagens);
                        MensagemPolitica(atual, 0x202, 0, xy[0], xy[1], mensagens);
                        string primeiro = QaCommon.Json.Serialize(Pt(F(atual, "_destinoPedido")));
                        QaCommon.Require(Pendente(atual) == "FixarDestino" && F(atual, "_destinoPedido") != null, "Primeira pressao nao ficou pendente.");
                        r["antesSegundaPressao"] = Detalhe(atual);
                        MensagemPolitica(atual, 0x201, 0, xy[2], xy[3], mensagens);
                        MensagemPolitica(atual, 0x202, 0, xy[2], xy[3], mensagens);
                        r["depoisSegundaPressao"] = Detalhe(atual);
                        QaCommon.Require(Pendente(atual) == "FixarDestino" && !(bool)P(estado, "Fixado") &&
                            QaCommon.Json.Serialize(Pt(F(atual, "_destinoPedido"))) == primeiro, "Segunda pressao substituiu o pedido pendente.");
                        processar.Invoke(atual, null);
                        r["processado"] = Detalhe(atual); r["depois"] = Contagem(qa);
                        QaCommon.Require((bool)P(estado, "Fixado") && Convert.ToInt32(F(atual, "_montagens")) == montagens &&
                            QaCommon.Json.Serialize(r["antes"]) == QaCommon.Json.Serialize(r["depois"]), "Fixacao criou elementos ou nao fixou.");
                        AppDomain.CurrentDomain.SetData(Chave + ".PedidoMensagens", new object[] { atual, montagens, xy, QaCommon.Json.Serialize(r["depois"]) });
                        r["controlePendente"] = "Aguardar quadro desenhado e chamar controlePedidoProcessado; deixa destino fixado, sem montar.";
                    }
                    catch { CancelarEnsaio(atual); throw; }
                }
                else
                {
                    QaCommon.Require((bool)P(estado, "Fixado") && (bool)P(estado, "PodeConfirmar"), "Requer destino fixado valido.");
                    object previa = F(atual, "_previa");
                    previa.GetType().GetMethod("ExigirDisponivel", I).Invoke(previa, null);
                    if (modo == "controlePedidoProcessado")
                    {
                        object[] prova = AppDomain.CurrentDomain.GetData(Chave + ".PedidoMensagens") as object[];
                        QaCommon.Require(prova != null && Object.ReferenceEquals(prova[0], atual) && (int)prova[1] == montagens &&
                            (string)prova[3] == QaCommon.Json.Serialize(r["antes"]), "Controle nao corresponde ao ensaio pendente ou o modelo mudou.");
                        int[] xy = (int[])prova[2];
                        try
                        {
                            MensagemPolitica(atual, 0x201, 0, xy[0], xy[1], mensagens);
                            MensagemPolitica(atual, 0x202, 0, xy[0], xy[1], mensagens);
                            r["controleEnfileirado"] = Detalhe(atual);
                            processar.Invoke(atual, null);
                            r["controleProcessado"] = Detalhe(atual);
                            QaCommon.Require(Convert.ToInt32(F(atual, "_montagens")) == montagens + 1 &&
                                !(bool)F(atual, "_descartada") && !(bool)P(estado, "Fixado"), "Controle nao criou exatamente uma montagem com continuacao.");
                        }
                        finally { AppDomain.CurrentDomain.SetData(Chave + ".PedidoMensagens", null); CancelarEnsaio(atual); }
                    }
                    else
                    {
                        string erroCallback = null;
                        int chamadas = 0;
                        EventHandler<DocumentChangedEventArgs> aoConfirmar = delegate(object sender, DocumentChangedEventArgs e) {
                            if (!e.GetDocument().Equals(qa) || !(bool)F(atual, "_montando") || !(bool)F(atual, "_ocupada")) return;
                            chamadas++;
                            if (chamadas != 1) return;
                            try
                            {
                                r["duranteMontagemAntesEsc"] = Detalhe(atual);
                                r["elementosAdicionadosNoCommit"] = e.GetAddedElementIds().Select(id => id.IntegerValue).ToArray();
                                MensagemPolitica(atual, 0x100, 27, 0, 0, mensagens);
                                MensagemPolitica(atual, 0x101, 27, 0, 0, mensagens);
                                r["duranteMontagemDepoisEsc"] = Detalhe(atual);
                            }
                            catch (Exception ex) { erroCallback = ex.GetBaseException().Message; }
                        };
                        app.Application.DocumentChanged += aoConfirmar;
                        try
                        {
                            MethodInfo pedir = tipo.GetMethod("PedirPelaBarra", I);
                            pedir.Invoke(atual, new object[] { Enum.Parse(pedir.GetParameters()[0].ParameterType, "Confirmar") });
                            processar.Invoke(atual, null);
                            r["eventosDuranteMontagem"] = chamadas; r["erroCallback"] = erroCallback;
                            r["resultado"] = Detalhe(atual);
                            QaCommon.Require(erroCallback == null && chamadas >= 1 && Cancelamento(atual) &&
                                Convert.ToInt32(F(atual, "_montagens")) == montagens + 1 && (bool)F(atual, "_descartada"),
                                "Esc no commit nao encerrou preservando exatamente uma montagem.");
                        }
                        finally { app.Application.DocumentChanged -= aoConfirmar; CancelarEnsaio(atual); }
                    }
                    r["depois"] = Contagem(qa); r["encerrada"] = tipo.GetField("_atual", S).GetValue(null) == null;
                }
            }
            else if (modo == "regressaoCursor" || modo == "pedidoDuplo")
            {
                // Prova API sincrona: chama os metodos reais, sem injetar mouse nem alterar campos da sessao.
                // Os dois modos sempre encerram sem confirmar montagem; nao comprovam entrada fisica ou pintura.
                QaCommon.Require(atual != null && ativa, "Sem sessao ativa na planta QA.");
                SessaoNaQa(atual);
                object estado = F(atual, "_estado");
                QaCommon.Require(!(bool)P(estado, "Fixado") && !(bool)F(atual, "_ocupada") &&
                    !(bool)F(atual, "_invalidada") && !Cancelamento(atual) &&
                    Pendente(atual) == "Nenhuma", "Requer sessao movel, livre e sem acao pendente.");
                object[] pixels = QaCommon.Array(pedido["pixels"]);
                QaCommon.Require(pixels.Length == (modo == "pedidoDuplo" ? 4 : 2), "Quantidade de coordenadas invalida.");
                int[] xy = pixels.Select(Convert.ToInt32).ToArray();
                var ret = ui.GetOpenUIViews().Single(v => v.ViewId.IntegerValue == ViewId).GetWindowRectangle();
                for (int i = 0; i < xy.Length; i += 2)
                    QaCommon.Require(xy[i] > ret.Left && xy[i] < ret.Right && xy[i + 1] > ret.Top && xy[i + 1] < ret.Bottom,
                        "Coordenada fora da planta QA.");
                MethodInfo atualizar = tipo.GetMethod("AtualizarDestino", I), processar = tipo.GetMethod("ProcessarAcao", I);
                MethodInfo pedirVista = tipo.GetMethod("PedirPelaVista", I);
                Type acaoVista = pedirVista.GetParameters()[0].ParameterType;
                Action<string, int, int> pedirAcao = delegate(string nome, int x, int y) {
                    pedirVista.Invoke(atual, new object[] { Enum.Parse(acaoVista, nome), x, y });
                };
                object antes = Contagem(qa);
                int montagens = Convert.ToInt32(F(atual, "_montagens"));
                r["prova"] = "API sincrona, sem entrada fisica nem confirmacao de montagem";
                r["antes"] = antes;
                try
                {
                    QaCommon.Require((bool)atualizar.Invoke(atual, new object[] { xy[0], xy[1], false }), "Primeiro ponto sem rota valida.");
                    r["previaInicial"] = Detalhe(atual);
                    if (modo == "regressaoCursor")
                    {
                        object captura = F(atual, "_captura");
                        QaCommon.Require(captura != null && P(captura, "Recusa") == null, "Requer captura compativel inicial.");
                        object ponta = P(captura, "Ponta");
                        int tuboAlvo = Convert.ToInt32(P(ponta, "TuboId")), portaAlvo = Convert.ToInt32(P(ponta, "ConectorId"));
                        QaCommon.Require(tuboAlvo == Convert.ToInt32(pedido["tuboAlvo"]), "Captura inicial nao corresponde ao alvo pedido.");
                        double[] cursor = Pt(F(atual, "_cursor")), destino = Pt(P(ponta, "PosicaoMm"));
                        QaCommon.Require(Math.Abs(cursor[0] - destino[0]) + Math.Abs(cursor[1] - destino[1]) > 0.1,
                            "O pixel deve ficar perto da ponta, sem coincidir com ela.");
                        pedirAcao("FixarPontoLivre", xy[0], xy[1]); processar.Invoke(atual, null);
                        QaCommon.Require((bool)P(estado, "Fixado") && F(atual, "_captura") == null, "Ponto livre nao ficou fixado sem captura.");
                        r["pontoLivre"] = Detalhe(atual);
                        pedirAcao("AjustarDestino", 0, 0); processar.Invoke(atual, null);
                        r["cursorInvalidado"] = F(atual, "_cursor") == null;
                        QaCommon.Require(!(bool)P(estado, "Fixado") && (bool)r["cursorInvalidado"], "Ajustar nao invalidou o cursor.");
                        QaCommon.Require((bool)atualizar.Invoke(atual, new object[] { xy[0], xy[1], false }), "Mesmo pixel nao recuperou a rota.");
                        object recaptura = F(atual, "_captura");
                        QaCommon.Require(recaptura != null && P(recaptura, "Recusa") == null, "Mesmo pixel nao recuperou captura compativel.");
                        object novaPonta = P(recaptura, "Ponta");
                        QaCommon.Require(Convert.ToInt32(P(novaPonta, "TuboId")) == tuboAlvo &&
                            Convert.ToInt32(P(novaPonta, "ConectorId")) == portaAlvo, "Recaptura mudou a ponta.");
                        r["recaptura"] = Detalhe(atual);
                        pedirAcao("FixarDestino", xy[0], xy[1]); processar.Invoke(atual, null);
                        QaCommon.Require((bool)P(estado, "Fixado") &&
                            QaCommon.Json.Serialize(Pt(P(estado, "Destino"))) == QaCommon.Json.Serialize(destino), "Primeiro clique divergiu da previa capturada.");
                        r["primeiroClique"] = Detalhe(atual);
                    }
                    else
                    {
                        QaCommon.Require(xy[0] != xy[2] || xy[1] != xy[3], "Os dois pedidos precisam de pixels diferentes.");
                        pedirAcao("FixarDestino", xy[0], xy[1]);
                        string primeiro = QaCommon.Json.Serialize(Pt(F(atual, "_destinoPedido")));
                        QaCommon.Require(Pendente(atual) == "FixarDestino" && F(atual, "_destinoPedido") != null,
                            "Primeiro pedido nao ficou pendente.");
                        pedirAcao("FixarDestino", xy[2], xy[3]);
                        QaCommon.Require(Pendente(atual) == "FixarDestino" &&
                            QaCommon.Json.Serialize(Pt(F(atual, "_destinoPedido"))) == primeiro, "Segundo pedido sobrescreveu o primeiro pendente.");
                        r["pendentePreservado"] = Detalhe(atual);
                        processar.Invoke(atual, null);
                        QaCommon.Require((bool)P(estado, "Fixado"), "Primeiro pedido nao fixou o destino.");
                        r["primeiroProcessado"] = Detalhe(atual);
                    }
                    QaCommon.Require(Convert.ToInt32(F(atual, "_montagens")) == montagens, "O ensaio criou uma montagem inesperada.");
                }
                finally
                {
                    pedirAcao("Cancelar", 0, 0); processar.Invoke(atual, null);
                    r["depois"] = Contagem(qa);
                    r["encerrada"] = tipo.GetField("_atual", S).GetValue(null) == null;
                }
                QaCommon.Require((bool)r["encerrada"] && QaCommon.Json.Serialize(antes) == QaCommon.Json.Serialize(r["depois"]),
                    "A sessao nao encerrou ou o inventario/rede mudou.");
            }
            else if (modo == "fixar")
            {
                // Fixa um destino em coordenadas de modelo pelos mesmos metodos da sessao, sem cursor. Nao e entrada real.
                QaCommon.Require(atual != null && ativa, "Sem sessao ativa na planta QA.");
                SessaoNaQa(atual);
                object[] d = QaCommon.Array(pedido["destinoMm"]);
                MethodInfo aplicar = tipo.GetMethod("AplicarDestino", I);
                object ponto = Activator.CreateInstance(aplicar.GetParameters()[0].ParameterType,
                    Convert.ToDouble(d[0]), Convert.ToDouble(d[1]), 0.0);
                aplicar.Invoke(atual, new object[] { ponto, !pedido.ContainsKey("livre") });
                object estado = F(atual, "_estado");
                r["fixou"] = estado.GetType().GetMethod("Fixar").Invoke(estado, null);
                tipo.GetMethod("AtualizarBarra", I).Invoke(atual, null);
                r["detalhe"] = Detalhe(atual);
            }
            else if (modo == "pedir")
            {
                // Mesmas intencoes dos botoes da barra, na ordem dada, antes de o ExternalEvent da sessao executar.
                // Reproduz corridas entre acoes pendentes sem depender de tempo de mouse. Nao e entrada real.
                QaCommon.Require(atual != null, "Sem sessao ativa.");
                SessaoNaQa(atual);
                MethodInfo pedir = tipo.GetMethod("PedirPelaBarra", I);
                Type acao = pedir.GetParameters()[0].ParameterType;
                foreach (object nome in QaCommon.Array(pedido["acoes"]))
                    pedir.Invoke(atual, new object[] { Enum.Parse(acao, QaCommon.Text(nome)) });
                r["detalhe"] = Detalhe(atual);
            }
            else throw new InvalidOperationException("Modo desconhecido: " + modo);
            r["ok"] = true;
        }
        catch (Exception ex) { r["erro"] = (ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex).ToString(); }
        return QaCommon.Json.Serialize(r);
    }

    private static int[] Pixels(UIDocument ui, Dictionary<string, object> pedido, int quantidade)
    {
        int[] xy = QaCommon.Array(pedido["pixels"]).Select(Convert.ToInt32).ToArray();
        QaCommon.Require(xy.Length == quantidade, "Quantidade de coordenadas invalida.");
        var ret = ui.GetOpenUIViews().Single(v => v.ViewId.IntegerValue == ViewId).GetWindowRectangle();
        for (int i = 0; i < xy.Length; i += 2)
            QaCommon.Require(xy[i] > ret.Left && xy[i] < ret.Right && xy[i + 1] > ret.Top && xy[i + 1] < ret.Bottom, "Pixel fora da QA.");
        return xy;
    }

    private static void MensagemPolitica(object sessao, uint mensagem, int tecla, int x, int y, List<object> registro)
    {
        object politica = F(F(sessao, "_entrada"), "_entrada");
        object decisao = politica.GetType().GetMethod("Processar").Invoke(politica,
            new object[] { mensagem, tecla, false, false, true, false, unchecked((uint)Environment.TickCount) });
        string acao = Tx(P(decisao, "Acao"));
        bool consumir = (bool)P(decisao, "Consumir");
        if (consumir && acao != "Nenhuma")
        {
            MethodInfo pedir = sessao.GetType().GetMethod("PedirPelaVista", I);
            pedir.Invoke(sessao, new object[] { P(decisao, "Acao"), x, y });
        }
        registro.Add(new { mensagem = "0x" + mensagem.ToString("X"), tecla = tecla, consumir = consumir, acao = acao,
            pendente = Pendente(sessao), fixado = P(F(sessao, "_estado"), "Fixado"), montagens = F(sessao, "_montagens") });
        QaCommon.Require(consumir, "Politica nao consumiu a mensagem sintetica.");
    }

    private static void CancelarEnsaio(object sessao)
    {
        if ((bool)F(sessao, "_descartada")) return;
        MethodInfo pedir = sessao.GetType().GetMethod("PedirPelaVista", I);
        pedir.Invoke(sessao, new object[] { Enum.Parse(pedir.GetParameters()[0].ParameterType, "Cancelar"), 0, 0 });
        sessao.GetType().GetMethod("ProcessarAcao", I).Invoke(sessao, null);
    }

    // A sessao do plugin e unica no Revit e pode estar aberta num projeto do usuario: so age a de uma copia QA propria.
    private static void SessaoNaQa(object sessao)
    {
        Document dono = F(sessao, "_doc") as Document;
        QaCommon.Require(dono != null && dono.IsValidObject && (String.Equals(dono.PathName, PathQa1, StringComparison.OrdinalIgnoreCase)
            || String.Equals(dono.PathName, PathQa2, StringComparison.OrdinalIgnoreCase)
            || Local.Modelos.Any(m => String.Equals(dono.PathName, PathModelo(m), StringComparison.OrdinalIgnoreCase))),
            "A sessao aberta nao e de uma copia QA propria.");
    }

    // Vinculos RVT, IFC e CAD do modelo copiado ficam descarregados: abrir nao procura nem carrega os arquivos do projeto
    // original, e nao abre o aviso de referencias nao resolvidas. So grava na copia, que ainda esta fechada.
    private static object DescarregarVinculos(string caminho)
    {
        ModelPath mp = ModelPathUtils.ConvertUserVisiblePathToModelPath(caminho);
        TransmissionData td = TransmissionData.ReadTransmissionData(mp);
        if (td == null) return new string[0];
        var feitos = new List<string>();
        foreach (ElementId id in td.GetAllExternalFileReferenceIds())
        {
            ExternalFileReference ref0 = td.GetLastSavedReferenceData(id);
            if (ref0.ExternalFileReferenceType != ExternalFileReferenceType.RevitLink && ref0.ExternalFileReferenceType != ExternalFileReferenceType.CADLink) continue;
            td.SetDesiredReferenceData(id, ref0.GetPath(), ref0.PathType, false);
            feitos.Add(ref0.ExternalFileReferenceType + ": " + ModelPathUtils.ConvertModelPathToUserVisiblePath(ref0.GetPath()));
        }
        td.IsTransmitted = true;
        TransmissionData.WriteTransmissionData(mp, td);
        return feitos;
    }

    private static object Tentar(Func<object> ler)
    {
        try { return ler(); }
        catch (Exception ex) { return new { erro = ex.GetBaseException().GetType().Name + ": " + ex.GetBaseException().Message }; }
    }

    private static object F(object o, string nome)
    {
        if (o == null) return null;
        for (Type t = o.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo f = t.GetField(nome, I | BindingFlags.DeclaredOnly);
            if (f != null) return f.GetValue(o);
        }
        return "<sem campo " + nome + ">";
    }
    private static object P(object o, string nome)
    {
        if (o == null) return null;
        PropertyInfo p = o.GetType().GetProperty(nome, I);
        return p == null ? "<sem propriedade " + nome + ">" : p.GetValue(o, null);
    }
    private static double[] Pt(object ponto)
    {
        return ponto == null || ponto is string ? null : new[] { (double)P(ponto, "X"), (double)P(ponto, "Y"), (double)P(ponto, "Z") };
    }
    private static string Tx(object o) { return o == null ? null : o.ToString(); }
    // Acao pendente e pedido de encerrar ficam no estado da sessao (EstadoTracadoRamal.Pedir).
    private static string Pendente(object sessao) { return Tx(P(F(sessao, "_estado"), "Pendente")); }
    private static bool Cancelamento(object sessao) { return (bool)P(F(sessao, "_estado"), "CancelamentoPedido"); }
    private static double Pe(object mm) { return Convert.ToDouble(mm) / 304.8; }
    private static double Mm(double pes) { return pes * 304.8; }
    private static double[] Xyz(XYZ p) { return new[] { Mm(p.X), Mm(p.Y), Mm(p.Z) }; }

    private static object Rota(object alternativa)
    {
        if (alternativa == null || alternativa is string) return null;
        object rota = P(alternativa, "Rota");
        return new { id = P(alternativa, "Id"), nome = P(alternativa, "Nome"),
            pontosMm = ((IEnumerable)P(rota, "PontosMm")).Cast<object>().Select(Pt).ToArray(),
            dnMm = P(rota, "DiametroMm"), declividade = P(rota, "DeclividadePercentual"),
            comprimentoMm = P(rota, "ComprimentoHorizontalMm"), quedaMm = P(rota, "QuedaMm") };
    }

    private static object Camera(object c)
    {
        if (c == null || c is string) return null;
        return new { valido = F(c, "_valido"), ret = new[] { F(c, "_left"), F(c, "_top"), F(c, "_right"), F(c, "_bottom") },
            cantosMm = new[] { Pt(F(c, "_canto1")), Pt(F(c, "_canto2")) } };
    }

    private static object Detalhe(object s)
    {
        if (s == null) return null;
        object e = F(s, "_estado");
        var d = new Dictionary<string, object>();
        foreach (string n in new[] { "_descartada", "_invalidada", "_ocupada", "_montando", "_erro", "_montagens", "_conectorId", "_inscrita" })
            d[n] = F(s, n);
        // Mesmas chaves dos recibos anteriores: o pedido pendente e o de encerrar passaram ao estado.
        d["_cancelar"] = Cancelamento(s);
        d["_pendente"] = Pendente(s);
        ElementId tubo = F(s, "_tuboId") as ElementId;
        d["_tuboId"] = tubo == null ? (int?)null : tubo.IntegerValue;
        d["fixado"] = P(e, "Fixado"); d["encerrado"] = P(e, "Encerrado"); d["podeConfirmar"] = P(e, "PodeConfirmar");
        d["indice"] = P(e, "Indice"); d["quantidade"] = P(e, "Quantidade");
        d["destinoMm"] = Pt(P(e, "Destino")); d["rota"] = Rota(P(e, "Atual"));
        object captura = F(s, "_captura"), pontas = F(s, "_pontas");
        d["pontasCandidatas"] = pontas is Array ? ((Array)pontas).Length : (int?)null;
        if (captura != null && !(captura is string))
        {
            object ponta = P(captura, "Ponta");
            d["captura"] = new { tubo = P(ponta, "TuboId"), conector = P(ponta, "ConectorId"), posicaoMm = Pt(P(ponta, "PosicaoMm")),
                direcao = Pt(P(ponta, "Direcao")), dnMm = P(ponta, "DiametroMm"), recusa = P(captura, "Recusa"),
                rotas = ((IEnumerable)P(captura, "Alternativas")).Cast<object>().Select(a => P(a, "Id")).ToArray() };
        }
        d["destinoPedidoMm"] = Pt(F(s, "_destinoPedido"));
        d["camera"] = Camera(F(s, "_camera")); d["cameraPedido"] = Camera(F(s, "_cameraPedido"));
        object pulso = F(s, "_pulso");
        d["pulsoAtivo"] = pulso == null || pulso is string ? null : P(pulso, "IsEnabled");
        d["alvo"] = Tx(F(s, "_alvo"));
        return d;
    }

    private static object Previa(object s)
    {
        object p = s == null ? null : F(s, "_previa");
        if (p == null || p is string) return null;
        var servico = ExternalServiceRegistry.GetService(ExternalServices.BuiltInExternalServices.DirectContext3DService) as MultiServerService;
        Guid id = (Guid)F(p, "_id");
        lock (F(p, "_sincronia"))
        {
            object quadro = F(p, "_quadro"), desenhado = F(p, "_quadroDesenhado"), falha = F(p, "_falhaDeDesenho");
            return new { descartada = F(p, "_descartada"), desenhada = F(p, "_desenhada"), quadro = quadro != null,
                quadroAtualDesenhado = quadro != null && Object.ReferenceEquals(quadro, desenhado), falha = falha != null,
                linhas = quadro == null ? 0 : ((Array)F(quadro, "Linhas")).Length,
                servidorRegistrado = servico.IsRegisteredServerId(id), servidorAtivo = servico.GetActiveServerIds().Contains(id) };
        }
    }

    private static object Entrada(object s)
    {
        object en = s == null ? null : F(s, "_entrada");
        if (en == null || en is string) return null;
        object politica = F(en, "_entrada"), area = F(en, "_area");
        IList pendentes = (IList)en.GetType().GetField("LimpezasPendentes", S).GetValue(null);
        var cursor = new Ponto2();
        GetCursorPos(out cursor);
        object[] args = { 0, 0 };
        bool elegivel = (bool)en.GetType().GetMethod("TentarCursor", I).Invoke(en, args);
        IntPtr vista = (IntPtr)F(en, "_vista"), frente = GetForegroundWindow(), foco = GetFocus();
        return new { descartada = F(en, "_descartada"), falhou = F(en, "_falhou"), hook = ((IntPtr)F(en, "_hook")).ToInt64(),
            limpezasPendentes = pendentes.Count, habilitada = P(politica, "Habilitada"),
            capturados = ((IEnumerable)F(politica, "_capturados")).Cast<object>().ToArray(),
            vistaDisponivel = en.GetType().GetMethod("VistaDisponivel", I).Invoke(en, null),
            area = new[] { F(area, "Esquerda"), F(area, "Topo"), F(area, "Direita"), F(area, "Base") },
            vista = vista.ToInt64(), frente = Janela(frente), foco = Janela(foco), focoNaVista = foco == vista || IsChild(vista, foco),
            cursor = new[] { cursor.X, cursor.Y }, cursorElegivel = elegivel, sobCursor = Janela(WindowFromPoint(cursor)) };
    }

    private static object Janela(IntPtr h)
    {
        var classe = new StringBuilder(256); var titulo = new StringBuilder(256);
        uint pid = 0;
        if (h != IntPtr.Zero) { GetClassName(h, classe, classe.Capacity); GetWindowText(h, titulo, titulo.Capacity); GetWindowThreadProcessId(h, out pid); }
        return new { h = h.ToInt64(), classe = classe.ToString(), titulo = titulo.ToString(), pid };
    }

    private static object Barra(object s)
    {
        var w = (s == null ? null : F(s, "_barra")) as System.Windows.Window;
        if (w == null) return null;
        var d = new Dictionary<string, object>();
        bool viva = System.Windows.PresentationSource.FromVisual(w) != null;
        d["visivel"] = w.IsVisible; d["ativa"] = w.IsActive; d["viva"] = viva;
        foreach (string n in new[] { "_estado", "_dados", "_dica" })
        {
            var t = F(w, n) as System.Windows.Controls.TextBlock;
            d[n] = t == null ? null : t.Text;
        }
        var botoes = new List<object>();
        Coletar(w, botoes, viva);
        d["botoes"] = botoes;
        if (viva)
        {
            System.Windows.Point a = w.PointToScreen(new System.Windows.Point(0, 0));
            d["cliente"] = new[] { (int)a.X, (int)a.Y, (int)(a.X + w.ActualWidth), (int)(a.Y + w.ActualHeight) };
        }
        return d;
    }

    private static void Coletar(object no, List<object> botoes, bool viva)
    {
        var b = no as System.Windows.Controls.Button;
        if (b != null)
        {
            int[] centro = null;
            if (viva && b.IsVisible)
            {
                System.Windows.Point p = b.PointToScreen(new System.Windows.Point(b.ActualWidth / 2, b.ActualHeight / 2));
                centro = new[] { (int)p.X, (int)p.Y };
            }
            botoes.Add(new { texto = Tx(b.Content), habilitado = b.IsEnabled, focado = b.IsKeyboardFocused, centro });
            return;
        }
        var d = no as System.Windows.DependencyObject;
        if (d == null) return;
        foreach (object filho in System.Windows.LogicalTreeHelper.GetChildren(d)) Coletar(filho, botoes, viva);
    }

    private static object Vista(UIDocument ui, Dictionary<string, object> pedido)
    {
        View v = ui.ActiveGraphicalView;
        UIView uv = ui.GetOpenUIViews().Single(x => x.ViewId == v.Id);
        var ret = uv.GetWindowRectangle();
        IList<XYZ> c = uv.GetZoomCorners();
        XYZ dir = v.RightDirection, cima = v.UpDirection, delta = c[1] - c[0];
        double largura = delta.DotProduct(dir), altura = delta.DotProduct(cima);
        var d = new Dictionary<string, object>();
        d["ret"] = new[] { ret.Left, ret.Top, ret.Right, ret.Bottom };
        d["cantosMm"] = new[] { Xyz(c[0]), Xyz(c[1]) };
        d["direita"] = new[] { dir.X, dir.Y, dir.Z }; d["cima"] = new[] { cima.X, cima.Y, cima.Z };
        d["mmPorPixel"] = Mm(largura) / (ret.Right - ret.Left);
        if (pedido.ContainsKey("pontosMm"))
        {
            // Pixels de tela dos pontos de modelo pedidos, no enquadramento atual.
            d["pixels"] = QaCommon.Array(pedido["pontosMm"]).Select(item =>
            {
                object[] a = QaCommon.Array(item);
                XYZ rel = new XYZ(Pe(a[0]), Pe(a[1]), c[0].Z) - c[0];
                return new[] { (int)Math.Round(ret.Left + rel.DotProduct(dir) / largura * (ret.Right - ret.Left)),
                    (int)Math.Round(ret.Bottom - rel.DotProduct(cima) / altura * (ret.Bottom - ret.Top)) };
            }).ToArray();
        }
        return d;
    }

    private static HashSet<int> Ids(Document doc)
    {
        return new HashSet<int>(new FilteredElementCollector(doc).WherePasses(new LogicalOrFilter(
            new ElementIsElementTypeFilter(false), new ElementIsElementTypeFilter(true))).ToElementIds().Select(id => id.IntegerValue));
    }

    private static object Contagem(Document doc)
    {
        int[] ids = Ids(doc).OrderBy(i => i).ToArray();
        Pipe[] tubos = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>().OrderBy(p => p.Id.IntegerValue).ToArray();
        string rede = QaCommon.Json.Serialize(tubos.Select(Medir).ToArray());
        return new { elementos = ids.Length, tubos = tubos.Length, maiorId = ids.Length == 0 ? 0 : ids[ids.Length - 1],
            idsSha256 = Sha(String.Join(",", ids)), redeSha256 = Sha(rede), modificado = doc.IsModified };
    }
    private static string Sha(string texto)
    {
        using (var h = SHA256.Create()) return QaCommon.Hex(h.ComputeHash(Encoding.UTF8.GetBytes(texto)));
    }

    private static object Info(Document doc, int id)
    {
        Element e = doc.GetElement(new ElementId(id));
        if (e == null) return new { id, ausente = true };
        string nome;
        try { nome = e.Name; } catch { nome = "?"; }
        return new { id, classe = e.GetType().Name, categoria = e.Category == null ? null : e.Category.Name, nome };
    }

    private static Connector[] Portas(Pipe p)
    {
        return p.ConnectorManager.Connectors.Cast<Connector>()
            .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End).OrderBy(c => c.Id).ToArray();
    }
    private static PipingSystemType Sistema(Pipe p)
    {
        Parameter par = p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
        ElementId id = par == null ? null : par.AsElementId();
        return id == null || id == ElementId.InvalidElementId ? null : p.Document.GetElement(id) as PipingSystemType;
    }
    private static object Ponta(Pipe p, Connector c)
    {
        PipingSystemType s = Sistema(p);
        XYZ z = c.CoordinateSystem.BasisZ;
        return new { tubo = p.Id.IntegerValue, porta = c.Id, xyzMm = Xyz(c.Origin), direcao = new[] { z.X, z.Y, z.Z },
            dnMm = Mm(c.Radius * 2), sistema = s == null ? null : s.Name, classe = s == null ? null : s.SystemClassification.ToString(),
            tipo = p.PipeType.Name, reto = ((LocationCurve)p.Location).Curve is Line };
    }
    private static object Medir(Pipe p)
    {
        return new { id = p.Id.IntegerValue, tipo = p.PipeType.Name,
            portas = Portas(p).Select(c => new { id = c.Id, xyzMm = Xyz(c.Origin), dnMm = Mm(c.Radius * 2), conectada = c.IsConnected,
                refs = c.AllRefs.Cast<Connector>().Where(o => o.Owner.Id != c.Owner.Id && o.ConnectorType == ConnectorType.End && c.IsConnectedTo(o))
                    .OrderBy(o => o.Owner.Id.IntegerValue).ThenBy(o => o.Id).Select(o => new { dono = o.Owner.Id.IntegerValue, porta = o.Id }).ToArray() }).ToArray() };
    }

    [StructLayout(LayoutKind.Sequential)] private struct Ponto2 { public int X, Y; }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Ponto2 p);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Ponto2 p);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint mensagem, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, uint mensagem, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr h, IntPtr area, IntPtr regiao, uint opcoes);
    [DllImport("user32.dll")] private static extern IntPtr SetActiveWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern bool IsChild(IntPtr pai, IntPtr filho);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
}
