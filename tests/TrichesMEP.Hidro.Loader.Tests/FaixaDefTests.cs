using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using TrichesMEP.Hidro.Loader;
using Xunit;

namespace TrichesMEP.Hidro.Loader.Tests
{
    public sealed class FaixaDefTests : IDisposable
    {
        // Leitor da faixa: os mesmos testes do TrichesMEP, cujo FaixaDef é a mesma cópia.
        const string Exemplo = @"{
  ""aba"": ""Teste"",
  ""paineis"": [""Painel A"", ""Painel B""],
  ""botoes"": [
    { ""id"": ""Um"", ""painel"": ""Painel A"", ""texto"": ""Um"", ""formato"": ""pequeno"", ""icone"": ""um"", ""comando"": ""X.Um"", ""dica"": ""Dica um"" },
    { ""id"": ""Dois"", ""painel"": ""Painel B"", ""texto"": ""Dois"", ""formato"": ""grande"", ""icone"": ""dois"", ""comando"": ""X.Dois"", ""dica"": ""Dica dois"" }
  ]
}";

        readonly PastaTemporaria temp = new PastaTemporaria();

        public void Dispose()
        {
            temp.Dispose();
        }

        static string Botao(string id, string painel, string formato)
        {
            return "{ \"id\": \"" + id + "\", \"painel\": \"" + painel + "\", \"texto\": \"" + id
                + "\", \"formato\": \"" + formato + "\", \"comando\": \"X." + id + "\" }";
        }

        static string FaixaJson(params string[] botoes)
        {
            return "{ \"aba\": \"Teste\", \"paineis\": [\"P\"], \"botoes\": [" + string.Join(",", botoes) + "] }";
        }

        static string Item(string id, string grupo)
        {
            return "{ \"id\": \"" + id + "\", \"texto\": \"" + id + "\", \"grupo\": \"" + grupo + "\", \"comando\": \"X." + id + "\" }";
        }

        static string ListaJson(string id, params string[] itens)
        {
            return "{ \"id\": \"" + id + "\", \"painel\": \"P\", \"texto\": \"" + id + "\", \"formato\": \"lista\", \"icone\": \"l\", \"itens\": ["
                + string.Join(",", itens) + "] }";
        }

        [Fact]
        public void ListaComItensELidaComGruposEOrdem()
        {
            var def = FaixaDef.DeTexto(FaixaJson(Botao("G1", "P", "grande"),
                ListaJson("L", Item("A", "Um"), Item("B", "Um"), Item("C", "Dois"))));

            var lista = def.Botoes[1];
            Assert.Equal(FaixaDef.FormatoLista, lista.Formato);
            Assert.Equal(new[] { "A", "B", "C" }, lista.Itens.Select(i => i.Id));
            Assert.Equal(new[] { "Um", "Um", "Dois" }, lista.Itens.Select(i => i.Grupo));
            Assert.Equal("X.C", lista.Itens[2].Comando);
            Assert.Null(def.Botoes[0].Itens);
            Assert.Equal(new[] { "G1", "L" }, def.Grupos("P").Select(g => g.Single().Id));
        }

        [Fact]
        public void ListaSemItensERecusada()
        {
            var semChave = Assert.Throws<InvalidDataException>(() => FaixaDef.DeTexto(FaixaJson(
                "{ \"id\": \"L\", \"painel\": \"P\", \"texto\": \"L\", \"formato\": \"lista\" }")));
            Assert.Contains("itens", semChave.Message);
            var vazia = Assert.Throws<InvalidDataException>(() => FaixaDef.DeTexto(FaixaJson(ListaJson("L"))));
            Assert.Contains("itens", vazia.Message);
        }

