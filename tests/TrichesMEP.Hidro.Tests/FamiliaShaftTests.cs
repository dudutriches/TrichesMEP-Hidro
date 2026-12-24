using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class FamiliaShaftTests
    {
        [Fact]
        public void OsDezGuidsNaoSeRepetem()
        {
            var guids = Campos().Where(c => c.FieldType == typeof(Guid)).Select(c => (Guid)c.GetValue(null)).ToArray();
            Assert.Equal(10, guids.Length);
            Assert.Equal(10, guids.Distinct().Count());
        }

        [Fact]
        public void ONomeEODoArquivoQueOEmpacotadorExige()
        {
            var nome = (string)Campos().Single(c => c.Name == "Nome").GetRawConstantValue();
            Assert.Contains($@"'familias\{nome}.rfa'", File.ReadAllText(Path.Combine(Repositorio.Raiz, "tools", "empacotar.ps1")));
        }

        private static FieldInfo[] Campos() => Repositorio.Produto("TrichesMEP.Hidro")
            .GetType("TrichesMEP.Hidro.Revit.Shafts.FamiliaShaft", true).GetFields(BindingFlags.Static | BindingFlags.NonPublic);
    }
}
