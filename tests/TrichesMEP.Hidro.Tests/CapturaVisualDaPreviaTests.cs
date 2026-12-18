using System;
using System.Linq;
using System.Reflection;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>Na busca interativa do One Click, a alternativa já recusada não copia a vista nem exporta as conexões.
    /// As sondas de tests\nativo buscam ConexoesDaPrevia.Capturar só pelo nome: uma sobrecarga as quebraria.</summary>
    public sealed class CapturaVisualDaPreviaTests
    {
        private const string Espaco = "TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.";
        private const BindingFlags Estatico = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        private static Type Tipo(string nome) => Repositorio.Produto("TrichesMEP.Hidro").GetType(Espaco + nome, true);

        [Fact]
        public void CapturarContinuaUnicoComTresParametros()
        {
            MethodInfo[] capturar = Tipo("ConexoesDaPrevia").GetMethods(Estatico).Where(m => m.Name == "Capturar").ToArray();
            Assert.Single(capturar);
            Assert.Equal(new[] { "Document", "View", "ImplantacaoSanitaria" },
                capturar[0].GetParameters().Select(p => p.ParameterType.Name).ToArray());
        }

        [Fact]
        public void CapturarComEscolhaCapturaPorPadraoMesmoImpedida()
        {
            ParameterInfo[] parametros = Tipo("ConexoesDaPrevia").GetMethod("CapturarComEscolha", Estatico).GetParameters();
            Assert.Equal(5, parametros.Length);
            ParameterInfo ultimo = parametros[4];
            Assert.Equal("capturarVisuaisSeImpedida", ultimo.Name);
            Assert.Equal(typeof(bool), ultimo.ParameterType);
            Assert.True(ultimo.IsOptional && ultimo.HasDefaultValue);
            Assert.True(ultimo.DefaultValue is bool padrao && padrao);
        }

        [Theory]
        [InlineData(0, 0, 0, 1, 1, false)]
        [InlineData(1, 0, 0, 1, 1, true)]
        [InlineData(0, 1, 0, 1, 1, true)]
        [InlineData(0, 0, 1, 1, 1, true)]
        [InlineData(0, 0, 0, 0, 1, true)]
        public void ImpedeComQualquerUmDosQuatroMotivos(int interferencias, int impedimentos, int pendencias,
            int destinosConferidos, int destinosAtendidos, bool esperado)
        {
            MethodInfo impede = Tipo("MontagemVisualDaPrevia").GetMethod("Impede", Estatico);
            Assert.Equal(esperado, impede.Invoke(null,
                new object[] { interferencias, impedimentos, pendencias, destinosConferidos, destinosAtendidos }));
        }
    }
}