        [Theory]
        [InlineData("{ \"texto\": \"A\", \"grupo\": \"G\", \"comando\": \"X.A\" }", "id")]
        [InlineData("{ \"id\": \"A\", \"grupo\": \"G\", \"comando\": \"X.A\" }", "texto")]
        [InlineData("{ \"id\": \"A\", \"texto\": \"A\", \"comando\": \"X.A\" }", "grupo")]
        [InlineData("{ \"id\": \"A\", \"texto\": \"A\", \"grupo\": \"G\" }", "comando")]
        [InlineData("{ \"id\": \"A\", \"texto\": \"A\", \"grupo\": \"G\", \"comando\": \"X.A\", \"formato\": \"grande\" }", "formato")]
        public void ItemIncompletoOuComFormatoERecusado(string item, string chave)
        {
            var ex = Assert.Throws<InvalidDataException>(() => FaixaDef.DeTexto(FaixaJson(ListaJson("L", item))));
            Assert.Contains("itens[0]." + chave, ex.Message);
        }

        [Fact]
        public void IdRepetidoEntreBotaoEItemERecusado()
        {
            var ex = Assert.Throws<InvalidDataException>(() => FaixaDef.DeTexto(FaixaJson(
                Botao("A", "P", "grande"), ListaJson("L", Item("A", "Um")))));
            Assert.Contains("id repetido: A", ex.Message);
        }

        [Fact]
        public void ComandosIncluiItensDasListas()
        {
            var def = FaixaDef.DeTexto(FaixaJson(Botao("G1", "P", "grande"),
                ListaJson("L", Item("A", "Um"), Item("B", "Dois")), Botao("P1", "P", "pequeno")));

            Assert.Equal(new[] { "G1", "A", "B", "P1" }, def.Comandos().Select(b => b.Id));
            Assert.Equal("X.B", def.ComandoDe("B"));
        }

        [Fact]
        public void Ler_ArquivoValido_LeAbaPaineisEBotoesNaOrdem()
        {
            var arquivo = Path.Combine(temp.Caminho, "faixa.json");
            File.WriteAllText(arquivo, Exemplo);

            var def = FaixaDef.Ler(arquivo);

            Assert.Equal("Teste", def.Aba);
            Assert.Equal(new[] { "Painel A", "Painel B" }, def.Paineis);
            Assert.Equal(new[] { "Um", "Dois" }, def.Botoes.Select(b => b.Id));
            var um = def.Botoes[0];
            Assert.Equal("Painel A", um.Painel);
            Assert.Equal("Um", um.Texto);
            Assert.Equal("pequeno", um.Formato);
            Assert.Equal("um", um.Icone);
            Assert.Equal("X.Um", um.Comando);
            Assert.Equal("Dica um", um.Dica);
        }

        [Fact]
        public void DeTexto_ChavesComMaiusculas_SaoAceitas()
        {
            var def = FaixaDef.DeTexto(
                "{ \"Aba\": \"Teste\", \"Paineis\": [\"P\"], \"Botoes\": [ { \"Id\": \"Um\", \"Painel\": \"P\", \"Texto\": \"Um\", \"Formato\": \"grande\", \"Comando\": \"X.Um\" } ] }");
            Assert.Equal("Teste", def.Aba);
            Assert.Equal("X.Um", def.Botoes.Single().Comando);
        }

        [Fact]
        public void DeTexto_SemDicaNemIcone_UsaTextoVazio()
        {
            var botao = FaixaDef.DeTexto(FaixaJson(Botao("Um", "P", "grande"))).Botoes.Single();
            Assert.Equal("", botao.Dica);
            Assert.Equal("", botao.Icone);
        }

        [Fact]
        public void DeTexto_JsonMalFormado_LancaInvalidData()
        {
            var ex = Assert.Throws<InvalidDataException>(() => FaixaDef.DeTexto("{ \"aba\": "));
            Assert.StartsWith("faixa.json inválido", ex.Message);
        }

        [Fact]
        public void DeTexto_SemAba_LancaInvalidData()
        {
            var ex = Assert.Throws<InvalidDataException>(() => FaixaDef.DeTexto("{ \"paineis\": [\"P\"], \"botoes\": [] }"));
            Assert.Contains("aba", ex.Message);
        }

        [Fact]
        public void DeTexto_FormatoDesconhecido_LancaInvalidData()
        {
            var ex = Assert.Throws<InvalidDataException>(() => FaixaDef.DeTexto(FaixaJson(Botao("Um", "P", "medio"))));
            Assert.Contains("formato", ex.Message);
        }

