using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;
using Leitura = TrichesMEP.Hidro.Core.EstudosPreliminares.LeituraDaArquitetura;

namespace TrichesMEP.Hidro.Revit
{
    /// <summary>
    /// Lê projeto e vínculos carregados sem depender da visibilidade da vista. Usa sua fase apenas como sugestão; não usa
    /// geometria, transações ou arquivos intermediários. As regras que não dependem do Revit estão em LeituraDaArquitetura (Core).
    /// </summary>
    public static class ColetorEstudosPreliminares
    {
        private static readonly string[] CamposClasse = { "ifcentity", "ifctype", "ifcexportas", "ifcexportelementas", "ifcexporttypeas" };
        private static readonly string[] CamposGuid = { "ifcguid", "globalid", "ifcglobalid" };
        // ApplicationId que o importador IFC do Revit (Autodesk/revit-ifc, Importer.ImportAppGUID) grava nos DirectShape
        // que cria; nesses, ApplicationDataId guarda o GlobalId IFC da entidade.
        private static readonly Guid ImportadorIfcDoRevit = new Guid("88743F28-A2E1-4935-949D-4DB7A724A150");

        /// <summary>Cancelamento pelo usuário: interrompe a leitura inteira em vez de virar pendência de um elemento.</summary>
        public static bool Cancelamento(Exception ex) =>
            ex is Autodesk.Revit.Exceptions.OperationCanceledException || ex is OperationCanceledException;

        /// <summary>
        /// As origens para a janela abrir: sem "parametrosUnidade" (null), porque essa lista percorre todos os elementos
        /// da origem e, num vínculo IFC grande, leva segundos. A página pede a lista de uma origem com <see cref="Descrever"/>.
        /// </summary>
        public static JArray Fontes(Document doc)
        {
            var fontes = new JArray();
            if (doc == null || doc.IsFamilyDocument) return fontes;
            fontes.Add(Fonte(doc, listarParametros: false));
            foreach (RevitLinkInstance link in VinculosDiretos(doc)) fontes.Add(Fonte(link.GetLinkDocument(), link, listarParametros: false));
            return fontes;
        }

        /// <summary>A origem com esse id descrita por inteiro, com "parametrosUnidade"; null se ela já não é o projeto nem um vínculo direto.</summary>
        public static JObject Descrever(Document doc, string fonteId)
        {
            if (doc == null || doc.IsFamilyDocument) return null;
            if (fonteId == Leitura.ProjetoAtual) return Fonte(doc);
            RevitLinkInstance link = VinculosDiretos(doc).FirstOrDefault(l => l.UniqueId == fonteId);
            return link == null ? null : Fonte(link.GetLinkDocument(), link);
        }

