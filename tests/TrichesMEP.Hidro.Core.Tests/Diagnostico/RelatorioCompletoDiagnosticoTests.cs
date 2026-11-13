using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Diagnostico;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Diagnostico
{
    public class RelatorioCompletoDiagnosticoTests
    {
        static IdentidadeModelo Temporaria() => IdentidadeModelo.Criar("", "");
        static string Exportar(ResultadoDiagnostico resultado, PremissasDiagnostico premissas = null) =>
            RelatorioCompletoDiagnostico.ParaJson("Banheiro QA", Temporaria(), resultado,
                premissas ?? new PremissasDiagnostico(), false);

        [Fact]
        public void Exporta_snapshot_premissas_achados_e_limites_sem_declarar_conformidade()
        {
            var r = new ResultadoDiagnostico { Parcial = true, Avisos = new[] { "Leitura parcial" },
                Inicios = new[] { 17 }, Componentes = new[] { new ComponenteRede { Id = 17,
                    Portas = new[] { new PortaRede { ElementoId = 17, ConectorId = 0,
                        Conectada = false, ReferenciasCompletas = true } } } } };
            var inicio = DateTime.UtcNow;
            var j = JObject.Parse(Exportar(r));
            Assert.Equal(1, (int)j["Versao"]);
            Assert.Equal("Banheiro QA", (string)j["Projeto"]);
            Assert.False((bool)j["PremissasSalvas"]);
            Assert.False((bool)j["Identidade"]["Persistente"]);
            Assert.Equal("NaoInformado", (string)j["Premissas"]["Padrao"]);
            Assert.True((bool)j["Rede"]["Parcial"]);
            Assert.Equal(0, (int)j["Rede"]["Componentes"][0]["Portas"][0]["ConectorId"]);
            Assert.True(j["Achados"].Any());
            Assert.All(j["Achados"], a => { Assert.NotNull(a["Origem"]); Assert.NotNull(a["Situacao"]); });
            Assert.Contains("não comprova conformidade", (string)j["Limitacoes"], StringComparison.OrdinalIgnoreCase);
            Assert.InRange((DateTime)j["GeradoEmUtc"], inicio, DateTime.UtcNow);
            Assert.Equal(1, (double)j["ToleranciasTecnicas"]["DistanciaMm"]);
            Assert.Equal(5, (double)j["ToleranciasTecnicas"]["DesvioOposicaoGraus"]);
        }

        [Fact]
        public void Nao_finitos_viram_null_sem_mutar_snapshot()
        {
            var porta = new PortaRede { ElementoId = 17, PosicaoMm = new[] { double.NaN, double.PositiveInfinity, 7d } };
            var no = new ComponenteRede { Id = 17, DiametroMm = double.NaN, Portas = new[] { porta } };
            var r = new ResultadoDiagnostico { Componentes = new[] { no }, ComprimentoTotalMm = double.PositiveInfinity };
            var j = JObject.Parse(Exportar(r));
            Assert.Equal(JTokenType.Null, j["Rede"]["Componentes"][0]["DiametroMm"].Type);
            Assert.Equal(JTokenType.Null, j["Rede"]["Componentes"][0]["Portas"][0]["PosicaoMm"][0].Type);
            Assert.Equal(JTokenType.Null, j["Rede"]["ComprimentoTotalMm"].Type);
            Assert.True(double.IsNaN(no.DiametroMm.Value));
            Assert.True(double.IsNaN(porta.PosicaoMm[0]));
        }

        [Fact]
        public void Exportacao_temporaria_nao_pode_afirmar_ficha_salva()
        {
            Assert.Throws<ArgumentException>(() => RelatorioCompletoDiagnostico.ParaJson("QA", Temporaria(),
                new ResultadoDiagnostico(), new PremissasDiagnostico(), true));
        }

        [Fact]
        public void Recusa_ficha_invalida_e_argumentos_ausentes()
        {
            Assert.Throws<ArgumentException>(() => Exportar(new ResultadoDiagnostico(),
                new PremissasDiagnostico { AguaQuente = ContextoAguaQuente.Ausente, Recirculacao = true }));
            Assert.Throws<ArgumentNullException>(() => Exportar(null));
            Assert.Throws<ArgumentNullException>(() => RelatorioCompletoDiagnostico.ParaJson("QA", null,
                new ResultadoDiagnostico(), new PremissasDiagnostico(), false));
        }

        [Fact]
        public void Ficha_salva_identifica_arquivo_e_preserva_csv_anterior()
        {
            var identidade = IdentidadeModelo.Criar(@"C:\QA\Banheiro.rvt", "unico");
            var p = new PremissasDiagnostico { Padrao = PadraoImovel.Alto, AguaQuente = ContextoAguaQuente.Ausente, MaterialAF = "PVC" };
            var r = new ResultadoDiagnostico { Componentes = new[] { new ComponenteRede { Id = 1, Tipo = "=CMD", DiametroMm = 25 } } };
            var csvAntes = RelatorioDiagnostico.ParaCsv(r);
            var j = JObject.Parse(RelatorioCompletoDiagnostico.ParaJson("QA", identidade, r, p, true));
            Assert.Equal(identidade.Chave, (string)j["Identidade"]["Chave"]);
            Assert.True((bool)j["PremissasSalvas"]);
            Assert.Equal("Alto", (string)j["Premissas"]["Padrao"]);
            Assert.Equal(csvAntes, RelatorioDiagnostico.ParaCsv(r));
            Assert.Contains("'=CMD", csvAntes);
        }
    }
}