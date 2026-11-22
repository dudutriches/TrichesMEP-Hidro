using System.IO;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Loader;
using Xunit;

namespace TrichesMEP.Hidro.Loader.Tests
{
    /// <summary>
    /// As proxies implementam uma interface do Revit e não podem ser carregadas fora dele; este teste confere
    /// o código-fonte: uma classe Cmd_&lt;Id&gt; por botão do faixa.json, cada uma encaminhando o próprio Id.
    /// </summary>
    public sealed class ProxiesTests
    {
        [Fact]
        public void CadaBotaoDaFaixaTemUmaProxyQueEncaminhaOProprioId()
        {
            var fonte = File.ReadAllText(Path.Combine(Repositorio.Raiz(), "src", "TrichesMEP.Hidro.Loader", "Proxies.cs"));
            var botoes = FaixaDef.Padrao().Botoes;

            foreach (var botao in botoes)
            {
                string modo = botao.Id == "OneClickModelling" ? "ReadOnly" : "Manual";
                Assert.Matches(@"\[Transaction\(TransactionMode\." + modo + @"\)\]\s+public sealed class Cmd_" +
                    Regex.Escape(botao.Id) + @" : IExternalCommand", fonte);
                Assert.Contains("Encaminhador.Executar(App.Comando(\"" + botao.Id + "\"), commandData, ref message, elements)", fonte);
            }
            Assert.Equal(botoes.Count, Regex.Matches(fonte, @"class Cmd_\w+ : IExternalCommand").Count);
        }
    }
}
