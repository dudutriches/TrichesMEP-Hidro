using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Xunit;
using L = TrichesMEP.Hidro.Core.EstudosPreliminares.LeituraDaArquitetura;

namespace TrichesMEP.Hidro.Core.Tests.EstudosPreliminares
{
    // Regras que o coletor do Revit aplica ao que lê do modelo; aqui, sem o Revit.
    public sealed class LeituraDaArquiteturaTests
    {
        private const string GuidIfc = "2O2Fr$t4X7Zf8NOew3FLOH";
        private const string OutroGuidIfc = "0wMqN7X7j0Qe8bHHk_cG$X";

        [Theory]
        [InlineData("Pset_SpaceCommon.NetFloorArea", "netfloorarea")]
        [InlineData("Área Líquida", "arealiquida")]
        [InlineData("IFC Export As", "ifcexportas")]
        [InlineData(null, "")]
        public void UltimoNomeIgnoraAcentosEspacosEPrefixo(string nome, string esperado) => Assert.Equal(esperado, L.UltimoNome(nome));

        [Theory]
        [InlineData("Qto_SpaceBaseQuantities.NetFloorArea", L.AreaLiquida)]
        [InlineData("Área útil", L.AreaLiquida)]
        [InlineData("GrossFloorArea", L.AreaBruta)]
        [InlineData("Área", L.AreaSemNatureza)]
        [InlineData("Perímetro", null)]
        [InlineData(null, null)]
        public void NaturezaDaAreaVemDoNomeDaPropriedade(string nome, string esperada) => Assert.Equal(esperada, L.NaturezaDaArea(nome));

        [Theory]
        [InlineData("NetFloorArea(BaseQuantities)", L.AreaLiquida)]
        [InlineData("GrossFloorArea(BaseQuantities)", L.AreaBruta)]
        [InlineData("Área(Cotas)", L.AreaSemNatureza)]
        [InlineData("NetFloorArea (BaseQuantities)", L.AreaLiquida)]
        [InlineData("NetFloorArea(BaseQuantities) ", L.AreaLiquida)] // espaço depois do conjunto
        [InlineData("Área (líquida)(Dados)", L.AreaLiquida)]
        [InlineData("NetFloorArea(Dados v1.2)", L.AreaLiquida)]
        [InlineData("Área(Tabela da área (Área construída))", L.AreaSemNatureza)] // tabela do Revit exportada como conjunto
        public void ConjuntoDepoisDoNomeNaoEscondeAArea(string nome, string esperada) => Assert.Equal(esperada, L.NaturezaDaArea(nome));

        // Lida do tipo do elemento, a propriedade ganha " Type" nas duas formas de escrever o conjunto.
        [Theory]
        [InlineData("NetFloorArea(BaseQuantities Type)", L.AreaLiquida)]
        [InlineData("Área(Cotas Type)", L.AreaSemNatureza)]
        [InlineData("Pset_SpaceCommon.NetFloorArea Type", L.AreaLiquida)]
        [InlineData("Pset_SpaceCommon.GrossFloorArea Type", L.AreaBruta)]
        public void SufixoDoTipoNaoEscondeAArea(string nome, string esperada) => Assert.Equal(esperada, L.NaturezaDaArea(nome));

        [Theory]
        [InlineData("AREA DO LOTE(Geral)")]
        [InlineData("TotalArea(Pset_RoofCommon)")]
        [InlineData("Área da Superfície da Base (Líquida)(ArchiCADQuantities)")]
        [InlineData("Nível(Área)")] // aqui "Área" é o conjunto
        [InlineData("Área útil (apartamentos).Nível")] // e aqui, "Área útil (apartamentos)"
        [InlineData("Area Type(Other)")] // propriedade do Revit que diz o tipo da área, em texto
        [InlineData("Other.Area Type")]
        public void NomeQueNaoEhDeAreaNaoViraArea(string nome) => Assert.Null(L.NaturezaDaArea(nome));

