using System;
using System.IO;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.EstudosPreliminares;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.EstudosPreliminares
{
    public sealed class ServicoEstudosPreliminaresTests : IDisposable
    {
        private readonly string _pasta = Path.Combine(Path.GetTempPath(), "TrichesMEP-Estudos-" + Guid.NewGuid().ToString("N"));
        public ServicoEstudosPreliminaresTests() { Directory.CreateDirectory(_pasta); }
        public void Dispose() { if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true); }

        [Fact]
        public void NovoEstudoTemOrigemEEntradasAusentesSemAprovarResultado()
        {
            var s = new ServicoEstudosPreliminares();
            Assert.Equal("TrichesMEP.EstudosPreliminares", (string)s.Estudo["tipo"]);
            Assert.Equal(JTokenType.Null, s.Estudo["consumo"]["adotadoLdia"].Type);
            Assert.Equal(2, (int)s.Estudo["reservatorios"]["dias"]);
            Assert.Equal("modelo", (string)s.Estudo["populacao"]["modo"]);
            Assert.Equal(JTokenType.Null, s.Estudo["populacao"]["manual"]["pessoas"].Type);
            Assert.False((bool)s.Estudo["coleta"]["revalidada"]);
            JObject clone = s.Estudo; clone["nome"] = "Outra coisa";
            Assert.Equal("", (string)s.Estudo["nome"]);
        }

        [Fact]
        public void PopulacaoManualPersisteSemPerderParcelasENaoMigraLegado()
        {
            string path = Path.Combine(_pasta, "modo.json");
            var s = new ServicoEstudosPreliminares();
            JObject a = s.Estudo;
            a["populacao"]["modo"] = "manual";
            a["populacao"]["manual"] = new JObject { ["pessoas"] = 45, ["perCap"] = 200 };
            a["populacao"]["parcelas"] = new JArray(new JObject { ["id"] = "preservada", ["quantidade"] = 6 });
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = a }, _ => path, null).Ok);
            Assert.True(s.Executar(new JObject { ["cmd"] = "abrir" }, null, () => path).Ok);
            Assert.True(JToken.DeepEquals(a["populacao"], s.Estudo["populacao"]));
            ((JObject)a["populacao"]).Remove("modo");
            ((JObject)a["populacao"]).Remove("manual");
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = a }, _ => path, null).Ok);
            Assert.True(s.Executar(new JObject { ["cmd"] = "abrir" }, null, () => path).Ok);
            Assert.Null(s.Estudo["populacao"]["modo"]);
            Assert.True(JToken.DeepEquals(a["populacao"]["parcelas"], s.Estudo["populacao"]["parcelas"]));
        }

        [Fact]
        public void SalvarDescartaResultadoRecebidoEPreservaBackup()
        {
            string path = Path.Combine(_pasta, "estudo.json");
            var s = new ServicoEstudosPreliminares();
            JObject a = ServicoEstudosPreliminares.NovoEstudo();
            a["resultado"] = new JObject { ["completo"] = true, ["forjado"] = true };
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = a }, _ => path, () => null).Ok);
            Assert.Equal(JTokenType.Null, JObject.Parse(File.ReadAllText(path))["resultado"].Type);
            a["nome"] = "Revisão 2";
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = a }, _ => path, () => null).Ok);
            Assert.Equal("", (string)JObject.Parse(File.ReadAllText(path + ".bak"))["nome"]);
        }

        [Fact]
        public void AbrirExigeNovaConferenciaDoModeloEPreservaAdocaoManual()
        {
            string path = Path.Combine(_pasta, "estudo.json");
            JObject a = ServicoEstudosPreliminares.NovoEstudo();
            a["coleta"]["fontes"] = new JArray(new JObject { ["id"] = "v1" });
            a["coleta"]["revalidada"] = true;
            a["consumo"]["adotadoLdia"] = 8000;
            File.WriteAllText(path, a.ToString());
            var s = new ServicoEstudosPreliminares();
            Assert.True(s.Executar(new JObject { ["cmd"] = "abrir" }, _ => null, () => path).Ok);
            Assert.False((bool)s.Estudo["coleta"]["revalidada"]);
            Assert.True((bool)s.Estudo["coleta"]["exigeRecoleta"]);
            Assert.Equal(new[] { "v1" }, ((JArray)s.Estudo["coleta"]["fontesDesatualizadas"]).Values<string>());
            Assert.Equal(8000, (int)s.Estudo["consumo"]["adotadoLdia"]);
        }

        [Fact]
        public void AbreRegravaEReabreEstudoLegadoComMesmoDiscriminador()
        {
            string legado = Path.Combine(_pasta, "legado.json");
            File.WriteAllText(legado, @"{
              ""tipo"":""TrichesMEP.EstudosPreliminares"",""schema"":1,""nome"":""Prédio de teste"",
              ""identificacao"":{""obra"":""Obra original""},
              ""referencia"":{""arquivo"":""recalque-potavel_49.html"",
                ""sha256"":""FA254900C768E06D7499E555F09B2BAA9099F22BF726DF0206A97B0BA5297BA1"",""tabelasVersao"":""recalque-49""},
              ""coleta"":{""fontes"":[]},""ambientes"":[],
              ""populacao"":{""parcelas"":[]},
              ""consumo"":{""complementos"":{},""adotadoLdia"":5500},
              ""reservatorios"":{},""residuos"":{},""resultado"":null
            }");
            var servico = new ServicoEstudosPreliminares();
            Assert.True(servico.Executar(new JObject { ["cmd"] = "abrir" }, null, () => legado).Ok);
            string destino = Path.Combine(_pasta, "regravado.json");
            Assert.True(servico.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = servico.Estudo }, _ => destino, null).Ok);
            var reaberto = new ServicoEstudosPreliminares();
            Assert.True(reaberto.Executar(new JObject { ["cmd"] = "abrir" }, null, () => destino).Ok);
            Assert.Equal("TrichesMEP.EstudosPreliminares", (string)reaberto.Estudo["tipo"]);
            Assert.Equal(1, (int)reaberto.Estudo["schema"]);
            Assert.Equal("Obra original", (string)reaberto.Estudo["identificacao"]["obra"]);
            Assert.Equal(5500, (int)reaberto.Estudo["consumo"]["adotadoLdia"]);
        }

        [Theory]
        [InlineData("host")]
        [InlineData("inexistente")]
        public void ColetaRecusaOrigemAusenteDoContexto(string fonte)
        {
            var s = new ServicoEstudosPreliminares();
            Assert.False(s.Executar(new JObject { ["cmd"] = "coletar", ["estudo"] = ServicoEstudosPreliminares.NovoEstudo(),
                ["selecoes"] = new JArray(new JObject { ["fonteId"] = fonte }) }, null, null).Ok);
            Assert.False(s.Fechar);
            Assert.Null(s.PedidoColeta);
        }

        [Fact]
        public void ColetaAceitaProjetoAtualDisponivelEPreservaEscolhasEAdocoesManuais()
        {
            var s = new ServicoEstudosPreliminares(new JObject { ["fontes"] = new JArray(
                new JObject { ["id"] = "host", ["carregado"] = true }) });
            JObject estudo = s.Estudo;
            estudo["consumo"]["adotadoLdia"] = 8200;
            estudo["populacao"]["parcelas"] = new JArray(new JObject { ["id"] = "manual-1", ["populacao"] = 12 });
            var selecoes = new JArray(new JObject { ["fonteId"] = "host", ["faseId"] = "101",
                ["opcaoId"] = "-1", ["parametroUnidade"] = "Apartamento" });

            Assert.True(s.Executar(new JObject { ["cmd"] = "coletar", ["estudo"] = estudo,
                ["selecoes"] = selecoes }, null, null).Ok);
            Assert.True(s.Fechar);
            Assert.Equal("host", (string)s.PedidoColeta["selecoes"][0]["fonteId"]);
            Assert.Equal("101", (string)s.PedidoColeta["selecoes"][0]["faseId"]);
            Assert.Equal("-1", (string)s.PedidoColeta["selecoes"][0]["opcaoId"]);
            Assert.Equal("Apartamento", (string)s.PedidoColeta["selecoes"][0]["parametroUnidade"]);
            Assert.Equal(1, (int)s.Estudo["schema"]);
            Assert.Equal(8200, (int)s.Estudo["consumo"]["adotadoLdia"]);
            Assert.Equal(12, (int)s.Estudo["populacao"]["parcelas"][0]["populacao"]);
            selecoes[0]["faseId"] = "202";
            Assert.Equal("101", (string)s.PedidoColeta["selecoes"][0]["faseId"]);
        }

        [Fact]
        public void ColetaRecusaProjetoAtualIndisponivel()
        {
            var s = new ServicoEstudosPreliminares(new JObject { ["fontes"] = new JArray(
                new JObject { ["id"] = "host", ["carregado"] = false }) });
            Assert.False(s.Executar(new JObject { ["cmd"] = "coletar", ["estudo"] = s.Estudo,
                ["selecoes"] = new JArray(new JObject { ["fonteId"] = "host" }) }, null, null).Ok);
            Assert.False(s.Fechar);
            Assert.Null(s.PedidoColeta);
        }

        [Fact]
        public void ColetaRecusaProjetoAtualRepetidoSemSubstituirEstudo()
        {
            var s = new ServicoEstudosPreliminares(new JObject { ["fontes"] = new JArray(
                new JObject { ["id"] = "host", ["carregado"] = true }) });
            JObject estudo = s.Estudo;
            estudo["nome"] = "Não aceitar seleção duplicada";
            Assert.False(s.Executar(new JObject { ["cmd"] = "coletar", ["estudo"] = estudo,
                ["selecoes"] = new JArray(new JObject { ["fonteId"] = "host", ["faseId"] = "101" },
                    new JObject { ["fonteId"] = "host", ["faseId"] = "202" }) }, null, null).Ok);
            Assert.False(s.Fechar);
            Assert.Null(s.PedidoColeta);
            Assert.Equal("", (string)s.Estudo["nome"]);
        }

        [Fact]
        public void ColetaMistaPreservaIdsExatosESelecoesIndependentes()
        {
            const string vinculoId = "46df919e-63d8-4c98-a324-c79897657137-000001f4";
            var s = new ServicoEstudosPreliminares(new JObject { ["fontes"] = new JArray(
                new JObject { ["id"] = "host", ["carregado"] = true },
                new JObject { ["id"] = vinculoId, ["carregado"] = true }) });
            var selecoes = new JArray(
                new JObject { ["fonteId"] = "host", ["faseId"] = "101", ["opcaoId"] = "-1", ["parametroUnidade"] = "Apartamento" },
                new JObject { ["fonteId"] = vinculoId, ["faseId"] = "202", ["opcaoId"] = "303", ["parametroUnidade"] = "Unidade" });
            Assert.True(s.Executar(new JObject { ["cmd"] = "coletar", ["estudo"] = s.Estudo,
                ["selecoes"] = selecoes }, null, null).Ok);
            Assert.True(s.Fechar);
            Assert.Equal(2, ((JArray)s.PedidoColeta["selecoes"]).Count);
            Assert.True(JToken.DeepEquals(selecoes, s.PedidoColeta["selecoes"]));
            Assert.Empty((JArray)s.Estudo["ambientes"]);
        }

        [Fact]
        public void ColetaFechaDialogoSemAplicarPreviaAoEstudo()
        {
            var s = new ServicoEstudosPreliminares(new JObject { ["fontes"] = new JArray(new JObject { ["id"] = "v1", ["carregado"] = true }) });
            Assert.True(s.Executar(new JObject { ["cmd"] = "coletar", ["estudo"] = ServicoEstudosPreliminares.NovoEstudo(),
                ["selecoes"] = new JArray(new JObject { ["fonteId"] = "v1" }) }, null, null).Ok);
            Assert.True(s.Fechar); Assert.NotNull(s.PedidoColeta);
            Assert.True((bool)s.Carregar(true)["dados"]["alteracoesPendentes"]);
            s.ReceberPrevia(new JObject { ["ambientes"] = new JArray(new JObject { ["id"] = "a" }), ["fontes"] = new JArray(), ["pendencias"] = new JArray() });
            JObject carga = s.Carregar(true);
            Assert.Single((JArray)carga["dados"]["previa"]["ambientes"]);
            Assert.Empty((JArray)s.Estudo["ambientes"]);
        }

        [Fact]
        public void ArquivoDeOutraFuncionalidadeNaoSubstituiEstudoAtual()
        {
            string path = Path.Combine(_pasta, "outro.json");
            File.WriteAllText(path, "{\"schema\":1,\"tipo\":\"SPDA\"}");
            var s = new ServicoEstudosPreliminares();
            Assert.False(s.Executar(new JObject { ["cmd"] = "abrir" }, null, () => path).Ok);
            Assert.Equal("TrichesMEP.EstudosPreliminares", (string)s.Estudo["tipo"]);
        }

        [Fact]
        public void MemorialUsaCloneDasEntradasDescartaResultadoEValidaTipo()
        {
            var s = new ServicoEstudosPreliminares(); JObject a = s.Estudo;
            a["resultado"] = new JObject { ["completo"] = true };
            JObject payload = s.PrepararMemorial(a, "residuos");
            Assert.Equal("residuos", (string)payload["memorial"]);
            Assert.Equal(JTokenType.Null, payload["estudo"]["resultado"].Type);
            Assert.NotNull(payload["emitidoUtc"]);
            Assert.Throws<ArgumentException>(() => s.PrepararMemorial(a, "desconhecido"));
        }

        [Fact]
        public void NumeroNaoFinitoNaoEntraNoArquivoESelecaoRepetidaNaoFechaEstudo()
        {
            var s = new ServicoEstudosPreliminares(new JObject { ["fontes"] = new JArray(new JObject { ["id"] = "v1", ["carregado"] = true }) });
            JObject a = s.Estudo;
            a["consumo"]["adotadoLdia"] = double.NaN;
            Assert.False(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = a }, _ => Path.Combine(_pasta, "invalid.json"), null).Ok);
            Assert.False(File.Exists(Path.Combine(_pasta, "invalid.json")));
            Assert.False(s.Executar(new JObject { ["cmd"] = "coletar", ["estudo"] = s.Estudo,
                ["selecoes"] = new JArray(new JObject { ["fonteId"] = "v1" }, new JObject { ["fonteId"] = "v1" }) }, null, null).Ok);
            Assert.False(s.Fechar);
        }
    }
}
