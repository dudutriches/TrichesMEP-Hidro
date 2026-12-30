using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TrichesMEP.Hidro.Core.Config;
using TrichesMEP.Hidro.Core.EstudosPreliminares;
using TrichesMEP.Hidro.Core.Tests.Apoio;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.EstudosPreliminares
{
    public sealed class ServicoEstudosPreliminaresTests : IDisposable
    {
        private readonly PastaTemporaria _pasta = new PastaTemporaria();
        public void Dispose() => _pasta.Dispose();
        private string Arquivo(string nome) => Path.Combine(_pasta.Caminho, nome);

        // O menor estudo que o serviço aceita: o envelope do arquivo. As demais chaves são da página, que as completa.
        private static JObject EstudoMinimo() => JObject.Parse(@"{
          'tipo':'TrichesMEP.EstudosPreliminares','schema':1,'nome':'',
          'identificacao':{},
          'referencia':{'arquivo':'recalque-potavel_49.html','sha256':'FA254900C768E06D7499E555F09B2BAA9099F22BF726DF0206A97B0BA5297BA1','tabelasVersao':'recalque-49'},
          'coleta':{'fontes':[]},'ambientes':[],'populacao':{'parcelas':[]},'consumo':{'complementos':{}},'reservatorios':{},'residuos':{}
        }");

        private static JArray Fontes(params JObject[] fontes) => new JArray(fontes);
        private static JObject Fonte(string id, bool carregado = true) => new JObject { ["id"] = id, ["carregado"] = carregado };
        private static JObject Coletar(JObject estudo, params JObject[] selecoes) =>
            new JObject { ["cmd"] = "coletar", ["estudo"] = estudo, ["selecoes"] = new JArray(selecoes) };

        private static JObject Descrever(JObject estudo, string fonteId, bool? alterado = null)
        {
            var pedido = new JObject { ["cmd"] = "descrever", ["estudo"] = estudo, ["fonteId"] = fonteId, ["aba"] = "residuos" };
            if (alterado.HasValue) pedido["alterado"] = alterado.Value;
            return pedido;
        }

        [Fact]
        public void DescreverFechaAJanelaPedeSoAOrigemEPreservaEstudoPreviaAbaEAlteracao()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host"), Fonte("vinculo")));
            s.ReceberPrevia(new JObject { ["ambientes"] = new JArray(), ["fontes"] = new JArray() });
            JObject estudo = EstudoMinimo();
            estudo["nome"] = "Torre A";

            ResultadoOperacao resultado = s.Executar(Descrever(estudo, "vinculo", alterado: false), null, null);

            Assert.True(resultado.Ok, resultado.Mensagem);
            Assert.True(s.Fechar);
            Assert.Null(s.TomarPedidoDeColeta());
            Assert.Equal("vinculo", s.TomarPedidoDeDescricao());
            Assert.Null(s.TomarPedidoDeDescricao());
            var dados = (JObject)s.Carregar()["dados"];
            Assert.Equal("Torre A", (string)dados["estudo"]["nome"]);
            Assert.Equal(JTokenType.Object, dados["previa"].Type);
            Assert.Equal("residuos", (string)dados["aba"]);
            Assert.False((bool)dados["alteracoesPendentes"]);
            Assert.False(s.Fechar);
        }

        [Fact]
        public void DescreverSemDizerSeHaAlteracaoConsideraQueHa()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host")));
            Assert.True(s.Executar(Descrever(EstudoMinimo(), "host"), null, null).Ok);
            Assert.True((bool)s.Carregar()["dados"]["alteracoesPendentes"]);
        }

        [Theory]
        [InlineData("descarregado")]
        [InlineData("inexistente")]
        [InlineData("")]
        public void DescreverRecusaOrigemQueNaoPodeSerLidaSemFecharAJanela(string fonteId)
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host"), Fonte("descarregado", carregado: false)));
            ResultadoOperacao resultado = s.Executar(Descrever(EstudoMinimo(), fonteId), null, null);
            Assert.False(resultado.Ok);
            Assert.False(s.Fechar);
            Assert.Null(s.TomarPedidoDeDescricao());
            Assert.Null(s.Estudo);
        }

        [Fact]
        public void OrigemDescritaSubstituiAResumidaNasProximasCargas()
        {
            JObject resumida = Fonte("vinculo");
            resumida["parametrosUnidade"] = JValue.CreateNull();
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host"), resumida));
            JObject descrita = Fonte("vinculo");
            descrita["parametrosUnidade"] = new JArray("Apartamento");

            s.ReceberDescricao(descrita);
            descrita["parametrosUnidade"] = new JArray("alterada depois");

            var fontes = (JArray)s.Carregar()["dados"]["fontes"];
            Assert.Equal(new[] { "host", "vinculo" }, fontes.Select(f => (string)f["id"]));
            Assert.Equal(new[] { "Apartamento" }, fontes[1]["parametrosUnidade"].Values<string>());
        }

        [Fact]
        public void DescricaoDeOrigemDesconhecidaOuSemListaEhRecusada()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host")));
            JObject outra = Fonte("outra");
            outra["parametrosUnidade"] = new JArray();
            Assert.Throws<ArgumentException>(() => s.ReceberDescricao(outra));
            Assert.Throws<ArgumentException>(() => s.ReceberDescricao(Fonte("host")));
            Assert.Throws<ArgumentException>(() => s.ReceberDescricao(null));
        }

        [Fact]
        public void PrimeiraJanelaNaoTemEstudoEAPaginaComecaUmNovo()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host")), "TrichesMEP Hidro r52");
            Assert.Null(s.Estudo);
            var dados = (JObject)s.Carregar()["dados"];
            Assert.Equal(JTokenType.Null, dados["estudo"].Type);
            Assert.Equal(JTokenType.Null, dados["previa"].Type);
            Assert.Equal(JTokenType.Null, dados["aba"].Type);
            Assert.False((bool)dados["alteracoesPendentes"]);
            Assert.Equal("host", (string)dados["fontes"][0]["id"]);
            Assert.Equal("TrichesMEP Hidro r52", (string)dados["versao"]);
            // O tema não é assunto do serviço: quem monta a janela o acrescenta à carga.
            Assert.Null(dados["preferencias"]);
        }

        [Fact]
        public void EstudoDevolvidoEhCopia()
        {
            var s = new ServicoEstudosPreliminares();
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = EstudoMinimo() }, _ => Arquivo("copia.json"), null).Ok);
            JObject copia = s.Estudo; copia["nome"] = "Outra coisa";
            Assert.Equal("", (string)s.Estudo["nome"]);
            Assert.Equal("", (string)s.Carregar()["dados"]["estudo"]["nome"]);
        }

        [Fact]
        public void TodoComandoDeclaradoEhAtendido()
        {
            Assert.Equal(new[] { "salvar", "abrir", "coletar", "descrever", "fechar" }, ServicoEstudosPreliminares.Comandos);
            foreach (string cmd in ServicoEstudosPreliminares.Comandos)
            {
                ResultadoOperacao r = new ServicoEstudosPreliminares().Executar(new JObject { ["cmd"] = cmd }, _ => null, () => null);
                Assert.DoesNotContain("desconhecido", r.Mensagem ?? "");
            }
            ResultadoOperacao outro = new ServicoEstudosPreliminares().Executar(new JObject { ["cmd"] = "apagar" }, null, null);
            Assert.False(outro.Ok);
            Assert.Contains("desconhecido", outro.Mensagem);
        }

        [Fact]
        public void PopulacaoManualPersisteSemPerderParcelasENaoMigraLegado()
        {
            string path = Arquivo("modo.json");
            var s = new ServicoEstudosPreliminares();
            JObject a = EstudoMinimo();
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
            string path = Arquivo("estudo.json");
            var s = new ServicoEstudosPreliminares();
            JObject a = EstudoMinimo();
            a["resultado"] = new JObject { ["completo"] = true, ["forjado"] = true };
            ResultadoOperacao gravado = s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = a }, _ => path, () => null);
            Assert.True(gravado.Ok);
            // A página continua com o estudo que enviou: a resposta só confirma que não há mais o que gravar.
            Assert.Null(gravado.Dados["estudo"]);
            Assert.False((bool)gravado.Dados["alteracoesPendentes"]);
            Assert.Equal(JTokenType.Null, JObject.Parse(File.ReadAllText(path))["resultado"].Type);
            a["nome"] = "Revisão 2";
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = a }, _ => path, () => null).Ok);
            Assert.Equal("", (string)JObject.Parse(File.ReadAllText(path + ".bak"))["nome"]);
        }

        [Fact]
        public void GravacaoEAberturaCanceladasNaoMudamNada()
        {
            var s = new ServicoEstudosPreliminares();
            ResultadoOperacao gravacao = s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = EstudoMinimo() }, _ => null, null);
            ResultadoOperacao abertura = s.Executar(new JObject { ["cmd"] = "abrir" }, null, () => null);
            Assert.True(gravacao.Ok); Assert.Null(gravacao.Dados);
            Assert.True(abertura.Ok); Assert.Null(abertura.Dados);
            Assert.Null(s.Estudo);
        }

        [Fact]
        public void AbrirExigeNovaConferenciaDoModeloEPreservaAdocaoManual()
        {
            string path = Arquivo("estudo.json");
            JObject a = EstudoMinimo();
            a["coleta"]["fontes"] = new JArray(new JObject { ["id"] = "v1" });
            a["coleta"]["revalidada"] = true;
            a["consumo"]["adotadoLdia"] = 8000;
            File.WriteAllText(path, a.ToString());
            var s = new ServicoEstudosPreliminares();
            ResultadoOperacao aberto = s.Executar(new JObject { ["cmd"] = "abrir" }, _ => null, () => path);
            Assert.True(aberto.Ok);
            Assert.False((bool)s.Estudo["coleta"]["revalidada"]);
            Assert.True((bool)s.Estudo["coleta"]["exigeRecoleta"]);
            Assert.Equal(new[] { "v1" }, ((JArray)s.Estudo["coleta"]["fontesDesatualizadas"]).Values<string>());
            Assert.Equal(8000, (int)s.Estudo["consumo"]["adotadoLdia"]);
            // O estudo aberto vai na resposta: é ele que a página passa a mostrar.
            Assert.True(JToken.DeepEquals(s.Estudo, aberto.Dados["estudo"]));
            Assert.False((bool)aberto.Dados["alteracoesPendentes"]);
        }

        [Fact]
        public void AbreRegravaEReabreEstudoLegadoComMesmoDiscriminador()
        {
            string legado = Arquivo("legado.json");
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
            string destino = Arquivo("regravado.json");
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
            Assert.False(s.Executar(Coletar(EstudoMinimo(), new JObject { ["fonteId"] = fonte }), null, null).Ok);
            Assert.False(s.Fechar);
            Assert.Null(s.TomarPedidoDeColeta());
        }

        [Fact]
        public void ColetaAceitaProjetoAtualDisponivelEPreservaEscolhasEAdocoesManuais()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host")));
            JObject estudo = EstudoMinimo();
            estudo["consumo"]["adotadoLdia"] = 8200;
            estudo["populacao"]["parcelas"] = new JArray(new JObject { ["id"] = "manual-1", ["populacao"] = 12 });
            var selecao = new JObject { ["fonteId"] = "host", ["faseId"] = "101", ["opcaoId"] = "-1", ["parametroUnidade"] = "Apartamento" };

            Assert.True(s.Executar(Coletar(estudo, selecao), null, null).Ok);
            Assert.True(s.Fechar);
            JArray pedido = s.TomarPedidoDeColeta();
            Assert.Equal("host", (string)pedido[0]["fonteId"]);
            Assert.Equal("101", (string)pedido[0]["faseId"]);
            Assert.Equal("-1", (string)pedido[0]["opcaoId"]);
            Assert.Equal("Apartamento", (string)pedido[0]["parametroUnidade"]);
            Assert.Equal(1, (int)s.Estudo["schema"]);
            Assert.Equal(8200, (int)s.Estudo["consumo"]["adotadoLdia"]);
            Assert.Equal(12, (int)s.Estudo["populacao"]["parcelas"][0]["populacao"]);
            selecao["faseId"] = "202";
            Assert.Equal("101", (string)pedido[0]["faseId"]);
            // O pedido é entregue uma vez: a próxima janela não repete a leitura.
            Assert.Null(s.TomarPedidoDeColeta());
        }

        [Fact]
        public void ColetaRecusaProjetoAtualIndisponivel()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host", carregado: false)));
            Assert.False(s.Executar(Coletar(EstudoMinimo(), new JObject { ["fonteId"] = "host" }), null, null).Ok);
            Assert.False(s.Fechar);
            Assert.Null(s.TomarPedidoDeColeta());
        }

        [Fact]
        public void ColetaRecusaProjetoAtualRepetidoSemSubstituirEstudo()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host")));
            JObject guardado = EstudoMinimo();
            guardado["nome"] = "Estudo guardado";
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = guardado }, _ => Arquivo("guardado.json"), null).Ok);
            JObject estudo = EstudoMinimo();
            estudo["nome"] = "Não aceitar seleção duplicada";
            Assert.False(s.Executar(Coletar(estudo, new JObject { ["fonteId"] = "host", ["faseId"] = "101" },
                new JObject { ["fonteId"] = "host", ["faseId"] = "202" }), null, null).Ok);
            Assert.False(s.Fechar);
            Assert.Null(s.TomarPedidoDeColeta());
            Assert.Equal("Estudo guardado", (string)s.Estudo["nome"]);
        }

        [Fact]
        public void ColetaMistaPreservaIdsExatosESelecoesIndependentes()
        {
            const string vinculoId = "46df919e-63d8-4c98-a324-c79897657137-000001f4";
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("host"), Fonte(vinculoId)));
            var selecoes = new[]
            {
                new JObject { ["fonteId"] = "host", ["faseId"] = "101", ["opcaoId"] = "-1", ["parametroUnidade"] = "Apartamento" },
                new JObject { ["fonteId"] = vinculoId, ["faseId"] = "202", ["opcaoId"] = "303", ["parametroUnidade"] = "Unidade" },
            };
            Assert.True(s.Executar(Coletar(EstudoMinimo(), selecoes), null, null).Ok);
            Assert.True(s.Fechar);
            JArray pedido = s.TomarPedidoDeColeta();
            Assert.Equal(2, pedido.Count);
            Assert.True(JToken.DeepEquals(new JArray(selecoes), pedido));
            Assert.Empty((JArray)s.Estudo["ambientes"]);
        }

        [Fact]
        public void ColetaFechaDialogoSemAplicarPreviaAoEstudoEDevolveAAbaDaPagina()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("v1")));
            JObject pedido = Coletar(EstudoMinimo(), new JObject { ["fonteId"] = "v1" });
            pedido["aba"] = "residuos";
            Assert.True(s.Executar(pedido, null, null).Ok);
            Assert.True(s.Fechar); Assert.NotNull(s.TomarPedidoDeColeta());
            s.ReceberPrevia(new JObject { ["ambientes"] = new JArray(new JObject { ["id"] = "a" }), ["fontes"] = new JArray(), ["pendencias"] = new JArray() });
            var dados = (JObject)s.Carregar()["dados"];
            Assert.False(s.Fechar);
            Assert.True((bool)dados["alteracoesPendentes"]);
            Assert.Single((JArray)dados["previa"]["ambientes"]);
            Assert.Equal("residuos", (string)dados["aba"]);
            Assert.Empty((JArray)dados["estudo"]["ambientes"]);
            Assert.Throws<ArgumentException>(() => s.ReceberPrevia(new JObject { ["ambientes"] = "x" }));
        }

        [Fact]
        public void LeituraSemPreviaDevolveNaCargaAsSelecoesPedidas()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("v1")));
            Assert.Equal(JTokenType.Null, s.Carregar()["dados"]["selecoes"]?.Type);
            var selecao = new JObject { ["fonteId"] = "v1", ["faseId"] = "f2", ["opcaoId"] = "-1", ["faseDefinidaPor"] = "manual" };
            Assert.True(s.Executar(Coletar(EstudoMinimo(), selecao), null, null).Ok);
            Assert.NotNull(s.TomarPedidoDeColeta());
            // Leitura cancelada: nenhuma prévia chega, e a fase escolhida volta com a janela.
            var dados = (JObject)s.Carregar()["dados"];
            Assert.Equal(JTokenType.Null, dados["previa"].Type);
            Assert.True(JToken.DeepEquals(new JArray(selecao), dados["selecoes"]));
        }

        [Fact]
        public void AbrirOutroEstudoDescartaAsSelecoesDaUltimaLeitura()
        {
            string path = Arquivo("aberto.json");
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("v1")));
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = EstudoMinimo() }, _ => path, null).Ok);
            var selecao = new JObject { ["fonteId"] = "v1", ["faseId"] = "f2", ["opcaoId"] = "-1", ["faseDefinidaPor"] = "manual" };
            Assert.True(s.Executar(Coletar(EstudoMinimo(), selecao), null, null).Ok);
            Assert.NotNull(s.TomarPedidoDeColeta());
            s.Carregar();
            // Eram do estudo anterior, como a prévia: a reabertura do descrever não as aplica ao estudo aberto.
            Assert.True(s.Executar(new JObject { ["cmd"] = "abrir" }, null, () => path).Ok);
            Assert.True(s.Executar(Descrever(s.Estudo, "v1"), null, null).Ok);
            Assert.Equal("v1", s.TomarPedidoDeDescricao());
            Assert.Equal(JTokenType.Null, s.Carregar()["dados"]["selecoes"].Type);
        }

        [Fact]
        public void DescreverDevolveNaCargaAsSelecoesDaPagina()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("v1")));
            var selecao = new JObject { ["fonteId"] = "v1", ["faseId"] = "f2", ["opcaoId"] = "-1", ["faseDefinidaPor"] = "manual" };
            JObject pedido = Descrever(EstudoMinimo(), "v1");
            pedido["selecoes"] = new JArray(selecao);
            Assert.True(s.Executar(pedido, null, null).Ok);
            Assert.Equal("v1", s.TomarPedidoDeDescricao());
            s.ReceberDescricao(new JObject { ["id"] = "v1", ["carregado"] = true, ["parametrosUnidade"] = new JArray("Apartamento") });
            // A fase trocada na página antes de pedir a lista volta com a janela.
            Assert.True(JToken.DeepEquals(new JArray(selecao), s.Carregar()["dados"]["selecoes"]));
        }

        [Fact]
        public void PreviaDaLeituraTomaOLugarDasSelecoesPedidas()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("v1")));
            Assert.True(s.Executar(Coletar(EstudoMinimo(), new JObject { ["fonteId"] = "v1", ["faseId"] = "f2" }), null, null).Ok);
            Assert.NotNull(s.TomarPedidoDeColeta());
            s.ReceberPrevia(new JObject { ["ambientes"] = new JArray(), ["fontes"] = new JArray() });
            // A leitura terminou: vale a seleção da prévia, e a pedida não volta acima dela.
            Assert.Equal(JTokenType.Null, s.Carregar()["dados"]["selecoes"].Type);
        }

        [Fact]
        public void ArquivoDeOutraFuncionalidadeNaoSubstituiEstudoAtual()
        {
            string path = Arquivo("outro.json");
            File.WriteAllText(path, "{\"schema\":1,\"tipo\":\"SPDA\"}");
            var s = new ServicoEstudosPreliminares();
            JObject meu = EstudoMinimo();
            meu["nome"] = "Meu estudo";
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = meu }, _ => Arquivo("meu.json"), null).Ok);
            Assert.False(s.Executar(new JObject { ["cmd"] = "abrir" }, null, () => path).Ok);
            Assert.Equal("Meu estudo", (string)s.Estudo["nome"]);
        }

        [Fact]
        public void MemorialUsaCloneDasEntradasDescartaResultadoEValidaTipo()
        {
            var s = new ServicoEstudosPreliminares(); JObject a = EstudoMinimo();
            a["resultado"] = new JObject { ["completo"] = true };
            JObject payload = s.PrepararMemorial(a, ServicoEstudosPreliminares.MemorialDeResiduos);
            Assert.Equal("residuos", (string)payload["memorial"]);
            Assert.Equal(JTokenType.Null, payload["estudo"]["resultado"].Type);
            Assert.NotNull(payload["emitidoUtc"]);
            Assert.Equal("integrado", (string)s.PrepararMemorial(a, ServicoEstudosPreliminares.MemorialIntegrado)["memorial"]);
            Assert.Throws<ArgumentException>(() => s.PrepararMemorial(a, "desconhecido"));
            Assert.Throws<ArgumentException>(() => s.PrepararMemorial(a, null));
            Assert.Throws<ArgumentException>(() => s.PrepararMemorial(null, ServicoEstudosPreliminares.MemorialIntegrado));
        }

        // A página guarda no campo o número que recusou e conta com ele de volta para o apontar.
        [Fact]
        public void NumeroRecusadoPelaPaginaVoltaComoTextoNoMemorialENoArquivo()
        {
            string path = Arquivo("recusado.json");
            var s = new ServicoEstudosPreliminares(); JObject a = EstudoMinimo();
            a["residuos"]["populacao"] = "2.000";
            Assert.Equal("2.000", (string)s.PrepararMemorial(a, ServicoEstudosPreliminares.MemorialDeResiduos)["estudo"]["residuos"]["populacao"]);
            Assert.True(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = a }, _ => path, null).Ok);
            Assert.True(s.Executar(new JObject { ["cmd"] = "abrir" }, null, () => path).Ok);
            Assert.Equal(JTokenType.String, s.Estudo["residuos"]["populacao"].Type);
            Assert.Equal("2.000", (string)s.Estudo["residuos"]["populacao"]);
        }

        [Fact]
        public void NomeDoPdfUsaObraOuNomeSemCaracteresProibidos()
        {
            JObject a = EstudoMinimo();
            Assert.Equal("Estudos Preliminares_estudos_preliminares.pdf", ServicoEstudosPreliminares.NomeDoPdf(a, ServicoEstudosPreliminares.MemorialIntegrado));
            a["nome"] = "Prédio A";
            Assert.Equal("Prédio A_residuos.pdf", ServicoEstudosPreliminares.NomeDoPdf(a, ServicoEstudosPreliminares.MemorialDeResiduos));
            a["identificacao"]["obra"] = "Obra 1/2: \"Torre\"";
            Assert.Equal("Obra 1_2_ _Torre__estudos_preliminares.pdf", ServicoEstudosPreliminares.NomeDoPdf(a, ServicoEstudosPreliminares.MemorialIntegrado));
        }

        [Fact]
        public void RecusaInteiroAcimaDeUInt64SemVazarInvalidCastException()
        {
            var s = new ServicoEstudosPreliminares();
            JObject estudo = EstudoMinimo();
            estudo["residuos"]["populacao"] = JToken.Parse("999999999999999999999999999999");
            string caminho = Arquivo("inteiro.json");
            File.WriteAllText(caminho, estudo.ToString());

            ResultadoOperacao resultado = s.Executar(new JObject { ["cmd"] = "abrir" }, null, () => caminho);
            Assert.False(resultado.Ok);
            Assert.Contains("não finito", resultado.Mensagem);
            var erro = Assert.Throws<ArgumentException>(() =>
                s.PrepararMemorial(estudo, ServicoEstudosPreliminares.MemorialIntegrado));
            Assert.Contains("não finito", erro.Message);
        }

        [Fact]
        public void NumeroNaoFinitoNaoEntraNoArquivoESelecaoRepetidaNaoFechaEstudo()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("v1")));
            JObject a = EstudoMinimo();
            a["consumo"]["adotadoLdia"] = double.NaN;
            Assert.False(s.Executar(new JObject { ["cmd"] = "salvar", ["estudo"] = a }, _ => Arquivo("invalid.json"), null).Ok);
            Assert.False(File.Exists(Arquivo("invalid.json")));
            Assert.False(s.Executar(Coletar(EstudoMinimo(), new JObject { ["fonteId"] = "v1" }, new JObject { ["fonteId"] = "v1" }), null, null).Ok);
            Assert.False(s.Fechar);
        }

        [Fact]
        public void ColetaSemOrigemEComOrigensDemaisTemMensagensProprias()
        {
            var s = new ServicoEstudosPreliminares(Fontes(Fonte("v1")));
            ResultadoOperacao vazia = s.Executar(Coletar(EstudoMinimo()), null, null);
            var muitas = new JObject[101];
            for (int i = 0; i < muitas.Length; i++) muitas[i] = new JObject { ["fonteId"] = "v" + i };
            ResultadoOperacao demais = s.Executar(Coletar(EstudoMinimo(), muitas), null, null);
            Assert.Contains("pelo menos uma", vazia.Mensagem);
            Assert.Contains("no máximo 100", demais.Mensagem);
        }
    }
}
