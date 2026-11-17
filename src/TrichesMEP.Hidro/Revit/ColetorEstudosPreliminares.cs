using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Newtonsoft.Json.Linq;

namespace TrichesMEP.Hidro.Revit
{
    /// <summary>Lê projeto e vínculos carregados sem depender da visibilidade da vista. Usa sua fase apenas como sugestão; não usa geometria, transações ou arquivos intermediários.</summary>
    public static class ColetorEstudosPreliminares
    {
        private static readonly Regex ClasseIfc = new Regex(@"\bIfc[A-Za-z0-9]+\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex GuidIfc = new Regex("^[0-3][0-9A-Za-z_$]{21}$", RegexOptions.CultureInvariant);
        private static readonly Regex AreaTexto = new Regex(@"^\s*([+]?[0-9]+(?:[.,][0-9]+)?)\s*(m²|m2|m\^2|cm²|cm2|cm\^2|mm²|mm2|mm\^2|ft²|ft2|ft\^2|sq\s*ft)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly string[] CamposClasse = { "ifcentity", "ifctype", "ifcexportas", "ifcexportelementas", "ifcexporttypeas" };
        private static readonly string[] CamposGuid = { "ifcguid", "globalid", "ifcglobalid" };

        public static JArray Fontes(Document doc)
        {
            var fontes = new JArray();
            if (doc == null || doc.IsFamilyDocument) return fontes;
            fontes.Add(Fonte(doc));
            foreach (RevitLinkInstance link in VinculosDiretos(doc)) fontes.Add(Fonte(link.GetLinkDocument(), link));
            return fontes;
        }

        public static JObject Coletar(Document doc, JArray selecoes)
        {
            if (doc == null || doc.IsFamilyDocument) throw new ArgumentException("Abra um projeto para ler a arquitetura.");
            if (selecoes == null || selecoes.Count == 0) throw new ArgumentException("Escolha ao menos uma origem de arquitetura.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JToken item in selecoes)
            {
                if (!(item is JObject)) throw new ArgumentException("Seleção de origens inválida.");
                string id = (string)item["fonteId"];
                if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
                    throw new ArgumentException("Escolha origens de arquitetura sem repetição.");
            }

            var ambientes = new JArray();
            var fontes = new JArray();
            var pendencias = new JArray();
            string utc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            var vinculos = VinculosDiretos(doc).ToDictionary(l => l.UniqueId, StringComparer.Ordinal);
            foreach (JObject selecao in selecoes)
            {
                string id = (string)selecao["fonteId"];
                RevitLinkInstance link = null;
                if (id != "host" && !vinculos.TryGetValue(id, out link))
                {
                    pendencias.Add("A instância de vínculo " + id + " foi removida ou não é um vínculo direto. Selecione novamente a origem.");
                    continue;
                }
                Document arquitetura = id == "host" ? doc : link.GetLinkDocument();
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
                if (link != null && new FilteredElementCollector(arquitetura).OfClass(typeof(RevitLinkInstance)).Any())
                    pendencias.Add(nomeFonte + ": vínculos aninhados não foram incluídos; complete ou vincule diretamente as ocorrências necessárias.");
                if ((string)fonte["tipo"] == "IFC")
                    pendencias.Add(nomeFonte + ": a fase do Revit informa o intermediário/importação IFC; confira a fase real da arquitetura manualmente.");
                if (arquitetura.IsModified || doc.IsModified)
                    pendencias.Add(nomeFonte + ": há alterações não salvas observadas; confira a versão da arquitetura antes de aplicar a prévia.");

                var linhas = new List<JObject>();
                foreach (Element elemento in Candidatos(arquitetura))
                {
                    try
                    {
                        if (!NaOpcao(elemento, opcao) || !NaFase(elemento, fase)) continue;
                        List<ParametroLido> parametros = Parametros(elemento).ToList();
                        MetadadosIfc ifc = LerIfc(elemento, parametros, (string)fonte["tipo"] == "IFC");
                        if (!(elemento is Room) && !ifc.EspacoCandidato) continue;
                        linhas.Add(Ambiente(doc, id, elemento, parametros, ifc, parametroUnidade, fase));
                    }
                    catch (Autodesk.Revit.Exceptions.OperationCanceledException) { throw; }
                    catch (System.OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        pendencias.Add(nomeFonte + ", elemento " + Id(elemento.Id) + ": leitura incompleta: " + ex.Message);
                    }
                }
                ConciliarRepresentacoes(linhas, pendencias, nomeFonte);
                foreach (JObject linha in linhas) ambientes.Add(linha);
                if (linhas.Count == 0)
                    pendencias.Add(nomeFonte + ": nenhum Room/IfcSpace identificável na fase/opção escolhida. Complete o estudo manualmente; ausência não prova população zero.");
            }
            if (fontes.Count > 1)
                pendencias.Add("Confirme que as fontes escolhidas são ocorrências reais distintas. RVT e IFC da mesma arquitetura não devem ser somados.");
            foreach (var grupo in ambientes.OfType<JObject>().Where(a => !string.IsNullOrEmpty((string)a["origem"]["ifcGuid"]))
                .GroupBy(a => (string)a["origem"]["ifcGuid"], StringComparer.Ordinal))
                if (grupo.Select(a => (string)a["origem"]["fonteId"]).Distinct().Count() > 1)
                    pendencias.Add("GUID IFC " + grupo.Key + " aparece em fontes distintas; confirme instâncias reais ou exclua representações equivalentes.");
            return new JObject { ["ambientes"] = ambientes, ["fontes"] = fontes, ["coletadoUtc"] = utc, ["pendencias"] = pendencias };
        }

        private static IEnumerable<RevitLinkInstance> VinculosDiretos(Document doc) =>
            new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>()
                .Where(l => !(doc.GetElement(l.GetTypeId()) is RevitLinkType tipo) || !tipo.IsNestedLink)
                .OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Id.IntegerValue);

        private static JObject Fonte(Document doc, RevitLinkInstance link = null)
        {
            var fases = new JArray();
            var opcoes = new JArray { new JObject { ["id"] = "-1", ["nome"] = "Modelo principal (sem alternativas)" } };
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
                foreach (Element elemento in Candidatos(doc))
                {
                    List<ParametroLido> parametros = Parametros(elemento).ToList();
                    MetadadosIfc dadosIfc = LerIfc(elemento, parametros);
                    ifc |= dadosIfc.Importado;
                    if (!(elemento is Room) && !dadosIfc.EspacoCandidato) continue;
                    foreach (ParametroLido parametro in parametros.Where(p => p.Parametro.HasValue
                        && (p.Parametro.StorageType == StorageType.String || p.Parametro.StorageType == StorageType.Integer)))
                        unidades.Add(parametro.Parametro.Definition.Name);
                }
            }
            var fonte = new JObject
            {
                ["id"] = link?.UniqueId ?? "host", ["nome"] = link == null ? "Projeto atual — " + doc.Title : link.Name + " [" + Id(link.Id) + "]",
                ["tipo"] = ifc ? "IFC" : "RVT",
                ["carregado"] = doc != null, ["fases"] = fases, ["opcoes"] = opcoes, ["parametrosUnidade"] = new JArray(unidades),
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
            sugestao["opcaoId"] = "-1";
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
            var status = elemento.GetPhaseStatus(new ElementId(int.Parse(fase, CultureInfo.InvariantCulture)));
            return status == ElementOnPhaseStatus.New || status == ElementOnPhaseStatus.Existing || status == ElementOnPhaseStatus.None;
        }

        private static JObject Ambiente(Document host, string fonteId, Element elemento, List<ParametroLido> parametros,
            MetadadosIfc ifc, string parametroUnidade, string fase)
        {
            var pendencias = new JArray(ifc.Pendencias);
            Room room = elemento as Room;
            string unidade = string.IsNullOrEmpty(parametroUnidade) ? null : TextoUnico(parametros.Where(p => p.Parametro.Definition.Name == parametroUnidade), "unidade/apartamento", pendencias);
            if (string.IsNullOrEmpty(unidade)) pendencias.Add("Unidade/apartamento não identificado; agrupe manualmente antes de contar unidades para resíduos.");
            JObject area;
            if (room != null)
            {
                Parameter p = room.get_Parameter(BuiltInParameter.ROOM_AREA);
                area = DescreverArea(p, "instancia", "ambiente_revit", pendencias);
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
            if (room == null && elemento.GetPhaseStatus(new ElementId(int.Parse(fase, CultureInfo.InvariantCulture))) == ElementOnPhaseStatus.None)
                pendencias.Add("Elemento sem associação de fase Revit verificável; confirme a fase da arquitetura manualmente.");
            return new JObject
            {
                ["id"] = host.ProjectInformation.UniqueId + "/" + fonteId + "/" + elemento.UniqueId,
                ["origem"] = new JObject { ["projetoId"] = host.ProjectInformation.UniqueId, ["fonteId"] = fonteId,
                    ["elementoId"] = Id(elemento.Id), ["elementoUniqueId"] = elemento.UniqueId, ["ifcGuid"] = ifc.Guid },
                ["lido"] = new JObject { ["nome"] = nome, ["numero"] = numero, ["nivel"] = nivel, ["faseId"] = fase,
                    ["opcaoId"] = elemento.DesignOption == null ? "-1" : Id(elemento.DesignOption.Id), ["unidade"] = unidade,
                    ["entidadeIfc"] = ifc.Entidade, ["area"] = area, ["parametros"] = new JArray(parametros.Select(SerializarParametro)) },
                ["adotado"] = new JObject { ["incluir"] = room != null || ifc.Valido, ["uso"] = JValue.CreateNull(), ["areaM2"] = JValue.CreateNull(),
                    ["dormitorios"] = JValue.CreateNull(), ["unidadeId"] = JValue.CreateNull(), ["revisado"] = false },
                ["pendencias"] = pendencias
            };
        }

        private static JObject LerArea(List<ParametroLido> parametros, JArray pendencias)
        {
            var candidatos = parametros.Where(p => NaturezaArea(p.Parametro.Definition.Name) != null && p.Parametro.HasValue).ToList();
            // Área bruta permanece visível, mas exige adoção explícita. Nunca estimar pela geometria.
            string natureza = candidatos.Any(p => NaturezaArea(p.Parametro.Definition.Name) == "liquida") ? "liquida"
                : candidatos.Any(p => NaturezaArea(p.Parametro.Definition.Name) == "nao_identificada") ? "nao_identificada" : "bruta";
            var areas = candidatos.Where(p => NaturezaArea(p.Parametro.Definition.Name) == natureza)
                .Select(p => DescreverArea(p.Parametro, p.Fonte, natureza, pendencias)).ToList();
            if (areas.Count == 0) { pendencias.Add("Área IFC ausente; informe área manual documentada."); return AreaVazia(); }
            JObject escolhida = areas[0];
            var validas = areas.Where(a => a["valorM2"].Type != JTokenType.Null).ToList();
            if (validas.Count != areas.Count || (validas.Count > 1 && validas.Max(a => (double)a["valorM2"]) - validas.Min(a => (double)a["valorM2"]) > 0.0001))
            {
                pendencias.Add("Propriedades de área IFC ausentes/sem unidade ou conflitantes entre instância/tipo; adote a área manualmente.");
                escolhida["valorM2"] = JValue.CreateNull();
            }
            if (natureza != "liquida") pendencias.Add(natureza == "bruta" ? "Só foi encontrada área bruta; sua adoção exige escolha explícita." : "Natureza líquida/bruta da área IFC não identificada; confirme antes de adotar.");
            escolhida["candidatos"] = new JArray(areas.Select(a => a.DeepClone()));
            return escolhida;
        }

        private static JObject DescreverArea(Parameter p, string fonte, string natureza, JArray pendencias)
        {
            JObject area = AreaVazia();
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
            else if (p.StorageType == StorageType.String && TentarAreaTexto(p.AsString(), out m2, out string unidade, out string conversao))
            {
                area["unidadeOriginal"] = unidade;
                area["conversao"] = conversao;
            }
            else { pendencias.Add("Área '" + p.Definition.Name + "' sem grandeza de área tipada ou unidade textual inequívoca; informe manualmente."); return area; }
            if (double.IsNaN(m2) || double.IsInfinity(m2) || m2 <= 0)
                pendencias.Add("Área não positiva/inválida em '" + p.Definition.Name + "'; Room não delimitado ou dado incompleto.");
            else area["valorM2"] = m2;
            return area;
        }

        private static JObject AreaVazia() => new JObject { ["propriedade"] = JValue.CreateNull(), ["valorOriginal"] = JValue.CreateNull(),
            ["unidadeOriginal"] = JValue.CreateNull(), ["valorM2"] = JValue.CreateNull(), ["conversao"] = JValue.CreateNull(), ["natureza"] = "ausente" };

        private static bool TentarAreaTexto(string texto, out double m2, out string unidade, out string conversao)
        {
            m2 = 0; unidade = null; conversao = null;
            Match match = AreaTexto.Match(texto ?? "");
            if (!match.Success || !double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out double valor)) return false;
            unidade = match.Groups[2].Value;
            string chave = unidade.ToLowerInvariant().Replace(" ", "");
            double fator = chave.StartsWith("mm", StringComparison.Ordinal) ? 0.000001 : chave.StartsWith("cm", StringComparison.Ordinal) ? 0.0001
                : chave.StartsWith("ft", StringComparison.Ordinal) || chave.StartsWith("sq", StringComparison.Ordinal) ? 0.09290304 : 1;
            m2 = valor * fator;
            conversao = "Unidade explícita no texto: " + unidade + "; fator para m² = " + fator.ToString("R", CultureInfo.InvariantCulture);
            return true;
        }

        private static string NaturezaArea(string nome)
        {
            string chave = Chave(nome).Split('.').Last();
            if (new[] { "netfloorarea", "netarea", "arealiquida", "areautil" }.Contains(chave)) return "liquida";
            if (new[] { "grossfloorarea", "grossarea", "areabruta" }.Contains(chave)) return "bruta";
            return new[] { "area", "floorarea", "areaofspace" }.Contains(chave) ? "nao_identificada" : null;
        }

        private static MetadadosIfc LerIfc(Element elemento, List<ParametroLido> parametros, bool fonteIfc = false)
        {
            var classes = parametros.Where(p => CamposClasse.Contains(Chave(p.Parametro.Definition.Name).Split('.').Last())
                    || p.Parametro.Id.IntegerValue == (int)BuiltInParameter.IFC_EXPORT_ELEMENT_AS
                    || p.Parametro.Id.IntegerValue == (int)BuiltInParameter.IFC_EXPORT_ELEMENT_TYPE_AS)
                .SelectMany(p => ClasseIfc.Matches(Texto(p.Parametro) ?? "").Cast<Match>().Select(m => m.Value))
                .Select(c => c.Equals("IfcSpaceType", StringComparison.OrdinalIgnoreCase) ? "IfcSpace" : c).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            bool espaco = classes.Any(c => c.Equals("IfcSpace", StringComparison.OrdinalIgnoreCase));
            var guids = parametros.Where(p => p.Fonte == "instancia" && (CamposGuid.Contains(Chave(p.Parametro.Definition.Name).Split('.').Last())
                    || p.Parametro.Id.IntegerValue == (int)BuiltInParameter.IFC_GUID))
                .Select(p => Texto(p.Parametro)?.Trim()).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).ToList();
            bool aplicacaoIfc = elemento is DirectShape ds && ((ds.ApplicationId ?? "").IndexOf("IFC", StringComparison.OrdinalIgnoreCase) >= 0
                || (Guid.TryParse(ds.ApplicationId, out Guid appGuid) && appGuid == new Guid("88743F28-A2E1-4935-949D-4DB7A724A150")));
            if (guids.Count == 0 && aplicacaoIfc) guids.Add(((DirectShape)elemento).ApplicationDataId ?? "");
            var dados = new MetadadosIfc { EspacoCandidato = espaco, Importado = aplicacaoIfc || PorNome(parametros, "ifcentity", "ifctype").Any(p => ClasseIfc.IsMatch(Texto(p.Parametro) ?? "")),
                Entidade = classes.Count == 0 ? null : string.Join("; ", classes), Guid = guids.Count == 1 && GuidValido(guids[0]) ? guids[0] : null };
            if (espaco && classes.Count != 1) dados.Pendencias.Add("Classificação IFC conflitante entre instância e tipo; objeto excluído até revisão.");
            if (guids.Count > 1) dados.Pendencias.Add("GUID IFC conflitante entre propriedades da instância; identidade exige revisão manual.");
            else if (guids.Count == 1 && dados.Guid == null) dados.Pendencias.Add("GUID IFC da instância inválido; identidade exige revisão manual.");
            else if (espaco && dados.Guid == null) dados.Pendencias.Add("IfcSpace sem GUID IFC válido e único na instância; objeto excluído até revisão.");
            if (espaco && !dados.Importado && !fonteIfc) dados.Pendencias.Add("Configuração de exportação IFC não comprova objeto importado; confirme a origem manualmente.");
            dados.Valido = espaco && classes.Count == 1 && dados.Guid != null && (dados.Importado || fonteIfc);
            return dados;
        }

        private static void ConciliarRepresentacoes(List<JObject> linhas, JArray pendencias, string fonte)
        {
            foreach (var grupo in linhas.Where(a => !string.IsNullOrEmpty((string)a["origem"]["ifcGuid"]))
                .GroupBy(a => (string)a["origem"]["ifcGuid"], StringComparer.Ordinal).Where(g => g.Count() > 1).ToList())
            {
                var itens = grupo.ToList();
                JObject room = itens.FirstOrDefault(a => (string)a["lido"]["area"]["natureza"] == "ambiente_revit");
                // GUID repetido só permite conciliar um par completo e concordante. Ausência não prova equivalência.
                bool iguais = room != null && itens.Count == 2 && itens.Count(a => (string)a["lido"]["area"]["natureza"] == "ambiente_revit") == 1
                    && itens.All(a => new[] { "nome", "numero", "nivel", "unidade", "faseId", "opcaoId" }.All(c =>
                            !string.IsNullOrWhiteSpace((string)a["lido"][c]) && JToken.DeepEquals(a["lido"][c], room["lido"][c]))
                        && new[] { "projetoId", "fonteId" }.All(c => !string.IsNullOrWhiteSpace((string)a["origem"][c])
                            && JToken.DeepEquals(a["origem"][c], room["origem"][c]))
                        && (bool)a["adotado"]["incluir"] && ((JArray)a["pendencias"]).Count == 0
                        && (a == room || (string)a["lido"]["area"]["natureza"] == "liquida")
                        && a["lido"]["area"]["valorM2"].Type != JTokenType.Null && room["lido"]["area"]["valorM2"].Type != JTokenType.Null
                        && Math.Abs((double)a["lido"]["area"]["valorM2"] - (double)room["lido"]["area"]["valorM2"]) <= 0.0001);
                if (iguais)
                {
                    room["origem"]["representacoesEquivalentes"] = new JArray(itens.Where(a => a != room).Select(a => a["origem"].DeepClone()));
                    room["lido"]["representacoesEquivalentes"] = new JArray(itens.Where(a => a != room).Select(a => a["lido"].DeepClone()));
                    foreach (JObject item in itens.Where(a => a != room)) linhas.Remove(item);
                    pendencias.Add(fonte + ": Room e representação IFC com GUID, origem, nome, número, nível, unidade, fase, opção e área concordantes foram conciliados; confira a equivalência.");
                }
                else
                {
                    foreach (JObject item in itens)
                    {
                        ((JArray)item["pendencias"]).Add("GUID IFC repetido/conflitante nesta instância; resolva a identidade antes de consolidar.");
                        item["adotado"]["incluir"] = false;
                    }
                    pendencias.Add(fonte + ": GUID IFC repetido/conflitante " + grupo.Key + "; ocorrências excluídas até revisão.");
                }
            }
        }

        private static IEnumerable<ParametroLido> Parametros(Element elemento)
        {
            foreach (Parameter p in elemento.Parameters) if (p.Definition != null) yield return new ParametroLido { Parametro = p, Fonte = "instancia" };
            Element tipo = elemento.Document.GetElement(elemento.GetTypeId());
            if (tipo != null) foreach (Parameter p in tipo.Parameters) if (p.Definition != null) yield return new ParametroLido { Parametro = p, Fonte = "tipo" };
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
                    return double.IsNaN(valor) || double.IsInfinity(valor) ? JValue.CreateNull() : new JValue(valor);
                default: return JValue.CreateNull();
            }
        }

