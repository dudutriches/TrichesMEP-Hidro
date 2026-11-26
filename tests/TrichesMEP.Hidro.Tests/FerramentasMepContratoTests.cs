using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>Cada item da lista Ferramentas MEP abre um comando pelo nome escrito em faixa.json. O teste lê os fontes,
    /// sem carregar a API do Revit, para rodar também fora da máquina com o Revit.</summary>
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

            string[] fontes = Directory.GetFiles(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro"), "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                    && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
                .Select(File.ReadAllText).Where(t => Regex.IsMatch(t, @"namespace\s+" + Regex.Escape(Espaco) + @"\s*[{;]")).ToArray();
            string[] semClasse = classes.Except(Pendentes).Where(nome => !fontes.Any(t => Regex.IsMatch(t,
                @"public\s+(sealed\s+)?class\s+" + Regex.Escape(nome) + @"\s*:\s*([\w.]+\s*,\s*)*IExternalCommand\b"))).ToArray();
            Assert.True(semClasse.Length == 0, "faixa.json cita comandos de " + Espaco + " sem classe pública que implemente " +
                "IExternalCommand nos fontes do plugin:\n" + string.Join("\n", semClasse));
        }
    }
}