        [Fact]
        public void ParentesesDoProprioNomeContinuamNoNome() => Assert.Equal(L.AreaLiquida, L.NaturezaDaArea("Área (líquida)"));

        // Nomes medidos em ambientes IFC reais. O nome do conjunto não conta: "Área(Nível)" não é o pavimento.
        [Theory]
        [InlineData("Nível(Restrições)", "level", "nivel", "pavimento")]
        [InlineData("Level(Constraints)", "level", "nivel", "pavimento")]
        [InlineData("Nível(Tabela da área (Área construída))", "level", "nivel", "pavimento")]
        [InlineData("Nome(Dados de identidade)", "name", "nome")]
        [InlineData("Name(Identity Data)", "name", "nome")]
        public void ConjuntoDepoisDoNomeNaoEscondeOCampo(string nome, params string[] doCampo) =>
            Assert.Equal(new[] { nome }, L.PropriedadesDoCampo(new[] { "Área(Nível)", nome, "Área(Nome)" }, n => n, doCampo));

        // No ambiente IFC, "IfcName" e "Nome(Dados de identidade)" guardam textos diferentes: juntos, dariam conflito.
        [Fact]
        public void NomeInteiroGanhaDoNomeComConjunto() => Assert.Equal(new[] { "IfcName" },
            L.PropriedadesDoCampo(new[] { "Nome(Dados de identidade)", "IfcName", "Name(Identity Data)" }, n => n, "name", "ifcname", "nome"));

        [Fact]
        public void SoDisputamPropriedadesDoMesmoGrau()
        {
            Assert.Equal(new[] { "Nível(Restrições)", "Level(Constraints)" },
                L.PropriedadesDoCampo(new[] { "Nível(Restrições)", "Level(Constraints)" }, n => n, "level", "nivel"));
            Assert.Equal(new[] { "Nível", "Dados.Level" },
                L.PropriedadesDoCampo(new[] { "Nível", "Nível(Restrições)", "Dados.Level" }, n => n, "level", "nivel"));
        }

        // As propriedades de um ambiente IFC, em pares, como o coletor as entrega. Os nomes são os medidos em vínculos reais.
        private static (string Nome, string Valor)[] Propriedades(string pares) =>
            pares.Split(';').Select(p => p.Split('=')).Select(p => (p[0].Trim(), p[1])).ToArray();

        [Theory]
        [InlineData("IfcName=101; LongNameOverride=Dormitório", "Dormitório", "101")]
        [InlineData("IfcName=A1; LongNameOverride=Dormitório; Número(Dados de identidade)=101", "Dormitório", "101")]
        [InlineData("IfcName=101; Número(Dados de identidade)=101", "101", "101")]
        [InlineData("IfcName=Sala; LongNameOverride=Sala ", "Sala", null)] // iguais, a menos do espaço no fim: o Name pode ser o nome
        [InlineData("IfcName=101", "101", null)]
        [InlineData("IfcName=101; Nome(Dados de identidade)=Dormitório", "101", null)]
        [InlineData("LongNameOverride=Dormitório", "Dormitório", null)]
        // Pset_SpaceCommon.Reference é a referência do tipo de ambiente; nos vínculos medidos, guarda nome e número juntos.
        [InlineData("Reference(Pset_SpaceCommon)=Dormitório 101", null, null)]
        [InlineData("Pset_SpaceCommon.Reference=Dormitório 101", null, null)]
        // Tudo o que a exportação do Revit traz, nas duas formas de escrever o conjunto.
        [InlineData("IfcName=101; LongNameOverride=Dormitório; Nome(Dados de identidade)=Dormitório; Número(Dados de identidade)=101; Reference(Pset_SpaceCommon)=Dormitório 101", "Dormitório", "101")]
        [InlineData("IfcName=101; LongNameOverride=Dormitório; Dados de identidade.Nome=Dormitório; Dados de identidade.Número=101; Pset_SpaceCommon.Reference=Dormitório 101", "Dormitório", "101")]
        // Os outros nomes que cada campo aceita, um por caso.
        [InlineData("Name(Identity Data)=Sala", "Sala", null)]
        [InlineData("Nome(Dados de identidade)=Sala", "Sala", null)]
        [InlineData("IfcNumber=7", null, "7")]
        [InlineData("RoomNumber=7", null, "7")]
        [InlineData("Name=Sala; LongNameOverride=Dormitório", "Dormitório", null)] // só IfcName vira número
        public void NomeENumeroDoAmbienteIfc(string propriedades, string nome, string numero)
        {
            var pendencias = new JArray();
            Assert.Equal(nome, L.NomeDoAmbienteIfc(Propriedades(propriedades), pendencias));
            Assert.Equal(numero, L.NumeroDoAmbienteIfc(Propriedades(propriedades), pendencias));
            Assert.Empty(pendencias);
        }