        /// <summary>Lê as origens escolhidas: <paramref name="selecoes"/> são as que ServicoEstudosPreliminares já conferiu e entregou.</summary>
        public static JObject Coletar(Document doc, JArray selecoes)
        {
            if (doc == null || doc.IsFamilyDocument) throw new ArgumentException("Abra um projeto para ler a arquitetura.");
            var ambientes = new JArray();
            var fontes = new JArray();
            var pendencias = new JArray();
            string utc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            var vinculos = VinculosDiretos(doc).ToDictionary(l => l.UniqueId, StringComparer.Ordinal);
            foreach (JObject selecao in selecoes)
            {
                string id = (string)selecao["fonteId"];
                RevitLinkInstance link = null;
                if (id != Leitura.ProjetoAtual && !vinculos.TryGetValue(id, out link))
                {
                    pendencias.Add("A instância de vínculo " + id + " foi removida ou não é um vínculo direto. Selecione novamente a origem.");
                    continue;
                }
                Document arquitetura = id == Leitura.ProjetoAtual ? doc : link.GetLinkDocument();
                JObject fonte = Fonte(arquitetura, link);
                string nomeFonte = link?.Name ?? (string)fonte["nome"];
                fontes.Add(fonte);
                fonte["selecao"] = selecao.DeepClone();
                fonte["coletadoUtc"] = utc;
                fonte["projetoId"] = doc.ProjectInformation.UniqueId;
                fonte["projetoModificado"] = doc.IsModified;
                if (arquitetura == null)
                {
                    pendencias.Add("Vínculo descarregado: " + nomeFonte + ". Sua arquitetura não foi coletada.");
                    continue;
                }
                string fase = (string)selecao["faseId"], opcao = (string)selecao["opcaoId"];
                if (!((JArray)fonte["fases"]).OfType<JObject>().Any(p => (string)p["id"] == fase)
                    || !((JArray)fonte["opcoes"]).OfType<JObject>().Any(p => (string)p["id"] == opcao))
                {
                    pendencias.Add("Escolha fase e opção válidas para " + nomeFonte + "; nenhuma linha dessa origem foi coletada.");
                    continue;
                }
                string parametroUnidade = (string)selecao["parametroUnidade"];
                if (!string.IsNullOrEmpty(parametroUnidade) && !((JArray)fonte["parametrosUnidade"]).Values<string>().Contains(parametroUnidade))
                {
                    pendencias.Add("O parâmetro de unidade escolhido já não está disponível em " + nomeFonte + ". Escolha novamente.");
                    continue;
                }
                bool origemIfc = (string)fonte["tipo"] == Leitura.OrigemIfc;
                if (link != null && new FilteredElementCollector(arquitetura).OfClass(typeof(RevitLinkInstance)).Any())
                    pendencias.Add(nomeFonte + ": vínculos aninhados não foram incluídos; complete ou vincule diretamente as ocorrências necessárias.");
                if (origemIfc)
                    pendencias.Add(nomeFonte + ": a fase do Revit informa o intermediário/importação IFC; confira a fase real da arquitetura manualmente.");
                if (arquitetura.IsModified || doc.IsModified)
                    pendencias.Add(nomeFonte + ": há alterações não salvas observadas; confira a versão da arquitetura antes de aplicar a prévia.");

                var linhas = new List<JObject>();
                LerCadaElemento(Candidatos(arquitetura), elemento =>
                {
                    if (!NaOpcao(elemento, opcao) || !NaFase(elemento, fase)) return;
                    List<ParametroLido> parametros = Parametros(elemento).ToList();
                    Leitura.IdentidadeIfc ifc = LerIfc(elemento, parametros, origemIfc);
                    if (!(elemento is Room) && !ifc.EspacoCandidato) return;
                    linhas.Add(Ambiente(doc, id, elemento, parametros, ifc, parametroUnidade, fase));
                }, (elemento, ex) => pendencias.Add(nomeFonte + ", elemento " + Id(elemento.Id) + ": leitura incompleta: " + ex.Message));
                Leitura.ConciliarRepresentacoes(linhas, pendencias, nomeFonte);
                foreach (JObject linha in linhas) ambientes.Add(linha);
                if (linhas.Count == 0)
                    pendencias.Add(nomeFonte + ": nenhum Room/IfcSpace identificável na fase/opção escolhida. Complete o estudo manualmente; ausência não prova população zero.");
            }
            foreach (string aviso in Leitura.AvisosEntreOrigens(ambientes, fontes.Count)) pendencias.Add(aviso);
            return new JObject { ["ambientes"] = ambientes, ["fontes"] = fontes, ["coletadoUtc"] = utc, ["pendencias"] = pendencias };
        }

        // A mesma regra nos dois laços por elemento: um elemento que não se deixa ler não interrompe a leitura da origem
        // (na coleta vira pendência; ao descrever a origem, vai para o log); o cancelamento pelo usuário interrompe tudo.
        private static void LerCadaElemento(IEnumerable<Element> elementos, Action<Element> ler, Action<Element, Exception> falhou)
        {
            foreach (Element elemento in elementos)
            {
                try { ler(elemento); }
                catch (Exception ex) when (!Cancelamento(ex)) { falhou(elemento, ex); }
            }
        }

        private static IEnumerable<RevitLinkInstance> VinculosDiretos(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>()
                .Where(l => !(doc.GetElement(l.GetTypeId()) is RevitLinkType tipo) || !tipo.IsNestedLink)
                .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Id.IntegerValue);

