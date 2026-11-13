using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.Servicos;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Servicos
{
    [Collection("Log")]
    public sealed class RoteadorAssincronoTests
    {
        [Fact]
        public async Task Exportacao_AguardaArquivoAntesDeResponderSucesso()
        {
            var pronto = new TaskCompletionSource<ResultadoOperacao>();
            var roteador = new RoteadorMensagens();
            roteador.RegistrarAsync("exportar", mensagem => pronto.Task);
            Task<JObject> resposta = roteador.DespacharAsync("{\"cmd\":\"exportar\"}");
            Assert.False(resposta.IsCompleted);
            pronto.SetResult(ResultadoOperacao.Sucesso("Arquivo gravado"));
            JObject resultado = await resposta;
            Assert.True((bool)resultado["ok"]);
            Assert.Equal("exportar", (string)resultado["cmd"]);
        }

        [Fact]
        public async Task FalhaAssincrona_RetornaErroSemAnunciarSucesso()
        {
            var roteador = new RoteadorMensagens();
            roteador.RegistrarAsync("exportar", mensagem => Task.FromException<ResultadoOperacao>(new InvalidOperationException("Disco indisponível")));
            JObject resultado = await roteador.DespacharAsync("{\"cmd\":\"exportar\"}");
            Assert.False((bool)resultado["ok"]);
            Assert.Contains("Disco indisponível", (string)resultado["mensagem"]);
        }

        [Fact]
        public async Task RegistroSincrono_SubstituiAssincronoEPreservaChamadorAntigo()
        {
            var roteador = new RoteadorMensagens();
            roteador.RegistrarAsync("tema", mensagem => Task.FromResult(ResultadoOperacao.Falha("antigo")));
            roteador.Registrar("tema", mensagem => ResultadoOperacao.Sucesso("novo"));
            Assert.Equal("novo", (string)(await roteador.DespacharAsync("{\"cmd\":\"tema\"}"))["mensagem"]);
            Assert.True((bool)roteador.Despachar("{\"cmd\":\"tema\"}")["ok"]);
        }

        [Fact]
        public async Task RegistroAssincrono_SubstituiSincronoSemBloquearDespachoAntigo()
        {
            var roteador = new RoteadorMensagens();
            roteador.Registrar("exportar", mensagem => ResultadoOperacao.Falha("antigo"));
            roteador.RegistrarAsync("exportar", mensagem => Task.FromResult(ResultadoOperacao.Sucesso("novo")));
            Assert.Equal("novo", (string)(await roteador.DespacharAsync("{\"cmd\":\"exportar\"}"))["mensagem"]);
            Assert.False((bool)roteador.Despachar("{\"cmd\":\"exportar\"}")["ok"]);
        }

        [Theory]
        [InlineData("[]")]
        [InlineData("{\"cmd\":7}")]
        [InlineData("{\"cmd\":\"inexistente\"}")]
        public async Task MensagemInvalida_NaoEscapaComoExcecao(string json)
        {
            JObject resposta = await new RoteadorMensagens().DespacharAsync(json);
            Assert.False((bool)resposta["ok"]);
        }
    }
}