        [Theory]
        [InlineData("IfcDecomposes=Térreo", "Térreo")]
        [InlineData("IfcDecomposes=101", null)] // o ambiente faz parte de outro, como um apartamento
        [InlineData("IfcDecomposes=Edifício", null)]
        [InlineData("IfcDecomposes=Cobertura | Terraço", "Cobertura | Terraço")] // o Revit recusa "|", e o importador o troca no nome do nível
        [InlineData("Nível(Restrições)=2º Pavimento; IfcDecomposes=Térreo", "2º Pavimento")]
        // Os outros nomes que o campo aceita, um por caso.
        [InlineData("Storey=2º Pavimento", "2º Pavimento")]
        [InlineData("BuildingStorey=2º Pavimento", "2º Pavimento")]
        [InlineData("IfcBuildingStorey=2º Pavimento", "2º Pavimento")]
        [InlineData("Pavimento=2º Pavimento", "2º Pavimento")]
        public void PavimentoDoAmbienteIfc(string propriedades, string pavimento)
        {
            var pendencias = new JArray();
            Assert.Equal(pavimento, L.PavimentoDoAmbienteIfc(Propriedades(propriedades), new[] { "Subsolo", "Térreo", "Cobertura / Terraço" }, pendencias));
            Assert.Empty(pendencias);
        }

        // Com valores diferentes no mesmo grau, o campo fica em branco: o grau seguinte não decide pelo projetista.
        [Fact]
        public void ConflitoNoAmbienteIfcNaoPassaParaOGrauSeguinte()
        {
            var pendencias = new JArray();
            Assert.Null(L.NomeDoAmbienteIfc(Propriedades("LongNameOverride=Dormitório; LongName=Suíte; IfcName=101"), pendencias));
            Assert.Null(L.NumeroDoAmbienteIfc(Propriedades("Número(Dados de identidade)=101; Number(Identity Data)=102; LongNameOverride=Dormitório; IfcName=101"), pendencias));
            Assert.Null(L.PavimentoDoAmbienteIfc(Propriedades("Nível(Restrições)=Térreo; Level(Constraints)=Subsolo; IfcDecomposes=Térreo"), new[] { "Térreo" }, pendencias));
            Assert.Equal(new[] { "nome", "número", "pavimento" }.Select(c => "Valores conflitantes de " + c + " IFC entre propriedades/instância/tipo; escolha manualmente."),
                pendencias.Values<string>());
        }

        // O número não depende de qual dos nomes longos vale, desde que nenhum seja o próprio Name.
        [Theory]
        [InlineData("LongNameOverride=Dormitório; LongName=Suíte; IfcName=101", "101")]
        [InlineData("LongNameOverride=Dormitório; LongName=101; IfcName=101", null)]
        public void NameEhONumeroSeNenhumNomeLongoForIgualAEle(string propriedades, string numero) =>
            Assert.Equal(numero, L.NumeroDoAmbienteIfc(Propriedades(propriedades), new JArray()));

