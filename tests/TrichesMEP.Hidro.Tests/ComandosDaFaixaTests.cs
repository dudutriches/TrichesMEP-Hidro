using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O Loader cria cada comando pelo nome completo escrito em faixa.json: renomear a classe só apareceria
    /// como falha ao clicar no botão, dentro do Revit.</summary>
    public sealed class ComandosDaFaixaTests
    {
        [Fact]
        public void CadaComandoDaFaixaEUmaClasseDeComandoDoAddIn()
        {
            string faixa = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "faixa.json"));
            string[] comandos = Regex.Matches(faixa, @"""comando""\s*:\s*""([^""]+)""").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            Assert.NotEmpty(comandos);
            // shortcut: os comandos da lista Ferramentas MEP nascem nas Tarefas 5 a 7; tirar este filtro na Tarefa 7.
            comandos = comandos.Where(nome => !nome.StartsWith("TrichesMEP.Hidro.Comandos.FerramentasMep.", StringComparison.Ordinal)).ToArray();
            string[] semClasse = comandos.Where(nome => !EhComando(Repositorio.Produto("TrichesMEP.Hidro").GetType(nome, false))).ToArray();
            Assert.True(semClasse.Length == 0, "faixa.json cita comandos que não são classes públicas de comando, com construtor sem " +
                "parâmetros, em TrichesMEP.Hidro.dll:\n" + string.Join("\n", semClasse));
        }

        private static bool EhComando(Type tipo) => tipo != null && tipo.IsPublic && !tipo.IsAbstract
            && tipo.GetConstructor(Type.EmptyTypes) != null
            && tipo.GetInterfaces().Any(i => i.FullName == "Autodesk.Revit.UI.IExternalCommand");
    }
}