        [Fact]
        public void DeTexto_PainelForaDaLista_LancaInvalidData()
        {
            var ex = Assert.Throws<InvalidDataException>(() => FaixaDef.DeTexto(FaixaJson(Botao("Um", "Outro", "grande"))));
            Assert.Contains("Outro", ex.Message);
        }

        [Fact]
        public void DeTexto_IdRepetido_LancaInvalidData()
        {
            var ex = Assert.Throws<InvalidDataException>(
                () => FaixaDef.DeTexto(FaixaJson(Botao("Um", "P", "grande"), Botao("Um", "P", "grande"))));
            Assert.Contains("id repetido", ex.Message);
        }

        [Fact]
        public void Grupos_PequenosConsecutivosEmPilhasDeAteTresEGrandesSozinhos()
        {
            var def = FaixaDef.DeTexto(FaixaJson(
                Botao("P1", "P", "pequeno"), Botao("P2", "P", "pequeno"), Botao("G1", "P", "grande"),
                Botao("P3", "P", "pequeno"), Botao("P4", "P", "pequeno"), Botao("P5", "P", "pequeno"),
                Botao("P6", "P", "pequeno")));

            var grupos = def.Grupos("P").Select(g => string.Join("+", g.Select(b => b.Id))).ToArray();

            Assert.Equal(new[] { "P1+P2", "G1", "P3+P4+P5", "P6" }, grupos);
        }

        [Fact]
        public void ComandoDe_IdDoArquivo_DevolveOComandoDoArquivo()
        {
            var def = FaixaDef.DeTexto(Exemplo);
            Assert.Equal("X.Dois", def.ComandoDe("Dois"));
        }

        [Fact]
        public void ComandoDe_IdForaDoArquivo_DevolveOComandoPadraoDaVersao()
        {
            var def = FaixaDef.DeTexto(Exemplo);
            Assert.Equal("TrichesMEP.Hidro.Comandos.Outro", def.ComandoDe("Outro"));
        }

        [Fact]
        public void DaVersao_SemCurrentTxt_DevolveOEmbutidoSemIconesEOErro()
        {
            string pastaIcones;
            Exception erro;

            var def = FaixaDef.DaVersao(new VersaoAtiva(temp.Caminho), out pastaIcones, out erro);

            Assert.Equal(FaixaDef.Padrao().Botoes.Count, def.Botoes.Count);
            Assert.Null(pastaIcones);
            Assert.IsType<VersaoNaoEncontradaException>(erro);
        }