        // O parâmetro do vínculo existe em toda a categoria, também nos ambientes que não o preenchem.
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void PropriedadeEmBrancoNaoContaParaOGrau(string emBranco)
        {
            var pendencias = new JArray();
            Assert.Equal("101", L.NomeDoAmbienteIfc(new[] { ("LongNameOverride", emBranco), ("IfcName", "101") }, pendencias));
            Assert.Null(L.NumeroDoAmbienteIfc(new[] { ("LongNameOverride", emBranco), ("IfcName", "101") }, pendencias));
            Assert.Equal("101", L.NumeroDoAmbienteIfc(new[] { ("Number", emBranco), ("LongNameOverride", "Dormitório"), ("IfcName", "101") }, pendencias));
            Assert.Equal("Térreo", L.PavimentoDoAmbienteIfc(new[] { ("Nível", emBranco), ("Nível(Restrições)", "Térreo") }, new string[0], pendencias));
            Assert.Empty(pendencias);
        }

        [Fact]
        public void ValorUnicoIgnoraVaziosEEspacosEApontaOConflito()
        {
            var pendencias = new JArray();
            Assert.Equal("101", L.ValorUnico(new[] { null, " 101 ", "101", "" }, "unidade/apartamento", pendencias));
            Assert.Null(L.ValorUnico(new[] { null, " " }, "unidade/apartamento", pendencias));
            Assert.Empty(pendencias);
            Assert.Null(L.ValorUnico(new[] { "101", "102" }, "unidade/apartamento", pendencias));
            Assert.Equal("Valores conflitantes de unidade/apartamento entre propriedades/instância/tipo; escolha manualmente.", (string)pendencias.Single());
        }

        [Fact]
        public void NaturezaAdotadaPrefereLiquidaDepoisANaoDeclaradaEABrutaPorUltimo()
        {
            Assert.Equal(L.AreaLiquida, L.NaturezaAdotada(new[] { L.AreaBruta, L.AreaSemNatureza, L.AreaLiquida }));
            Assert.Equal(L.AreaSemNatureza, L.NaturezaAdotada(new[] { L.AreaBruta, L.AreaSemNatureza }));
            Assert.Equal(L.AreaBruta, L.NaturezaAdotada(new[] { L.AreaBruta }));
            Assert.Equal(L.AreaBruta, L.NaturezaAdotada(new string[0]));
        }

        [Theory]
        [InlineData("12,5 m²", 12.5, "m²")]
        [InlineData(" 12.5m2 ", 12.5, "m2")]
        [InlineData("1500 cm2", 0.15, "cm2")]
        [InlineData("2000000 mm^2", 2.0, "mm^2")]
        [InlineData("100 ft²", 9.290304, "ft²")]
        [InlineData("10 sq ft", 0.9290304, "sq ft")]
        [InlineData("+3 M2", 3.0, "M2")]
        [InlineData("1.250,50 m²", 1250.5, "m²")]
        [InlineData("1,250.50 sq ft", 116.17525152, "sq ft")]
        [InlineData("1.250.000 mm²", 1.25, "mm²")]
        [InlineData("1,250,000 mm2", 1.25, "mm2")]
        [InlineData("0,125 m²", 0.125, "m²")]
        [InlineData("0.125 m2", 0.125, "m2")]
        public void AreaEmTextoComUnidadeExplicitaVaiParaMetrosQuadrados(string texto, double m2, string unidade)
        {
            Assert.True(L.TentarAreaTexto(texto, out double lido, out string unidadeLida, out string conversao));
            Assert.Equal(m2, lido, 9);
            Assert.Equal(unidade, unidadeLida);
            Assert.StartsWith("Unidade explícita no texto: " + unidade + "; fator para m² = ", conversao);
        }