        private static IEnumerable<ParametroLido> PorNome(IEnumerable<ParametroLido> parametros, params string[] nomes) =>
            parametros.Where(p => nomes.Contains(Chave(p.Parametro.Definition.Name).Split('.').Last()));

        private static string TextoUnico(IEnumerable<ParametroLido> parametros, string campo, JArray pendencias)
        {
            var valores = parametros.Select(p => Texto(p.Parametro)?.Trim()).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).ToList();
            if (valores.Count > 1) { pendencias.Add("Valores conflitantes de " + campo + " entre propriedades/instância/tipo; escolha manualmente."); return null; }
            return valores.FirstOrDefault();
        }

        private static string Texto(Parameter p) => !p.HasValue ? null : p.StorageType == StorageType.String ? p.AsString()
            : p.StorageType == StorageType.Integer ? p.AsInteger().ToString(CultureInfo.InvariantCulture) : null;
        private static bool GuidValido(string valor) => GuidIfc.IsMatch(valor ?? "") || Guid.TryParse(valor, out _);
        private static string Id(ElementId id) => id.IntegerValue.ToString(CultureInfo.InvariantCulture);
        private static string Chave(string texto)
        {
            string semAcentos = (texto ?? "").Normalize(NormalizationForm.FormD);
            return new string(semAcentos.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark
                && (char.IsLetterOrDigit(c) || c == '.')).Select(char.ToLowerInvariant).ToArray());
        }
        private sealed class ParametroLido { public Parameter Parametro; public string Fonte; }
        private sealed class MetadadosIfc
        {
            public bool EspacoCandidato, Importado, Valido;
            public string Entidade, Guid;
            public readonly List<string> Pendencias = new List<string>();
        }
    }
}