        private static JObject Fonte(Document doc, RevitLinkInstance link = null, bool listarParametros = true)
        {
            var fases = new JArray();
            var opcoes = new JArray { new JObject { ["id"] = Leitura.ModeloPrincipal, ["nome"] = "Modelo principal (sem alternativas)" } };
            var unidades = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
            string caminhoExterno = "";
            var tipo = link?.Document.GetElement(link.GetTypeId()) as RevitLinkType;
            if (tipo != null && tipo.IsExternalFileReference())
                caminhoExterno = ModelPathUtils.ConvertModelPathToUserVisiblePath(tipo.GetExternalFileReference().GetAbsolutePath());
            bool ifc = (caminhoExterno + " " + doc?.PathName + " " + link?.Name).IndexOf(".ifc", StringComparison.OrdinalIgnoreCase) >= 0;
            if (doc != null)
            {
                foreach (Phase fase in doc.Phases) fases.Add(new JObject { ["id"] = Id(fase.Id), ["nome"] = fase.Name });
                foreach (DesignOption opcao in new FilteredElementCollector(doc).OfClass(typeof(DesignOption)).Cast<DesignOption>().OrderBy(o => o.Name))
                    opcoes.Add(new JObject { ["id"] = Id(opcao.Id), ["nome"] = opcao.Name });
            }
            if (doc != null && listarParametros)
            {
                var relogio = System.Diagnostics.Stopwatch.StartNew();
                int lidos = 0;
                LerCadaElemento(Candidatos(doc), elemento =>
                {
                    lidos++;
                    List<ParametroLido> parametros = Parametros(elemento).ToList();
                    Leitura.IdentidadeIfc dadosIfc = LerIfc(elemento, parametros);
                    ifc |= dadosIfc.Importado;
                    if (!(elemento is Room) && !dadosIfc.EspacoCandidato) return;
                    foreach (ParametroLido parametro in parametros.Where(p => p.Parametro.HasValue
                        && (p.Parametro.StorageType == StorageType.String || p.Parametro.StorageType == StorageType.Integer)))
                        unidades.Add(parametro.Parametro.Definition.Name);
                }, (elemento, ex) => Log.Erro("Estudos Preliminares: o elemento " + Id(elemento.Id) + " de " + doc.Title
                    + " não foi lido ao descrever a origem; seus parâmetros ficam fora da lista de parâmetros de unidade.", ex));
                Log.Info("Estudos Preliminares: origem " + doc.Title + " descrita em " + relogio.ElapsedMilliseconds + " ms ("
                    + lidos + " elementos candidatos).");
            }
            var fonte = new JObject
            {
                ["id"] = link?.UniqueId ?? Leitura.ProjetoAtual, ["nome"] = link == null ? "Projeto atual — " + doc.Title : link.Name + " [" + Id(link.Id) + "]",
                ["tipo"] = ifc ? Leitura.OrigemIfc : Leitura.OrigemRvt,
                ["carregado"] = doc != null, ["fases"] = fases, ["opcoes"] = opcoes,
                // null: lista ainda não montada (Fontes); vínculo descarregado não tem o que listar.
                ["parametrosUnidade"] = listarParametros || doc == null ? new JArray(unidades) : (JToken)JValue.CreateNull(),
                ["selecaoSugerida"] = SugerirSelecao(doc, link, tipo, fases),
                ["instanciaId"] = link == null ? null : Id(link.Id), ["fonteCaminho"] = doc?.PathName ?? "", ["referenciaExterna"] = caminhoExterno
            };
            if (doc != null)
            {
                DocumentVersion versao = Document.GetDocumentVersion(doc);
                fonte["documentoVersao"] = versao.VersionGUID.ToString("D") + ":" + versao.NumberOfSaves.ToString(CultureInfo.InvariantCulture);
                fonte["documentoModificado"] = doc.IsModified;
                Transform t = link?.GetTotalTransform() ?? Transform.Identity;
                fonte["transformacao"] = new JArray(t.BasisX.X, t.BasisX.Y, t.BasisX.Z, t.BasisY.X, t.BasisY.Y, t.BasisY.Z,
                    t.BasisZ.X, t.BasisZ.Y, t.BasisZ.Z, t.Origin.X, t.Origin.Y, t.Origin.Z);
                fonte["formatoTransformacao"] = "bases X/Y/Z e origem XYZ em pés internos Revit; fonte para projeto ativo";
            }
            return fonte;
        }