        [Theory]
        [InlineData("12 m")]
        [InlineData("-3 m2")]
        [InlineData("m2")]
        [InlineData("doze m2")]
        [InlineData("15,000 sq ft")]
        [InlineData("1.250 m²")]
        [InlineData("15,000 m²")]
        [InlineData("1.25,5 m²")]
        [InlineData("01.250,50 m²")]
        [InlineData(null)]
        public void TextoSemAreaInequivocaNaoEhLido(string texto) => Assert.False(L.TentarAreaTexto(texto, out _, out _, out _));

        private static JObject Area(double? m2, string propriedade = "NetFloorArea")
        {
            JObject area = L.AreaVazia();
            area["natureza"] = L.AreaLiquida;
            area["propriedade"] = propriedade;
            area["valorM2"] = m2.HasValue ? new JValue(m2.Value) : JValue.CreateNull();
            return area;
        }

        [Fact]
        public void AreasConcordantesSaoAdotadasEFicamTodasComoCandidatas()
        {
            var pendencias = new JArray();
            JObject escolhida = L.EscolherArea(new[] { Area(20.0), Area(20.00005, "Qto.NetFloorArea") }, L.AreaLiquida, pendencias);
            Assert.Equal(20.0, (double)escolhida["valorM2"]);
            Assert.Equal("NetFloorArea", (string)escolhida["propriedade"]);
            Assert.Empty(pendencias);
            Assert.Equal(new[] { 20.0, 20.00005 }, escolhida["candidatos"].Select(c => (double)c["valorM2"]));
        }

        [Fact]
        public void AreasConflitantesNaoSaoAdotadasMasCadaCandidataGuardaOSeuValor()
        {
            var entrada = new[] { Area(20.0), Area(21.0, "Qto.NetFloorArea") };
            var pendencias = new JArray();
            JObject escolhida = L.EscolherArea(entrada, L.AreaLiquida, pendencias);
            Assert.Equal(JTokenType.Null, escolhida["valorM2"].Type);
            Assert.Contains("conflitantes entre instância/tipo", (string)pendencias.Single());
            // A primeira candidata é a leitura que deixou de ser adotada; o valor dela continua registrado.
            Assert.Equal(new[] { 20.0, 21.0 }, escolhida["candidatos"].Select(c => (double)c["valorM2"]));
            Assert.Equal(20.0, (double)entrada[0]["valorM2"]);
        }

        [Fact]
        public void CandidataSemValorImpedeAAdocao()
        {
            var pendencias = new JArray();
            JObject escolhida = L.EscolherArea(new[] { Area(20.0), Area(null, "Qto.NetFloorArea") }, L.AreaLiquida, pendencias);
            Assert.Equal(JTokenType.Null, escolhida["valorM2"].Type);
            Assert.Single(pendencias);
        }

        [Fact]
        public void SemPropriedadeDeAreaPedeAreaManual()
        {
            var pendencias = new JArray();
            JObject area = L.EscolherArea(new JObject[0], L.AreaBruta, pendencias);
            Assert.Equal(L.AreaAusente, (string)area["natureza"]);
            Assert.Equal(JTokenType.Null, area["valorM2"].Type);
            Assert.Null(area["candidatos"]);
            Assert.Equal("Área IFC ausente; informe área manual documentada.", (string)pendencias.Single());
        }

        [Theory]
        [InlineData(L.AreaBruta, "Só foi encontrada área bruta; sua adoção exige escolha explícita.")]
        [InlineData(L.AreaSemNatureza, "Natureza líquida/bruta da área IFC não identificada; confirme antes de adotar.")]
        public void AreaQueNaoEhLiquidaFicaComValorMasPedeConfirmacao(string natureza, string aviso)
        {
            var pendencias = new JArray();
            JObject escolhida = L.EscolherArea(new[] { Area(20.0) }, natureza, pendencias);
            Assert.Equal(20.0, (double)escolhida["valorM2"]);
            Assert.Equal(aviso, (string)pendencias.Single());
        }

