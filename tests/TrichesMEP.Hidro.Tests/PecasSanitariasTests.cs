using System.Reflection;
using System;
using System.Linq;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class PecasSanitariasTests
    {
        [Theory]
        [InlineData("UnMEP_PH_AF-ESG_Bacia Sanitária com Caixa Acoplada / UnMEP", "Bacia")]
        [InlineData("UnMEP_ACE_ESG_Caixa Sifonada 150 x 150 x 50 / UnMEP - Grelha Circular", "CaixaSifonada")]
        [InlineData("UnMEP_PH_ESG_Peça Genérica de Parede / UnMEP - Lavatório de Uso Coletivo", "Lavatorio")]
        [InlineData("Pia de cozinha", "PiaCozinha")]
        [InlineData("Pia / Cuba", "Desconhecido")]
        [InlineData("Lavatório / Pia de cozinha", "Desconhecido")]
        [InlineData("Adaptador para bacia sanitária", "Desconhecido")]
        [InlineData("Ralo linear", "Desconhecido")]
        [InlineData("PLUV_Ralo Seco", "Desconhecido")]
        [InlineData("Ralo linear sifonado", "RaloSifonado")]
        [InlineData("USO_ESG_ConectorGeral_Parede / Bacia sanitária (UHC 6)", "Bacia")]
        [InlineData("LV ESPERA NO PISO", "Lavatorio")]
        [InlineData("TLR", "Tanque")]
        [InlineData("CSF 150 x 150 x 50", "CaixaSifonada")]
        [InlineData("MLR", "MaquinaLavarRoupa")]
        [InlineData("MLL", "MaquinaLavarLouca")]
        [InlineData("ML", "Desconhecido")]
        [InlineData("Mictório com Caixa de Descarga", "MictorioCaixa")]
        [InlineData("Mictório com Válvula de Descarga", "MictorioValvula")]
        [InlineData("Bacia sanitária com válvula de descarga", "Bacia")]
        [InlineData("Mictório com Descarga Automática", "MictorioAutomatico")]
        [InlineData("Válvula para Mictório", "Desconhecido")]
        public void IdentificaUsoSomenteQuandoFamiliaETipoSaoSuficientes(string nome, string esperado)
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.ColetorPecasSanitarias", true);
            var classificar = tipo.GetMethod("Classificar", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.Equal(esperado, classificar.Invoke(null, new object[] { nome }).ToString());
        }

        [Theory]
        [InlineData("Pia / Cuba", true, "Lavatorio,PiaCozinha")]
        [InlineData("Ralo linear Aminox", false, "RaloSeco,RaloSifonado")]
        [InlineData("UnMEP_PH_AF-ESG_Mictório com Sifão Integrado", true, "MictorioValvula,MictorioCaixa,MictorioAutomatico")]
        [InlineData("Torneira para pia", true, "")]
        [InlineData("Conexão da pia", true, "")]
        [InlineData("Pia", false, "")]
        [InlineData("Ralo pluvial", false, "")]
        [InlineData("Lavatório / Pia de cozinha", true, "")]
        public void OfereceSomenteUsosCompativeisParaUmaPecaGenerica(string nome, bool louca, string esperado)
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.ColetorPecasSanitarias", true);
            var opcoes = (Array)tipo.GetMethod("OpcoesUso", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { nome, louca });
            Assert.Equal(esperado, string.Join(",", opcoes.Cast<object>()));
        }

        [Fact]
        public void ParametrosAusentesPermanecemPendentesEDivergenciasBloqueiam()
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.ColetorPecasSanitarias", true);
            var medida = tipo.GetMethod("MedidaUnica", BindingFlags.NonPublic | BindingFlags.Static);
            var unidade = tipo.GetMethod("UnidadeUnica", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.Null(medida.Invoke(null, new object[] { Array.Empty<double>(), "corpo" }));
            Assert.Equal(150d, medida.Invoke(null, new object[] { new[] { 150d, 150.0001 }, "corpo" }));
            var falha = Assert.Throws<TargetInvocationException>(() => medida.Invoke(null,
                new object[] { new[] { 125d, 150d }, "corpo" }));
            Assert.IsType<ArgumentException>(falha.InnerException);
            Assert.Null(unidade.Invoke(null, new object[] { new[] { "", " " } }));
            Assert.Equal("A-101", unidade.Invoke(null, new object[] { new[] { "A-101", " A-101 " } }));
            falha = Assert.Throws<TargetInvocationException>(() => unidade.Invoke(null,
                new object[] { new[] { "A-101", "B-101" } }));
            Assert.IsType<ArgumentException>(falha.InnerException);
        }

        [Theory]
        [InlineData("UnMEP - Pia de Cozinha Industrial (Preparação)", 0, 3)]
        [InlineData("Pia industrial para lavagem de panelas", 2, 4)]
        [InlineData("Pia industrial para lavagem de panelas", 5, 5)]
        [InlineData("Pia de cozinha residencial", 2, 3)]
        public void CargaDaPiaRespeitaUsoECargaDeclarada(string nome, int informada, int esperado)
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.ColetorPecasSanitarias", true);
            var carga = tipo.GetMethod("CargaPia", BindingFlags.NonPublic | BindingFlags.Static);
            double? uhc = informada > 0 ? (double?)informada : null;
            Assert.Equal((double)esperado, (double)carga.Invoke(null, new object[] { nome, uhc }));
            var falha = Assert.Throws<TargetInvocationException>(() => carga.Invoke(null,
                new object[] { "Pia de cozinha industrial", uhc }));
            Assert.IsType<ArgumentException>(falha.InnerException);
        }
    }
}
