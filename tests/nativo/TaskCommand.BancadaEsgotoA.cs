using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

// Inventario somente leitura da copia QA da bancada. Nao abre, edita, salva ou fecha documentos/familias.
// Compilar separadamente de TaskCommand.Robustez.cs, com QaCommon.cs e Local.Execucao desta maquina.
public static class TaskCommand
{
    private static readonly string Pasta = Path.Combine(QaCommon.Root, Local.BancadaPasta);
    private static readonly string Arquivo = Path.Combine(Pasta, Local.BancadaArquivo);
    private static readonly BuiltInCategory[] CategoriasComPortas = {
        BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_PipeFitting,
        BuiltInCategory.OST_PipeAccessory, BuiltInCategory.OST_MechanicalEquipment
    };

    public static string Run(UIApplication app, string root)
    {
        var r = new Dictionary<string, object> { { "ok", false }, { "utc", DateTime.UtcNow.ToString("o") } };
        var erros = new List<object>();
        r["errosPorItem"] = erros;
        try
        {
            QaCommon.Guard(app, QaCommon.Root);
            QaCommon.Require(String.Equals(Path.GetFullPath(root).TrimEnd('\\'), Pasta, StringComparison.OrdinalIgnoreCase),
                "Este inventario aceita somente sua pasta QA da bancada.");
            QaCommon.Require(Directory.Exists(Pasta) && (new DirectoryInfo(Pasta).Attributes & FileAttributes.ReparsePoint) == 0,
                "Pasta QA ausente ou redirecionada.");
            var pedido = QaCommon.Object(QaCommon.Json.DeserializeObject(File.ReadAllText(Path.Combine(Pasta, "pedido.json"))));
            QaCommon.Require(pedido.ContainsKey("modo") && QaCommon.Text(pedido["modo"]) == "inventario", "Modo permitido: inventario.");
            Document doc = app.Application.Documents.Cast<Document>().SingleOrDefault(d =>
                String.Equals(d.PathName, Arquivo, StringComparison.OrdinalIgnoreCase));
            QaCommon.Require(doc != null && !doc.IsLinked && !doc.IsFamilyDocument, "Abra somente a copia QA esperada antes do inventario.");
            r["modo"] = "inventario";
            r["somenteLeitura"] = true;
            r["project_saved"] = false;
            r["unidades"] = "Posicoes, cotas, raios e diametros em mm; vetores de direcao adimensionais.";
            r["documento"] = new { titulo = doc.Title, caminho = doc.PathName, modificado = doc.IsModified,
                somenteLeitura = doc.IsReadOnly, ativo = app.ActiveUIDocument != null && app.ActiveUIDocument.Document.Equals(doc),
                versaoRevit = app.Application.VersionNumber };
            r["niveis"] = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.ProjectElevation)
                .Select(l => new { id = Id(l), nome = l.Name, cotaMm = Mm(l.Elevation), cotaProjetoMm = Mm(l.ProjectElevation) }).ToArray();
            r["plantas"] = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(v => !v.IsTemplate)
                .OrderBy(v => v.Name).Select(v => new { id = Id(v), nome = v.Name, tipo = v.ViewType.ToString(),
                    nivelId = v.GenLevel == null ? -1 : Id(v.GenLevel), escala = v.Scale }).ToArray();

            FamilyInstance[] instancias = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().ToArray();
            var familias = new List<object>();
            var representantes = new List<object>();
            foreach (var grupo in instancias.GroupBy(f => f.GetTypeId().IntegerValue).OrderBy(g => g.Key))
            {
                FamilyInstance[] itens = grupo.OrderBy(f => Id(f)).ToArray();
                FamilyInstance primeiro = itens[0];
                familias.Add(Tentar(erros, "familia-tipo", Id(primeiro), delegate {
                    FamilySymbol s = primeiro.Symbol;
                    return new { familiaId = s.Family.Id.IntegerValue, familia = s.FamilyName, tipoId = Id(s), tipo = s.Name,
                        colocacaoFamilia = s.Family.FamilyPlacementType.ToString(),
                        categoriaId = primeiro.Category == null ? 0 : primeiro.Category.Id.IntegerValue,
                        categoria = primeiro.Category == null ? null : primeiro.Category.Name, quantidade = itens.Length,
                        idsAmostra = itens.Take(5).Select(Id).ToArray(),
                        niveis = itens.Select(f => f.LevelId.IntegerValue).Distinct().OrderBy(id => id).ToArray() };
                }));
                if (primeiro.Category != null && CategoriasComPortas.Any(c => (int)c == primeiro.Category.Id.IntegerValue))
                    representantes.Add(Tentar(erros, "conectores-familia", Id(primeiro), delegate {
                        ConnectorManager cm = primeiro.MEPModel == null ? null : primeiro.MEPModel.ConnectorManager;
                        return new { id = Id(primeiro), familia = primeiro.Symbol.FamilyName, tipo = primeiro.Symbol.Name,
                            tipoId = primeiro.GetTypeId().IntegerValue, categoria = primeiro.Category.Name,
                            colocacaoFamilia = primeiro.Symbol.Family.FamilyPlacementType.ToString(),
                            nivelId = primeiro.LevelId.IntegerValue, hospedeiro = Hospedeiro(primeiro.Host),
                            quantidadeNoGrupo = itens.Length, portas = Conectores(cm, erros, Id(primeiro)),
                            caixaMm = Caixa(primeiro.get_BoundingBox(null)) };
                    }));
            }
            r["familiasUtilizadas"] = familias;
            r["representantesComConectores"] = representantes;

            Pipe[] tubos = new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>().ToArray();
            var tipos = new List<object>();
            foreach (var grupo in tubos.GroupBy(p => p.GetTypeId().IntegerValue).OrderBy(g => g.Key))
            {
                Pipe[] itens = grupo.OrderBy(p => Id(p)).ToArray();
                tipos.Add(Tentar(erros, "tipo-tubo", grupo.Key, delegate {
                    PipeType tipo = doc.GetElement(new ElementId(grupo.Key)) as PipeType;
                    QaCommon.Require(tipo != null, "PipeType usado nao encontrado.");
                    return new { id = Id(tipo), nome = tipo.Name, quantidade = itens.Length,
                        idsAmostra = itens.Take(5).Select(Id).ToArray(),
                        diametros = itens.GroupBy(p => Math.Round(Mm(p.Diameter), 3)).OrderBy(g => g.Key)
                            .Select(g => new { dnMm = g.Key, quantidade = g.Count(), amostra = Id(g.First()) }).ToArray(),
                        sistemas = itens.GroupBy(SistemaId).OrderBy(g => g.Key).Select(g => new {
                            sistema = Sistema(doc, g.Key), quantidade = g.Count(), amostra = Id(g.First()) }).ToArray(),
                        amostra = new { id = Id(itens[0]), portas = Conectores(itens[0].ConnectorManager, erros, Id(itens[0])) },
                        roteamento = Roteamento(doc, tipo, erros) };
                }));
            }
            r["tiposDeTuboUtilizados"] = tipos;
            r["totais"] = new { instanciasDeFamilia = instancias.Length, tiposDeFamiliaUtilizados = familias.Count,
                tubos = tubos.Length, tiposDeTuboUtilizados = tipos.Count, representantesComConectores = representantes.Count };
            r["extensaoModelo"] = Extensao(doc, erros);
            string manifestoArquivo = Path.Combine(Pasta, "bancada-manifest.json");
            if (File.Exists(manifestoArquivo))
                r["parametrosVisuaisCopiasBancada"] = Tentar(erros, "parametros-visuais-manifesto", -1, delegate {
                    var manifesto = QaCommon.Object(QaCommon.Json.DeserializeObject(File.ReadAllText(manifestoArquivo)));
                    QaCommon.Require(String.Equals(QaCommon.Text(manifesto["documento"]), doc.PathName, StringComparison.OrdinalIgnoreCase),
                        "Manifesto de outro documento.");
                    return QaCommon.Array(manifesto["copias"]).Select(item => {
                        var copia = QaCommon.Object(item);
                        int id = Convert.ToInt32(copia["copiaId"]);
                        return Tentar(erros, "parametros-visuais-copia", id, delegate {
                            var f = doc.GetElement(new ElementId(id)) as FamilyInstance;
                            QaCommon.Require(f != null && f.GetTypeId().IntegerValue == Convert.ToInt32(copia["tipoId"]),
                                "A copia deve existir com o tipo registrado no manifesto.");
                            return new { copiaId = id, originalId = Convert.ToInt32(copia["originalId"]), posto = Convert.ToInt32(copia["posto"]),
                                familia = f.Symbol.FamilyName, tipo = f.Symbol.Name, tipoId = f.GetTypeId().IntegerValue,
                                instancia = ParametrosVisuais(f, "instancia", erros), tipoCompartilhado = ParametrosVisuais(f.Symbol, "tipo", erros) };
                        });
                    }).ToArray();
                });
            r["ok"] = true;
        }
        catch (Exception ex) { r["erro"] = ex.GetType().Name + ": " + ex.Message; }
        return QaCommon.Json.Serialize(r);
    }

    private static int Id(Element e) { return e.Id.IntegerValue; }
    private static object[] ParametrosVisuais(Element e, string escopo, List<object> erros)
    {
        return e.Parameters.Cast<Parameter>().Where(p => p.StorageType == StorageType.Integer || NomeVisual(p.Definition.Name))
            .OrderBy(p => p.Definition.Name).ThenBy(p => p.Id.IntegerValue).Select(p => Tentar(erros, "parametro-visual-" + escopo, Id(e), delegate {
                object valor = null;
                if (p.HasValue)
                {
                    if (p.StorageType == StorageType.Integer) valor = p.AsInteger();
                    else if (p.StorageType == StorageType.Double) valor = p.AsDouble();
                    else if (p.StorageType == StorageType.String) valor = p.AsString();
                    else if (p.StorageType == StorageType.ElementId) valor = p.AsElementId().IntegerValue;
                }
                return new { escopo = escopo, donoId = Id(e), id = p.Id.IntegerValue, nome = p.Definition.Name,
                    somenteLeitura = p.IsReadOnly, temValor = p.HasValue, armazenamento = p.StorageType.ToString(),
                    tipoDado = p.Definition.GetDataType().TypeId, valor = valor,
                    valorFormatado = p.StorageType == StorageType.String ? p.AsString() : p.AsValueString() };
            })).ToArray();
    }
    private static bool NomeVisual(string nome)
    {
        return new[] { "visib", "exibir", "mostrar", "modelo", "3d", "geometr", "aparelho", "louca", "bacia", "sanit", "representa", "corpo", "simplific" }
            .Any(t => CultureInfo.GetCultureInfo("pt-BR").CompareInfo.IndexOf(nome, t, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
    }
    private static double Mm(double pes) { return pes * 304.8; }
    private static double? LimiteMm(double pes)
    {
        double mm = Mm(pes);
        return Double.IsNaN(mm) || Double.IsInfinity(mm) ? (double?)null : mm;
    }
    private static double[] Ponto(XYZ p) { return new[] { Mm(p.X), Mm(p.Y), Mm(p.Z) }; }
    private static double[] Vetor(XYZ p) { return new[] { p.X, p.Y, p.Z }; }
    private static object Hospedeiro(Element host)
    {
        return host == null ? null : new { id = Id(host), classe = host.GetType().Name, nome = host.Name,
            categoria = host.Category == null ? null : host.Category.Name };
    }
    private static object Tentar(List<object> erros, string etapa, int id, Func<object> ler)
    {
        try { return ler(); }
        catch (Exception ex) {
            var erro = new { etapa = etapa, id = id, erro = ex.GetType().Name + ": " + ex.Message };
            erros.Add(erro); return erro;
        }
    }
    private static int SistemaId(Pipe p)
    {
        Parameter parametro = p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
        return parametro == null ? -1 : parametro.AsElementId().IntegerValue;
    }
    private static object Sistema(Document doc, int id)
    {
        PipingSystemType sistema = doc.GetElement(new ElementId(id)) as PipingSystemType;
        return new { id = id, nome = sistema == null ? null : sistema.Name,
            classificacao = sistema == null ? null : sistema.SystemClassification.ToString() };
    }
    private static object[] Conectores(ConnectorManager cm, List<object> erros, int dono)
    {
        if (cm == null) return new object[0];
        return cm.Connectors.Cast<Connector>().OrderBy(c => c.Id).Select(c => Tentar(erros, "conector", dono, delegate {
            var d = new Dictionary<string, object> { { "id", c.Id }, { "dominio", c.Domain.ToString() },
                { "tipo", c.ConnectorType.ToString() } };
            // Conectores logicos nao oferecem geometria ou IsConnected fisicos.
            if (c.ConnectorType == ConnectorType.Logical) return d;
            d["origemMm"] = Ponto(c.Origin);
            d["direcao"] = Vetor(c.CoordinateSystem.BasisZ);
            d["forma"] = c.Shape.ToString();
            d["conectado"] = c.IsConnected;
            d["referencias"] = c.AllRefs.Cast<Connector>().Where(q => q.Owner != null && q.Owner.Id.IntegerValue != dono)
                .Select(q => new { donoId = q.Owner.Id.IntegerValue, conectorId = q.Id }).Distinct().ToArray();
            if (c.Shape == ConnectorProfileType.Round) { d["raioMm"] = Mm(c.Radius); d["dnMm"] = Mm(c.Radius * 2); }
            else if (c.Shape == ConnectorProfileType.Rectangular || c.Shape == ConnectorProfileType.Oval) {
                d["larguraMm"] = Mm(c.Width); d["alturaMm"] = Mm(c.Height);
            }
            if (c.Domain == Domain.DomainPiping) { d["sistemaTubulacao"] = c.PipeSystemType.ToString(); d["sentidoFluxo"] = c.Direction.ToString(); }
            return d;
        })).ToArray();
    }
    private static object Roteamento(Document doc, PipeType tipo, List<object> erros)
    {
        RoutingPreferenceManager m = tipo.RoutingPreferenceManager;
        var resultado = new Dictionary<string, object>();
        foreach (RoutingPreferenceRuleGroupType grupo in new[] { RoutingPreferenceRuleGroupType.Elbows,
            RoutingPreferenceRuleGroupType.Junctions, RoutingPreferenceRuleGroupType.Unions,
            RoutingPreferenceRuleGroupType.Transitions, RoutingPreferenceRuleGroupType.Segments })
        {
            var regras = new List<object>();
            for (int i = 0; i < m.GetNumberOfRules(grupo); i++)
            {
                int indice = i;
                regras.Add(Tentar(erros, "roteamento-" + grupo + "-" + i, Id(tipo), delegate {
                    RoutingPreferenceRule regra = m.GetRule(grupo, indice);
                    Element parte = doc.GetElement(regra.MEPPartId);
                    FamilySymbol simbolo = parte as FamilySymbol;
                    var criterios = new List<object>();
                    for (int j = 0; j < regra.NumberOfCriteria; j++)
                    {
                        var criterio = regra.GetCriterion(j);
                        PrimarySizeCriterion tamanho = criterio as PrimarySizeCriterion;
                        criterios.Add(tamanho == null ? (object)new { tipo = criterio.GetType().Name }
                            : new { tipo = criterio.GetType().Name, minimoMm = LimiteMm(tamanho.MinimumSize), maximoMm = LimiteMm(tamanho.MaximumSize),
                                limiteNaoFinito = !LimiteMm(tamanho.MinimumSize).HasValue || !LimiteMm(tamanho.MaximumSize).HasValue });
                    }
                    return new { indice = indice, parteId = regra.MEPPartId.IntegerValue, descricao = regra.Description,
                        classe = parte == null ? null : parte.GetType().Name, familia = simbolo == null ? null : simbolo.FamilyName,
                        nome = parte == null ? null : parte.Name, criterios = criterios };
                }));
            }
            resultado[grupo.ToString()] = regras;
        }
        return resultado;
    }
    private static object Caixa(BoundingBoxXYZ caixa)
    {
        if (caixa == null) return null;
        XYZ[] cantos = Cantos(caixa);
        return new { minimoMm = Ponto(new XYZ(cantos.Min(p => p.X), cantos.Min(p => p.Y), cantos.Min(p => p.Z))),
            maximoMm = Ponto(new XYZ(cantos.Max(p => p.X), cantos.Max(p => p.Y), cantos.Max(p => p.Z))) };
    }
    private static XYZ[] Cantos(BoundingBoxXYZ caixa)
    {
        var cantos = new List<XYZ>();
        foreach (double x in new[] { caixa.Min.X, caixa.Max.X })
            foreach (double y in new[] { caixa.Min.Y, caixa.Max.Y })
                foreach (double z in new[] { caixa.Min.Z, caixa.Max.Z }) cantos.Add(caixa.Transform.OfPoint(new XYZ(x, y, z)));
        return cantos.ToArray();
    }
    private static object Extensao(Document doc, List<object> erros)
    {
        XYZ minimo = null, maximo = null;
        int comCaixa = 0, semCaixa = 0;
        foreach (Element elemento in new FilteredElementCollector(doc).WhereElementIsNotElementType())
        {
            if (elemento.ViewSpecific || elemento.Category == null || elemento.Category.CategoryType != CategoryType.Model) continue;
            Tentar(erros, "extensao-modelo", Id(elemento), delegate {
                BoundingBoxXYZ caixa = elemento.get_BoundingBox(null);
                if (caixa == null) { semCaixa++; return null; }
                foreach (XYZ p in Cantos(caixa)) {
                    minimo = minimo == null ? p : new XYZ(Math.Min(minimo.X, p.X), Math.Min(minimo.Y, p.Y), Math.Min(minimo.Z, p.Z));
                    maximo = maximo == null ? p : new XYZ(Math.Max(maximo.X, p.X), Math.Max(maximo.Y, p.Y), Math.Max(maximo.Z, p.Z));
                }
                comCaixa++; return null;
            });
        }
        return new { elementosComCaixa = comCaixa, elementosSemCaixa = semCaixa,
            minimoMm = minimo == null ? null : Ponto(minimo), maximoMm = maximo == null ? null : Ponto(maximo) };
    }
}
