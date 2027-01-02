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
        [InlineData("estudos-preliminares", 128, 32)]
        [InlineData("analisar-shafts", 128, 32)]
        [InlineData("relatorio", 128, 32)]
        [InlineData("tracar-ramal", 128, 32)]
        [InlineData("estudos-preliminares", 32, 32)]
        [InlineData("cotovelo-esquerda", 128, 44)]
        [InlineData("cotovelo-cima", 128, 57.2)]
        [InlineData("cotovelo-baixo", 128, 57.2)]
        [InlineData("cotovelo-baixo", 32, 57.2)]
        [InlineData("cotovelo-baixo", 16, 57.2)]
        public void IconeGrandeMantemOsPixelsOriginaisNaDimensaoDaFaixaOuDoMenu(string nome, int tamanho, double tamanhoDip)
        {
            string pasta = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "Icons");
            var original = (BitmapSource)Faixa.Icone(pasta, nome, tamanho);
            double larguraOriginal = original.Width, dpiOriginal = original.DpiX;
            var ajustar = typeof(Faixa).GetMethod("IconeGrande", BindingFlags.NonPublic | BindingFlags.Static);
            var grande = (BitmapSource)ajustar.Invoke(null, new object[] { original, tamanhoDip });

            Assert.Equal(tamanho, grande.PixelWidth);
            Assert.Equal(tamanho, grande.PixelHeight);
            Assert.Equal(tamanhoDip, grande.Width, 3);
            Assert.Equal(tamanhoDip, grande.Height, 3);
            Assert.Equal(tamanho * 96.0 / tamanhoDip, grande.DpiX, 3);
            Assert.Equal(tamanho * 96.0 / tamanhoDip, grande.DpiY, 3);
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
        public void ItensDosMenusMepEJuncoesMantemOAcrescimoDeDezPorCento()
        {
            var medir = typeof(Faixa).GetMethod("TamanhoImagemNaLista", BindingFlags.NonPublic | BindingFlags.Static);
            var menus = FaixaDef.Padrao().Botoes.Where(b => b.Id == "FerramentasMep" || b.Id == "CriarJuncoes" || b.Id == "Ventilacao");
            foreach (var menu in menus)
            foreach (var item in menu.Itens)
            {
                double tamanhoAnterior = item.Id == "CotoveloCima" || item.Id == "CotoveloBaixo" ? 52.0 : 40.0;
                double tamanhoAtual = (double)medir.Invoke(null, new object[] { menu.Id, item.Id });
                Assert.Equal(1.1, tamanhoAtual / tamanhoAnterior, 12);
            }
            Assert.Equal(32.0, (double)medir.Invoke(null, new object[] { "OutraLista", "CotoveloCima" }));
        }

        [Theory]
        [InlineData("cotovelo-cima", 128)]
        [InlineData("cotovelo-baixo", 128)]
        [InlineData("cotovelo-cima", 32)]
        [InlineData("cotovelo-baixo", 32)]
        [InlineData("cotovelo-cima", 16)]
        [InlineData("cotovelo-baixo", 16)]
        public void CotoveloOcupaUmaLinhaNormalMantendoAEscalaEOsPixelsVisiveis(string nome, int lado)
        {
            var metodo = typeof(Faixa).GetMethod("EnquadrarCotoveloNoMenu", BindingFlags.NonPublic | BindingFlags.Static);
            string pasta = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "Icons");
            var imagem = (BitmapSource)Faixa.Icone(pasta, nome, lado);
            var recorte = (BitmapSource)metodo.Invoke(null, new object[] { imagem });
            int margem = (int)Math.Round(lado * 15.0 / 128);
            Assert.Equal(lado - 2 * margem, recorte.PixelWidth);
            Assert.Equal(recorte.PixelWidth, recorte.PixelHeight);
            double larguraAnterior = lado >= 128 ? Math.Min(40.0, 52.0 * recorte.PixelWidth / lado) : 40.0;
            Assert.Equal(1.1, recorte.Width / larguraAnterior, 6);
            Assert.Equal(recorte.Width, recorte.Height);
            Assert.True(recorte.IsFrozen);

            var antes = new int[lado * lado];
            var original = new FormatConvertedBitmap(imagem, PixelFormats.Bgra32, null, 0);
            original.CopyPixels(antes, lado * 4, 0);
            var depois = new int[recorte.PixelWidth * recorte.PixelHeight];
            recorte.CopyPixels(depois, recorte.PixelWidth * 4, 0);
            var visiveis = Enumerable.Range(0, antes.Length).Where(i => ((uint)antes[i] >> 24) > 0).ToArray();
            var noQuadro = Enumerable.Range(0, depois.Length).Where(i => ((uint)depois[i] >> 24) > 0).ToArray();
            int topo = noQuadro.First() / recorte.PixelWidth;
            int rodape = recorte.PixelHeight - 1 - noQuadro.Last() / recorte.PixelWidth;
            Assert.InRange(Math.Abs(topo - rodape), 0, 1);
            int deslocamentoY = topo - visiveis.First() / lado;
            Assert.Equal(visiveis.Length, noQuadro.Length);
            foreach (var i in visiveis)
            {
                int x = i % lado - margem, y = i / lado + deslocamentoY;
                Assert.Equal(antes[i], depois[y * recorte.PixelWidth + x]);
            }
            if (lado == 128) Assert.Equal(128 * 96.0 / 57.2, recorte.DpiX, 3);
        }

        [Fact]
        public void ArteAntigaQueChegaAsBordasMantemTodosOsPixelsNaLinhaCompacta()
        {
            var metodo = typeof(Faixa).GetMethod("EnquadrarCotoveloNoMenu", BindingFlags.NonPublic | BindingFlags.Static);
            var borda = new int[128 * 128];
            borda[0] = unchecked((int)0xFF0000FF);
            borda[borda.Length - 1] = unchecked((int)0xFF00FF00);
            var antiga = BitmapSource.Create(128, 128, 96, 96, PixelFormats.Bgra32, null, borda, 128 * 4);
            var menu = (BitmapSource)metodo.Invoke(null, new object[] { antiga });
            Assert.Equal(44.0, menu.Width, 3);
            Assert.Equal(44.0, menu.Height, 3);
            var pixels = new int[borda.Length];
            menu.CopyPixels(pixels, 128 * 4, 0);
            Assert.Equal(borda, pixels);
        }

        [Theory]
        [InlineData(16)]
        [InlineData(32)]
        [InlineData(128)]
        public void CotoveloMantemEntradaFixaEGiraSomenteASaida(int tamanho)
        {
            string pasta = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "Icons");
            var cima = (BitmapSource)Faixa.Icone(pasta, "cotovelo-cima", tamanho);
            var baixo = (BitmapSource)Faixa.Icone(pasta, "cotovelo-baixo", tamanho);
            var pixelsCima = new int[tamanho * tamanho];
            var pixelsBaixo = new int[tamanho * tamanho];
            int bytesPorLinha = tamanho * sizeof(int);
            new FormatConvertedBitmap(cima, PixelFormats.Bgra32, null, 0).CopyPixels(pixelsCima, bytesPorLinha, 0);
            new FormatConvertedBitmap(baixo, PixelFormats.Bgra32, null, 0).CopyPixels(pixelsBaixo, bytesPorLinha, 0);
            var indices = Enumerable.Range(0, tamanho * tamanho).ToArray();
            // Boca frontal e primeiro trecho de tubo, incluindo o aro e o interior.
            var boca = indices.Where(i => i % tamanho < 0.37 * tamanho &&
                i / tamanho > 0.48 * tamanho && i / tamanho < 0.84 * tamanho).ToArray();
            Assert.Contains(boca, i => ((uint)pixelsCima[i] >> 24) > 128);
            Assert.Equal(boca.Select(i => pixelsCima[i]), boca.Select(i => pixelsBaixo[i]));

            Point Centro(int[] pixels, bool seta)
            {
                var amostra = indices.Where(i =>
                {
                    uint cor = (uint)pixels[i];
                    if ((cor >> 24) < 155) return false;
                    int r = (int)(cor >> 16) & 255, g = (int)(cor >> 8) & 255, b = (int)cor & 255;
                    if (seta) return g > r + 50 && g > b + 48;
                    return i % tamanho > 0.60 * tamanho && Math.Abs(b - r) < 35 && Math.Abs(g - r) < 29;
                }).ToArray();
                Assert.NotEmpty(amostra);
                return new Point(amostra.Average(i => i % tamanho), amostra.Average(i => i / tamanho));
            }
            Point saidaCima = Centro(pixelsCima, false), saidaBaixo = Centro(pixelsBaixo, false);
            Assert.InRange(Math.Abs(saidaCima.X - saidaBaixo.X), 0, 1.25);
            Assert.True(saidaCima.Y < 0.34 * tamanho && saidaBaixo.Y > 0.70 * tamanho);
            Assert.True(Centro(pixelsCima, true).Y < 0.48 * tamanho && Centro(pixelsBaixo, true).Y > 0.66 * tamanho);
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
        public void DesenhosDoMenuMepNaoPassamDaTintaDoTe()
        {
            string raiz = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro");
            var menu = FaixaDef.Ler(Path.Combine(raiz, "faixa.json")).Botoes.Single(b => b.Id == "FerramentasMep");
            // As versões com % levam também a tinta do sinal: seguem o fator da peça base, medida aqui.
            foreach (var item in menu.Itens.Where(i => !i.Icone.EndsWith("-declividade")))
            {
                var arte = new FormatConvertedBitmap((BitmapSource)Faixa.Icone(Path.Combine(raiz, "Icons"), item.Icone, 128),
                    PixelFormats.Bgra32, null, 0);
                var pixels = new int[128 * 128];
                arte.CopyPixels(pixels, 128 * 4, 0);
                double quadro = item.Id == "CotoveloCima" || item.Id == "CotoveloBaixo" ? 57.2 : 44;
                double area = pixels.Count(p => ((uint)p >> 24) > 40) * (quadro / 128) * (quadro / 128);
                Assert.True(area <= 640, item.Icone + ": " + area.ToString("F0") + " DIP²");
            }
        }

        [Fact]
        public void DesenhoDaVentilacaoNaoPesaMaisQueOsVizinhosNaFaixa()
        {
            string raiz = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro");
            var botoes = FaixaDef.Ler(Path.Combine(raiz, "faixa.json")).Botoes;
            // Traçar Ramal e as listas da Modelagem mostram a arte de 128 px no mesmo quadro: a tinta se compara em pixels.
            int Tinta(string id)
            {
                var arte = new FormatConvertedBitmap((BitmapSource)Faixa.Icone(Path.Combine(raiz, "Icons"),
                    botoes.Single(b => b.Id == id).Icone, 128), PixelFormats.Bgra32, null, 0);
                var pixels = new int[128 * 128];
                arte.CopyPixels(pixels, 128 * 4, 0);
                return pixels.Count(p => ((uint)p >> 24) > 40);
            }
            int maior = new[] { "TracarRamal", "FerramentasMep", "CriarJuncoes" }.Max(Tinta);
            Assert.True(Tinta("Ventilacao") <= maior, "Ventilação: " + Tinta("Ventilacao") + " px; vizinhos até " + maior + " px");
        }

        [Fact]
        public void LargurasDosBotoesGrandesComportamTextoNaFonteDaFaixa()
        {
            var espaco = typeof(FaixaDef).Assembly.GetType("TrichesMEP.Hidro.Loader.EspacamentoFaixa", true);
            var campos = BindingFlags.NonPublic | BindingFlags.Static;
            double grande = (double)espaco.GetField("LarguraGrande", campos).GetRawConstantValue();
            var fonte = new Typeface("Segoe UI");
            foreach (var b in FaixaDef.Padrao().Botoes.Where(b => b.Formato == FaixaDef.FormatoGrande))
            {
                bool compacto = b.Id == "TracarRamal";
                double maior = b.Texto.Split('\n').Max(linha => new FormattedText(linha, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, fonte, compacto ? 11.5 : 12, Brushes.Black, 1.0).WidthIncludingTrailingWhitespace);
                Assert.True(grande >= maior + (compacto ? 4 : 12), b.Texto);
            }
        }

        [Fact]
        public void FallbackMostraSomenteOsComandosHidrossanitarios()
        {
            var faixa = FaixaDef.Padrao();
            Assert.Equal("TrichesMEP Hidro", faixa.Aba);
            var ids = faixa.Botoes.Select(b => b.Id).ToArray();
            Assert.Equal(new[] { "EstudosPreliminares", "AnalisarShafts", "TracarRamal", "OneClickModelling", "Ventilacao", "FerramentasMep", "CriarJuncoes", "Tutorial" }, ids);
            Assert.Equal(new[] { "Estudos Preliminares", "Modelagem", "Ajuda" }, faixa.Paineis);
            Assert.All(faixa.Botoes.Where(b => b.Formato != FaixaDef.FormatoLista),
                botao => Assert.Equal(FaixaDef.PrefixoComando + botao.Id, botao.Comando));
            var ferramentas = faixa.Botoes.Single(b => b.Id == "FerramentasMep");
            var juncoes = faixa.Botoes.Single(b => b.Id == "CriarJuncoes");
            Assert.All(new[] { ferramentas, juncoes }, b =>
            {
                Assert.Equal("Modelagem", b.Painel);
                Assert.Equal(FaixaDef.FormatoLista, b.Formato);
            });
            Assert.Equal(("Ferramentas\u00a0MEP", "ferramentas-mep"), (ferramentas.Texto, ferramentas.Icone));
            Assert.Equal(24, ferramentas.Itens.Count);
            Assert.Equal(new[] { "Conectar", "Ramal", "Conexões", "Sistema" }, ferramentas.Itens.Select(i => i.Grupo).Distinct());

            Assert.Equal(("Criar Junções", "juncao-ortogonal-45"), (juncoes.Texto.Replace('\u00a0', ' '), juncoes.Icone));
            Assert.Equal(new[] { ("CriarInspecao", "Criar Inspeção Vertical", "criar-inspecao"),
                ("CriarInspecaoHorizontal", "Criar Inspeção Horizontal", "criar-inspecao-horizontal"),
                ("ComandoJuncaoOrtogonal45", "Junção Ortogonal a 45°", "juncao-ortogonal-45") },
                juncoes.Itens.Select(i => (i.Id, i.Texto, i.Icone)));
            Assert.All(juncoes.Itens, item => Assert.Equal("Junções", item.Grupo));
            Assert.Empty(ferramentas.Itens.Select(i => i.Id).Intersect(juncoes.Itens.Select(i => i.Id)));
            var ventilacao = faixa.Botoes.Single(b => b.Id == "Ventilacao");
            Assert.Equal(("Modelagem", FaixaDef.FormatoLista, "Ventilação", "ventilacao"),
                (ventilacao.Painel, ventilacao.Formato, ventilacao.Texto, ventilacao.Icone));
            Assert.Equal(new[] { ("VentilarRamal", "Ventilar Ramal", "ventilar-ramal"), ("ConectarPrumada", "Conectar Prumada", "conectar-prumada") },
                ventilacao.Itens.Select(i => (i.Id, i.Texto, i.Icone)));
            Assert.All(ventilacao.Itens, i => { Assert.Equal("Ventilação", i.Grupo); Assert.Equal(FaixaDef.PrefixoComando + i.Id, i.Comando); });
            Assert.All(ferramentas.Itens.Concat(juncoes.Itens),
                item => Assert.Equal(FaixaDef.PrefixoComando + "FerramentasMep." + item.Id, item.Comando));
        }

        [Fact]
        public void TutorialFicaEmAjudaComIconeEDicaNaVersao()
        {
            var faixa = FaixaDef.Ler(Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "faixa.json"));
            var tutorial = Assert.Single(faixa.Botoes, b => b.Painel == "Ajuda");
            Assert.Equal(("Tutorial", "Tutorial", FaixaDef.FormatoGrande, "tutorial"),
                (tutorial.Id, tutorial.Texto, tutorial.Formato, tutorial.Icone));
            Assert.False(string.IsNullOrWhiteSpace(tutorial.Dica));
        }

        [Fact]
        public void VentilacaoDaVersaoTemDicas()
        {
            var def = FaixaDef.Ler(Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "faixa.json"));
            var lista = def.Botoes.Single(b => b.Id == "Ventilacao");
            Assert.Equal("ventilacao", lista.Icone);
            Assert.False(string.IsNullOrWhiteSpace(lista.Dica));
            Assert.All(lista.Itens, i => Assert.False(string.IsNullOrWhiteSpace(i.Dica)));
            Assert.Equal("Em planta ou em 3D ortográfica, clique no tubo de esgoto para inserir o tê girado, o joelho de 45° e 15 cm de tubo em aclive de 1%. Enter inverte o lado da última ventilação. Clique em outro tubo para continuar ou pressione Esc para encerrar.",
                lista.Itens.Single(i => i.Id == "VentilarRamal").Dica);
            var conectar = lista.Itens.Single(i => i.Id == "ConectarPrumada").Dica;
            Assert.Contains("Enter", conectar);
            Assert.Contains("Esc", conectar);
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
            foreach (var lista in fallback.Botoes.Where(b => b.Formato == FaixaDef.FormatoLista))
            {
                var daVersao = instalada.Botoes.Single(b => b.Id == lista.Id);
                Assert.Equal(lista.Itens.Select(i => i.Id), daVersao.Itens.Select(i => i.Id));
            }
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
        [InlineData("ComandoJuncaoOrtogonal45")]
        [InlineData("CriarInspecao")]
        [InlineData("CriarInspecaoHorizontal")]
        [InlineData("ApararRamal")]
        [InlineData("ApararRamalDeclividade")]
        [InlineData("AlinharRamal")]
        [InlineData("AlinharRamalDeclividade")]
        [InlineData("RecalcularDeclividade")]
        [InlineData("ApagarSistema")]
        public void ComandosDeTubulacaoEstaoAtivosNaVersao(string id)
        {
            var faixa = FaixaDef.Ler(Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro", "faixa.json"));
            var item = faixa.Comandos().Single(b => b.Id == id);
            Assert.Equal(FaixaDef.PrefixoComando + "FerramentasMep." + id, item.Comando);
        }
    }
}
