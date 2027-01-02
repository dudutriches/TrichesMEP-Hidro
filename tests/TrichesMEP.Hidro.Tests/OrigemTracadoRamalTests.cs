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

        private static (double Queda, bool Contra)? InclinacaoDaPonta(Ponto eixo)
        {
            var comando = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Comandos.TracarRamal", true);
            var metodo = comando.GetMethod("InclinacaoDaPonta", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(metodo);
            return ((double Queda, bool Contra)?)metodo.Invoke(null, new object[] { eixo });
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1e-12)]
        [InlineData(-1e-12)]
        [InlineData(1e-5)]
        [InlineData(-1e-5)]
        [InlineData(0.000999)]
        [InlineData(-0.000999)]
        public void PontaQuasePlanaPedeInclinacaoSemHerdarOSentidoDoRuido(double z)
        {
            var eixo = new Ponto(Math.Sqrt(1 - z * z), 0, z);
            Assert.Null(InclinacaoDaPonta(eixo));
        }

        [Theory]
        [InlineData(0.1)]
        [InlineData(-0.1)]
        [InlineData(1.5)]
        [InlineData(-1.5)]
        public void APartirDoLimiteMantemAInclinacaoEOSentidoDaPonta(double percentual)
        {
            double razao = percentual / 100;
            double x = 1 / Math.Sqrt(1 + razao * razao);
            var inclinacao = InclinacaoDaPonta(new Ponto(x, 0, x * razao));
            Assert.True(inclinacao.HasValue);
            Assert.Equal(Math.Abs(percentual), inclinacao.Value.Queda, 12);
            Assert.Equal(percentual > 0, inclinacao.Value.Contra);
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

        [Theory]
        [InlineData("OtherPipe", "UnMEP Pluv - Pluvial", true)]
        [InlineData("OtherPipe", "  ÁGUAS  PLUVIAIS ", true)]
        [InlineData("OtherPipe", "UnMEP Pluv - Dreno de AC", false)]
        [InlineData("OtherPipe", "Aproveitamento Pluvial", false)]
        [InlineData("OtherPipe", "Pluv", false)]
        [InlineData("OtherPipe", "Outro", false)]
        [InlineData("OtherPipe", null, false)]
        [InlineData("DomesticColdWater", "Pluvial", false)]
        [InlineData("Storm", null, true)]
        public void ExigeIdentificacaoPluvialExplicitaSomenteEmOtherPipe(string classe, string nome, bool aceito)
        {
            Type tipo = Repositorio.Produto("RevitAPI").GetType("Autodesk.Revit.DB.MEPSystemClassification", true);
            var metodo = MetodoDoMontador("SistemaDoTuboSuportado");
            Assert.NotNull(metodo);
            Assert.Equal(aceito, (bool)metodo.Invoke(null, new[] { Enum.Parse(tipo, classe), nome }));
        }
    }
}
