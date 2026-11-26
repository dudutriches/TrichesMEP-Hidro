using System.Reflection;
using System;
using System.Linq;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    public sealed class PecasSanitariasTests
    {
        [Theory]
        [InlineData("Sanitary", "Esgoto - Sabão", "Servico")]
        [InlineData("Sanitary", "Esgoto - Gordura e Sabão", null)]
        [InlineData("Sanitary", "Grease / Laundry", null)]
        [InlineData("Sanitary", "3.0_Dreno Climatização", null)]
        [InlineData("Sanitary", "Dreno Floreira", null)]
        [InlineData("Sanitary", "Dreno de AC", null)]
        [InlineData("Sanitary", "Esgoto - Dreno de piso", "Esgoto")]
        [InlineData("Sanitary", "Esgoto - Secundário", "Esgoto")]
        [InlineData("Sanitary", "1.3_Esg. Serviço", "Servico")]
        [InlineData("Sanitary", "Águas Servidas", "Servico")]
        [InlineData("Sanitary", "Laundry Drain", "Servico")]
        [InlineData("Sanitary", "Kitchen Grease", "Gordura")]
        [InlineData("Sanitary", "Esgoto - Gordura", "Gordura")]
        [InlineData("Sanitary", "Esgoto / Águas Pluviais", null)]
        [InlineData("Sanitary", "UnMEP Pool - Esgoto", null)]
        [InlineData("Sanitary", "UnMEP Slope - Ventilação", null)]
        [InlineData("Vent", "1.4_Esg. Ventilação", "Ventilacao")]
        [InlineData("Storm", "Esgoto", null)]
        public void RespeitaUsoDoSistemaNoCatalogoENasAmostras(string classificacao, string nome, string esperado)
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.TiposDeTuboDaPrevia", true);
            var metodo = tipo.GetMethod("RedeDoSistema", BindingFlags.NonPublic | BindingFlags.Static);
            var classe = Enum.Parse(metodo.GetParameters()[0].ParameterType, classificacao);
            Assert.Equal(esperado, metodo.Invoke(null, new[] { classe, nome })?.ToString());
        }

        [Theory]
        [InlineData(0, 0, false, false, true)] // Aminox 100 cm, saída física livre sem classe na instância.
        [InlineData(0, 0, true, false, false)]
        [InlineData(0, 0, false, true, false)]
        [InlineData(28, 0, false, false, true)]
        [InlineData(28, 28, false, false, true)]
        [InlineData(16, 16, false, false, true)]
        [InlineData(16, 16, false, true, false)]
        [InlineData(0, 20, false, false, false)]
        [InlineData(19, 0, false, false, false)]
        [InlineData(28, 18, false, false, false)]
        [InlineData(17, 17, false, false, false)]
        [InlineData(29, 29, false, false, false)]
        public void OfertaBocasDeCatalogoSomenteQuandoClassesESentidoPermitem(int atribuida, int efetiva,
            bool temRede, bool entrada, bool esperado)
        {
            var coletor = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.ColetorPecasSanitarias", true);
            var metodo = coletor.GetMethod("ClasseDeBocaElegivel", BindingFlags.NonPublic | BindingFlags.Static);
            var classe = metodo.GetParameters()[0].ParameterType;
            var parametros = new object[] { Enum.ToObject(classe, atribuida), Enum.ToObject(classe, efetiva), temRede, entrada };
            Assert.Equal(esperado, (bool)metodo.Invoke(null, parametros));
        }

        [Theory]
        [InlineData("Ralo Linear Central 85mm - Aminox", true)]
        [InlineData("BrittoBIM / Ralo linear com grelha inox", true)]
        [InlineData("Linear Shower Drain", true)]
        [InlineData("Ralo seco", false)]
        [InlineData("Grelha para Ralo Linear BrittoBIM", false)]
        [InlineData("Acabamento ralo linear", false)]
        [InlineData("Adaptador de saída para ralo linear", false)]
        [InlineData("Ralo linear pluvial", false)]
        [InlineData("Roof - Linear Drain", false)]
        [InlineData("Ralo linear de água de chuva", false)]
        public void AutorizaEscolhaDeBocaSomenteParaRaloLinearDeCatalogo(string nome, bool esperado)
        {
            var coletor = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.ColetorPecasSanitarias", true);
            var metodo = coletor.GetMethod("RaloLinearNomeado", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.Equal(esperado, (bool)metodo.Invoke(null, new object[] { nome }));
        }

        [Theory]
        [InlineData("UnMEP_PH_AF-ESG_Bacia Sanitária com Caixa Acoplada / UnMEP", "Bacia")]
        [InlineData("Deca_Bacia Carrara_P.606_Caixa Acoplada / Dual Flux 3 lpf / 6 lpf", "Bacia")]
        [InlineData("Assento para bacia Carrara com caixa acoplada", "Desconhecido")]
        [InlineData("UnMEP_ACE_ESG_Caixa Sifonada 150 x 150 x 50 / UnMEP - Grelha Circular", "CaixaSifonada")]
        [InlineData("UnMEP_PH_ESG_Peça Genérica de Parede / UnMEP - Lavatório de Uso Coletivo", "Lavatorio")]
        [InlineData("Pia de cozinha", "PiaCozinha")]
        [InlineData("Pia / Cuba", "Desconhecido")]
        [InlineData("Lavatório / Pia de cozinha", "Desconhecido")]
        [InlineData("Adaptador para bacia sanitária", "Desconhecido")]
        [InlineData("Ralo linear", "Desconhecido")]
        [InlineData("Linear shower drain", "Desconhecido")]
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
        [InlineData("PVC Esgoto_Adaptador para Saida de Vaso Sanitário", "Bacia Sanitária BS (6 UHC)", true)]
        [InlineData("PVC Esgoto_Adaptador para Saida de Vaso Sanitário", "DN 100", false)]
        [InlineData("Adaptador para bacia sanitária", "Bacia sanitária", false)]
        [InlineData("Junção de passagem", "Bacia sanitária", false)]
        public void ReconheceNomeDaFamiliaETipoDoPontoTerminal(string familia, string nomeTipo, bool esperado)
        {
            var coletor = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.ColetorPecasSanitarias", true);
            Assert.Equal(esperado, (bool)coletor.GetMethod("NomeDePontoDeBacia", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { familia, nomeTipo }));
        }

        [Theory]
        [InlineData("Pia / Cuba", true, "Lavatorio,PiaCozinha")]
        [InlineData("Ralo linear Aminox", false, "RaloSeco,RaloSifonado")]
        [InlineData("Linear shower drain", true, "RaloSeco,RaloSifonado")]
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
            Assert.Null(medida.Invoke(null, new object[] { Array.Empty<double>(), "corpo", false }));
            Assert.Equal(150d, medida.Invoke(null, new object[] { new[] { 150d, 150.0001 }, "corpo", false }));
            var falha = Assert.Throws<TargetInvocationException>(() => medida.Invoke(null,
                new object[] { new[] { 125d, 150d }, "corpo", false }));
            Assert.IsType<ArgumentException>(falha.InnerException);
            Assert.Null(unidade.Invoke(null, new object[] { new[] { "", " " } }));
            Assert.Equal("A-101", unidade.Invoke(null, new object[] { new[] { "A-101", " A-101 " } }));
            falha = Assert.Throws<TargetInvocationException>(() => unidade.Invoke(null,
                new object[] { new[] { "A-101", "B-101" } }));
            Assert.IsType<ArgumentException>(falha.InnerException);
        }

        [Fact]
        public void FechoZeroConsistenteEAdmitidoSomenteParaLavatorio()
        {
            var tipo = Repositorio.Produto("TrichesMEP.Hidro")
                .GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.ColetorPecasSanitarias", true);
            var medida = tipo.GetMethod("MedidaUnica", BindingFlags.NonPublic | BindingFlags.Static);
            object Fecho(bool lavatorio, params double[] valores) => medida.Invoke(null, new object[] { valores, "fecho hídrico", lavatorio });
            Assert.Equal(0d, Fecho(true, 0, 0));
            Assert.Null(Fecho(true));
            Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() => Fecho(false, 0)).InnerException);
            Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() => Fecho(true, 0, 50)).InnerException);
            Assert.IsType<ArgumentException>(Assert.Throws<TargetInvocationException>(() => Fecho(true, -1)).InnerException);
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