        [Fact]
        public void DaVersao_VersaoComFaixaJson_LeOArquivoDaVersaoEAPastaIcons()
        {
            var pasta = Path.Combine(temp.Caminho, "versoes", "1.0.0_20261014");
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, VersaoAtiva.DllPrincipal), "x");
            File.WriteAllText(Path.Combine(pasta, VersaoAtiva.DllCore), "x");
            File.WriteAllText(Path.Combine(pasta, "faixa.json"), Exemplo);
            File.WriteAllText(Path.Combine(temp.Caminho, "current.txt"), "1.0.0_20261014");
            string pastaIcones;
            Exception erro;

            var def = FaixaDef.DaVersao(new VersaoAtiva(temp.Caminho), out pastaIcones, out erro);

            Assert.Null(erro);
            Assert.Equal("Teste", def.Aba);
            Assert.Equal(Path.Combine(pasta, "Icons"), pastaIcones);
        }

        [Fact]
        public void DaVersao_VersaoSemFaixaJson_DevolveOEmbutidoComOsIconesDaVersao()
        {
            var pasta = Path.Combine(temp.Caminho, "versoes", "1.0.0_20261014");
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, VersaoAtiva.DllPrincipal), "x");
            File.WriteAllText(Path.Combine(pasta, VersaoAtiva.DllCore), "x");
            File.WriteAllText(Path.Combine(temp.Caminho, "current.txt"), "1.0.0_20261014");
            string pastaIcones;
            Exception erro;

            var def = FaixaDef.DaVersao(new VersaoAtiva(temp.Caminho), out pastaIcones, out erro);

            Assert.IsType<FileNotFoundException>(erro);
            Assert.Equal("TrichesMEP Hidro", def.Aba);
            Assert.Equal(Path.Combine(pasta, "Icons"), pastaIcones);
        }

        [Theory]
        [InlineData("estudos-preliminares", 128)]
        [InlineData("relatorio", 128)]
        [InlineData("tracar-ramal", 128)]
        [InlineData("estudos-preliminares", 32)]
        public void IconeGrandeCabeEm32DipSemPerderPixelsOuAlpha(string nome, int tamanho)
        {
            string pasta = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "Icons");
            var original = (BitmapSource)Faixa.Icone(pasta, nome, tamanho);
            double larguraOriginal = original.Width, dpiOriginal = original.DpiX;
            var ajustar = typeof(Faixa).GetMethod("IconeGrande", BindingFlags.NonPublic | BindingFlags.Static);
            var grande = (BitmapSource)ajustar.Invoke(null, new object[] { original });

            Assert.Equal(tamanho, grande.PixelWidth);
            Assert.Equal(tamanho, grande.PixelHeight);
            Assert.Equal(32.0, grande.Width, 8);
            Assert.Equal(32.0, grande.Height, 8);
            Assert.Equal(tamanho * 3.0, grande.DpiX, 8);
            Assert.Equal(tamanho * 3.0, grande.DpiY, 8);
            Assert.Equal(original.Format, grande.Format);
            Assert.True(grande.IsFrozen);
            int stride = (original.PixelWidth * original.Format.BitsPerPixel + 7) / 8;
            byte[] antes = new byte[stride * original.PixelHeight], depois = new byte[antes.Length];
            original.CopyPixels(antes, stride, 0);
            grande.CopyPixels(depois, stride, 0);
            Assert.Equal(antes, depois);
            // A imagem original continua disponível ao tooltip com sua dimensão lógica e DPI originais.
            Assert.Equal(larguraOriginal, original.Width);
            Assert.Equal(dpiOriginal, original.DpiX);
        }

        [Fact]
        public void CadaIconeDaFaixaTemOsTresTamanhos()
        {
            string raiz = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro");
            var def = FaixaDef.Ler(Path.Combine(raiz, "faixa.json"));
            // Botoes traz a lista; Comandos() traz os itens dela.
            var ausentes = def.Botoes.Concat(def.Comandos()).Select(b => b.Icone).Where(i => i != null).Distinct()
                .SelectMany(i => new[] { 16, 32, 128 }.Select(t => i + "_" + t + ".png"))
                .Where(a => !File.Exists(Path.Combine(raiz, "Icons", a)));
            Assert.Empty(ausentes);
        }

        [Fact]
        public void LarguraGrandeAmpliaAreaDoBotaoSemCortarRotulos()
        {
            double largura = (double)typeof(FaixaDef).Assembly.GetType("TrichesMEP.Hidro.Loader.EspacamentoFaixa", true)
                .GetField("LarguraGrande", BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue();
            var fonte = new Typeface("Segoe UI");
            double maior = FaixaDef.Padrao().Botoes.Where(b => b.Formato != FaixaDef.FormatoPequeno)
                .SelectMany(b => b.Texto.Split('\n'))
                .Max(linha => new FormattedText(linha, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    fonte, 12, Brushes.Black, 1.0).WidthIncludingTrailingWhitespace);
            // Ao menos 16 DIP por lado; os três comandos mantêm a mesma área ampliada de clique.
            Assert.InRange(largura - maior, 32, 48);
        }

        [Fact]
        public void FallbackMostraSomenteOsComandosHidrossanitarios()
        {
            var faixa = FaixaDef.Padrao();
            Assert.Equal("TrichesMEP Hidro", faixa.Aba);
            var ids = faixa.Botoes.Select(b => b.Id).ToArray();
            Assert.Equal(new[] { "EstudosPreliminares", "DiagnosticoRede", "TracarRamal", "OneClickModelling", "VentilarRamal", "FerramentasMep" }, ids);
            Assert.Equal(new[] { "Estudos Preliminares", "Redes", "Modelagem" }, faixa.Paineis);
            Assert.All(faixa.Botoes.Where(b => b.Formato != FaixaDef.FormatoLista),
                botao => Assert.Equal(FaixaDef.PrefixoComando + botao.Id, botao.Comando));
            var lista = faixa.Botoes.Single(b => b.Formato == FaixaDef.FormatoLista);
            Assert.Equal(("Modelagem", "Ferramentas\nMEP", "ferramentas-mep"), (lista.Painel, lista.Texto, lista.Icone));
            Assert.Equal(23, lista.Itens.Count);
            Assert.Equal(new[] { "Conectar", "Ramal", "Conexões", "Sistema" }, lista.Itens.Select(i => i.Grupo).Distinct());
            // O embutido já aponta para o comando final de cada item; o faixa.json da versão pode usar EmBreve.
            Assert.All(lista.Itens, item => Assert.Equal(FaixaDef.PrefixoComando + "FerramentasMep." + item.Id, item.Comando));
        }

        [Fact]
        public void ManifestoRegistraSomenteAIdentidadeDoHidro()
        {
            var arquivo = Path.Combine(Repositorio.Raiz(), "tools", "TrichesMEP.Hidro.addin");
            var addin = Assert.Single(XDocument.Load(arquivo).Root.Elements("AddIn"));
            Assert.Equal("Application", (string)addin.Attribute("Type"));
            Assert.Equal("TrichesMEP Hidro", (string)addin.Element("Name"));
            Assert.Equal(new Guid("9DE761C4-777C-480D-98AC-B9611FEFCA91"), Guid.Parse((string)addin.Element("AddInId")));
            Assert.Equal(@"TrichesMEP.Hidro\loader\TrichesMEP.Hidro.Loader.dll", (string)addin.Element("Assembly"));
            Assert.Equal("TrichesMEP.Hidro.Loader.App", (string)addin.Element("FullClassName"));
        }

        [Fact]
        public void FaixaDaVersaoEEmbutidaTemOsMesmosBotoes()
        {
            var instalada = FaixaDef.Ler(Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "faixa.json"));
            var fallback = FaixaDef.Padrao();

            Assert.Equal(fallback.Aba, instalada.Aba);
            Assert.Equal(fallback.Paineis, instalada.Paineis);
            Assert.Equal(fallback.Botoes.Select(b => new { b.Id, b.Painel, b.Texto, b.Comando, b.Formato, b.Icone }),
                instalada.Botoes.Select(b => new { b.Id, b.Painel, b.Texto, b.Comando, b.Formato, b.Icone }));
            // Comando e dica dos itens ficam livres: as etapas seguintes trocam EmBreve pelo comando só no faixa.json.
            Assert.Equal(fallback.Comandos().Select(b => new { b.Id, b.Painel, b.Texto, b.Grupo, b.Icone }),
                instalada.Comandos().Select(b => new { b.Id, b.Painel, b.Texto, b.Grupo, b.Icone }));
        }

        [Theory]
        [InlineData("CotoveloCima")]
        [InlineData("CotoveloBaixo")]
        [InlineData("CotoveloEsquerda")]
        [InlineData("CotoveloDireita")]
        [InlineData("Extensao")]
        [InlineData("Te")]
        [InlineData("TeDeclividade")]
        [InlineData("ApararRamal")]
        [InlineData("ApararRamalDeclividade")]
        [InlineData("AlinharRamal")]
        [InlineData("AlinharRamalDeclividade")]
        [InlineData("ApagarSistema")]
        public void ComandosDeTubulacaoEstaoAtivosNaVersao(string id)
        {
            var faixa = FaixaDef.Ler(Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "faixa.json"));
            var item = faixa.Comandos().Single(b => b.Id == id);
            Assert.Equal(FaixaDef.PrefixoComando + "FerramentasMep." + id, item.Comando);
        }
    }
}
