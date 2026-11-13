using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Diagnostico;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Diagnostico
{
    public sealed class PremissasDiagnosticoTests
    {
        [Fact]
        public void Nao_informado_continua_desconhecido_sem_assumir_materiais()
        {
            var premissas = new PremissasDiagnostico();
            Assert.Empty(premissas.Validar());
            var achados = AnalisadorPremissas.Analisar(premissas);
            Assert.Contains(achados, a => a.Codigo == "PREM_PADRAO" && a.Situacao == "Não avaliado");
            Assert.Contains(achados, a => a.Codigo == "PREM_AQ" && a.Situacao == "Não avaliado");
            Assert.Contains(achados, a => a.Codigo == "PREM_MATERIAL_AF" && a.Situacao == "Não avaliado");
            Assert.All(achados, a => Assert.False(string.IsNullOrWhiteSpace(a.Origem)));
            Assert.True(string.IsNullOrEmpty(premissas.MaterialAF));
            Assert.True(string.IsNullOrEmpty(premissas.MaterialAQ));
            Assert.Null(premissas.Recirculacao);
        }

        [Theory]
        [InlineData(ContextoAguaQuente.NaoInformado)]
        [InlineData(ContextoAguaQuente.Ausente)]
        [InlineData(ContextoAguaQuente.Individual)]
        public void Recirculacao_fora_da_central_bloqueia_inclusive_nao(ContextoAguaQuente contexto)
        {
            var premissas = new PremissasDiagnostico { AguaQuente = contexto, Recirculacao = false };
            Assert.NotEmpty(premissas.Validar());
        }

        [Theory]
        [InlineData(ContextoAguaQuente.NaoInformado)]
        [InlineData(ContextoAguaQuente.Ausente)]
        public void Material_AQ_sem_contexto_aplicavel_bloqueia(ContextoAguaQuente contexto)
        {
            Assert.NotEmpty(new PremissasDiagnostico { AguaQuente = contexto, MaterialAQ = "CPVC" }.Validar());
        }

        [Theory]
        [InlineData(ContextoAguaQuente.Individual)]
        [InlineData(ContextoAguaQuente.Central)]
        public void AQ_presente_com_material_desconhecido_fica_nao_avaliado(ContextoAguaQuente contexto)
        {
            var premissas = new PremissasDiagnostico { AguaQuente = contexto };
            Assert.Empty(premissas.Validar());
            Assert.Contains(AnalisadorPremissas.Analisar(premissas),
                a => a.Codigo == "PREM_MATERIAL_AQ" && a.Situacao == "Não avaliado");
        }

        [Fact]
        public void Recirculacao_nao_informada_so_vira_pendencia_na_central()
        {
            var central = AnalisadorPremissas.Analisar(new PremissasDiagnostico { AguaQuente = ContextoAguaQuente.Central });
            var individual = AnalisadorPremissas.Analisar(new PremissasDiagnostico { AguaQuente = ContextoAguaQuente.Individual });
            var ausente = AnalisadorPremissas.Analisar(new PremissasDiagnostico { AguaQuente = ContextoAguaQuente.Ausente });
            Assert.Contains(central, a => a.Codigo == "PREM_RECIRCULACAO" && a.Situacao == "Não avaliado");
            Assert.DoesNotContain(individual, a => a.Codigo == "PREM_RECIRCULACAO");
            Assert.DoesNotContain(ausente, a => a.Codigo == "PREM_RECIRCULACAO" || a.Codigo == "PREM_MATERIAL_AQ");
        }

        [Fact]
        public void Alto_padrao_informa_perfil_sem_declarar_obrigacao_normativa()
        {
            var premissas = new PremissasDiagnostico
            {
                Padrao = PadraoImovel.Alto, AguaQuente = ContextoAguaQuente.Ausente, MaterialAF = "PVC"
            };
            var achado = Assert.Single(AnalisadorPremissas.Analisar(premissas));
            Assert.Equal("ESG-L32", achado.Codigo);
            Assert.Equal("Informação", achado.Situacao);
            Assert.Equal("Padrão do escritório", achado.Origem);
            Assert.Null(achado.Medicao);
            Assert.Null(achado.Tolerancia);
            Assert.Null(achado.ElementoId);
        }

        [Fact]
        public void Premissas_completas_nao_inventam_achados_de_conformidade()
        {
            var premissas = new PremissasDiagnostico
            {
                Padrao = PadraoImovel.Medio, AguaQuente = ContextoAguaQuente.Central,
                MaterialAF = "PVC", MaterialAQ = "CPVC", Recirculacao = false
            };
            Assert.Empty(premissas.Validar());
            Assert.Empty(AnalisadorPremissas.Analisar(premissas));
        }

        [Fact]
        public void Enums_invalidos_bloqueiam_sem_virar_padrao_conhecido()
        {
            Assert.NotEmpty(new PremissasDiagnostico { Padrao = (PadraoImovel)99 }.Validar());
            Assert.NotEmpty(new PremissasDiagnostico { AguaQuente = (ContextoAguaQuente)99 }.Validar());
        }

        [Fact]
        public void Materiais_respeitam_limite_de_120_caracteres()
        {
            var premissas = new PremissasDiagnostico { AguaQuente = ContextoAguaQuente.Individual,
                MaterialAF = new string('a', 120), MaterialAQ = new string('b', 120) };
            Assert.Empty(premissas.Validar());
            premissas.MaterialAF += "a";
            Assert.NotEmpty(premissas.Validar());
            premissas.MaterialAF = "";
            premissas.MaterialAQ += "b";
            Assert.NotEmpty(premissas.Validar());
        }

        [Fact]
        public void Dados_invalidos_nao_geram_analise_parcialmente_confiavel()
        {
            Assert.Throws<ArgumentNullException>(() => AnalisadorPremissas.Analisar(null));
            Assert.Throws<ArgumentException>(() => AnalisadorPremissas.Analisar(
                new PremissasDiagnostico { Padrao = (PadraoImovel)99 }));
        }
    }
}
