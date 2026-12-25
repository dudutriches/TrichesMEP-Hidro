using System.IO;
using System.Linq;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O que a leitura do pavimento pergunta ao Revit. Sem ele aberto não há elemento para ler: confere o código-fonte.</summary>
    public sealed class LeituraDeShaftsContratoTests
    {
        private static readonly string Leitura = string.Concat(Directory.GetFiles(
            Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "Shafts"), "*.cs").Select(File.ReadAllText));

        /// <summary>O IFC guarda LoadBearing num conjunto por classe, com um nome por importador. A regra e os testes dela ficam no
        /// Core, e um nome escrito aqui passaria por fora deles.</summary>
        [Fact]
        public void NomesDoParametroEstruturalDoIfcVemDoCore()
        {
            Assert.Contains("RegrasDaLeitura.ParametrosEstruturais(", Leitura);
            Assert.DoesNotContain("Pset_", Leitura);
        }
    }
}