        private static JObject SugerirSelecao(Document doc, RevitLinkInstance link, RevitLinkType tipo, JArray fases)
        {
            var sugestao = new JObject();
            if (doc == null) return sugestao;
            Document principal = link?.Document ?? doc;
            ElementId fase = principal.ActiveView?.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();
            string origem = "fase da vista ativa";
            if (link != null)
            {
                origem = "mapa de fases do vínculo";
                ElementId vinculada = null;
                try
                {
                    if (fase != null && tipo != null) tipo.GetPhaseMap().TryGetValue(fase, out vinculada);
                }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException) { /* Mapa ausente: exigir escolha, salvo fase única. */ }
                fase = vinculada;
            }
            string id = fase == null ? null : Id(fase);
            if (!fases.OfType<JObject>().Any(f => (string)f["id"] == id))
            {
                id = fases.Count == 1 ? (string)fases[0]["id"] : null;
                origem = "fase única";
            }
            if (id != null) { sugestao["faseId"] = id; sugestao["faseDefinidaPor"] = origem; }
            sugestao["opcaoId"] = Leitura.ModeloPrincipal;
            sugestao["opcaoDefinidaPor"] = "modelo principal";
            return sugestao;
        }

        private static IEnumerable<Element> Candidatos(Document doc) => new FilteredElementCollector(doc).WhereElementIsNotElementType()
            .WherePasses(new LogicalOrFilter(new ElementCategoryFilter(BuiltInCategory.OST_Rooms),
                new LogicalOrFilter(new ElementCategoryFilter(BuiltInCategory.OST_GenericModel), new ElementClassFilter(typeof(DirectShape)))))
            .OrderBy(e => e.Id.IntegerValue);

        private static bool NaOpcao(Element elemento, string opcao) => elemento.DesignOption == null || Id(elemento.DesignOption.Id) == opcao;

        private static bool NaFase(Element elemento, string fase)
        {
            if (elemento is Room)
            {
                Parameter parametro = elemento.get_Parameter(BuiltInParameter.ROOM_PHASE_ID);
                return parametro != null && parametro.StorageType == StorageType.ElementId && Id(parametro.AsElementId()) == fase;
            }
            var status = elemento.GetPhaseStatus(IdDe(fase));
            return status == ElementOnPhaseStatus.New || status == ElementOnPhaseStatus.Existing || status == ElementOnPhaseStatus.None;
        }

        // Formato da linha da prévia: a página (arquitetura.mjs) e a conciliação (LeituraDaArquitetura) leem estas chaves.
        private static JObject Ambiente(Document host, string fonteId, Element elemento, List<ParametroLido> parametros,
            Leitura.IdentidadeIfc ifc, string parametroUnidade, string fase)
        {
            var pendencias = new JArray(ifc.Pendencias);
            Room room = elemento as Room;
            string unidade = string.IsNullOrEmpty(parametroUnidade) ? null : TextoUnico(parametros.Where(p => p.Parametro.Definition.Name == parametroUnidade), "unidade/apartamento", pendencias);
            if (string.IsNullOrEmpty(unidade)) pendencias.Add("Unidade/apartamento não identificado; agrupe manualmente antes de contar unidades para resíduos.");
            JObject area;
            if (room != null)
            {
                Parameter p = room.get_Parameter(BuiltInParameter.ROOM_AREA);
                area = DescreverArea(p, Leitura.DaInstancia, Leitura.AreaDoAmbienteRevit, pendencias);
                if (room.Location == null) { pendencias.Add("Room não posicionado."); area["valorM2"] = JValue.CreateNull(); }
            }
            else area = LerArea(parametros, pendencias);
            if (!ifc.Valido && room == null) area["valorM2"] = JValue.CreateNull();
            string nome = room?.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString()
                ?? TextoUnico(PorNome(parametros, "name", "ifcname", "longname", "nome"), "nome IFC", pendencias) ?? elemento.Name;
            string numero = room?.Number ?? TextoUnico(PorNome(parametros, "number", "ifcnumber", "roomnumber", "numero", "reference"), "número IFC", pendencias);
            string nivel = room?.Level?.Name ?? elemento.Document.GetElement(elemento.LevelId)?.Name
                ?? TextoUnico(PorNome(parametros, "storey", "buildingstorey", "ifcbuildingstorey", "level", "nivel", "pavimento"), "pavimento IFC", pendencias);
            if (string.IsNullOrEmpty(nivel)) pendencias.Add("Nível/pavimento não identificado.");
            if (room == null && elemento.GetPhaseStatus(IdDe(fase)) == ElementOnPhaseStatus.None)
                pendencias.Add("Elemento sem associação de fase Revit verificável; confirme a fase da arquitetura manualmente.");
            return new JObject
            {
                ["id"] = host.ProjectInformation.UniqueId + "/" + fonteId + "/" + elemento.UniqueId,
                ["origem"] = new JObject { ["projetoId"] = host.ProjectInformation.UniqueId, ["fonteId"] = fonteId,
                    ["elementoId"] = Id(elemento.Id), ["elementoUniqueId"] = elemento.UniqueId, ["ifcGuid"] = ifc.Guid },
                ["lido"] = new JObject { ["nome"] = nome, ["numero"] = numero, ["nivel"] = nivel, ["faseId"] = fase,
                    ["opcaoId"] = elemento.DesignOption == null ? Leitura.ModeloPrincipal : Id(elemento.DesignOption.Id), ["unidade"] = unidade,
                    ["entidadeIfc"] = ifc.Entidade, ["area"] = area, ["parametros"] = new JArray(parametros.Select(SerializarParametro)) },
                ["adotado"] = new JObject { ["incluir"] = room != null || ifc.Valido, ["uso"] = JValue.CreateNull(), ["areaM2"] = JValue.CreateNull(),
                    ["dormitorios"] = JValue.CreateNull(), ["unidadeId"] = JValue.CreateNull(), ["revisado"] = false },
                ["pendencias"] = pendencias
            };
        }

