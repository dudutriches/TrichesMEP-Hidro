using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>Cada item da lista Ferramentas MEP abre um comando pelo nome escrito em faixa.json: o Loader cria a classe
    /// por esse nome em TrichesMEP.Hidro.dll, e um nome sem classe só falharia ao clicar no item, dentro do Revit.</summary>
    public sealed class FerramentasMepContratoTests
    {
        private const string Espaco = "TrichesMEP.Hidro.Comandos.FerramentasMep";

        // Comandos da etapa 1 que chegam nas Tarefas 6 e 7; a Tarefa 7 esvazia esta lista.
        private static readonly string[] Pendentes =
        {
            "ConectarElementos", "ConectarCadeia", "ConectarAlinhar", "ConectarAlinharCadeia", "Desconectar", "DesconectarTudo",
            "Alinhar3D", "GirarLivre", "Girar45", "Girar90", "Girar180"
        };

        [Fact]
        public void CadaItemDaListaTemClasseDeComandoNoPlugin()
        {
            string faixa = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "faixa.json"));
            string[] classes = Regex.Matches(faixa, @"""comando""\s*:\s*""" + Regex.Escape(Espaco) + @"\.([^""]+)""")
                .Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToArray();
            Assert.Contains("EmBreve", classes);

            var plugin = Repositorio.Produto("TrichesMEP.Hidro");
            string[] semClasse = classes.Except(Pendentes).Where(nome => !EhComando(plugin.GetType(Espaco + "." + nome, false))).ToArray();
            Assert.True(semClasse.Length == 0, "faixa.json cita comandos de " + Espaco + " que não são classes públicas de comando, " +
                "com construtor sem parâmetros, em TrichesMEP.Hidro.dll:\n" + string.Join("\n", semClasse));
        }

        private static bool EhComando(Type tipo) => tipo != null && tipo.IsPublic && !tipo.IsAbstract
            && tipo.GetConstructor(Type.EmptyTypes) != null
            && tipo.GetInterfaces().Any(i => i.FullName == "Autodesk.Revit.UI.IExternalCommand");
    }
}
