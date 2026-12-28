using System;
using System.Reflection;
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

        [Theory]
        [InlineData("Union", true)]
        [InlineData("Elbow", true)]
        [InlineData("Tee", true)]
        [InlineData("LateralTee", true)]
        [InlineData("Wye", true)]
        [InlineData("Cross", true)]
        [InlineData("Transition", true)]
        [InlineData("Cap", true)]
        [InlineData("EndCap", true)]
        [InlineData("Undefined", false)]
        [InlineData("ValveBreaksInto", false)]
        [InlineData("MultiPort", false)]
        public void ColetorRedeAtravessaJuncoesDe45GrausETampoesFinaisMasBloqueiaLimites(string parte, bool esperado)
        {
            Type tipo = Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.PartType", true);
            var metodo = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Revit.ColetorRede", true)
                .GetMethod("ConexaoContinua", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.Equal(esperado, (bool)metodo.Invoke(null, new[] { Enum.Parse(tipo, parte) }));
        }
    }
}
