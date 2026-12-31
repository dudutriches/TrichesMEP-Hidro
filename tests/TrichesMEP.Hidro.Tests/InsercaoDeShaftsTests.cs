using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O que a inserção dos shafts decide sem perguntar nada ao Revit.</summary>
    public sealed class InsercaoDeShaftsTests
    {
        private const BindingFlags Interno = BindingFlags.Static | BindingFlags.NonPublic;

        [Fact]
        public void CadaParametroDaFamiliaLevaOSeuValor()
        {
            var esperados = new Dictionary<string, object>
            {
                ["Largura"] = 530.0, ["Profundidade"] = 210.0, ["Altura"] = 2820.0, ["ComprimentoDaRota"] = 12400.0 + 5000,
                ["SobraDeQueda"] = -136.0, ["Codigo"] = "SH-02", ["Prumadas"] = "Esgoto 1001, DN 100",
                ["VigasNoCaminho"] = "1: Viga 11", ["Situacao"] = "Sugerido",
                ["Observacoes"] = "Não conferido: Pendência.\r\nDo local.\r\nDa análise.",
            };
            var dimensoes = new DimensoesDoShaft(530, 210);
            var prumada = new PrumadaDeEntrada("Esgoto 1001", RedeDaPrumada.Esgoto, new Ponto(0, 0, 0), 100, null, null);
            var local = new LocalAnalisado(
                new LocalDeShaft(new Ponto(6000, 2000, 0), new Ponto(1, 0, 0), dimensoes, "Pilar 1", 0, doUsuario: false),
                new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]),
                new[] { new Rota(new Ponto[0], 12400, -135.8, new[] { "Viga 11" }, new string[0]) },
                new Rota(new Ponto[0], 5000, 90, new string[0], new string[0]), new[] { "Do local." }, redes: 1);
            Assert.Equal(esperados, Gravar(local, prumada));
        }

        [Theory]
        [InlineData("Chuveiro 4", "lugar de Chuveiro 4")]
        [InlineData("outro canto", "outro canto de Chuveiro 4")]
        [InlineData("Meu ponto 1", "Meu ponto 1")]
        public void ObservacoesDoTipo(string nome, string descricao)
        {
            bool meuPonto = nome == "Meu ponto 1";
            var local = new LocalDeShaft(new Ponto(6000, 2000, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(530, 210),
                "Pilar 1", 0, meuPonto);
            var chuveiro = new Aparelho(TipoDeAparelho.Chuveiro, 4, new[] { local.Centro }, 1, false);
            var lugar = new LugarNoTipo(nome, meuPonto ? Array.Empty<Aparelho>() : new[] { chuveiro },
                meuPonto ? (double?)null : 0, nome == "outro canto", false, null);
            var janela = new ObstaculoDaDescida(MotivoDaDescida.Janela, "janela 1234 (ARQ)", null, "Intermediário");
            TuboDaDescida Tubo(RedeDaPrumada rede, double x) => new TuboDaDescida(rede, 100, 101.6, new Ponto(x, 2000, 0));
            var tubos = new[] { Tubo(RedeDaPrumada.Esgoto, 5880), Tubo(RedeDaPrumada.Ventilacao, 6000), Tubo(RedeDaPrumada.Pluvial, 6120) };
            var descida = new DescidaReta(null, SituacaoDaDescida.Para, 2, "Intermediário", janela, Array.Empty<ObstaculoDaDescida>(),
                tubos, 2, Array.Empty<TuboPedido>(), 344.8);
            var gravados = Gravar(new LocalAnalisado(local,
                new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                Array.Empty<Rota>(), null, new[] { "Do local." }, 0, descida, lugar));

            Assert.Equal(0.0, gravados["ComprimentoDaRota"]);
            Assert.Equal(0.0, gravados["SobraDeQueda"]);
            Assert.Equal("0", gravados["VigasNoCaminho"]);
            Assert.Equal("Esgoto, DN 100; Ventilação, DN 100; Pluvial, DN 100", gravados["Prumadas"]);
            Assert.Equal($"Sem rota: {descricao}. Reto até o teto: Intermediário (janela 1234 na frente).\r\n" +
                "Não conferido: Pendência.\r\nDo local.\r\nDa análise.", gravados["Observacoes"]);
        }

        private static Dictionary<string, object> Gravar(LocalAnalisado local, params PrumadaDeEntrada[] prumadas)
        {
            var pavimento = new PavimentoLido(12000, 15000, new[]
            {
                Placa("Piso 1", CategoriaDoPrisma.Piso, 12000, 12030), Placa("Laje 1", CategoriaDoPrisma.Laje, 14850, 15000),
            });
            var resultado = new ResultadoDaAnalise(new[] { local }, new LocalAnalisado[0], new[] { "Pendência." }, new[] { "Da análise." },
                new AlturasDoPavimento(pavimento, AlturasInformadas.Nenhuma), null);
            ShaftAInserir shaft = ShaftAInserir.Preparar(resultado.Locais, new[] { "SH-01" }, Array.Empty<ShaftExistente>(),
                resultado.AlturasDoAnalisado).Single();

            Dictionary<Guid, string> campos = Tipo("FamiliaShaft").GetFields(Interno).Where(c => c.FieldType == typeof(Guid))
                .ToDictionary(c => (Guid)c.GetValue(null), c => c.Name);
            var gravados = new Dictionary<string, object>();
            foreach (var (guid, mm) in (IEnumerable<(Guid, double)>)Chamar("Medidas", shaft)) gravados.Add(campos[guid], mm);
            foreach (var (guid, texto) in (IEnumerable<(Guid, string)>)Chamar("Textos", shaft, prumadas, resultado))
                gravados.Add(campos[guid], texto);

            Assert.Equal(campos.Count, gravados.Count); // nenhum parâmetro da família fica sem valor
            return gravados;
        }

        /// <summary>O documento do teste é nulo: uma pergunta a ele derruba o teste.</summary>
        [Fact]
        public void SemNenhumMarcadoNadaSePerguntaAoRevit() =>
            Assert.Empty((IEnumerable<object>)Chamar("Inserir", null, null, null, new LocalAnalisado[0], null, null, null));

        [Theory]
        [InlineData(0.1, 210, 2820, "largura")]
        [InlineData(530, 0.1, 2820, "profundidade")]
        [InlineData(530, 210, 0.1, "altura")]
        [InlineData(0.8, 0.8, 0.8, null)]
        public void ConfereAsTresDimensoesContraAToleranciaDoRevit(double largura, double profundidade, double altura, string menor)
        {
            var local = new LocalDeShaft(new Ponto(6000, 2000, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(largura, profundidade),
                "Pilar 1", 0, false);
            var analisado = new LocalAnalisado(local,
                new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>()),
                Array.Empty<Rota>(), null, Array.Empty<string>(), 0);
            void Conferir() => Chamar("ConferirDimensoes", analisado, altura, 0.8);
            if (menor == null) { Conferir(); return; }

            var erro = Assert.Throws<TargetInvocationException>(Conferir);
            string recusa = Assert.IsType<InvalidOperationException>(erro.InnerException).Message;
            Assert.StartsWith($"A {menor} do shaft é menor que a tolerância do Revit.", recusa);
            Assert.Contains("Pilar 1", recusa);
        }

        [Fact]
        public void ConfereOsShaftsDoNivelNaHoraDeInserirAntesDeAbrirOGrupo()
        {
            string fonte = Fonte("InsercaoDeShafts.cs");
            int grupo = fonte.IndexOf("new TransactionGroup(", StringComparison.Ordinal);
            Assert.True(grupo >= 0);
            string antes = Regex.Replace(fonte.Substring(0, grupo), @"\s+", " ");
            Assert.Contains("ShaftAInserir.Preparar(locais, codigosEmUso, FamiliaShaft.Existentes(doc, nivel),", antes);
            Assert.Contains("doc.Application.ShortCurveTolerance * Medida.MmPorPe", antes);
            Assert.Contains("ConferirDimensoes(shaft.Analisado, shaft.AlturaMm, minimoMm)", antes);
            Assert.Contains("daTransicao, FamiliaShaft.DoModelo(doc))", antes); // a reserva do mesmo aparelho pode estar em outro andar
        }

        /// <summary>Na transação que cria o shaft, um Ctrl+Z leva os dois.</summary>
        [Fact]
        public void QuemOShaftAtendeEntraNaMesmaTransacaoDele()
        {
            string fonte = Fonte("InsercaoDeShafts.cs");
            int transacao = fonte.IndexOf("OperacoesMep.EmTransacao(doc, Grupo", StringComparison.Ordinal);
            int cria = fonte.IndexOf("NewFamilyInstance(", StringComparison.Ordinal);
            int grava = fonte.IndexOf("DadosDoShaft.Gravar(novo, shaft.Identidade);", StringComparison.Ordinal);
            int confirma = fonte.IndexOf("grupo.Assimilate()", StringComparison.Ordinal);
            Assert.True(0 <= transacao && transacao < cria && cria < grava && grava < confirma);
        }

        /// <summary>Os projetos salvos guardam este esquema. Outro GUID ou outro campo perderia o que já foi gravado.</summary>
        [Fact]
        public void OEsquemaGravadoNosProjetosNaoMuda()
        {
            const BindingFlags fixo = BindingFlags.Static | BindingFlags.NonPublic;
            Assert.Equal(new Guid("f8b56a26-ee26-4cec-8a25-048889a5b2df"), Tipo("DadosDoShaft").GetField("Esquema", fixo).GetValue(null));
            Assert.Equal("QuemAtende", Tipo("DadosDoShaft").GetField("Campo", fixo).GetRawConstantValue());
            string fonte = Fonte("DadosDoShaft.cs");
            Assert.Contains("SetSchemaName(\"TrichesHidroQuemOShaftAtende\")", fonte);
            Assert.Contains("AddSimpleField(Campo, typeof(string))", fonte);
            // Todo shaft lido passa pelo dado e pela cota do nível em que está agora.
            Assert.Contains("DadosDoShaft.Ler(instancia, codigo), nivel == null ? double.NaN : ColetorDoPavimento.CotaMm(nivel)",
                Regex.Replace(Fonte("FamiliaShaft.cs"), @"\s+", " "));
        }

        private static string Fonte(string arquivo) =>
            File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "Shafts", arquivo));

        private static Prisma Placa(string nome, CategoriaDoPrisma categoria, double fundoMm, double topoMm) => new Prisma(nome, categoria,
            new RegiaoEmPlanta(new[] { new Ponto(0, 0, 0), new Ponto(10000, 0, 0), new Ponto(10000, 8000, 0), new Ponto(0, 8000, 0) }),
            fundoMm, topoMm);

        private static object Chamar(string metodo, params object[] argumentos) =>
            Tipo("InsercaoDeShafts").GetMethod(metodo, Interno).Invoke(null, argumentos);

        private static Type Tipo(string nome) =>
            Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.Shafts." + nome, true);
    }
}
