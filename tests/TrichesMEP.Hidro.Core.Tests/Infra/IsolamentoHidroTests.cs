using System;
using System.IO;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Tests.Apoio;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Infra
{
    public sealed class IsolamentoHidroTests
    {
        [Fact]
        public void CaminhosPadraoUsamDiretoriosProprios()
        {
            var caminhos = Caminhos.Padrao();
            Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrichesMEP.Hidro"),
                caminhos.PastaConfig);
            Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrichesMEP.Hidro", "WebView2"),
                caminhos.PastaWebView2);
            Assert.Equal(Path.Combine(caminhos.PastaConfig, "logs"), caminhos.PastaLogs);
            Assert.Equal("TrichesMEP.Hidro.PastaVersao", Caminhos.ChavePastaVersao);
        }

        [Fact]
        public void GravarTemaUsaPastaHidroEPreservaOutrasChaves()
        {
            using (var pasta = new PastaTemporaria())
            {
                string original = Path.Combine(pasta.Caminho, "TrichesMEP", "UserPreferences.json");
                Directory.CreateDirectory(Path.GetDirectoryName(original));
                const string originais = "{\"IsDarkTheme\":false,\"TutorialChapter\":5}";
                File.WriteAllText(original, originais);
                string hidro = Path.Combine(pasta.Caminho, "TrichesMEP.Hidro");
                Directory.CreateDirectory(hidro);
                var tema = new RepositorioPreferencias(new Caminhos(hidro, Path.Combine(pasta.Caminho, "dados")));
                string arquivo = Path.Combine(hidro, "UserPreferences.json");
                Assert.True(tema.LerTemaEscuro());
                Assert.False(File.Exists(arquivo));
                File.WriteAllText(arquivo, "{\"IsDarkTheme\":true,\"OutroCampo\":42}");

                Assert.False(tema.GravarTema(new JValue("claro")).Ok);
                Assert.True(tema.GravarTema(new JValue(false)).Ok);
                Assert.False(tema.LerTemaEscuro());
                Assert.Equal(42, (int)JObject.Parse(File.ReadAllText(arquivo))["OutroCampo"]);
                Assert.True((bool)JObject.Parse(File.ReadAllText(arquivo + ".bak"))["IsDarkTheme"]);
                Assert.Equal(originais, File.ReadAllText(original));
            }
        }
    }
}