        [Theory]
        [InlineData(GuidIfc, true)]
        [InlineData(OutroGuidIfc, true)]
        [InlineData("4O2Fr$t4X7Zf8NOew3FLOH", false)]
        [InlineData("2O2Fr$t4X7Zf8NOew3FLO", false)]
        [InlineData("46df919e-63d8-4c98-a324-c79897657137", true)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void GuidValidoEhGlobalIdDoIfcOuGuidComum(string valor, bool valido) => Assert.Equal(valido, L.GuidValido(valor));

        [Fact]
        public void TipoDeEspacoContaComoEspaco()
        {
            Assert.Equal(new[] { L.EspacoIfc }, L.ClassesIfc("IfcSpaceType.USERDEFINED"));
            Assert.Equal(new[] { "IfcSpace", "IfcZone" }, L.ClassesIfc("IfcSpace; IfcZone"));
            Assert.Empty(L.ClassesIfc(null));
            Assert.True(L.CitaClasseIfc("IfcWallStandardCase"));
            Assert.False(L.CitaClasseIfc("Parede"));
        }

        [Fact]
        public void EspacoImportadoComUmaClasseEUmGuidValidoEhValido()
        {
            L.IdentidadeIfc id = L.Identificar(new[] { L.EspacoIfc }, new[] { GuidIfc }, importado: true);
            Assert.True(id.Valido);
            Assert.True(id.EspacoCandidato);
            Assert.Equal(GuidIfc, id.Guid);
            Assert.Equal(L.EspacoIfc, id.Entidade);
            Assert.Empty(id.Pendencias);
        }

        [Fact]
        public void ImportacaoPrecisaDeIndicioNoObjetoOuDeOrigemIfc()
        {
            L.IdentidadeIfc semIndicio = L.Identificar(new[] { L.EspacoIfc }, new[] { GuidIfc }, importado: false);
            Assert.False(semIndicio.Valido);
            Assert.Contains("não comprova objeto importado", semIndicio.Pendencias.Single());
            Assert.True(L.Identificar(new[] { L.EspacoIfc }, new[] { GuidIfc }, importado: false, origemIfc: true).Valido);
        }

        [Fact]
        public void ClassificacaoOuGuidAmbiguosExcluemOEspaco()
        {
            L.IdentidadeIfc duasClasses = L.Identificar(new[] { L.EspacoIfc, "IfcZone" }, new[] { GuidIfc }, importado: true);
            Assert.False(duasClasses.Valido);
            Assert.Equal("IfcSpace; IfcZone", duasClasses.Entidade);
            Assert.StartsWith("Classificação IFC conflitante", duasClasses.Pendencias.Single());

            L.IdentidadeIfc doisGuids = L.Identificar(new[] { L.EspacoIfc }, new[] { GuidIfc, OutroGuidIfc }, importado: true);
            Assert.Null(doisGuids.Guid);
            Assert.StartsWith("GUID IFC conflitante", doisGuids.Pendencias.Single());

            L.IdentidadeIfc guidInvalido = L.Identificar(new[] { L.EspacoIfc }, new[] { "abc" }, importado: true);
            Assert.StartsWith("GUID IFC da instância inválido", guidInvalido.Pendencias.Single());

            L.IdentidadeIfc semGuid = L.Identificar(new[] { L.EspacoIfc }, new string[0], importado: true);
            Assert.StartsWith("IfcSpace sem GUID IFC válido e único", semGuid.Pendencias.Single());
        }

        [Fact]
        public void ObjetoQueNaoEhEspacoNaoTemPendenciaDeEspaco()
        {
            L.IdentidadeIfc parede = L.Identificar(new[] { "IfcWall" }, new string[0], importado: true);
            Assert.False(parede.EspacoCandidato);
            Assert.False(parede.Valido);
            Assert.Empty(parede.Pendencias);
        }

        // Uma linha da prévia no formato que o coletor grava.
        private static JObject Linha(string natureza, double? area, string nome = "Sala", string fonte = L.ProjetoAtual) => new JObject
        {
            ["origem"] = new JObject { ["projetoId"] = "projeto", ["fonteId"] = fonte, ["ifcGuid"] = GuidIfc },
            ["lido"] = new JObject
            {
                ["nome"] = nome, ["numero"] = "101", ["nivel"] = "Térreo", ["unidade"] = "A1", ["faseId"] = "1", ["opcaoId"] = L.ModeloPrincipal,
                ["area"] = new JObject { ["natureza"] = natureza, ["valorM2"] = area.HasValue ? new JValue(area.Value) : JValue.CreateNull() }
            },
            ["adotado"] = new JObject { ["incluir"] = true },
            ["pendencias"] = new JArray()
        };

        [Fact]
        public void RoomERepresentacaoIfcConcordantesViramUmaLinha()
        {
            JObject room = Linha(L.AreaDoAmbienteRevit, 20.0), ifc = Linha(L.AreaLiquida, 20.00005);
            var linhas = new List<JObject> { room, ifc };
            var pendencias = new JArray();
            L.ConciliarRepresentacoes(linhas, pendencias, "Arquitetura");
            Assert.Same(room, linhas.Single());
            Assert.True(JToken.DeepEquals(ifc["lido"], room["lido"]["representacoesEquivalentes"][0]));
            Assert.True(JToken.DeepEquals(ifc["origem"], room["origem"]["representacoesEquivalentes"][0]));
            Assert.StartsWith("Arquitetura: Room e representação IFC", (string)pendencias.Single());
        }

        [Theory]
        [InlineData("Sala 2", 20.0, L.AreaLiquida)]
        [InlineData("Sala", 21.0, L.AreaLiquida)]
        [InlineData("Sala", 20.0, L.AreaBruta)]
        [InlineData("", 20.0, L.AreaLiquida)]
        public void GuidRepetidoSemConcordanciaPlenaExcluiAsDuas(string nome, double area, string natureza)
        {
            var linhas = new List<JObject> { Linha(L.AreaDoAmbienteRevit, 20.0), Linha(natureza, area, nome) };
            var pendencias = new JArray();
            L.ConciliarRepresentacoes(linhas, pendencias, "Arquitetura");
            Assert.Equal(2, linhas.Count);
            Assert.All(linhas, l => Assert.False((bool)l["adotado"]["incluir"]));
            Assert.All(linhas, l => Assert.StartsWith("GUID IFC repetido/conflitante", (string)((JArray)l["pendencias"]).Single()));
            Assert.Equal("Arquitetura: GUID IFC repetido/conflitante " + GuidIfc + "; ocorrências excluídas até revisão.", (string)pendencias.Single());
        }

        [Fact]
        public void TresOcorrenciasDoMesmoGuidNuncaSaoConciliadas()
        {
            var linhas = new List<JObject> { Linha(L.AreaDoAmbienteRevit, 20.0), Linha(L.AreaLiquida, 20.0), Linha(L.AreaLiquida, 20.0) };
            L.ConciliarRepresentacoes(linhas, new JArray(), "Arquitetura");
            Assert.Equal(3, linhas.Count);
            Assert.All(linhas, l => Assert.False((bool)l["adotado"]["incluir"]));
        }

        [Fact]
        public void LeituraDeVariasOrigensAvisaOcorrenciasDistintasEGuidRepetidoEntreElas()
        {
            Assert.Empty(L.AvisosEntreOrigens(new JArray(Linha(L.AreaLiquida, 20.0)), 1));
            var avisos = L.AvisosEntreOrigens(new JArray(Linha(L.AreaDoAmbienteRevit, 20.0), Linha(L.AreaLiquida, 20.0, fonte: "vinculo")), 2).ToList();
            Assert.Equal(2, avisos.Count);
            Assert.StartsWith("Confirme que as fontes escolhidas são ocorrências reais distintas.", avisos[0]);
            Assert.Equal("GUID IFC " + GuidIfc + " aparece em fontes distintas; confirme instâncias reais ou exclua representações equivalentes.", avisos[1]);
        }
    }
}
