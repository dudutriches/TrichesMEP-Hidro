using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    public static class ColetorPecasSanitarias
    {
        internal static bool AceitaCategoria(Element e)
        {
            int? categoria = e?.Category?.Id.IntegerValue;
            return e is FamilyInstance && (categoria == (int)BuiltInCategory.OST_PlumbingFixtures ||
                categoria == (int)BuiltInCategory.OST_PipeAccessory || categoria == (int)BuiltInCategory.OST_PipeFitting);
        }

        public static IReadOnlyList<PecaSanitaria> Ler(Document doc, IEnumerable<ElementId> selecionados)
            => LerComUso(doc, selecionados, null);

        internal static IReadOnlyList<PecaSanitaria> LerComUso(Document doc, IEnumerable<ElementId> selecionados,
            Func<string, TipoPecaSanitaria[], TipoPecaSanitaria> confirmar)
        {
            var ids = selecionados.Distinct().OrderBy(id => id.IntegerValue).ToList();
            if (ids.Count < 2) throw new ArgumentException("Selecione pelo menos duas peças distintas.");
            var pecas = new List<PecaSanitaria>();
            var problemas = new List<string>();
            foreach (ElementId id in ids)
            {
                var instancia = doc.GetElement(id) as FamilyInstance;
                string nome = instancia?.Symbol == null ? "" : instancia.Symbol.FamilyName + " / " + instancia.Symbol.Name;
                try
                {
                    if (!AceitaCategoria(instancia)) throw new ArgumentException("Selecione uma peça hidrossanitária ou caixa.");
                    pecas.Add(LerInstancia(instancia, nome, confirmar));
                }
                catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException ||
                    ex is Autodesk.Revit.Exceptions.InvalidOperationException)
                {
                    problemas.Add("ID " + id.IntegerValue + " " + nome + " — " + ex.Message);
                }
            }
            if (problemas.Count > 0)
                throw new ArgumentException(string.Join(Environment.NewLine, problemas));
            return pecas;
        }

        private static string TextoComparavel(string nome)
        {
            string texto = Regex.Replace((nome ?? "").Normalize(NormalizationForm.FormD).ToLowerInvariant(), @"\p{Mn}", "");
            return Regex.Replace(texto, @"[^a-z0-9]+", " ");
        }

        private static bool Componente(string texto) => Regex.IsMatch(texto,
            @"\b(adaptador|prolongador|joelho|valvula|torneira|registro|engate|anel de vedacao|tubo|luva|juncao|conexao|te|porta grelha)\b");

        internal static TipoPecaSanitaria Classificar(string nome)
        {
            string texto = TextoComparavel(nome);
            if (Regex.IsMatch(texto, @"\b(pluv|pluvial)\b") ||
                Componente(Regex.Replace(texto, @"\b(com|c) valvula de descarga\b", " ")))
                return TipoPecaSanitaria.Desconhecido;
            var tipos = new List<TipoPecaSanitaria>();
            if (Regex.IsMatch(texto, @"\b(bacias? sanitarias?|vasos? sanitarios?|vsca|vcsa|water closet|toilet)\b")) tipos.Add(TipoPecaSanitaria.Bacia);
            if (Regex.IsMatch(texto, @"\b(lavatorios?|lv|washbasin|wash basin|bathroom sink|pia (de |do )?banheiro)\b")) tipos.Add(TipoPecaSanitaria.Lavatorio);
            if (Regex.IsMatch(texto, @"\b((pia|cuba) (de |da )?(cozinha|copa|sacada|churrasqueira|gourmet|industrial)|kitchen sink)\b")) tipos.Add(TipoPecaSanitaria.PiaCozinha);
            if (Regex.IsMatch(texto, @"\bralo( linear)? seco\b")) tipos.Add(TipoPecaSanitaria.RaloSeco);
            if (Regex.IsMatch(texto, @"\bralo( linear)? sifonado\b")) tipos.Add(TipoPecaSanitaria.RaloSifonado);
            if (Regex.IsMatch(texto, @"\b(caixa sifonada|csf|cs)\b")) tipos.Add(TipoPecaSanitaria.CaixaSifonada);
            if (Regex.IsMatch(texto, @"\b(chuveiro|shower|ch)\b") && !texto.Contains("ralo")) tipos.Add(TipoPecaSanitaria.Chuveiro);
            if (Regex.IsMatch(texto, @"\b(tanque (de )?(lavar|lavanderia|roupa|servico)|laundry tub|tlr)\b") ||
                texto.Trim() == "tanque") tipos.Add(TipoPecaSanitaria.Tanque);
            if (Regex.IsMatch(texto, @"\b(maquina (de )?lavar loucas?|lava loucas?|mll|dishwasher)\b")) tipos.Add(TipoPecaSanitaria.MaquinaLavarLouca);
            if (Regex.IsMatch(texto, @"\b(maquina (de )?lavar roupas?|lava roupas?|mlr|washing machine)\b")) tipos.Add(TipoPecaSanitaria.MaquinaLavarRoupa);
            if (Regex.IsMatch(texto, @"\bmictorio com valvula de descarga\b")) tipos.Add(TipoPecaSanitaria.MictorioValvula);
            if (Regex.IsMatch(texto, @"\bmictorio com caixa de descarga\b")) tipos.Add(TipoPecaSanitaria.MictorioCaixa);
            if (Regex.IsMatch(texto, @"\bmictorio (com )?descarga automatica\b")) tipos.Add(TipoPecaSanitaria.MictorioAutomatico);
            return tipos.Count == 1 ? tipos[0] : TipoPecaSanitaria.Desconhecido;
        }

        internal static TipoPecaSanitaria[] OpcoesUso(string nome, bool categoriaLouca)
        {
            string texto = TextoComparavel(nome);
            if (Componente(texto) || Regex.IsMatch(texto, @"\b(pluvial|pluv|impermeabilizacao|lavatorio|cozinha|sifonado|seco|caixa|tampa|acabamento|grelha para)\b"))
                return Array.Empty<TipoPecaSanitaria>();
            if (categoriaLouca && Regex.IsMatch(texto, @"\b(pia|cuba|sink)\b"))
                return new[] { TipoPecaSanitaria.Lavatorio, TipoPecaSanitaria.PiaCozinha };
            if (categoriaLouca && Regex.IsMatch(texto, @"\b(mictorio|urinal)\b"))
                return new[] { TipoPecaSanitaria.MictorioValvula, TipoPecaSanitaria.MictorioCaixa, TipoPecaSanitaria.MictorioAutomatico };
            if (Regex.IsMatch(texto, @"\bralo\b"))
                return new[] { TipoPecaSanitaria.RaloSeco, TipoPecaSanitaria.RaloSifonado };
            return Array.Empty<TipoPecaSanitaria>();
        }

        private static PecaSanitaria LerInstancia(FamilyInstance instancia, string nome,
            Func<string, TipoPecaSanitaria[], TipoPecaSanitaria> confirmar)
        {
            var manager = instancia.MEPModel?.ConnectorManager;
            if (manager == null) throw new ArgumentException("A família não possui conectores de tubulação.");
            var portas = manager.Connectors.Cast<Connector>()
                .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End &&
                    Sanitaria(c)).ToList();
            var saidas = portas.Where(c => c.AssignedFlowDirection == FlowDirectionType.Out).ToList();
            if (saidas.Count != 1)
                throw new ArgumentException("É necessária uma única saída de esgoto com sentido de fluxo definido na família.");
            Connector saida = saidas[0];
            if (saida.IsConnected) throw new ArgumentException("A saída de esgoto já está conectada.");
            double dn = LerDn(saida);
            TipoPecaSanitaria tipo = Classificar(nome);
            if (tipo == TipoPecaSanitaria.Desconhecido)
            {
                bool louca = instancia.Category.Id.IntegerValue == (int)BuiltInCategory.OST_PlumbingFixtures;
                var opcoes = OpcoesUso(nome, louca);
                if (confirmar == null || opcoes.Length == 0 || instancia.Category.Id.IntegerValue == (int)BuiltInCategory.OST_PipeFitting)
                    throw new ArgumentException("Uso sanitário da família/tipo ausente, ambíguo ou sem regra de cálculo.");
                tipo = confirmar("ID " + instancia.Id.IntegerValue + " — " + nome, opcoes);
                if (!opcoes.Contains(tipo)) throw new OperationCanceledException();
            }
            double? uhc = LerUhc(instancia);
            var peca = new PecaSanitaria(instancia.Id.IntegerValue, tipo, saida.Origin.EmMm(), dn)
            {
                DirecaoSaida = saida.CoordinateSystem.BasisZ.SemUnidade(),
                UhcInformada = tipo == TipoPecaSanitaria.PiaCozinha ? CargaPia(nome, uhc) : uhc,
                UnidadeAutonoma = LerUnidade(instancia)
            };
            if (tipo == TipoPecaSanitaria.CaixaSifonada)
            {
                if (portas.Any(c => c.AssignedFlowDirection == FlowDirectionType.In && c.IsConnected))
                    throw new ArgumentException("A caixa já recebe esgoto em uma entrada. A contribuição existente precisa ser apurada antes de acrescentar descargas.");
                peca.DiametroCorpoMm = LerComprimentoCaixa(instancia, "diâmetro do corpo", "diâmetro nominal do corpo",
                    "diâmetro do corpo da caixa", "diâmetro interno da caixa", "dn do corpo da caixa sifonada");
                peca.FechoHidricoMm = LerComprimentoCaixa(instancia, "fecho hídrico", "altura do fecho hídrico",
                    "profundidade do fecho hídrico", "altura do selo hídrico");
                peca.Entradas = portas.Where(c => c.AssignedFlowDirection == FlowDirectionType.In)
                    .OrderBy(c => c.Id)
                    .Select(c => new EntradaCaixaSanitaria(c.Origin.EmMm(), LerDn(c)) { Direcao = c.CoordinateSystem.BasisZ.SemUnidade() })
                    .ToArray();
            }
            return peca;
        }

        internal static double CargaPia(string nome, double? informada)
        {
            string uso = TextoComparavel(nome);
            bool panelas = Regex.IsMatch(uso, @"\b(lavagem|lavar) (de )?panelas?\b");
            if (!panelas && Regex.IsMatch(uso, @"\bindustrial\b") && !Regex.IsMatch(uso, @"\b(preparacao|preparo)\b"))
                throw new ArgumentException("Identifique no tipo da pia industrial o uso de preparação ou de lavagem de panelas.");
            // NBR 8160, tabela 3: a família pode declarar carga maior para o aparelho.
            return Math.Max(panelas ? 4 : 3, informada ?? 0);
        }

        private static string LerUnidade(FamilyInstance instancia)
        {
            var valores = ParametrosNomeados(instancia, "unidade autônoma", "identificação da unidade autônoma",
                "número da unidade autônoma", "código da unidade autônoma", "identificador da unidade autônoma")
                .Select(p => p.StorageType == StorageType.String ? p.AsString() :
                    p.StorageType == StorageType.Integer ? p.AsInteger().ToString(CultureInfo.InvariantCulture) : null);
            return UnidadeUnica(valores);
        }

        internal static string UnidadeUnica(IEnumerable<string> valores)
        {
            var ids = valores.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (ids.Count > 1) throw new ArgumentException("Há identificações divergentes para a unidade autônoma.");
            return ids.FirstOrDefault();
        }

        private static double? LerComprimentoCaixa(FamilyInstance instancia, params string[] nomes)
        {
            var valores = new Element[] { instancia, instancia.Symbol }.SelectMany(e => ParametrosNomeados(e, nomes))
                .Where(p => p.StorageType == StorageType.Double && p.Definition.GetDataType().Equals(SpecTypeId.Length))
                .Select(p => p.AsDouble() * Medida.MmPorPe);
            return MedidaUnica(valores, nomes[0]);
        }

        internal static double? MedidaUnica(IEnumerable<double> valores, string nome)
        {
            var medidas = valores.ToArray();
            if (medidas.Length == 0) return null;
            if (medidas.Any(v => !Medida.Positivo(v)) || medidas.Max() - medidas.Min() > Medida.Epsilon)
                throw new ArgumentException("Verifique os valores de " + nome + " da caixa. Há medidas inválidas ou divergentes.");
            return medidas.Min();
        }

        private static IEnumerable<Parameter> ParametrosNomeados(Element elemento, params string[] nomes)
        {
            var chaves = new HashSet<string>(nomes.Select(n => TextoComparavel(n).Trim()));
            return elemento.Parameters.Cast<Parameter>()
                .Where(p => p.HasValue && chaves.Contains(TextoComparavel(p.Definition.Name).Trim()));
        }

        private static double? LerUhc(FamilyInstance instancia)
        {
            // Fixture Units do Revit pode seguir outro método. Usar só cargas declaradas explicitamente em UHC.
            foreach (Element elemento in new Element[] { instancia, instancia.Symbol })
            {
                var cargas = new List<double>();
                foreach (string nome in new[] { "UHC", "Unidades Hunter de Contribuição" })
                foreach (Parameter parametro in elemento.GetParameters(nome))
                {
                    if (!parametro.HasValue) continue;
                    double valor;
                    if (parametro.StorageType == StorageType.Double) valor = parametro.AsDouble();
                    else if (parametro.StorageType == StorageType.Integer) valor = parametro.AsInteger();
                    else if (parametro.StorageType != StorageType.String ||
                        !double.TryParse((parametro.AsString() ?? "").Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out valor)) continue;
                    if (Medida.Positivo(valor)) cargas.Add(valor);
                }
                if (cargas.Distinct().Count() > 1) throw new ArgumentException("Há parâmetros UHC com valores divergentes.");
                if (cargas.Count > 0) return cargas[0];
            }
            var explicita = Regex.Match(instancia.Symbol.Name, @"\(\s*(?:UHC\s+(?<uhc>\d+(?:[.,]\d+)?)|(?<uhc>\d+(?:[.,]\d+)?)\s+UHC)\s*\)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!explicita.Success) return null;
            double carga = double.Parse(explicita.Groups["uhc"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            return Medida.Positivo(carga) ? (double?)carga : null;
        }

        private static bool Sanitaria(Connector c)
        {
            // A classe atribuída pertence à porta específica da família. A de uma rede próxima pode ser outra.
            using (var info = c.GetMEPConnectorInfo() as MEPFamilyConnectorInfo)
            {
                var id = new ElementId(BuiltInParameter.RBS_PIPE_CONNECTOR_SYSTEM_CLASSIFICATION_PARAM);
                using (var valor = info?.GetConnectorParameterValue(id) as IntegerParameterValue)
                {
                    if (valor != null) return valor.Value == (int)PipeSystemType.Sanitary;
                }
            }
            return c.PipeSystemType == PipeSystemType.Sanitary;
        }

        private static double LerDn(Connector c)
        {
            if (c.Shape != ConnectorProfileType.Round || !c.Origin.Finito() ||
                !c.CoordinateSystem.BasisZ.Finito() || !Medida.Positivo(MontadorRamal.DnMm(c)))
                throw new ArgumentException("A porta sanitária precisa de seção circular, diâmetro e eixo válidos.");
            return MontadorRamal.DnMm(c);
        }
    }
}
