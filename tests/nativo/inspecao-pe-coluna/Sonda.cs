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

public static partial class TaskCommand
{
    const double Mm = 304.8;

    public static string Run(UIApplication app, string root)
    {
        string arquivo = Path.Combine(root, "Inspecao-QA.rvt");
        var caminho = ModelPathUtils.ConvertUserVisiblePathToModelPath(arquivo);
        using (var dados = TransmissionData.ReadTransmissionData(caminho))
        {
            if (dados != null)
            {
                foreach (var id in dados.GetAllExternalFileReferenceIds())
                {
                    var referencia = dados.GetLastSavedReferenceData(id);
                    if (referencia.ExternalFileReferenceType == ExternalFileReferenceType.RevitLink ||
                        referencia.ExternalFileReferenceType == ExternalFileReferenceType.CADLink)
                        dados.SetDesiredReferenceData(id, referencia.GetPath(), referencia.PathType, false);
                }
                dados.IsTransmitted = true;
                TransmissionData.WriteTransmissionData(caminho, dados);
            }
        }
        var tipos = new Dictionary<string, object>();
        var opcoes = new OpenOptions();
        using (var info = BasicFileInfo.Extract(arquivo))
            if (info.IsWorkshared) opcoes.DetachFromCentralOption = DetachFromCentralOption.DetachAndPreserveWorksets;
        var marcador = Path.Combine(root, "modelo-em-uso");
        File.WriteAllText(marcador, arquivo);
        Document doc = null;
        try
        {
            doc = app.Application.OpenDocumentFile(caminho, opcoes);
            if (File.Exists(Path.Combine(root, "pares.json"))) return TestarSelecao(app, doc, root);
            var amostra = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>()
                .Where(p => Sistema(p) != null && Sistema(p).SystemClassification == MEPSystemClassification.Sanitary)
                .GroupBy(p => p.GetTypeId().IntegerValue).OrderByDescending(g => g.Count()).First().First();
            var tipo = (PipeType)doc.GetElement(amostra.GetTypeId());
            tipos["tipo"] = tipo.Name;
            foreach (var grupo in new[] { RoutingPreferenceRuleGroupType.Junctions, RoutingPreferenceRuleGroupType.Elbows,
                RoutingPreferenceRuleGroupType.Caps })
                tipos[grupo.ToString()] = Regras(tipo, grupo);
            tipos["tampoesCarregados"] = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol))
                .OfCategory(BuiltInCategory.OST_PipeFitting).Cast<FamilySymbol>()
                .Select(s => s.FamilyName + " : " + s.Name)
                .Where(n => new[] { "cap", "plug", "tamp", "buj" }.Any(t => n.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0))
                .Distinct().ToArray();
            var r = new Dictionary<string, object> { { "catalogo", tipos }, { "aprovado", true } };
            if (File.Exists(Path.Combine(root, "TrichesMEP.Hidro.dll")))
                ExecutarCasos(doc, root, amostra, tipo, r);
            return new JavaScriptSerializer().Serialize(r);
        }
        finally
        {
            if (doc != null && !doc.Close(false)) throw new InvalidOperationException("O Revit manteve aberta a cópia " + arquivo);
            File.Delete(marcador);
        }
    }

    static PipingSystemType Sistema(Pipe p)
    {
        return p.Document.GetElement(p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId()) as PipingSystemType;
    }

    static string[] Regras(PipeType tipo, RoutingPreferenceRuleGroupType grupo)
    {
        var m = tipo.RoutingPreferenceManager;
        var regras = new List<string>();
        for (int i = 0; i < m.GetNumberOfRules(grupo); ++i)
            using (var regra = m.GetRule(grupo, i))
            {
                var s = tipo.Document.GetElement(regra.MEPPartId) as FamilySymbol;
                regras.Add(s == null ? regra.MEPPartId.IntegerValue.ToString() : s.FamilyName + " : " + s.Name);
            }
        return regras.ToArray();
    }

    static void ExecutarCasos(Document doc, string root, Pipe amostra, PipeType tipo, Dictionary<string, object> r)
    {
        var core = Assembly.Load(File.ReadAllBytes(Path.Combine(root, "TrichesMEP.Hidro.Core.dll")));
        var produto = Assembly.Load(File.ReadAllBytes(Path.Combine(root, "TrichesMEP.Hidro.dll")));
        ResolveEventHandler resolver = (s, e) => e.Name == core.FullName ? core : null;
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try
        {
            var fluxo = produto.GetType("TrichesMEP.Hidro.Revit.FerramentasMep.FluxoInspecao", true);
            var aplicar = fluxo.GetMethod("Aplicar", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
                null, new[] { typeof(Pipe), typeof(Pipe), typeof(int), typeof(double) }, null);
            if (aplicar == null) throw new MissingMethodException(fluxo.FullName, "Aplicar");
            r["mvid"] = produto.ManifestModule.ModuleVersionId.ToString();
            var casos = new List<Dictionary<string, object>>();
            var inventario = Elementos(doc);
            var nivel = amostra.ReferenceLevel;
            var sistema = Sistema(amostra);
            if (File.Exists(Path.Combine(root, "horizontal.txt")))
                casos.AddRange(CasosHorizontais(doc, fluxo, tipo, sistema, nivel));
            else
                foreach (string nome in new[] { "coletor a 1%", "coletor em sentido inverso", "joelho existente",
                    "coluna fixada", "sem regra de tampão", "tê ortogonal antes de junção", "coluna DN 75 em coletor DN 100" })
                    casos.Add(Caso(doc, aplicar, nome, tipo, sistema, nivel));
            r["casos"] = casos;
            r["restaurado"] = inventario.SetEquals(Elementos(doc));
            r["aprovado"] = (bool)r["restaurado"] && casos.All(c => (bool)c["aprovado"]);
        }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
    }

    static Dictionary<string, object> Caso(Document doc, MethodInfo aplicar, string nome, PipeType tipo,
        PipingSystemType sistema, Level nivel, Action<Pipe, Pipe, XYZ, double> selecionar = null,
        bool inverterExtremosColetor = false)
    {
        var resultado = new Dictionary<string, object> { { "caso", nome }, { "aprovado", false } };
        using (var grupo = new TransactionGroup(doc, "QA " + nome))
        {
            grupo.Start();
            try
            {
                bool fixada = nome == "coluna fixada", semTampao = nome == "sem regra de tampão";
                bool teeAntes = nome == "tê ortogonal antes de junção", reducao = nome == "coluna DN 75 em coletor DN 100";
                bool inverso = nome == "coletor em sentido inverso";
                bool inicioNaSaida = inverso ^ inverterExtremosColetor;
                var origem = new XYZ(500, 500, nivel.Elevation + 1000 / Mm);
                var topo = origem + XYZ.BasisZ * (3000 / Mm);
                bool joelhoExistente = nome == "joelho existente";
                var saida = origem + new XYZ(inverso ? -4000 : 4000, 0, joelhoExistente ? 0 : -40) / Mm;
                ElementId idJoelhoAntes = null, selecaoComColuna = null, selecaoSoJoelho = null;
                PipeType tipoOriginal = tipo;
                Pipe coluna, coletor;
                using (var t = new Transaction(doc, "Tubos para inspeção"))
                {
                    t.Start();
                    if (teeAntes)
                    {
                        tipo = (PipeType)tipo.Duplicate("QA inspeção tê ortogonal");
                        var m = tipo.RoutingPreferenceManager;
                        while (m.GetNumberOfRules(RoutingPreferenceRuleGroupType.Junctions) > 0)
                            m.RemoveRule(RoutingPreferenceRuleGroupType.Junctions, 0);
                        AdicionarRegra(tipo, tipoOriginal, "_Te");
                    }
                    if (semTampao)
                    {
                        tipo = (PipeType)tipo.Duplicate("QA inspeção sem tampão");
                        var m = tipo.RoutingPreferenceManager;
                        while (m.GetNumberOfRules(RoutingPreferenceRuleGroupType.Caps) > 0)
                            m.RemoveRule(RoutingPreferenceRuleGroupType.Caps, 0);
                    }
                    coluna = NovoTubo(doc, sistema, tipo, nivel, topo, origem, reducao ? 75 : 100);
                    coletor = NovoTubo(doc, sistema, tipo, nivel, inicioNaSaida ? saida : origem, inicioNaSaida ? origem : saida);
                    if (fixada) coluna.Pinned = true;
                    if (joelhoExistente)
                    {
                        doc.Regenerate();
                        var bocaColuna = Portas(coluna).OrderBy(c => c.Origin.DistanceTo(origem)).First();
                        var bocaColetor = Portas(coletor).OrderBy(c => c.Origin.DistanceTo(origem)).First();
                        idJoelhoAntes = doc.Create.NewElbowFitting(bocaColuna, bocaColetor).Id;
                        string sufixo = Guid.NewGuid().ToString("N");
                        var mista = SelectionFilterElement.Create(doc, "QA joelho e coluna " + sufixo);
                        var unitaria = SelectionFilterElement.Create(doc, "QA somente joelho " + sufixo);
                        mista.SetElementIds(new[] { coluna.Id, idJoelhoAntes });
                        unitaria.SetElementIds(new[] { idJoelhoAntes });
                        selecaoComColuna = mista.Id;
                        selecaoSoJoelho = unitaria.Id;
                    }
                    if (t.Commit() != TransactionStatus.Committed) throw new InvalidOperationException("Criação dos tubos de QA recusada.");
                }
                if (teeAntes)
                {
                    using (var controle = new Transaction(doc, "Controle da regra de tê a 90°"))
                    {
                        controle.Start();
                        var centro = origem + new XYZ(0, 10, 0);
                        var tubos = new[] { XYZ.BasisX, -XYZ.BasisX, XYZ.BasisY }
                            .Select(v => NovoTubo(doc, sistema, tipo, nivel, centro, centro + 5 * v)).ToArray();
                        doc.Regenerate();
                        var portas = tubos.Select(p => Portas(p).OrderBy(c => c.Origin.DistanceTo(centro)).First()).ToArray();
                        var tee = doc.Create.NewTeeFitting(portas[0], portas[1], portas[2]);
                        doc.Regenerate();
                        var bocas = Portas(tee);
                        var principal = bocas.Single(c => Liga(c, tubos[0]));
                        var lateral = bocas.Single(c => Liga(c, tubos[2]));
                        resultado["familiaRegraOrtogonal"] = tee.Symbol.FamilyName;
                        resultado["anguloControle"] = Graus(principal, lateral);
                        controle.RollBack();
                    }
                    bool recusou45 = false;
                    try { aplicar.Invoke(null, new object[] {coluna, coletor, 1, 300.0}); }
                    catch (TargetInvocationException e) { recusou45 = true; resultado["recusaSoComTe"] = e.InnerException.Message; }
                    if (!recusou45 || Math.Abs((double)resultado["anguloControle"] - 90) > 0.1)
                        throw new InvalidOperationException("O controle de tê ortogonal também aceitou 45° ou não formou 90°.");
                    using (var adicionar = new Transaction(doc, "Segunda regra para junção"))
                    {
                        adicionar.Start();
                        AdicionarRegra(tipo, tipoOriginal, "_Te_Juncao");
                        adicionar.Commit();
                    }
                }
                var idColuna = coluna.Id;
                var idColetor = coletor.Id;
                HashSet<int> componentesOriginais = null;
                if (joelhoExistente)
                {
                    using (var medir = new Transaction(doc, "Dependências do joelho original"))
                    {
                        medir.Start();
                        var excluidos = doc.Delete(idJoelhoAntes).ToArray();
                        medir.RollBack();
                        componentesOriginais = new HashSet<int>(excluidos.Select(id => id.IntegerValue));
                        componentesOriginais.Remove(selecaoComColuna.IntegerValue);
                        componentesOriginais.Remove(selecaoSoJoelho.IntegerValue);
                    }
                    coluna = (Pipe)doc.GetElement(idColuna);
                    coletor = (Pipe)doc.GetElement(idColetor);
                }
                var antes = Elementos(doc);
                var bocasAntes = Extremidades(coluna, coletor);
                var regrasAntes = RegrasDoTipo(tipo);
                Exception recusa = null;
                double comprimentoMm = joelhoExistente ? 200 : (inverso ? 450 : 300);
                try
                {
                    if (selecionar == null) aplicar.Invoke(null, new object[] { coluna, coletor, inicioNaSaida ? 0 : 1, comprimentoMm });
                    else selecionar(coluna, coletor, origem, comprimentoMm);
                }
                catch (TargetInvocationException e) { recusa = e.InnerException ?? e; }
                coluna = (Pipe)doc.GetElement(idColuna);
                coletor = (Pipe)doc.GetElement(idColetor);
                if (recusa != null) resultado["recusa"] = recusa.Message;
                bool regrasIguais = regrasAntes.SequenceEqual(RegrasDoTipo(tipo));
                resultado["regrasPreservadas"] = regrasIguais;
                if (fixada || semTampao)
                {
                    bool integro = antes.SetEquals(Elementos(doc)) && coluna != null && coletor != null &&
                        bocasAntes.SequenceEqual(Extremidades(coluna, coletor)) && coluna.Pinned == fixada;
                    resultado["modeloIntegro"] = integro;
                    bool motivo = recusa is InvalidOperationException && (!semTampao ||
                        recusa.Message.IndexOf("tamp", StringComparison.OrdinalIgnoreCase) >= 0);
                    resultado["aprovado"] = motivo && integro && regrasIguais;
                }
                else if (recusa == null)
                {
                    bool passou = Medir(resultado, coluna, coletor, topo, saida, origem, comprimentoMm) &&
                        Math.Abs(coluna.Diameter * Mm - (reducao ? 75 : 100)) < 0.1 &&
                        Math.Abs(coletor.Diameter * Mm - 100) < 0.1;
                    if (teeAntes) passou = passou && (string)resultado["juncao"] != (string)resultado["familiaRegraOrtogonal"];
                    if (joelhoExistente)
                    {
                        bool soJoelho = componentesOriginais.SetEquals(antes.Except(Elementos(doc)));
                        resultado["removidoApenasJoelhoOriginal"] = soJoelho;
                        var novo = VizinhoOposto(coluna, topo).Id;
                        var filtroMisto = doc.GetElement(selecaoComColuna) as SelectionFilterElement;
                        var filtroUnitario = doc.GetElement(selecaoSoJoelho) as SelectionFilterElement;
                        bool mista = filtroMisto != null && new HashSet<ElementId>(filtroMisto.GetElementIds()).SetEquals(new[] { coluna.Id, novo });
                        bool unitaria = filtroUnitario != null && new HashSet<ElementId>(filtroUnitario.GetElementIds()).SetEquals(new[] { novo });
                        resultado["selecaoComColunaMigrada"] = mista;
                        resultado["selecaoUnitariaMigrada"] = unitaria;
                        passou = passou && soJoelho && mista && unitaria;
                    }
                    resultado["aprovado"] = passou && regrasIguais;
                }
            }
            catch (Exception e) { resultado["falha"] = e.ToString(); }
            finally { grupo.RollBack(); }
        }
        return resultado;
    }

    static bool Medir(Dictionary<string, object> resultado, Pipe coluna, Pipe coletor, XYZ topo, XYZ saida, XYZ origem,
        double comprimentoMm, bool extremidadesLivres = true)
    {
        var juncao = VizinhoOposto(coletor, saida);
        var joelho = VizinhoOposto(coluna, topo);
        var portasJuncao = Portas(juncao);
        var portasJoelho = Portas(joelho);
        bool ligadas = portasJuncao.Length == 3 && portasJuncao.All(p => p.IsConnected) &&
            portasJoelho.Length == 2 && portasJoelho.All(p => p.IsConnected);
        var bocaColetor = portasJuncao.Single(p => Liga(p, coletor));
        var bocaInspecao = portasJuncao.Except(new[] { bocaColetor }).OrderByDescending(
            p => p.CoordinateSystem.BasisZ.AngleTo(bocaColetor.CoordinateSystem.BasisZ)).First();
        var bocaRamal = portasJuncao.Single(p => p.Id != bocaInspecao.Id && p.Id != bocaColetor.Id);
        var lado = Ligados(bocaRamal).Single();
        bool reducao = false;
        if (lado.Id != joelho.Id && lado is FamilyInstance && coluna.Diameter < coletor.Diameter)
        {
            var f = (FamilyInstance)lado;
            reducao = ((MechanicalFitting)f.MEPModel).PartType == PartType.Transition && Vizinhos(f).Any(p=>p.Id == joelho.Id);
        }
        var parametro = joelho.GetParameters("Ligação em Conexão").SingleOrDefault(p=>p.StorageType==StorageType.Integer);
        bool ajustado = parametro == null || parametro.AsInteger() == 1;
        bool ramalConectado = lado.Id == joelho.Id || reducao;
        resultado["contatoJoelhoJuncao"] = lado.Id == joelho.Id;
        resultado["comReducao"] = reducao;
        resultado["ligacaoEmConexaoJoelho"] = parametro == null ? null : (object)parametro.AsInteger();
        var juntaFlag = juncao.GetParameters("Ligação em Conexão").SingleOrDefault(p=>p.StorageType==StorageType.Integer);
        resultado["ligacaoEmConexaoJuncao"] = juntaFlag == null ? null : (object)juntaFlag.AsInteger();
        var extensao = (Pipe)Ligados(bocaInspecao).Single();
        var tampao = Vizinhos(extensao).OfType<FamilyInstance>().Single(p => p.Id != juncao.Id);
        var portasTampao = Portas(tampao);
        var tipoTampao = ((MechanicalFitting)tampao.MEPModel).PartType;
        double anguloJoelho = 180 - Graus(portasJoelho[0], portasJoelho[1]);
        double anguloJuncao = 180 - Graus(bocaRamal, bocaColetor);
        var eixo = (Line)((LocationCurve)coletor.Location).Curve;
        var rumoOriginal = (saida - origem).Normalize();
        var eixoInspecao = (Line)((LocationCurve)extensao.Location).Curve;
        double erroColetor = 1 - Math.Abs(eixo.Direction.DotProduct(rumoOriginal));
        double erroInspecao = 1 - Math.Abs(eixoInspecao.Direction.DotProduct(rumoOriginal));
        double medido = eixoInspecao.Length * Mm;
        bool extremos = Portas(coluna).Any(c => (!extremidadesLivres || !c.IsConnected) && c.Origin.DistanceTo(topo) < 0.1/Mm) &&
            Portas(coletor).Any(c => (!extremidadesLivres || !c.IsConnected) && c.Origin.DistanceTo(saida) < 0.1/Mm);
        bool fechamento = portasTampao.Length == 1 && Liga(portasTampao[0], extensao) &&
            (tipoTampao == PartType.Cap || tipoTampao == PartType.EndCap);
        resultado["juncao"] = juncao.Symbol.FamilyName;
        resultado["joelho"] = joelho.Symbol.FamilyName;
        resultado["tampao"] = tampao.Symbol.FamilyName;
        resultado["anguloJoelho"] = anguloJoelho;
        resultado["anguloJuncao"] = anguloJuncao;
        resultado["comprimentoAMm"] = medido;
        resultado["dnColunaMm"] = coluna.Diameter * Mm;
        resultado["dnColetorMm"] = coletor.Diameter * Mm;
        resultado["dnInspecaoMm"] = extensao.Diameter * Mm;
        resultado["sistemaInspecao"] = Sistema(extensao).Name;
        resultado["idSistemaInspecao"] = Sistema(extensao).Id.IntegerValue;
        resultado["extremidadesPreservadas"] = extremos;
        resultado["todasAsPecasLigadas"] = ligadas && ramalConectado && fechamento;
        resultado["inclinacaoColetorPct"] = eixo.Direction.Z / Math.Sqrt(1 - eixo.Direction.Z * eixo.Direction.Z) * 100;
        return ajustado && ligadas && ramalConectado && fechamento && extremos && erroColetor < 1e-8 && erroInspecao < 1e-6 &&
            Math.Abs(extensao.Diameter - coletor.Diameter) * Mm < 0.1 && Math.Abs(medido - comprimentoMm) < 0.5 &&
            Math.Abs(anguloJoelho - 45) < 2 && Math.Abs(anguloJuncao - 45) < 2;
    }

    static FamilyInstance VizinhoOposto(Pipe tubo, XYZ pontaPreservada)
    {
        return Ligados(Portas(tubo).OrderByDescending(c=>c.Origin.DistanceTo(pontaPreservada)).First()).OfType<FamilyInstance>().Single();
    }

    static void AdicionarRegra(PipeType destino, PipeType origem, string sufixo)
    {
        var grupo = RoutingPreferenceRuleGroupType.Junctions;
        var m = origem.RoutingPreferenceManager;
        for (int i = 0; i < m.GetNumberOfRules(grupo); ++i)
            using (var regra = m.GetRule(grupo, i))
            {
                var simbolo = origem.Document.GetElement(regra.MEPPartId) as FamilySymbol;
                if (simbolo == null || !simbolo.FamilyName.EndsWith(sufixo, StringComparison.OrdinalIgnoreCase)) continue;
                destino.RoutingPreferenceManager.AddRule(grupo, regra);
                return;
            }
        throw new InvalidOperationException("A bancada UnMEP não contém a regra " + sufixo);
    }

    static Pipe NovoTubo(Document doc, PipingSystemType sistema, PipeType tipo, Level nivel, XYZ a, XYZ b, double dnMm = 100)
    {
        var p = Pipe.Create(doc, sistema.Id, tipo.Id, nivel.Id, a, b);
        p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(dnMm / Mm);
        return p;
    }

    static string[] RegrasDoTipo(PipeType tipo)
    {
        return new[] { RoutingPreferenceRuleGroupType.Junctions, RoutingPreferenceRuleGroupType.Elbows,
            RoutingPreferenceRuleGroupType.Caps }.SelectMany(g => Regras(tipo, g)).ToArray();
    }

    static HashSet<int> Elementos(Document doc)
    {
        return new HashSet<int>(new FilteredElementCollector(doc).WhereElementIsNotElementType().ToElementIds()
            .Select(id => id.IntegerValue));
    }

    static string[] Extremidades(params Pipe[] tubos)
    {
        return tubos.SelectMany(p => Portas(p).OrderBy(c => c.Id)).Select(c => string.Format(
            System.Globalization.CultureInfo.InvariantCulture, "{0:R} {1:R} {2:R} {3}", c.Origin.X, c.Origin.Y,
            c.Origin.Z, string.Join(",", Ligados(c).Select(v => v.Id.IntegerValue).OrderBy(i => i)))).ToArray();
    }

    static Connector[] Portas(Element elemento)
    {
        var p = elemento as Pipe;
        var m = p != null ? p.ConnectorManager : ((FamilyInstance)elemento).MEPModel.ConnectorManager;
        return m.Connectors.Cast<Connector>().Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End).ToArray();
    }

    static IEnumerable<Element> Vizinhos(Element elemento) { return Portas(elemento).SelectMany(Ligados); }
    static bool Liga(Connector porta, Element elemento) { return Ligados(porta).Any(v => v.Id == elemento.Id); }
    static IEnumerable<Element> Ligados(Connector porta)
    {
        return porta.AllRefs.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End &&
            c.Owner.Id != porta.Owner.Id && porta.IsConnectedTo(c)).Select(c => c.Owner);
    }

    static double Graus(Connector a, Connector b)
    {
        return a.CoordinateSystem.BasisZ.AngleTo(b.CoordinateSystem.BasisZ) * 180 / Math.PI;
    }
}
