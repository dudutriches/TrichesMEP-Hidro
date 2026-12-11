using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>Os itens de Ferramentas MEP e Criar Junções abrem comandos pelo nome escrito em faixa.json: o Loader cria a classe
    /// por esse nome em TrichesMEP.Hidro.dll, e um nome sem classe só falharia ao clicar no item, dentro do Revit.</summary>
    public sealed class FerramentasMepContratoTests
    {
        private const string Espaco = "TrichesMEP.Hidro.Comandos.FerramentasMep";

        [Fact]
        public void CadaItemDasListasTemClasseDeComandoNoPlugin()
        {
            string faixa = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "faixa.json"));
            string[] classes = Regex.Matches(faixa, @"""comando""\s*:\s*""" + Regex.Escape(Espaco) + @"\.([^""]+)""")
                .Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToArray();
            Assert.Equal(27, classes.Length);
            Assert.DoesNotContain("EmBreve", classes);

            var plugin = Repositorio.Produto("TrichesMEP.Hidro");
            string[] semClasse = classes.Where(nome => !EhComando(plugin.GetType(Espaco + "." + nome, false))).ToArray();
            Assert.True(semClasse.Length == 0, "faixa.json cita comandos de " + Espaco + " que não são classes públicas de comando, " +
                "com construtor sem parâmetros, em TrichesMEP.Hidro.dll:\n" + string.Join("\n", semClasse));
        }

        private static bool EhComando(Type tipo) => tipo != null && tipo.IsPublic && !tipo.IsAbstract
            && tipo.GetConstructor(Type.EmptyTypes) != null
            && tipo.GetInterfaces().Any(i => i.FullName == "Autodesk.Revit.UI.IExternalCommand");
    }
}
