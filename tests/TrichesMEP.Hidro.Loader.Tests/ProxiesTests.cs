using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Loader;
using Xunit;

namespace TrichesMEP.Hidro.Loader.Tests
{
    /// <summary>
    /// As proxies implementam uma interface do Revit e não podem ser carregadas fora dele; este teste confere
    /// o código-fonte dos comandos expostos na faixa e das proxies mantidas para versões anteriores.
    /// </summary>
    public sealed class ProxiesTests
    {
        [Fact]
        public void CadaBotaoDaFaixaTemUmaProxyQueEncaminhaOProprioId()
        {
            var fonte = File.ReadAllText(Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro.Loader", "Proxies.cs"));
            var faixa = FaixaDef.Padrao();
            var ids = faixa.Comandos().Select(botao => botao.Id).ToList();
            // O Diagnóstico saiu da faixa, mas sua proxy continua atendendo configurações e atalhos anteriores.
            Assert.DoesNotContain("DiagnosticoRede", ids);
            Assert.Equal("TrichesMEP.Hidro.Comandos.DiagnosticoRede", faixa.ComandoDe("DiagnosticoRede"));
            ids.Add("DiagnosticoRede");

            foreach (var id in ids)
            {
                string modo = id == "Tutorial" ? "ReadOnly" : "Manual";
                Assert.Matches(@"\[Transaction\(TransactionMode\." + modo + @"\)\]\s+public sealed class Cmd_" +
                    Regex.Escape(id) + @" : IExternalCommand", fonte);
                Assert.Contains("Encaminhador.Executar(App.Comando(\"" + id + "\"), commandData, ref message, elements)", fonte);
            }
            Assert.Equal(ids.Count, Regex.Matches(fonte, @"class Cmd_\w+ : IExternalCommand").Count);
        }

        [Fact]
        public void TutorialFicaDisponivelMesmoSemProjeto()
        {
            string pasta = Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro.Loader");
            Assert.Matches(@"if\s*\(botao\.Id\s*==\s*""Tutorial""\)\s*dados\.AvailabilityClassName\s*=\s*typeof\(DisponivelSempre\)\.FullName;",
                File.ReadAllText(Path.Combine(pasta, "Faixa.cs")));
            string proxies = File.ReadAllText(Path.Combine(pasta, "Proxies.cs"));
            Assert.Contains("public sealed class DisponivelSempre : IExternalCommandAvailability", proxies);
            Assert.Matches(@"IsCommandAvailable\([^)]+\)\s*=>\s*true;", proxies);
        }
    }
}