        private static JObject LerArea(List<ParametroLido> parametros, JArray pendencias)
        {
            var candidatos = parametros.Where(p => Leitura.NaturezaDaArea(p.Parametro.Definition.Name) != null && p.Parametro.HasValue).ToList();
            string natureza = Leitura.NaturezaAdotada(candidatos.Select(p => Leitura.NaturezaDaArea(p.Parametro.Definition.Name)));
            var areas = candidatos.Where(p => Leitura.NaturezaDaArea(p.Parametro.Definition.Name) == natureza)
                .Select(p => DescreverArea(p.Parametro, p.Fonte, natureza, pendencias)).ToList();
            return Leitura.EscolherArea(areas, natureza, pendencias);
        }

        private static JObject DescreverArea(Parameter p, string fonte, string natureza, JArray pendencias)
        {
            JObject area = Leitura.AreaVazia();
            area["natureza"] = natureza;
            if (p == null || !p.HasValue) { pendencias.Add("Área ausente ou Room não delimitado."); return area; }
            area["propriedade"] = p.Definition.Name;
            area["fonteParametro"] = fonte;
            area["valorOriginal"] = Valor(p);
            double m2;
            if (p.StorageType == StorageType.Double && p.Definition.GetDataType().Equals(SpecTypeId.Area))
            {
                area["unidadeOriginal"] = "ft² (valor interno Revit)";
                area["unidadeExibicao"] = p.GetUnitTypeId().TypeId;
                m2 = UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.SquareMeters);
                area["conversao"] = "UnitUtils.ConvertFromInternalUnits(valor, UnitTypeId.SquareMeters)";
            }
            else if (p.StorageType == StorageType.String && Leitura.TentarAreaTexto(p.AsString(), out m2, out string unidade, out string conversao))
            {
                area["unidadeOriginal"] = unidade;
                area["conversao"] = conversao;
            }
            else { pendencias.Add("Área '" + p.Definition.Name + "' sem grandeza de área tipada ou unidade textual inequívoca; informe manualmente."); return area; }
            if (!Medida.Positivo(m2))
                pendencias.Add("Área não positiva/inválida em '" + p.Definition.Name + "'; Room não delimitado ou dado incompleto.");
            else area["valorM2"] = m2;
            return area;
        }

        private static Leitura.IdentidadeIfc LerIfc(Element elemento, List<ParametroLido> parametros, bool origemIfc = false)
        {
            var classes = parametros.Where(p => CamposClasse.Contains(Leitura.UltimoNome(p.Parametro.Definition.Name))
                    || p.Parametro.Id.IntegerValue == (int)BuiltInParameter.IFC_EXPORT_ELEMENT_AS
                    || p.Parametro.Id.IntegerValue == (int)BuiltInParameter.IFC_EXPORT_ELEMENT_TYPE_AS)
                .SelectMany(p => Leitura.ClassesIfc(Texto(p.Parametro))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var guids = parametros.Where(p => p.Fonte == Leitura.DaInstancia && (CamposGuid.Contains(Leitura.UltimoNome(p.Parametro.Definition.Name))
                    || p.Parametro.Id.IntegerValue == (int)BuiltInParameter.IFC_GUID))
                .Select(p => Texto(p.Parametro)?.Trim()).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).ToList();
            var forma = elemento as DirectShape;
            bool criadoPeloImportador = forma != null && ((forma.ApplicationId ?? "").IndexOf("IFC", StringComparison.OrdinalIgnoreCase) >= 0
                || (Guid.TryParse(forma.ApplicationId, out Guid aplicacao) && aplicacao == ImportadorIfcDoRevit));
            if (guids.Count == 0 && criadoPeloImportador) guids.Add(forma.ApplicationDataId ?? "");
            bool importado = criadoPeloImportador || PorNome(parametros, "ifcentity", "ifctype").Any(p => Leitura.CitaClasseIfc(Texto(p.Parametro)));
            return Leitura.Identificar(classes, guids, importado, origemIfc);
        }

        private static IEnumerable<ParametroLido> Parametros(Element elemento)
        {
            foreach (Parameter p in elemento.Parameters) if (p.Definition != null) yield return new ParametroLido { Parametro = p, Fonte = Leitura.DaInstancia };
            Element tipo = elemento.Document.GetElement(elemento.GetTypeId());
            if (tipo != null) foreach (Parameter p in tipo.Parameters) if (p.Definition != null) yield return new ParametroLido { Parametro = p, Fonte = Leitura.DoTipo };
        }

        private static JObject SerializarParametro(ParametroLido p) => new JObject { ["nome"] = p.Parametro.Definition.Name,
            ["id"] = Id(p.Parametro.Id), ["fonte"] = p.Fonte, ["armazenamento"] = p.Parametro.StorageType.ToString(),
            ["grandeza"] = p.Parametro.Definition.GetDataType().TypeId, ["valorOriginal"] = Valor(p.Parametro) };

        private static JToken Valor(Parameter p)
        {
            if (!p.HasValue) return JValue.CreateNull();
            switch (p.StorageType)
            {
                case StorageType.String: return new JValue(p.AsString());
                case StorageType.Integer: return new JValue(p.AsInteger());
                case StorageType.ElementId: return new JValue(Id(p.AsElementId()));
                case StorageType.Double:
                    double valor = p.AsDouble();
                    return Medida.Finito(valor) ? new JValue(valor) : JValue.CreateNull();
                default: return JValue.CreateNull();
            }
        }

        private static IEnumerable<ParametroLido> PorNome(IEnumerable<ParametroLido> parametros, params string[] nomes) =>
            parametros.Where(p => nomes.Contains(Leitura.UltimoNome(p.Parametro.Definition.Name)));

        private static string TextoUnico(IEnumerable<ParametroLido> parametros, string campo, JArray pendencias)
        {
            var valores = parametros.Select(p => Texto(p.Parametro)?.Trim()).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).ToList();
            if (valores.Count > 1) { pendencias.Add("Valores conflitantes de " + campo + " entre propriedades/instância/tipo; escolha manualmente."); return null; }
            return valores.FirstOrDefault();
        }

        private static string Texto(Parameter p) => !p.HasValue ? null : p.StorageType == StorageType.String ? p.AsString()
            : p.StorageType == StorageType.Integer ? p.AsInteger().ToString(CultureInfo.InvariantCulture) : null;
        private static string Id(ElementId id) => id.IntegerValue.ToString(CultureInfo.InvariantCulture);
        private static ElementId IdDe(string id) => new ElementId(int.Parse(id, CultureInfo.InvariantCulture));
        private sealed class ParametroLido { public Parameter Parametro; public string Fonte; }
    }
}
