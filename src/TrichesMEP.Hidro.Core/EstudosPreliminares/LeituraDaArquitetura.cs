using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace TrichesMEP.Hidro.Core.EstudosPreliminares
{
    /// <summary>
    /// Regras da leitura de arquitetura dos Estudos Preliminares que não dependem do Revit: o nome de uma propriedade, a
    /// área escrita em texto e a sua natureza, a identidade IFC de um objeto e quando um Room e a sua representação IFC são
    /// o mesmo ambiente. O coletor do add-in (Revit/ColetorEstudosPreliminares.cs) lê o modelo e decide com estas regras.
    /// </summary>
    public static class LeituraDaArquitetura
    {
        // Valores gravados na prévia e no estudo. A página lê o tipo da origem e a natureza da área com os mesmos textos
        // (origens.mjs e arquitetura.mjs); tests/ui/estudos-documento.test.mjs confere que os dois lados coincidem.

        /// <summary>Id da origem que é o próprio projeto aberto; as outras origens têm o UniqueId da instância do vínculo.</summary>
        public const string ProjetoAtual = "host";
        /// <summary>Id da "opção" dos elementos que não pertencem a nenhuma opção de projeto.</summary>
        public const string ModeloPrincipal = "-1";
        public const string OrigemIfc = "IFC", OrigemRvt = "RVT";
        /// <summary>Onde um parâmetro foi lido: no próprio elemento ou no seu tipo.</summary>
        public const string DaInstancia = "instancia", DoTipo = "tipo";
        public const string AreaDoAmbienteRevit = "ambiente_revit", AreaLiquida = "liquida", AreaBruta = "bruta",
            AreaSemNatureza = "nao_identificada", AreaAusente = "ausente";
        /// <summary>Diferença, em m², até a qual duas leituras da área do mesmo ambiente concordam.</summary>
        public const double ToleranciaDeAreaM2 = 0.0001;
        public const string EspacoIfc = "IfcSpace";
        // IfcSpaceType é o tipo IFC de IfcSpace: um tipo exportado como IfcSpaceType classifica o mesmo espaço.
        private const string TipoDeEspacoIfc = "IfcSpaceType";

        private static readonly Regex ClasseIfc = new Regex(@"\bIfc[A-Za-z0-9]+\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // GlobalId do IFC: 128 bits em 22 caracteres da base 64 do IFC; o primeiro guarda só 2 bits, por isso vai de 0 a 3.
        private static readonly Regex GuidIfc = new Regex("^[0-3][0-9A-Za-z_$]{21}$", RegexOptions.CultureInvariant);
        private static readonly Regex AreaTexto = new Regex(@"^\s*([+]?[0-9][0-9.,]*)\s*(m²|m2|m\^2|cm²|cm2|cm\^2|mm²|mm2|mm\^2|ft²|ft2|ft\^2|sq\s*ft)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex MilharComVirgulaDecimal = new Regex(@"^[+]?[1-9][0-9]{0,2}(?:\.[0-9]{3})+,[0-9]+$", RegexOptions.CultureInvariant);
        private static readonly Regex MilharComPontoDecimal = new Regex(@"^[+]?[1-9][0-9]{0,2}(?:,[0-9]{3})+\.[0-9]+$", RegexOptions.CultureInvariant);
        private static readonly Regex MultiplosMilhares = new Regex(@"^[+]?[1-9][0-9]{0,2}(?:(?:\.[0-9]{3}){2,}|(?:,[0-9]{3}){2,})$", RegexOptions.CultureInvariant);
        private static readonly Regex DecimalSimples = new Regex(@"^[+]?[0-9]+(?:[.,][0-9]+)?$", RegexOptions.CultureInvariant);
        private static readonly Regex MilharOuTresDecimaisAmbiguo = new Regex(@"^[+]?[1-9][0-9]{0,2}[.,][0-9]{3}$", RegexOptions.CultureInvariant);

        private static readonly string[] NomesDeAreaLiquida = { "netfloorarea", "netarea", "arealiquida", "areautil" };
        private static readonly string[] NomesDeAreaBruta = { "grossfloorarea", "grossarea", "areabruta" };
        private static readonly string[] NomesDeAreaSemNatureza = { "area", "floorarea", "areaofspace" };
        // O que precisa coincidir, e estar preenchido, para um Room e uma representação IFC serem o mesmo ambiente.
        private static readonly string[] LeiturasConciliadas = { "nome", "numero", "nivel", "unidade", "faseId", "opcaoId" };
        private static readonly string[] OrigensConciliadas = { "projetoId", "fonteId" };

        /// <summary>Nome de propriedade comparável: sem acentos, em minúsculas, só com letras, dígitos e pontos.</summary>
        public static string Chave(string texto)
        {
            string semAcentos = (texto ?? "").Normalize(NormalizationForm.FormD);
            return new string(semAcentos.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark
                && (char.IsLetterOrDigit(c) || c == '.')).Select(char.ToLowerInvariant).ToArray());
        }

        /// <summary>A última parte do nome comparável: "Pset_SpaceCommon.NetFloorArea" vira "netfloorarea".</summary>
        public static string UltimoNome(string nome) => Chave(nome).Split('.').Last();

        /// <summary>A natureza da área que a propriedade guarda, pelo nome dela, ou null se ela não for uma área.</summary>
        public static string NaturezaDaArea(string nomeDaPropriedade)
        {
            string chave = UltimoNome(nomeDaPropriedade);
            if (NomesDeAreaLiquida.Contains(chave)) return AreaLiquida;
            if (NomesDeAreaBruta.Contains(chave)) return AreaBruta;
            return NomesDeAreaSemNatureza.Contains(chave) ? AreaSemNatureza : null;
        }

        /// <summary>
        /// A natureza adotada entre as das propriedades de área de um objeto: a líquida, se houver; senão a de natureza não
        /// declarada; a bruta só por último.
        /// </summary>
        public static string NaturezaAdotada(IEnumerable<string> naturezas)
        {
            var lista = naturezas.ToList();
            return lista.Contains(AreaLiquida) ? AreaLiquida : lista.Contains(AreaSemNatureza) ? AreaSemNatureza : AreaBruta;
        }

        /// <summary>Área escrita em texto com a unidade explícita ("12,5 m²", "1500 cm2", "100 sq ft"), convertida para m².</summary>
        public static bool TentarAreaTexto(string texto, out double m2, out string unidade, out string conversao)
        {
            m2 = 0; unidade = null; conversao = null;
            Match match = AreaTexto.Match(texto ?? "");
            if (!match.Success || !TentarNumeroArea(match.Groups[1].Value, out double valor)) return false;
            unidade = match.Groups[2].Value;
            string chave = unidade.ToLowerInvariant().Replace(" ", "");
            double fator = chave.StartsWith("mm", StringComparison.Ordinal) ? 0.000001 : chave.StartsWith("cm", StringComparison.Ordinal) ? 0.0001
                : chave.StartsWith("ft", StringComparison.Ordinal) || chave.StartsWith("sq", StringComparison.Ordinal) ? 0.09290304 : 1;
            m2 = valor * fator;
            conversao = "Unidade explícita no texto: " + unidade + "; fator para m² = " + fator.ToString("R", CultureInfo.InvariantCulture);
            return true;
        }

        private static bool TentarNumeroArea(string numero, out double valor)
        {
            valor = 0;
            string normalizado;
            if (MilharComVirgulaDecimal.IsMatch(numero))
                normalizado = numero.Replace(".", "").Replace(',', '.');
            else if (MilharComPontoDecimal.IsMatch(numero))
                normalizado = numero.Replace(",", "");
            else if (MultiplosMilhares.IsMatch(numero))
                normalizado = numero.Replace(".", "").Replace(",", "");
            else if (DecimalSimples.IsMatch(numero) && !MilharOuTresDecimaisAmbiguo.IsMatch(numero))
                normalizado = numero.Replace(',', '.');
            else
                return false;
            return double.TryParse(normalizado, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out valor);
        }

        /// <summary>A descrição de uma área que não foi lida.</summary>
        public static JObject AreaVazia() => new JObject { ["propriedade"] = JValue.CreateNull(), ["valorOriginal"] = JValue.CreateNull(),
            ["unidadeOriginal"] = JValue.CreateNull(), ["valorM2"] = JValue.CreateNull(), ["conversao"] = JValue.CreateNull(), ["natureza"] = AreaAusente };

        /// <summary>
        /// A área de um objeto IFC entre as descrições das suas propriedades de área da natureza adotada. Se alguma não tem
        /// valor, ou se divergem além da tolerância, nenhuma é adotada: nunca se estima pela geometria. A área bruta fica
        /// visível, mas sua adoção exige escolha explícita. Todas as descrições lidas vão em "candidatos", cada uma com o
        /// seu valor.
        /// </summary>
        public static JObject EscolherArea(IReadOnlyList<JObject> areas, string natureza, JArray pendencias)
        {
            if (areas.Count == 0) { pendencias.Add("Área IFC ausente; informe área manual documentada."); return AreaVazia(); }
            var candidatos = new JArray(areas.Select(a => a.DeepClone()));
            var escolhida = (JObject)areas[0].DeepClone();
            var valores = areas.Where(a => a["valorM2"].Type != JTokenType.Null).Select(a => (double)a["valorM2"]).ToList();
            if (valores.Count != areas.Count || valores.Max() - valores.Min() > ToleranciaDeAreaM2)
            {
                pendencias.Add("Propriedades de área IFC ausentes/sem unidade ou conflitantes entre instância/tipo; adote a área manualmente.");
                escolhida["valorM2"] = JValue.CreateNull();
            }
            if (natureza != AreaLiquida) pendencias.Add(natureza == AreaBruta ? "Só foi encontrada área bruta; sua adoção exige escolha explícita." : "Natureza líquida/bruta da área IFC não identificada; confirme antes de adotar.");
            escolhida["candidatos"] = candidatos;
            return escolhida;
        }

        /// <summary>As classes IFC citadas no texto de uma propriedade de classificação; IfcSpaceType conta como IfcSpace.</summary>
        public static IEnumerable<string> ClassesIfc(string texto) => ClasseIfc.Matches(texto ?? "").Cast<Match>()
            .Select(m => m.Value.Equals(TipoDeEspacoIfc, StringComparison.OrdinalIgnoreCase) ? EspacoIfc : m.Value);

        /// <summary>Se o texto cita alguma classe IFC.</summary>
        public static bool CitaClasseIfc(string texto) => ClasseIfc.IsMatch(texto ?? "");

        /// <summary>GlobalId do IFC (22 caracteres) ou GUID comum.</summary>
        public static bool GuidValido(string valor) => GuidIfc.IsMatch(valor ?? "") || Guid.TryParse(valor, out _);

        /// <summary>O que a leitura conclui sobre a identidade IFC de um objeto.</summary>
        public sealed class IdentidadeIfc
        {
            /// <summary>Classificado como IfcSpace: pode ser um ambiente, se a identidade for válida.</summary>
            public bool EspacoCandidato;
            /// <summary>Há indício de que o objeto veio de uma importação IFC.</summary>
            public bool Importado;
            /// <summary>Espaço com uma só classe, GUID válido e único e importação comprovada.</summary>
            public bool Valido;
            public string Entidade, Guid;
            public readonly List<string> Pendencias = new List<string>();
        }

        /// <summary>
        /// A identidade IFC de um objeto pelas classes citadas nas suas propriedades de classificação, pelos GUIDs IFC
        /// distintos lidos na instância e por indícios de importação. Um espaço só vale com uma classe só, um GUID válido e
        /// único e a importação comprovada pelo próprio objeto ou porque a origem inteira é IFC.
        /// </summary>
        public static IdentidadeIfc Identificar(IReadOnlyCollection<string> classes, IReadOnlyList<string> guids, bool importado, bool origemIfc = false)
        {
            bool espaco = classes.Any(c => c.Equals(EspacoIfc, StringComparison.OrdinalIgnoreCase));
            var dados = new IdentidadeIfc
            {
                EspacoCandidato = espaco, Importado = importado,
                Entidade = classes.Count == 0 ? null : string.Join("; ", classes),
                Guid = guids.Count == 1 && GuidValido(guids[0]) ? guids[0] : null
            };
            if (espaco && classes.Count != 1) dados.Pendencias.Add("Classificação IFC conflitante entre instância e tipo; objeto excluído até revisão.");
            if (guids.Count > 1) dados.Pendencias.Add("GUID IFC conflitante entre propriedades da instância; identidade exige revisão manual.");
            else if (guids.Count == 1 && dados.Guid == null) dados.Pendencias.Add("GUID IFC da instância inválido; identidade exige revisão manual.");
            else if (espaco && dados.Guid == null) dados.Pendencias.Add("IfcSpace sem GUID IFC válido e único na instância; objeto excluído até revisão.");
            if (espaco && !importado && !origemIfc) dados.Pendencias.Add("Configuração de exportação IFC não comprova objeto importado; confirme a origem manualmente.");
            dados.Valido = espaco && classes.Count == 1 && dados.Guid != null && (importado || origemIfc);
            return dados;
        }

        /// <summary>
        /// Entre as linhas lidas de uma origem, as que repetem um GUID IFC. Um Room e uma só representação IFC concordantes
        /// em tudo (origem, nome, número, nível, unidade, fase, opção e área líquida) viram uma linha, que guarda a outra em
        /// "representacoesEquivalentes". Qualquer outra repetição exclui todas as ocorrências até revisão: ausência de dado
        /// não prova equivalência.
        /// </summary>
        public static void ConciliarRepresentacoes(List<JObject> linhas, JArray pendencias, string origem)
        {
            foreach (var grupo in linhas.Where(a => !string.IsNullOrEmpty((string)a["origem"]["ifcGuid"]))
                .GroupBy(a => (string)a["origem"]["ifcGuid"], StringComparer.Ordinal).Where(g => g.Count() > 1).ToList())
            {
                var itens = grupo.ToList();
                JObject room = itens.FirstOrDefault(a => (string)a["lido"]["area"]["natureza"] == AreaDoAmbienteRevit);
                bool iguais = room != null && itens.Count == 2 && itens.Count(a => (string)a["lido"]["area"]["natureza"] == AreaDoAmbienteRevit) == 1
                    && itens.All(a => LeiturasConciliadas.All(c => !string.IsNullOrWhiteSpace((string)a["lido"][c]) && JToken.DeepEquals(a["lido"][c], room["lido"][c]))
                        && OrigensConciliadas.All(c => !string.IsNullOrWhiteSpace((string)a["origem"][c]) && JToken.DeepEquals(a["origem"][c], room["origem"][c]))
                        && (bool)a["adotado"]["incluir"] && ((JArray)a["pendencias"]).Count == 0
                        && (a == room || (string)a["lido"]["area"]["natureza"] == AreaLiquida)
                        && a["lido"]["area"]["valorM2"].Type != JTokenType.Null && room["lido"]["area"]["valorM2"].Type != JTokenType.Null
                        && Math.Abs((double)a["lido"]["area"]["valorM2"] - (double)room["lido"]["area"]["valorM2"]) <= ToleranciaDeAreaM2);
                if (iguais)
                {
                    room["origem"]["representacoesEquivalentes"] = new JArray(itens.Where(a => a != room).Select(a => a["origem"].DeepClone()));
                    room["lido"]["representacoesEquivalentes"] = new JArray(itens.Where(a => a != room).Select(a => a["lido"].DeepClone()));
                    foreach (JObject item in itens.Where(a => a != room)) linhas.Remove(item);
                    pendencias.Add(origem + ": Room e representação IFC com GUID, origem, nome, número, nível, unidade, fase, opção e área concordantes foram conciliados; confira a equivalência.");
                }
                else
                {
                    foreach (JObject item in itens)
                    {
                        ((JArray)item["pendencias"]).Add("GUID IFC repetido/conflitante nesta instância; resolva a identidade antes de consolidar.");
                        item["adotado"]["incluir"] = false;
                    }
                    pendencias.Add(origem + ": GUID IFC repetido/conflitante " + grupo.Key + "; ocorrências excluídas até revisão.");
                }
            }
        }

        /// <summary>Avisos de uma leitura de várias origens juntas: que sejam ocorrências distintas e onde um GUID IFC se repete entre elas.</summary>
        public static IEnumerable<string> AvisosEntreOrigens(JArray ambientes, int origens)
        {
            if (origens > 1)
                yield return "Confirme que as fontes escolhidas são ocorrências reais distintas. RVT e IFC da mesma arquitetura não devem ser somados.";
            foreach (var grupo in ambientes.OfType<JObject>().Where(a => !string.IsNullOrEmpty((string)a["origem"]["ifcGuid"]))
                .GroupBy(a => (string)a["origem"]["ifcGuid"], StringComparer.Ordinal))
                if (grupo.Select(a => (string)a["origem"]["fonteId"]).Distinct().Count() > 1)
                    yield return "GUID IFC " + grupo.Key + " aparece em fontes distintas; confirme instâncias reais ou exclua representações equivalentes.";
        }
    }
}
