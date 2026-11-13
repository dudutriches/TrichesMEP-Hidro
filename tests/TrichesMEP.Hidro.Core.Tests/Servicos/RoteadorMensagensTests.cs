using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.Servicos;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Servicos
{
    /// <summary>Despachar sempre escreve no Log estático, que os testes de LogTests configuram: não rodam em paralelo.</summary>
    [Collection("Log")]
    public sealed class RoteadorMensagensTests
    {
        private static RoteadorMensagens RoteadorComEco()
        {
            var roteador = new RoteadorMensagens();
            roteador.Registrar("eco", m => ResultadoOperacao.Sucesso("ok", new JObject { ["x"] = 1 }));
            return roteador;
        }

        private static void AssertFalha(JObject resposta, string cmdEsperado)
        {
            Assert.Equal("resultado", (string)resposta["tipo"]);
            Assert.Equal(cmdEsperado, (string)resposta["cmd"]);
            Assert.False((bool)resposta["ok"]);
            Assert.False(string.IsNullOrWhiteSpace((string)resposta["mensagem"]));
            Assert.Equal(JTokenType.Array, resposta["erros"].Type);
        }

        [Fact]
        public void Despachar_ComandoRegistrado_DevolveResultadoDoManipulador()
        {
            JObject resposta = RoteadorComEco().Despachar("{\"cmd\":\"eco\"}");

            Assert.Equal("resultado", (string)resposta["tipo"]);
            Assert.Equal("eco", (string)resposta["cmd"]);
            Assert.True((bool)resposta["ok"]);
            Assert.Equal("ok", (string)resposta["mensagem"]);
            Assert.Empty((JArray)resposta["erros"]);
            Assert.Equal(1, (int)resposta["dados"]["x"]);
        }

        [Fact]
        public void Despachar_EntregaAMensagemInteiraAoManipulador()
        {
            JObject recebida = null;
            var roteador = new RoteadorMensagens();
            roteador.Registrar("salvarPerfil", m =>
            {
                recebida = m;
                return ResultadoOperacao.Sucesso();
            });

            roteador.Despachar("{\"cmd\":\"salvarPerfil\",\"nome\":\"Obra A\",\"dados\":{\"vigas\":{\"MarginCm\":7.5}}}");

            Assert.Equal("salvarPerfil", (string)recebida["cmd"]);
            Assert.Equal("Obra A", (string)recebida["nome"]);
            Assert.Equal(7.5, (double)recebida["dados"]["vigas"]["MarginCm"]);
        }

        [Fact]
        public void Despachar_ComandoDesconhecido_DevolveOkFalse()
        {
            JObject resposta = RoteadorComEco().Despachar("{\"cmd\":\"voar\"}");

            AssertFalha(resposta, "voar");
            Assert.Contains("voar", (string)resposta["mensagem"]);
        }

        [Fact]
        public void Despachar_ManipuladorLancaExcecao_DevolveOkFalseSemPropagar()
        {
            var roteador = new RoteadorMensagens();
            roteador.Registrar("salvar", m => throw new InvalidOperationException("falhou de propósito"));

            JObject resposta = roteador.Despachar("{\"cmd\":\"salvar\"}");

            AssertFalha(resposta, "salvar");
            Assert.Contains("falhou de propósito", (string)resposta["mensagem"]);
        }

        [Theory]
        [InlineData("")]
        [InlineData("{")]
        [InlineData("nao e json")]
        [InlineData("[1,2]")]
        [InlineData("\"texto\"")]
        [InlineData("{\"cmd\":\"eco\"} lixo")]
        public void Despachar_JsonInvalido_DevolveOkFalse(string json)
        {
            AssertFalha(RoteadorComEco().Despachar(json), "");
        }

        [Fact]
        public void Despachar_Nulo_DevolveOkFalse()
        {
            AssertFalha(RoteadorComEco().Despachar(null), "");
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"cmd\":5}")]
        [InlineData("{\"cmd\":\"\"}")]
        [InlineData("{\"cmd\":{}}")]
        public void Despachar_SemCmdValido_DevolveOkFalse(string json)
        {
            AssertFalha(RoteadorComEco().Despachar(json), "");
        }

        [Fact]
        public void Despachar_ErrosDeCampo_VaoNaResposta()
        {
            var roteador = new RoteadorMensagens();
            roteador.Registrar("salvar", m => ResultadoOperacao.Falha("Corrija os campos.", new List<ErroCampo>
            {
                new ErroCampo { Arquivo = "vigas", Campo = "MarginCm", Mensagem = "O valor não pode ser negativo." }
            }));

            JObject resposta = roteador.Despachar("{\"cmd\":\"salvar\"}");

            Assert.False((bool)resposta["ok"]);
            Assert.Equal("Corrija os campos.", (string)resposta["mensagem"]);
            JToken erro = resposta["erros"].Single();
            Assert.Equal("vigas", (string)erro["Arquivo"]);
            Assert.Equal("MarginCm", (string)erro["Campo"]);
            Assert.Equal("O valor não pode ser negativo.", (string)erro["Mensagem"]);
            Assert.Equal(JTokenType.Null, resposta["dados"].Type);
        }

        [Fact]
        public void Despachar_ManipuladorDevolveNulo_DevolveOkFalse()
        {
            var roteador = new RoteadorMensagens();
            roteador.Registrar("padroes", m => null);

            AssertFalha(roteador.Despachar("{\"cmd\":\"padroes\"}"), "padroes");
        }

        [Fact]
        public void Despachar_TextoComFormatoDeData_ChegaComoTexto()
        {
            var roteador = new RoteadorMensagens();
            roteador.Registrar("eco", m => ResultadoOperacao.Sucesso(null, m["dados"]));

            JObject resposta = roteador.Despachar("{\"cmd\":\"eco\",\"dados\":{\"WorksetName\":\"2026-10-13T10:00:00\"}}");

            JToken valor = resposta["dados"]["WorksetName"];
            Assert.Equal(JTokenType.String, valor.Type);
            Assert.Equal("2026-10-13T10:00:00", (string)valor);
            Assert.Equal("", (string)resposta["mensagem"]);
        }

        [Fact]
        public void Registrar_ArgumentosInvalidos_Lanca()
        {
            var roteador = new RoteadorMensagens();

            Assert.Throws<ArgumentException>(() => roteador.Registrar("", m => ResultadoOperacao.Sucesso()));
            Assert.Throws<ArgumentException>(() => roteador.Registrar("   ", m => ResultadoOperacao.Sucesso()));
            Assert.Throws<ArgumentNullException>(() => roteador.Registrar("eco", null));
        }
    }
}
