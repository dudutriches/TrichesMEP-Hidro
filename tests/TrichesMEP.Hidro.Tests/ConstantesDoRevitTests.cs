using System;
using TrichesMEP.Hidro.Core.Diagnostico;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O coletor grava o ToString() destes enums do Revit e o Core compara o texto com as constantes: um nome
    /// errado compila e só faz a comparação falhar em silêncio, dentro do Revit.</summary>
    public sealed class ConstantesDoRevitTests
    {
        [Theory]
        [InlineData("Autodesk.Revit.DB.Domain", PortaRede.DominioIndefinido)]
        [InlineData("Autodesk.Revit.DB.ConnectorProfileType", PortaRede.FormaRedonda)]
        public void CadaConstanteEONomeDeUmMembroDoEnumDoRevit(string enumDoRevit, string constante)
        {
            Type tipo = Repositorio.Produto("RevitAPI").GetType(enumDoRevit, true);
            Assert.Contains(constante, Enum.GetNames(tipo));
        }
    }
}
