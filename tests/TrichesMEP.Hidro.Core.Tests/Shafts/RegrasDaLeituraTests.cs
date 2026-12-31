using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class RegrasDaLeituraTests
    {
        private static readonly TipoLido[] TodosOsTipos = (TipoLido[])Enum.GetValues(typeof(TipoLido));
        private static readonly TipoLido[] CorrigidosPelaClasse = { TipoLido.Generico, TipoLido.Viga, TipoLido.Parede };

        /// <summary>Menos do que qualquer medida: só a sobra da conversão de pés.</summary>
        private const double Ruido = 1e-7;

        // Classe

        [Theory]
        [InlineData("IfcOpeningElement", "IfcSlabType", "IfcOpeningElement")]
        [InlineData(null, "IfcSlabType", "IfcSlab")]
        [InlineData("", "IfcSlabType", "IfcSlab")]
        [InlineData("Exportar pelo tipo", "IfcDoorType", "IfcDoor")]
        [InlineData("IfcWallType", null, "IfcWall")]
        [InlineData("IfcSlab.FLOOR", null, "IfcSlab")]
        [InlineData("IFCSLABTYPE", null, "IFCSLAB")]
        [InlineData("IfcWallStandardCase", null, "IfcWall")]
        [InlineData("IfcSlabElementedCase", null, "IfcSlab")]
        [InlineData("", "", null)]
        [InlineData(null, null, null)]
        public void ClasseVemDaInstanciaESemElaDoTipo(string daInstancia, string doTipo, string esperada)
        {
            Assert.Equal(esperada, RegrasDaLeitura.Classe(daInstancia, doTipo));
        }

        // Tipo

        [Theory]
        [InlineData("IfcOpeningElement")]
        [InlineData("IfcOpening")] // o que sobra de IfcOpeningStandardCase
        [InlineData("IfcSpace")]
        [InlineData("IfcDistributionPort")]
        [InlineData("IfcDistributionFlowElement")]
        [InlineData("IFCOPENINGELEMENT")]
        [InlineData("IFCSPACE")]
        [InlineData("IFCDISTRIBUTIONPORT")]
        public void VazioAmbienteERedeSaemEmQualquerCategoria(string classe)
        {
            Assert.All(TodosOsTipos, daCategoria => Assert.Null(RegrasDaLeitura.Tipo(daCategoria, classe)));
        }

        [Theory]
        [InlineData("IfcSlab", TipoLido.Piso)]
        [InlineData("IfcBeam", TipoLido.Viga)]
        [InlineData("IfcMember", TipoLido.Barra)]
        [InlineData("IfcColumn", TipoLido.PilarEstrutural)]
        [InlineData("IfcWall", TipoLido.Parede)]
        [InlineData("IfcDoor", TipoLido.Vao)]
        [InlineData("IfcWindow", TipoLido.Vao)]
        [InlineData("IfcPlate", TipoLido.Vao)]
        [InlineData("IfcCurtainWall", TipoLido.Vao)]
        [InlineData("IfcStairFlight", TipoLido.Escada)]
        [InlineData("IFCSLAB", TipoLido.Piso)]
        public void ClasseCorrigeGenericoVigaEParedeENasOutrasValeACategoria(string classe, TipoLido daClasse)
        {
            Assert.All(CorrigidosPelaClasse, daCategoria => Assert.Equal(daClasse, RegrasDaLeitura.Tipo(daCategoria, classe)));
            Assert.All(TodosOsTipos.Except(CorrigidosPelaClasse).Except(new[] { TipoLido.Fundacao }),
                daCategoria => Assert.Equal(daCategoria, RegrasDaLeitura.Tipo(daCategoria, classe)));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("IfcBuildingElementProxy")]
        [InlineData("IfcSpaceHeater")] // não é o ambiente
        public void ClasseQueNaoDizOTipoDeixaACategoria(string classe)
        {
            Assert.All(TodosOsTipos.Except(new[] { TipoLido.Fundacao }),
                daCategoria => Assert.Equal(daCategoria, RegrasDaLeitura.Tipo(daCategoria, classe)));
        }

        [Theory]
        [InlineData("IfcSlab", TipoLido.Piso)]
        [InlineData("IfcFooting", null)]
        [InlineData("IfcBeam", null)]
        [InlineData(null, null)]
        public void FundacaoSoFicaComClasseDeLaje(string classe, TipoLido? esperado)
        {
            Assert.Equal(esperado, RegrasDaLeitura.Tipo(TipoLido.Fundacao, classe));
        }

        /// <summary>As variantes do IFC4 são a mesma classe. O vínculo do Revit põe quase todas em modelo genérico.</summary>
        [Theory]
        [InlineData("IfcSlabStandardCase", TipoLido.Piso)]
        [InlineData("IfcSlabElementedCase", TipoLido.Piso)]
        [InlineData("IfcWallStandardCase", TipoLido.Parede)]
        [InlineData("IfcWallElementedCase", TipoLido.Parede)]
        [InlineData("IfcBeamStandardCase", TipoLido.Viga)]
        [InlineData("IfcColumnStandardCase", TipoLido.PilarEstrutural)]
        [InlineData("IfcOpeningStandardCase", null)]
        public void VarianteDoIfc4EhLidaComoAClasseDela(string classe, TipoLido? esperado)
        {
            Assert.Equal(esperado, RegrasDaLeitura.Tipo(TipoLido.Generico, RegrasDaLeitura.Classe(classe, null)));
        }

        // Categorias

        private static string Lidas(PapelDaFonte papel, TipoLido tipo, bool? estrutural, double espessuraMm = 150) =>
            string.Join(", ", RegrasDaLeitura.Categorias(papel, tipo, estrutural, espessuraMm));

        [Theory]
        // tipo, Arq, Est e, em ArqEEst: sem dizer se é estrutural, estrutural e não estrutural
        [InlineData(TipoLido.Piso, "Piso", "Laje", "LajeSuposta, Piso", "Laje, Piso", "LajeSuposta, Piso")]
        [InlineData(TipoLido.Viga, "", "Viga", "Viga", "Viga", "Viga")]
        [InlineData(TipoLido.Barra, "", "Viga", "", "", "")]
        [InlineData(TipoLido.PilarEstrutural, "", "Pilar", "Pilar", "Pilar", "Pilar")]
        [InlineData(TipoLido.PilarArquitetonico, "Pilar", "Pilar", "Pilar", "Pilar", "Pilar")]
        [InlineData(TipoLido.Parede, "ParedeLeve", "ParedeEstrutural", "ParedeLeve", "ParedeEstrutural", "ParedeLeve")]
        [InlineData(TipoLido.Vao, "PortaOuJanela", "", "PortaOuJanela", "PortaOuJanela", "PortaOuJanela")]
        [InlineData(TipoLido.Forro, "Forro", "", "Forro", "Forro", "Forro")]
        [InlineData(TipoLido.Escada, "Escada", "Escada", "Escada", "Escada", "Escada")]
        [InlineData(TipoLido.Rampa, "", "Laje", "Laje", "Laje", "Laje")]
        [InlineData(TipoLido.Generico, "", "NaoClassificado", "", "", "")]
        [InlineData(TipoLido.Fundacao, "", "", "", "", "")]
        [InlineData(TipoLido.Vaga, "", "", "", "", "")]
        [InlineData(TipoLido.Telhado, "", "", "", "", "")]
        public void CadaPapelLeASuaColunaDaTabela(TipoLido tipo, string daArq, string daEst, string semDizer, string estrutural,
            string naoEstrutural)
        {
            foreach (bool? valor in new bool?[] { null, true, false })
            {
                Assert.Equal(daArq, Lidas(PapelDaFonte.Arq, tipo, valor));
                Assert.Equal(daEst, Lidas(PapelDaFonte.Est, tipo, valor));
                Assert.Equal("", Lidas(PapelDaFonte.Ignorar, tipo, valor));
            }
            Assert.Equal(semDizer, Lidas(PapelDaFonte.ArqEEst, tipo, null));
            Assert.Equal(estrutural, Lidas(PapelDaFonte.ArqEEst, tipo, true));
            Assert.Equal(naoEstrutural, Lidas(PapelDaFonte.ArqEEst, tipo, false));
            // o leitor pergunta antes de medir o elemento: a resposta tem de ser a da tabela
            Assert.All((PapelDaFonte[])Enum.GetValues(typeof(PapelDaFonte)),
                papel => Assert.Equal(Lidas(papel, tipo, null) != "", RegrasDaLeitura.Le(papel, tipo)));
        }

        [Theory]
        [InlineData(null, 70 - Ruido, "LajeSuposta, Piso")]
        [InlineData(null, 69.9, "Piso")]
        [InlineData(null, 69.999, "Piso")]
        [InlineData(false, 70 - Ruido, "LajeSuposta, Piso")]
        [InlineData(false, 69.9, "Piso")]
        [InlineData(true, 70 - Ruido, "Laje, Piso")]
        [InlineData(true, 69.9, "LajeSuposta, Piso")] // há arquivo que declara estrutural até o revestimento
        public void PisoComMenosDe70MmSoPodeSerLajeSeOModeloODizEstrutural(bool? estrutural, double espessuraMm, string esperadas)
        {
            Assert.Equal(esperadas, Lidas(PapelDaFonte.ArqEEst, TipoLido.Piso, estrutural, espessuraMm));
            // nas outras fontes, a espessura não decide
            Assert.Equal("Laje", Lidas(PapelDaFonte.Est, TipoLido.Piso, estrutural, espessuraMm));
            Assert.Equal("Piso", Lidas(PapelDaFonte.Arq, TipoLido.Piso, estrutural, espessuraMm));
        }

        /// <summary>A leitura fica com o primeiro preenchido: a instância antes do tipo e, em cada um, o nome do importador do Revit
        /// 2023 antes do nome do IFC for Revit, da versão 23.1 em diante.</summary>
        [Theory]
        [InlineData(TipoLido.Piso, "Pset_SlabCommon")]
        [InlineData(TipoLido.Parede, "Pset_WallCommon")]
        public void ParametroEstruturalEhODoConjuntoDaClasse(TipoLido tipo, string conjunto)
        {
            Assert.Equal(new[]
            {
                ($"LoadBearing({conjunto})", false), ($"{conjunto}.LoadBearing", false),
                ($"LoadBearing({conjunto} Type)", true), ($"{conjunto}.LoadBearing Type", true),
            }, RegrasDaLeitura.ParametrosEstruturais(tipo));
        }

        [Fact]
        public void SoPisoEParedePrecisamDizerSeSaoEstruturais()
        {
            Assert.All(TodosOsTipos.Except(new[] { TipoLido.Piso, TipoLido.Parede }),
                tipo => Assert.Empty(RegrasDaLeitura.ParametrosEstruturais(tipo)));
        }

        /// <summary>A estrutura que o papel não lê sai num aviso, que diz a causa e o que fazer.</summary>
        [Theory]
        [InlineData(PapelDaFonte.Arq, TipoLido.Viga, "escolha ARQ e EST")]
        [InlineData(PapelDaFonte.Arq, TipoLido.PilarEstrutural, "escolha ARQ e EST")]
        [InlineData(PapelDaFonte.Arq, TipoLido.Rampa, "escolha ARQ e EST")]
        [InlineData(PapelDaFonte.Est, TipoLido.Telhado, "confira ali a altura e o contorno")]
        [InlineData(PapelDaFonte.ArqEEst, TipoLido.Telhado, "confira ali a altura e o contorno")]
        [InlineData(PapelDaFonte.ArqEEst, TipoLido.Generico, "marque a área dele em Sem shaft e sem tubo")]
        // da outra disciplina: o telhado, na arquitetura, e o forro, na estrutura
        [InlineData(PapelDaFonte.Arq, TipoLido.Telhado, null)]
        [InlineData(PapelDaFonte.Arq, TipoLido.Generico, null)]
        [InlineData(PapelDaFonte.Est, TipoLido.Forro, null)]
        public void EstruturaQueOPapelNaoLeTemAviso(PapelDaFonte papel, TipoLido tipo, string trecho)
        {
            string aviso = RegrasDaLeitura.NaoLido(papel, tipo);
            if (trecho == null) Assert.Null(aviso);
            else Assert.Contains(trecho, aviso);
        }

        [Fact]
        public void OQueOPapelLeNaoTemAvisoDeNaoLido()
        {
            foreach (PapelDaFonte papel in Enum.GetValues(typeof(PapelDaFonte)))
                Assert.All(TodosOsTipos.Where(tipo => RegrasDaLeitura.Le(papel, tipo)),
                    tipo => Assert.Null(RegrasDaLeitura.NaoLido(papel, tipo)));
        }

        // Referência

        [Theory]
        [InlineData(CategoriaDoPrisma.Laje, "Laje 1234")]
        [InlineData(CategoriaDoPrisma.LajeSuposta, "Laje 1234")]
        [InlineData(CategoriaDoPrisma.Viga, "Viga 1234")]
        [InlineData(CategoriaDoPrisma.Pilar, "Pilar 1234")]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural, "Parede 1234")]
        [InlineData(CategoriaDoPrisma.ParedeLeve, "Parede 1234")]
        [InlineData(CategoriaDoPrisma.Piso, "Piso 1234")]
        [InlineData(CategoriaDoPrisma.Forro, "Forro 1234")]
        [InlineData(CategoriaDoPrisma.PortaOuJanela, "Porta ou janela 1234")]
        [InlineData(CategoriaDoPrisma.Escada, "Escada 1234")]
        [InlineData(CategoriaDoPrisma.NaoClassificado, "Elemento 1234")]
        public void ReferenciaDizOQueOElementoEh(CategoriaDoPrisma categoria, string esperada)
        {
            Assert.Equal(esperada, RegrasDaLeitura.Referencia(categoria, "1234", 1, null));
        }

        [Fact]
        public void TodaCategoriaTemNomeNaReferencia()
        {
            Assert.All((CategoriaDoPrisma[])Enum.GetValues(typeof(CategoriaDoPrisma)),
                categoria => Assert.EndsWith(" 1234", RegrasDaLeitura.Referencia(categoria, "1234", 1, null)));
        }

        [Theory]
        [InlineData(1, null, "Pilar 1234")]
        [InlineData(1, "Estrutura", "Pilar 1234 (Estrutura)")]
        [InlineData(2, null, "Pilar 1234, parte 2")]
        [InlineData(2, "Estrutura", "Pilar 1234, parte 2 (Estrutura)")]
        public void ReferenciaMostraAParteDaSegundaEmDianteEONomeDoVinculo(int parte, string fonte, string esperada)
        {
            Assert.Equal(esperada, RegrasDaLeitura.Referencia(CategoriaDoPrisma.Pilar, "1234", parte, fonte));
        }

        [Theory]
        [InlineData("Laje 1234", "Laje 1234")]
        [InlineData("Laje 1234, parte 2", "Laje 1234")]
        [InlineData("Laje 1234, parte 12 (Estrutura)", "Laje 1234 (Estrutura)")]
        [InlineData("Porta ou janela 1234, parte 2 (Bloco A, parte 2)", "Porta ou janela 1234 (Bloco A, parte 2)")] // o nome do vínculo fica
        public void ReferenciaSemAParteEhADoElemento(string referencia, string esperada)
        {
            Assert.Equal(esperada, RegrasDaLeitura.SemParte(referencia));
        }

        [Theory]
        [InlineData(TipoDePeca.Lavatorio, "1234", "ARQ", "Lavatório 1234 (ARQ)")]
        [InlineData(TipoDePeca.Box, "9", null, "Vidro de box 9")]
        [InlineData(TipoDePeca.Chuveiro, "7", null, "Chuveiro 7")]
        public void ReferenciaDaPecaDizOQueElaEh(TipoDePeca peca, string id, string fonte, string esperada)
        {
            Assert.Equal(esperada, RegrasDaLeitura.Referencia(peca, id, fonte));
        }

        // Peça

        /// <param name="daCategoria">Nulo na categoria que a análise não lê, como a da louça.</param>
        private static TipoDePeca Peca(TipoLido? daCategoria, string classe, string nome) =>
            RegrasDaLeitura.Peca(PapelDaFonte.Arq, daCategoria, classe, nome, null);

        [Theory]
        [InlineData(PapelDaFonte.Arq, TipoDePeca.Chuveiro)]
        [InlineData(PapelDaFonte.ArqEEst, TipoDePeca.Chuveiro)]
        [InlineData(PapelDaFonte.Est, TipoDePeca.Nenhuma)] // lá, o modelo genérico é obstáculo com qualquer nome
        [InlineData(PapelDaFonte.Ignorar, TipoDePeca.Nenhuma)]
        public void PecaSoEmFonteDeArquitetura(PapelDaFonte papel, TipoDePeca esperada)
        {
            Assert.Equal(esperada, RegrasDaLeitura.Peca(papel, TipoLido.Generico, null, "Chuveiro", null));
            Assert.Equal(esperada, RegrasDaLeitura.Peca(papel, null, "IfcFlowTerminal", "123456", "Chuveiro"));
        }

        [Theory]
        [InlineData(TipoLido.Vao, null)]
        [InlineData(TipoLido.Parede, null)]
        [InlineData(TipoLido.Generico, "IfcDoor")]
        [InlineData(TipoLido.Generico, "IfcWall")]
        public void VaoEParedeSoReconhecemBox(TipoLido daCategoria, string classe)
        {
            Assert.Equal(TipoDePeca.Nenhuma, Peca(daCategoria, classe, "Porta do tanque"));
            Assert.Equal(TipoDePeca.Box, Peca(daCategoria, classe, "Box de vidro"));
        }

        [Theory]
        [InlineData(TipoLido.Piso, null)]
        [InlineData(TipoLido.Generico, "IfcSlab")]
        public void PisoComBoxNoNomeContinuaPiso(TipoLido daCategoria, string classe)
        {
            Assert.Equal(TipoDePeca.Nenhuma, Peca(daCategoria, classe, "Porcelanato box"));
        }

        [Fact]
        public void ForroEscadaEstruturaTelhadoEVagaNaoSaoPeca()
        {
            Assert.All(TodosOsTipos.Except(new[] { TipoLido.Generico, TipoLido.Vao, TipoLido.Parede }), daCategoria =>
            {
                Assert.Equal(TipoDePeca.Nenhuma, Peca(daCategoria, null, "Box"));
                Assert.Equal(TipoDePeca.Nenhuma, Peca(daCategoria, null, "Chuveiro"));
            });
        }

        [Fact]
        public void ClasseDeRedeNaoEscondeAPeca()
        {
            Assert.Equal(TipoDePeca.Tanque, Peca(null, "IfcDistributionElement", "Tanque"));
            Assert.Equal(TipoDePeca.Tanque, Peca(TipoLido.Generico, "IfcDistributionElement", "Tanque"));
        }

        [Theory]
        [InlineData("IfcOpeningElement")]
        [InlineData("IFCOPENINGELEMENT")]
        [InlineData("IfcSpace")]
        [InlineData("IFCSPACE")]
        public void VazioEAmbienteNaoSaoPeca(string classe)
        {
            Assert.Equal(TipoDePeca.Nenhuma, Peca(null, classe, "Chuveiro"));
            Assert.Equal(TipoDePeca.Nenhuma, Peca(TipoLido.Generico, classe, "Chuveiro"));
        }

        private static readonly RegiaoEmPlanta Corpo = new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 300, 300));

        [Fact]
        public void ArmarioSoEmArquiteturaESemClasseDeRede()
        {
            Assert.Equal(TipoDePeca.Armario, RegrasDaLeitura.Peca(PapelDaFonte.Arq, null, null, "Armário", null));
            Assert.Equal(TipoDePeca.Armario, RegrasDaLeitura.Peca(PapelDaFonte.ArqEEst, TipoLido.Generico, "IfcFurniture", "Roupeiro", null));
            Assert.Equal(TipoDePeca.Nenhuma, RegrasDaLeitura.Peca(PapelDaFonte.Est, TipoLido.Generico, null, "Armário", null));
            Assert.Equal(TipoDePeca.Nenhuma, RegrasDaLeitura.Peca(PapelDaFonte.Arq, null, "IfcDistributionElement", "Armário", null));
            Assert.Equal("Armário 17 (ARQ)", RegrasDaLeitura.Referencia(TipoDePeca.Armario, "17", "ARQ"));
        }

        [Fact]
        public void FrenteDoArmarioPrecisaDeDirecaoConfiavelNaPlanta()
        {
            Ponto? Frente(Ponto? v) => new PecaLida(TipoDePeca.Armario, Corpo, 0, 2100, "Armário", v).Frente;
            Ponto frente = Frente(new Ponto(-3, 4, 0)).Value;
            Assert.Equal(-0.6, frente.X, 8);
            Assert.Equal(0.8, frente.Y, 8);
            Assert.Equal(0, frente.Z);
            Assert.Null(new PecaLida(TipoDePeca.Armario, Corpo, 0, 2100, "Armário").Frente);
            Assert.Null(Frente(new Ponto(0, 0, 0)));
            Assert.Null(Frente(new Ponto(1e-8, 0, 1)));
            Assert.Null(Frente(new Ponto(double.NaN, 1, 0)));
        }

        [Fact]
        public void PecaEDoPavimentoDoMeioDaAlturaDela()
        {
            const double acimaMm = NivelMm + 3000;
            PecaLida ComOMeioEm(double meioMm) =>
                new PecaLida(TipoDePeca.Chuveiro, Corpo, meioMm - 100, meioMm + 100, "Chuveiro 1");
            PecaLida noPiso = ComOMeioEm(NivelMm - 100), deBaixo = ComOMeioEm(NivelMm - 101),
                deCima = ComOMeioEm(acimaMm - 100), juntoDoTeto = ComOMeioEm(acimaMm - 101);

            Assert.Equal(new[] { noPiso, juntoDoTeto },
                PecaLida.DoPavimento(new[] { noPiso, deBaixo, deCima, juntoDoTeto }, NivelMm, acimaMm));
            // no limite a menos do ruído, a peça nem some nem conta nos dois pavimentos
            PecaLida[] comRuido = { ComOMeioEm(acimaMm - 100 - Ruido), ComOMeioEm(acimaMm - 100 + Ruido) };
            Assert.Empty(PecaLida.DoPavimento(comRuido, NivelMm, acimaMm));
            Assert.Equal(comRuido, PecaLida.DoPavimento(comRuido, acimaMm, acimaMm + 3000));
        }

        [Fact]
        public void PecaLidaRecusaOQueNaoTemTipoCorpoNemAltura()
        {
            void AssertRecusa(TipoDePeca tipo, RegiaoEmPlanta corpo, double fundoMm, double topoMm) =>
                Assert.Throws<ArgumentException>(() => new PecaLida(tipo, corpo, fundoMm, topoMm, "Chuveiro 1"));

            AssertRecusa(TipoDePeca.Nenhuma, Corpo, 0, 900);
            AssertRecusa(TipoDePeca.Chuveiro, null, 0, 900);
            AssertRecusa(TipoDePeca.Chuveiro, Corpo, 900, 899);
            AssertRecusa(TipoDePeca.Chuveiro, Corpo, double.NaN, 900);
            AssertRecusa(TipoDePeca.Chuveiro, Corpo, 0, double.PositiveInfinity);
            Assert.Null(Record.Exception(() => new PecaLida(TipoDePeca.Chuveiro, Corpo, 900, 900, "Chuveiro 1")));
        }

        // Vaga

        [Theory]
        [InlineData("Vaga Garagem 25x50:Comum:1", true)]
        [InlineData("VAGA:PCD:2", true)]
        [InlineData("Garagem_vaga_dupla", true)]
        [InlineData("PlacaVagaExclusiva-Vaga Idoso-2", true)] // sem os dois-pontos, quem separa a placa é o tamanho
        [InlineData("PlacaVagaExclusiva:Vaga Idoso:2", false)]
        [InlineData("Vagas:Comum:1", false)]
        [InlineData("SemVaga:Comum:1", false)]
        [InlineData("Vaga2:Comum:1", false)]
        [InlineData("2vaga:Comum:1", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void VagaEhAPalavraInteiraNoNomeDaFamilia(string nomeIfc, bool esperado)
        {
            Assert.Equal(esperado, RegrasDaLeitura.EhVaga(nomeIfc));
        }

        private const double NivelMm = 6300;

        private static Ponto[] Parte(double x0, double y0, double x1, double y1, double acimaDoNivelMm) =>
            PredioFicticio.Retangulo(x0, y0, x1, y1).Select(p => new Ponto(p.X, p.Y, NivelMm + acimaDoNivelMm)).ToArray();

        [Fact]
        public void VagaComCarroContaRecuada20MmDeCadaLado()
        {
            Ponto[][] partes =
            {
                Parte(0, 0, 100, 5000, 0), Parte(2400, 0, 2500, 5000, 0), Parte(100, 4900, 2400, 5000, 0),
                Parte(400, 300, 2100, 4600, 0).Concat(Parte(400, 300, 2100, 4600, 1500)).ToArray(), // o carro, do piso a 1,5 m
            };
            ContornosEmPlantaTests.AssertContorno(PredioFicticio.Retangulo(20, 20, 2480, 4980),
                RegrasDaLeitura.AreaDaVaga(partes, NivelMm));
        }

        [Theory]
        [InlineData(300, 50, false)]
        [InlineData(5000, 799, false)]
        [InlineData(799, 5000, false)]
        [InlineData(5000, 800 - Ruido, true)]
        [InlineData(800, 5000, true)]
        public void PlacaDeSinalizacaoNaoEhVaga(double larguraMm, double alturaMm, bool ehVaga)
        {
            Assert.Equal(ehVaga, RegrasDaLeitura.AreaDaVaga(new[] { Parte(0, 0, larguraMm, alturaMm, 0) }, NivelMm) != null);
        }

        [Theory]
        [InlineData(3000, false)]
        [InlineData(501, false)]
        [InlineData(500 + Ruido, true)]
        [InlineData(-500 - Ruido, true)]
        [InlineData(-501, false)]
        public void VagaDeOutroPavimentoNaoConta(double acimaDoNivelMm, bool conta)
        {
            // a base é o ponto mais baixo: o que a vaga tem por cima não a tira do pavimento
            Ponto[][] partes = { Parte(0, 0, 2500, 5000, acimaDoNivelMm + 2000), Parte(0, 0, 2500, 5000, acimaDoNivelMm) };
            Assert.Equal(conta, RegrasDaLeitura.AreaDaVaga(partes, NivelMm) != null);
        }

        [Fact]
        public void VagaSemPontosNaoTemArea()
        {
            Assert.Null(RegrasDaLeitura.AreaDaVaga(new Ponto[0][], NivelMm));
        }

        // Papéis

        private static IReadOnlyDictionary<TipoLido, int> Fonte(params (TipoLido Tipo, int Quantos)[] contagem) =>
            contagem.ToDictionary(c => c.Tipo, c => c.Quantos);

        private static readonly IReadOnlyDictionary<TipoLido, int> SoArquitetura = Fonte(
            (TipoLido.Piso, 40), (TipoLido.Parede, 900), (TipoLido.Vao, 500), (TipoLido.Forro, 300),
            (TipoLido.PilarArquitetonico, 12), (TipoLido.Generico, 4000));
        private static readonly IReadOnlyDictionary<TipoLido, int> SoEstrutura = Fonte(
            (TipoLido.Piso, 60), (TipoLido.Viga, 800), (TipoLido.PilarEstrutural, 350), (TipoLido.Parede, 20),
            (TipoLido.Escada, 8), (TipoLido.Vao, 0), (TipoLido.Forro, 0));

        private static void AssertPapeis(IReadOnlyDictionary<TipoLido, int>[] fontes, params PapelDaFonte[] esperados)
        {
            Assert.Equal(esperados, RegrasDaLeitura.Papeis(fontes));
        }

        [Fact]
        public void ArquiteturaEEstruturaSeparadasTemCadaUmaOSeuPapel()
        {
            AssertPapeis(new[] { SoArquitetura, SoEstrutura }, PapelDaFonte.Arq, PapelDaFonte.Est);
            AssertPapeis(new[] { SoEstrutura, SoArquitetura }, PapelDaFonte.Est, PapelDaFonte.Arq);
        }

        [Fact]
        public void ArquivoComTudoEhDasDuas()
        {
            AssertPapeis(new[] { Fonte((TipoLido.Piso, 60), (TipoLido.Viga, 800), (TipoLido.Vao, 500)) }, PapelDaFonte.ArqEEst);
            AssertPapeis(new[] { Fonte((TipoLido.PilarEstrutural, 350), (TipoLido.Forro, 300)) }, PapelDaFonte.ArqEEst);
        }

        [Fact]
        public void ModeloHidraulicoEhIgnorado()
        {
            var hidraulico = Fonte((TipoLido.Generico, 700), (TipoLido.Barra, 5), (TipoLido.Piso, 0));
            AssertPapeis(new[] { hidraulico, Fonte(), SoArquitetura },
                PapelDaFonte.Ignorar, PapelDaFonte.Ignorar, PapelDaFonte.ArqEEst);
        }

        /// <summary>O papel sugerido continua Ignorar: o projeto hidráulico não traz paredes nem lajes. As louças que só ele tem saem em
        /// aviso, e as que a arquitetura também traz, mesmo num ponto um pouco diferente, não.</summary>
        [Fact]
        public void LoucaQueSoAFonteIgnoradaTemNaoSomeCalada()
        {
            PecaLida Peca(TipoDePeca tipo, double x, string id) => new PecaLida(tipo,
                new RegiaoEmPlanta(PredioFicticio.Retangulo(x, 0, x + 600, 600)), 0, 800, id);
            var lidas = new[] { Peca(TipoDePeca.Chuveiro, 0, "da arquitetura"), Peca(TipoDePeca.Bacia, 5000, "da arquitetura") };
            var ignoradas = new[]
            {
                Peca(TipoDePeca.Chuveiro, 1000, "o mesmo"), Peca(TipoDePeca.Chuveiro, 1001, "outro"), Peca(TipoDePeca.Pia, 5000, "outro tipo"),
                Peca(TipoDePeca.Bancada, 9000, "bancada"), Peca(TipoDePeca.Box, 9000, "vidro"), Peca(TipoDePeca.Armario, 9000, "armário"),
            };
            IEnumerable<string> Faltam(params PecaLida[] daAnalise) =>
                RegrasDaLeitura.LoucasQueFaltam(ignoradas, daAnalise).Select(p => p.Referencia);
            Assert.Equal(new[] { "outro", "outro tipo" }, Faltam(lidas));
            Assert.Equal(new[] { "o mesmo", "outro", "outro tipo" }, Faltam());
            Assert.Equal("Projeto aberto: está em Ignorar e tem louças que nenhuma outra fonte trouxe. Para a análise contar com elas, " +
                "troque para ARQ em Fontes. Louças não lidas", RegrasDaLeitura.LoucasEmIgnorar("Projeto aberto"));
        }

        [Fact]
        public void VinculoDescarregadoEhDasDuasAteOUsuarioIgnorar()
        {
            AssertPapeis(new[] { null, SoEstrutura, SoArquitetura }, PapelDaFonte.ArqEEst, PapelDaFonte.Est, PapelDaFonte.Arq);
            // sozinho, ele não conta como a estrutura da outra fonte
            AssertPapeis(new[] { SoArquitetura, null }, PapelDaFonte.ArqEEst, PapelDaFonte.ArqEEst);
        }

        [Theory]
        [InlineData(TipoLido.Piso, PapelDaFonte.Arq)]
        [InlineData(TipoLido.PilarArquitetonico, PapelDaFonte.Arq)]
        [InlineData(TipoLido.Parede, PapelDaFonte.Arq)]
        [InlineData(TipoLido.Vao, PapelDaFonte.Arq)]
        [InlineData(TipoLido.Forro, PapelDaFonte.Arq)]
        [InlineData(TipoLido.Escada, PapelDaFonte.Arq)]
        [InlineData(TipoLido.Rampa, PapelDaFonte.Arq)]
        [InlineData(TipoLido.Viga, PapelDaFonte.Est)]
        [InlineData(TipoLido.PilarEstrutural, PapelDaFonte.Est)]
        [InlineData(TipoLido.Fundacao, PapelDaFonte.Ignorar)]
        [InlineData(TipoLido.Barra, PapelDaFonte.Ignorar)]
        [InlineData(TipoLido.Vaga, PapelDaFonte.Ignorar)]
        [InlineData(TipoLido.Generico, PapelDaFonte.Ignorar)]
        [InlineData(TipoLido.Telhado, PapelDaFonte.Ignorar)]
        public void UmElementoSoJaDaPapelAFonte(TipoLido tipo, PapelDaFonte esperado)
        {
            AssertPapeis(new[] { Fonte((tipo, 1)), SoEstrutura }, esperado, PapelDaFonte.Est);
        }

        // Pavimentos

        private static void AssertPavimentos(double[] esperados, IEnumerable<double> niveisMm,
            IEnumerable<(double TopoMm, double AreaM2)> pisos, double daVistaMm)
        {
            Assert.Equal(esperados, RegrasDaLeitura.Pavimentos(niveisMm, pisos.ToList(), daVistaMm));
            // na outra ordem de leitura, e com cada nível repetido
            Assert.Equal(esperados,
                RegrasDaLeitura.Pavimentos(niveisMm.Reverse().Concat(niveisMm), pisos.Reverse().ToList(), daVistaMm));
        }

        private static readonly double[] Niveis = { 0, -520, 1440, 3000, 6000, 7500 };
        private static readonly (double TopoMm, double AreaM2)[] Pisos =
            { (0, 400), (-520, 66.8), (1440, 3), (3000, 380), (6000, 14.5) };

        [Theory]
        [InlineData(0, new double[] { 0, 3000, 6000 })] // calçada e patamar saem
        [InlineData(7500, new double[] { 0, 3000, 6000, 7500 })] // sem piso, e a exatos 1,5 m do vizinho
        [InlineData(-520, new double[] { -520, 3000, 6000 })] // o da vista fica no lugar do vizinho, mesmo com menos área
        [InlineData(1440, new double[] { 1440, 3000, 6000 })] // a calçada perdeu para o térreo e não volta quando a vista o tira
        public void PavimentosSaoOsNiveisComPisoEODaVista(double daVistaMm, double[] esperados)
        {
            AssertPavimentos(esperados, Niveis, Pisos, daVistaMm);
        }

        // Um pavimento a 20 m da vista, só com estes pisos.
        private static bool EhPavimento(double nivelMm, params (double TopoMm, double AreaM2)[] pisos) =>
            RegrasDaLeitura.Pavimentos(new[] { nivelMm, nivelMm - 20000 }, pisos, nivelMm - 20000).Contains(nivelMm);

        [Fact]
        public void PavimentoTem10M2SomandoOsPisos()
        {
            Assert.True(EhPavimento(3000, (3000, 10)));
            Assert.False(EhPavimento(3000, (3000, 9.99)));
            Assert.True(EhPavimento(3000, (2950, 6), (3000, 4)));
            Assert.True(EhPavimento(3000, Enumerable.Repeat((3000.0, 0.1), 100).ToArray())); // a soma dá 9,99999999999998
        }

        [Theory]
        [InlineData(3500 + Ruido, true)]
        [InlineData(2500 - Ruido, true)]
        [InlineData(3501, false)]
        [InlineData(2499, false)]
        public void PisoContaParaONivelAAte500MmDoTopoDele(double topoMm, bool conta)
        {
            Assert.Equal(conta, EhPavimento(3000, (topoMm, 400)));
        }

        [Fact]
        public void PisoContaSoParaONivelMaisProximo()
        {
            // o topo em 480 alcança os dois níveis, mais perto do de cima; se contasse nos dois, o de baixo passaria à frente
            AssertPavimentos(new double[] { -9000, 900 }, new double[] { 0, 900 },
                new (double, double)[] { (480, 60), (0, 50) }, -9000);
            // à mesma distância dos dois, vale o de baixo, em qualquer ordem de leitura
            AssertPavimentos(new double[] { -9000, 0 }, new double[] { 0, 900 }, new (double, double)[] { (450, 60) }, -9000);
        }

        [Theory]
        [InlineData(1499, new double[] { -9000, 1499 })]
        [InlineData(1500 - Ruido, new double[] { -9000, 0, 1500 - Ruido })]
        public void DeDoisAMenosDe1500MmFicaODeMaiorArea(double deCimaMm, double[] esperados)
        {
            AssertPavimentos(esperados, new[] { 0, deCimaMm }, new[] { (0, 100), (deCimaMm, 100.5) }, -9000);
        }

        [Fact]
        public void NoEmpateDeAreaFicaONivelDeBaixo()
        {
            AssertPavimentos(new double[] { -9000, 0 }, new double[] { 0, 1000 },
                new (double, double)[] { (0, 100), (1000, 100) }, -9000);
        }

        [Fact]
        public void NivelQueJaSaiuNaoTiraOVizinho()
        {
            // o do meio perde para o de baixo e não pode levar junto o de cima, a 2 m do que ficou
            AssertPavimentos(new double[] { -9000, 0, 2000 }, new double[] { 0, 1000, 2000 },
                new (double, double)[] { (2000, 100), (1000, 200), (0, 300) }, -9000);
        }

        [Theory]
        [InlineData(3000, 3000d)]
        [InlineData(2950, 3000d)] // o osso do mesmo piso
        [InlineData(1499, 0d)]
        [InlineData(1501, 3000d)]
        [InlineData(1500, null)] // a 1,5 m dos dois
        [InlineData(4500 - Ruido, null)]
        [InlineData(-1500 + Ruido, null)]
        public void NivelAMenosDe1500MmDeUmPavimentoEDele(double nivelMm, double? esperado)
        {
            Assert.Equal(esperado, RegrasDaLeitura.PavimentoDoNivel(nivelMm, new double[] { 0, 3000 }));
        }

        [Fact]
        public void EntreDoisPavimentosONivelEDoMaisPertoENoEmpateDoPrimeiro()
        {
            Assert.Equal(2800, RegrasDaLeitura.PavimentoDoNivel(1450, new double[] { 0, 2800 }));
            Assert.Equal(0, RegrasDaLeitura.PavimentoDoNivel(1400, new[] { 0, 2800 - Ruido })); // o ruído não desempata
            Assert.Equal(2800, RegrasDaLeitura.PavimentoDoNivel(1400, new double[] { 2800, 0 }));
            Assert.Null(RegrasDaLeitura.PavimentoDoNivel(1400, new double[0]));
        }

        [Fact]
        public void SemPisoFicaSoONivelDaVista()
        {
            AssertPavimentos(new double[] { 3000 }, new double[] { 0, 3000 }, new (double, double)[0], 3000);
            AssertPavimentos(new double[] { 3000 }, new double[0], new (double, double)[] { (3000, 400) }, 3000);
        }
    }
}
