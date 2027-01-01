using System;
using System.IO;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class OrigemTracadoRamalTests
    {
        private static MethodInfo MetodoDoMontador(string nome) => Repositorio.Produto("TrichesMEP.Hidro")
            .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.MontadorRamal", true)
            .GetMethod(nome, BindingFlags.NonPublic | BindingFlags.Static);

        [Theory]
        [InlineData(true, false, 0)]
        [InlineData(false, true, 1)]
        [InlineData(true, true, null)]
        [InlineData(false, false, null)]
        public void APreSelecaoExigeUmaUnicaPontaElegivel(bool primeira, bool segunda, int? indice)
        {
            var escolher = MetodoDoMontador("IndiceDaPontaUnica");
            Assert.NotNull(escolher);
            Assert.Equal(indice, (int?)escolher.Invoke(null, new object[] { primeira, segunda }));
        }

        [Fact]
        public void ConfirmarAbaixoDoUsualSoLiberaOMesmoValorEExigeAlinhamentoNaPonta()
        {
            var janela = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.JanelaDeclividadeRamal", true);
            var metodo = janela.GetMethod("ConferirInclinacao", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(metodo);
            var plana = new Ponto(1, 0, 0);
            string Aviso(double valor, double? avisado, Ponto? eixo) =>
                (string)metodo.Invoke(null, new object[] { 50d, valor, avisado, eixo });

            Assert.Contains("Confirme de novo", Aviso(1, null, plana));
            Assert.Null(Aviso(1, 1, plana));
            Assert.Contains("Confirme de novo", Aviso(1.2, 1, plana));
            Assert.Contains("luva", Aviso(2, 2, plana));
            Assert.Null(Aviso(2, null, null));
        }

        [Fact]
        public void APartidaDispensaAJanelaDeEscolhaAntesDoTubo()
        {
            string comando = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Comandos", "TracarRamal.cs"));
            Assert.DoesNotContain("JanelaDeclividadeRamal.Escolher(", comando);
        }

        [Theory]
        [InlineData("Sanitary", true)]
        [InlineData("Storm", true)]
        [InlineData("Vent", true)]
        [InlineData("DomesticColdWater", false)]
        [InlineData("OtherPipe", false)]
        [InlineData(null, false)]
        public void AdmiteSomenteSistemasDeEsgotoPluvialEVentilacao(string nome, bool aceito)
        {
            Type classificacao = Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.MEPSystemClassification", true);
            var metodo = MetodoDoMontador("SistemaSuportado");
            Assert.NotNull(metodo);
            object classe = nome == null ? null : Enum.Parse(classificacao, nome);
            Assert.Equal(aceito, (bool)metodo.Invoke(null, new[] { classe }));
        }
    }
}
