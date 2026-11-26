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
    public static partial class ColetorPecasSanitarias
    {
        internal static bool AceitaCategoria(Element e)
        {
            int? categoria = e?.Category?.Id.IntegerValue;
            if (!(e is FamilyInstance f)) return false;
            var texto = TextoComparavel(Nome(f));
            if (NomeDeRaloLinear(texto) && !RaloLinearNomeado(texto)) return false;
            return (categoria == (int)BuiltInCategory.OST_PlumbingFixtures ||
                categoria == (int)BuiltInCategory.OST_PipeAccessory || categoria == (int)BuiltInCategory.OST_PipeFitting ||
                (categoria == (int)BuiltInCategory.OST_GenericModel && RaloLinearNomeado(Nome(f))) ||
                ((categoria == (int)BuiltInCategory.OST_MechanicalEquipment || categoria == (int)BuiltInCategory.OST_GenericModel) &&
                    Classificar(Nome(f)) == TipoPecaSanitaria.Chuveiro));
        }

        internal static bool RaloLinearNomeado(string nome)
        {
            var texto = TextoComparavel(nome);
            return NomeDeRaloLinear(texto) &&
                !Componente(texto) && !Regex.IsMatch(texto,
                    @"\b(pluv|pluviais|pluvial|chuva|rain|storm|roof|cobertura|tampa|acabamento|impermeabilizacao|acessorio|grelha (para|de|ralo)|grate for|aro|moldura)\b");
        }

        private static bool NomeDeRaloLinear(string texto) =>
            Regex.IsMatch(texto, @"\b(ralos? (linear|lineares|canaleta)|linear (floor |shower )?drain)\b");

        public static IReadOnlyList<PecaSanitaria> Ler(Document doc, IEnumerable<ElementId> selecionados)
            => LerComUso(doc, selecionados, null);

        internal static IReadOnlyList<PecaSanitaria> LerComUso(Document doc, IEnumerable<ElementId> selecionados,
            Func<string, TipoPecaSanitaria[], TipoPecaSanitaria> confirmar)
            => LerPecas(doc, selecionados, confirmar, null, null);

        public static SelecaoImplantacao LerSelecao(Document doc, IEnumerable<ElementId> selecionados,
            Func<string, TipoPecaSanitaria[], TipoPecaSanitaria> confirmar = null)
            => LerSelecaoComBocas(doc, selecionados, confirmar, null);

        public static SelecaoImplantacao LerSelecaoComBocas(Document doc, IEnumerable<ElementId> selecionados,
            Func<string, TipoPecaSanitaria[], TipoPecaSanitaria> confirmar,
            Func<string, BocaRaloCatalogo[], int> escolherBoca)
        {
            var referencias = new List<FamilyInstance>();
            var avisos = new List<string>();
            var observacoes = new List<string>();
            var descargas = LerPecas(doc, selecionados, confirmar, referencias, avisos, escolherBoca, observacoes).ToList();
            if (descargas.Count == 0)
                throw new ArgumentException("Os chuveiros selecionados são referências de alimentação. Selecione também o ralo e a caixa ou outra peça com descarga de esgoto.");
            var contexto = new ColetorLayoutSanitario(doc).Ler(descargas, referencias);
            if (observacoes.Count > 0)
                contexto.Motivo = string.Join(" ", new[] { contexto.Motivo }.Concat(observacoes).Where(s => !string.IsNullOrWhiteSpace(s)));
            if (avisos.Count > 0)
                contexto.Motivo = string.Join(" ", new[] { contexto.Motivo,
                    "Estudo de substituição hipotética das ligações existentes das peças " + string.Join(", ", avisos) +
                    ". A carga calculada abrange a seleção. Conferir os demais contribuintes, a capacidade a jusante e as reconexões antes de alterar o projeto." }
                    .Where(s => !string.IsNullOrWhiteSpace(s)));
            if (descargas.Count == 1 && descargas[0].Tipo != TipoPecaSanitaria.RaloSeco)
                throw new ArgumentException("O chuveiro de alimentação serve de referência. Selecione também uma caixa ou outra peça sanitária para estabelecer a interligação.");
            var caixaDoRecinto = DescobrirCaixaLivre(descargas, contexto, id =>
            {
                var instancia = doc.GetElement(new ElementId(id)) as FamilyInstance;
                // Sem substituir ligações, a leitura exige entradas e saída desocupadas.
                return instancia == null ? null : LerInstancia(instancia, Nome(instancia), null);
            });
            if (caixaDoRecinto != null)
            {
                descargas.Add(caixaDoRecinto);
                contexto.Motivo = $"Caixa sifonada {caixaDoRecinto.Id} identificada no mesmo recinto para receber as descargas. " + contexto.Motivo;
            }
            return new SelecaoImplantacao(descargas.AsReadOnly(), contexto);
        }

        internal static PecaSanitaria DescobrirCaixaLivre(IReadOnlyList<PecaSanitaria> descargas,
            ContextoImplantacao contexto, Func<int, PecaSanitaria> lerCaixaLivre)
        {
            var selecionadas = descargas.Where(p => p.Tipo == TipoPecaSanitaria.CaixaSifonada).ToList();
            bool variasUnidades = descargas.Select(p => p.UnidadeAutonoma?.Trim()).Where(u => !string.IsNullOrEmpty(u))
                .Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any();
            bool UnidadeCompativel(PecaSanitaria fonte, PecaSanitaria caixa) =>
                PlanejadorSanitario.MesmaUnidade(fonte, caixa) && (!variasUnidades ||
                (!string.IsNullOrWhiteSpace(fonte.UnidadeAutonoma) && !string.IsNullOrWhiteSpace(caixa.UnidadeAutonoma)));
            var fontes = descargas.Where(p => p.Tipo == TipoPecaSanitaria.RaloSeco || p.Tipo == TipoPecaSanitaria.Chuveiro ||
                (p.Tipo == TipoPecaSanitaria.Lavatorio && !PlanejadorSanitario.FechoProprioComprovado(p)))
                .Where(p => !selecionadas.Any(c => UnidadeCompativel(p, c) ||
                    c.Entradas.Any(e => e.FontesLigadas?.Contains(p.Id) == true))).ToArray();
            if (fontes.Length == 0) return null;
            var recintos = fontes.Select(p => contexto.Geometrias.FirstOrDefault(g => g.Id == p.Id)?.AmbienteId).Distinct().ToList();
            if (recintos.Count != 1 || recintos[0] == null)
                throw new ArgumentException("Selecione a caixa sifonada que recebe os aparelhos. Não foi possível identificar um único recinto para eles.");
            var candidatas = new List<PecaSanitaria>();
            foreach (var g in contexto.Geometrias.Where(g => g.Id > 0 && g.Fixa && g.Tipo == TipoPecaSanitaria.CaixaSifonada &&
                g.AmbienteId == recintos[0] && selecionadas.All(c => c.Id != g.Id)))
            {
                PecaSanitaria candidata;
                try
                {
                    candidata = lerCaixaLivre(g.Id);
                    if (candidata == null || fontes.Any(p => !UnidadeCompativel(p, candidata))) continue;
                    // Ensaiar as fontes juntas evita disputar a mesma entrada ou exceder a capacidade da caixa.
                    PlanejadorSanitario.Gerar(fontes.Concat(new[] { candidata }).ToArray());
                }
                catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException ||
                    ex is Autodesk.Revit.Exceptions.InvalidOperationException) { continue; }
                candidatas.Add(candidata);
            }
            if (candidatas.Count == 0)
                throw new ArgumentException("Selecione a caixa sifonada que receberá os aparelhos. Nenhuma caixa livre no mesmo recinto pôde receber todas as descargas por gravidade.");
            // O destino ainda será indicado. Uma caixa única não depende de um coletor provisório para ser considerada.
            if (candidatas.Count == 1) return candidatas[0];
            if (descargas.Count > fontes.Length)
            {
                var viaveis = candidatas.Where(c =>
                {
                    try { return PlanejadorSanitario.Gerar(descargas.Concat(new[] { c }).ToArray()).Count > 0; }
                    catch (ArgumentException) { return false; }
                }).Take(2).ToList();
                if (viaveis.Count == 1) return viaveis[0];
            }
            throw new ArgumentException($"Selecione a caixa sifonada que receberá os aparelhos. As caixas {string.Join(" e ", candidatas.Select(c => c.Id))} no mesmo recinto têm entradas compatíveis.");
        }

        internal static string Nome(FamilyInstance f) => f?.Symbol == null ? "" : f.Symbol.FamilyName + " / " + f.Symbol.Name;

        private static IReadOnlyList<PecaSanitaria> LerPecas(Document doc, IEnumerable<ElementId> selecionados,
            Func<string, TipoPecaSanitaria[], TipoPecaSanitaria> confirmar, List<FamilyInstance> referencias, List<string> avisos,
            Func<string, BocaRaloCatalogo[], int> escolherBoca = null, List<string> observacoes = null)
        {
            var ids = selecionados.Distinct().OrderBy(id => id.IntegerValue).ToList();
            if (ids.Count < 2) throw new ArgumentException("Selecione pelo menos duas peças distintas.");
            var pecas = new List<PecaSanitaria>();
            var problemas = new List<string>();
            var idsEstudo = avisos == null ? null : new HashSet<int>(ids.Select(i => i.IntegerValue));
            foreach (ElementId id in ids)
            {
                var instancia = doc.GetElement(id) as FamilyInstance;
                string nome = Nome(instancia);
                try
                {
                    if (!AceitaCategoria(instancia)) throw new ArgumentException("Selecione uma peça hidrossanitária ou caixa.");
                    int categoria = instancia.Category.Id.IntegerValue;
                    if (RaloLinearNomeado(nome) && (categoria == (int)BuiltInCategory.OST_PlumbingFixtures ||
                        categoria == (int)BuiltInCategory.OST_PipeAccessory || categoria == (int)BuiltInCategory.OST_GenericModel))
                    {
                        if (observacoes == null && categoria == (int)BuiltInCategory.OST_GenericModel)
                            throw new ArgumentException("O ralo de modelo genérico requer seleção no One Click Modelling.");
                        if (observacoes != null)
                        {
                            var ralo = LerRaloCatalogo(instancia, nome, confirmar, escolherBoca, observacoes);
                            if (ralo != null) { pecas.Add(ralo); continue; }
                        }
                    }
                    if (referencias != null && ChuveiroAlimentacao(instancia, nome))
                    {
                        referencias.Add(instancia);
                        continue;
                    }
                    pecas.Add(LerInstancia(instancia, nome, confirmar, idsEstudo, avisos, observacoes));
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

        internal static string TextoComparavel(string nome)
        {
            string texto = Regex.Replace((nome ?? "").Normalize(NormalizationForm.FormD).ToLowerInvariant(), @"\p{Mn}", "");
            return Regex.Replace(texto, @"[^a-z0-9]+", " ");
        }

        internal static bool ChuveiroAlimentacao(FamilyInstance f, string nome)
        {
            if (Classificar(nome) != TipoPecaSanitaria.Chuveiro || f.MEPModel?.ConnectorManager == null) return false;
            var classes = f.MEPModel.ConnectorManager.Connectors.Cast<Connector>()
                .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End)
                .Select(ClasseTubulacao).ToArray();
            return classes.Length > 0 && classes.All(c => c == PipeSystemType.DomesticHotWater || c == PipeSystemType.DomesticColdWater);
        }

        private static bool Componente(string texto) => Regex.IsMatch(texto,
            @"\b(adaptador|prolongador|joelho|valvula|torneira|registro|engate|anel de vedacao|tubo|luva|juncao|conexao|te|porta grelha)\b");

        internal static bool NomeDePontoDeBacia(string familia, string tipo) =>
            Regex.IsMatch(TextoComparavel(familia), @"\badaptador (?:para )?(?:a )?saida (?:de |do )(?:vaso sanitario|bacia sanitaria)\b") &&
            Regex.IsMatch(TextoComparavel(tipo), @"^bacia sanitaria\b");

        internal static TipoPecaSanitaria UsoNaInstancia(FamilyInstance f)
        {
            var uso = Classificar(Nome(f));
            if (uso != TipoPecaSanitaria.Desconhecido || f?.Symbol == null ||
                !NomeDePontoDeBacia(f.Symbol.FamilyName, f.Symbol.Name)) return uso;
            var portas = f.MEPModel?.ConnectorManager?.Connectors.Cast<Connector>()
                .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End &&
                    ClasseTubulacao(c) == PipeSystemType.Sanitary).ToArray();
            return portas?.Length == 1 && portas[0].AssignedFlowDirection == FlowDirectionType.Out &&
                portas[0].Shape == ConnectorProfileType.Round && Math.Abs(LerDn(portas[0]) - 100) <= 0.5
                ? TipoPecaSanitaria.Bacia : uso;
        }

        internal static TipoPecaSanitaria Classificar(string nome)
        {
            string texto = TextoComparavel(nome);
            if (Regex.IsMatch(texto, @"\b(pluv|pluvial)\b") ||
                Componente(Regex.Replace(texto, @"\b(com|c) valvula de descarga\b", " ")))
                return TipoPecaSanitaria.Desconhecido;
            var tipos = new List<TipoPecaSanitaria>();
            bool baciaAcoplada = Regex.IsMatch(texto, @"\bbacia\b.*\bcaixa acoplada\b") &&
                !Regex.IsMatch(texto, @"\b(assento|tampa|kit|mecanismo)\b");
            if (baciaAcoplada || Regex.IsMatch(texto, @"\b(bacias? sanitarias?|vasos? sanitarios?|vsca|vcsa|water closet|toilet)\b"))
                tipos.Add(TipoPecaSanitaria.Bacia);
            if (Regex.IsMatch(texto, @"\b(lavatorios?|lv|washbasin|wash basin|bathroom sink|pia (de |do )?banheiro)\b")) tipos.Add(TipoPecaSanitaria.Lavatorio);
            if (Regex.IsMatch(texto, @"\b((pia|cuba) (de |da )?(cozinha|copa|sacada|churrasqueira|gourmet|industrial)|kitchen sink)\b")) tipos.Add(TipoPecaSanitaria.PiaCozinha);
            if (Regex.IsMatch(texto, @"\bralo( linear)? seco\b")) tipos.Add(TipoPecaSanitaria.RaloSeco);
            if (Regex.IsMatch(texto, @"\bralo( linear)? sifonado\b")) tipos.Add(TipoPecaSanitaria.RaloSifonado);
            if (Regex.IsMatch(texto, @"\b(caixa sifonada|csf|cs)\b")) tipos.Add(TipoPecaSanitaria.CaixaSifonada);
            if (Regex.IsMatch(texto, @"\b(chuveiro|shower|ch)\b") && !texto.Contains("ralo") && !texto.Contains("drain"))
                tipos.Add(TipoPecaSanitaria.Chuveiro);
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
            if (Regex.IsMatch(texto, @"\bralo\b") || RaloLinearNomeado(nome))
                return new[] { TipoPecaSanitaria.RaloSeco, TipoPecaSanitaria.RaloSifonado };
            return Array.Empty<TipoPecaSanitaria>();
        }

        private static PecaSanitaria LerInstancia(FamilyInstance instancia, string nome,
            Func<string, TipoPecaSanitaria[], TipoPecaSanitaria> confirmar,
            HashSet<int> idsEstudo = null, List<string> avisos = null, List<string> observacoes = null)
        {
            var manager = instancia.MEPModel?.ConnectorManager;
            if (manager == null) throw new ArgumentException("A família não possui conectores de tubulação.");
            var portas = manager.Connectors.Cast<Connector>()
                .Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End &&
                    ClasseTubulacao(c) == PipeSystemType.Sanitary).ToList();
            var saidas = portas.Where(c => c.AssignedFlowDirection == FlowDirectionType.Out).ToList();
            if (saidas.Count != 1)
                throw new ArgumentException("É necessária uma única saída de esgoto com sentido de fluxo definido na família." +
                    (RaloLinearNomeado(nome) ? " Configure na família a saída de descarga do ralo como esgoto sanitário e fluxo de saída." : ""));
            Connector saida = saidas[0];
            if (saida.IsConnected && RedePluvial(saida))
                throw new ArgumentException("A saída da peça " + instancia.Id.IntegerValue +
                    " está ligada ao sistema de águas pluviais do projeto. Selecione uma descarga sanitária.");
            if (saida.IsConnected && idsEstudo == null) throw new ArgumentException("A saída de esgoto já está conectada.");
            bool substituir = saida.IsConnected;
            double dn = LerDn(saida);
            TipoPecaSanitaria tipo = UsoNaInstancia(instancia);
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
                string ramalExistente = idsEstudo != null && saida.IsConnected ? VentilacaoExistente.DiagnosticarRamalDaCaixa(saida) : null;
                var entradas = new List<EntradaCaixaSanitaria>();
                foreach (var porta in portas.Where(c => c.AssignedFlowDirection == FlowDirectionType.In).OrderBy(c => c.Id))
                {
                    var entrada = new EntradaCaixaSanitaria(porta.Origin.EmMm(), LerDn(porta))
                        { Direcao = porta.CoordinateSystem.BasisZ.SemUnidade() };
                    if (porta.IsConnected)
                    {
                        var fontes = new List<int>();
                        if (idsEstudo == null || !ContribuicoesSelecionadas(porta, idsEstudo, fontes))
                            throw new ArgumentException("A caixa já recebe esgoto na entrada " + porta.Id +
                                ". Inclua os aparelhos que a alimentam. Há contribuição externa ou um caminho físico que não pôde ser apurado." +
                                (ramalExistente == null ? "" : " " + ramalExistente));
                        entrada.FontesLigadas = fontes.AsReadOnly();
                        peca.GiroDeCaixaBloqueado = true;
                        substituir = true;
                    }
                    entradas.Add(entrada);
                }
                peca.Entradas = entradas.AsReadOnly();
                if (ramalExistente != null) observacoes?.Add(ramalExistente);
                peca.DiametroCorpoMm = LerComprimentoDaPeca(instancia, false, "diâmetro do corpo", "diâmetro nominal do corpo",
                    "diâmetro do corpo da caixa", "diâmetro interno da caixa", "dn do corpo da caixa sifonada");
            }
            if (tipo == TipoPecaSanitaria.CaixaSifonada || tipo == TipoPecaSanitaria.Lavatorio)
                peca.FechoHidricoMm = LerComprimentoDaPeca(instancia, tipo == TipoPecaSanitaria.Lavatorio, "fecho hídrico", "altura do fecho hídrico",
                    "profundidade do fecho hídrico", "altura do selo hídrico");
            if (substituir) avisos?.Add(instancia.Id.IntegerValue.ToString(CultureInfo.InvariantCulture));
            return peca;
        }

        internal static bool NomeDeSistemaPluvial(string nome) =>
            Regex.IsMatch(TextoComparavel(nome), @"\b(pluv|pluvial|pluviais|chuva|storm|stormwater|rainwater)\b");

        private static bool RedePluvial(Connector saida)
        {
            var doc = saida.Owner.Document;
            bool Pluvial(ElementId id)
            {
                if (id == null || !(doc.GetElement(id) is PipingSystemType sistema)) return false;
                return sistema.SystemClassification == MEPSystemClassification.Storm || NomeDeSistemaPluvial(sistema.Name);
            }
            if (Pluvial(saida.MEPSystem?.GetTypeId())) return true;
            var vistos = new HashSet<int> { saida.Owner.Id.IntegerValue };
            var porta = saida;
            while (porta.IsConnected)
            {
                var par = porta.AllRefs.Cast<Connector>().FirstOrDefault(c =>
                    c.Owner.Id != porta.Owner.Id && PortaFisica(c) && porta.IsConnectedTo(c));
                if (par == null || !vistos.Add(par.Owner.Id.IntegerValue)) return false;
                if (par.Owner is Pipe tubo) return Pluvial(tubo.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId());
                if (!(par.Owner is FamilyInstance f) || f.Category?.Id.IntegerValue != (int)BuiltInCategory.OST_PipeFitting)
                    return false;
                var outras = PortasDeTubulacao(f).Where(c => c.Id != par.Id).ToArray();
                if (outras.Length != 1) return false;
                porta = outras[0];
            }
            return false;
        }

        private static bool ContribuicoesSelecionadas(Connector entrada, HashSet<int> selecionados, List<int> fontes)
        {
            // O caminho de cada afluente deve terminar numa saída sanitária selecionada. Conexões lógicas,
            // laços, outras caixas, pontas abertas e acessórios de circuito desconhecido não comprovam a carga.
            var vistos = new HashSet<int> { entrada.Owner.Id.IntegerValue };
            var fila = new Queue<Connector>();
            fila.Enqueue(entrada);
            while (fila.Count > 0)
            {
                var local = fila.Dequeue();
                var pares = local.AllRefs.Cast<Connector>().Where(c => c.Owner.Id != local.Owner.Id &&
                    PortaFisica(c) && local.IsConnectedTo(c) && c.IsConnectedTo(local)).ToList();
                if (pares.Count != 1) return false;
                var outra = pares[0];
                var e = outra.Owner;
                if (!vistos.Add(e.Id.IntegerValue) || vistos.Count > 512) return false;
                if (selecionados.Contains(e.Id.IntegerValue) && e is FamilyInstance fi &&
                    Classificar(Nome(fi)) != TipoPecaSanitaria.CaixaSifonada &&
                    ClasseTubulacao(outra) == PipeSystemType.Sanitary && outra.AssignedFlowDirection == FlowDirectionType.Out)
                {
                    fontes.Add(e.Id.IntegerValue);
                    continue;
                }
                var manager = e is Pipe tubo ? tubo.ConnectorManager :
                    e.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_PipeFitting ? (e as FamilyInstance)?.MEPModel?.ConnectorManager : null;
                if (manager == null) return false;
                var portas = manager.Connectors.Cast<Connector>().Where(c => PortaFisica(c) && c.Id != outra.Id).ToList();
                if (portas.Count == 0 || portas.Any(c => !c.IsConnected)) return false;
                foreach (var proxima in portas) fila.Enqueue(proxima);
            }
            return true;
        }

        private static bool PortaFisica(Connector c) => c.Domain == Domain.DomainPiping &&
            (c.ConnectorType == ConnectorType.End || c.ConnectorType == ConnectorType.Curve || c.ConnectorType == ConnectorType.Physical);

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

        private static double? LerComprimentoDaPeca(FamilyInstance instancia, bool zeroIndicaSemSifao, params string[] nomes)
        {
            var valores = new Element[] { instancia, instancia.Symbol }.SelectMany(e => ParametrosNomeados(e, nomes))
                .Where(p => p.StorageType == StorageType.Double && p.Definition.GetDataType().Equals(SpecTypeId.Length))
                .Select(p => p.AsDouble() * Medida.MmPorPe);
            return MedidaUnica(valores, nomes[0], zeroIndicaSemSifao);
        }

        internal static double? MedidaUnica(IEnumerable<double> valores, string nome, bool zeroIndicaSemSifao)
        {
            var medidas = valores.ToArray();
            if (medidas.Length == 0) return null;
            if (zeroIndicaSemSifao && medidas.All(v => v == 0)) return 0;
            if (medidas.Any(v => !Medida.Positivo(v)) || medidas.Max() - medidas.Min() > Medida.Epsilon)
                throw new ArgumentException("Verifique os valores de " + nome + " da família. Há medidas inválidas ou divergentes.");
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

        internal static PipeSystemType ClasseTubulacao(Connector c)
        {
            // A classe atribuída pertence à porta específica da família. A de uma rede próxima pode ser outra.
            using (var info = c.GetMEPConnectorInfo() as MEPFamilyConnectorInfo)
            {
                var id = new ElementId(BuiltInParameter.RBS_PIPE_CONNECTOR_SYSTEM_CLASSIFICATION_PARAM);
                using (var valor = info?.GetConnectorParameterValue(id) as IntegerParameterValue)
                {
                    if (valor != null) return (PipeSystemType)valor.Value;
                }
            }
            return c.PipeSystemType;
        }

        private static double LerDn(Connector c)
        {
            if (c.Shape != ConnectorProfileType.Round || !c.Origin.Finito() ||
                !c.CoordinateSystem.BasisZ.Finito() || !Medida.Positivo(MontadorRamal.DnMm(c)))
                throw new ArgumentException("A porta sanitária precisa de seção circular, diâmetro e eixo válidos.");
            return MontadorRamal.DnMm(c);
        }
    }

    public sealed class SelecaoImplantacao
    {
        internal SelecaoImplantacao(IReadOnlyList<PecaSanitaria> descargas, ContextoImplantacao contexto)
        { Descargas = descargas; Contexto = contexto; }
        public IReadOnlyList<PecaSanitaria> Descargas { get; }
        public ContextoImplantacao Contexto { get; }
    }
}
