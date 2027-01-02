using System.Globalization;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria.ApoioRamal;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class TextoTracadoRamalTests
    {
        private static EstadoTracadoRamal Com(double x, double y)
        {
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(new Ponto(x, y, 0), TracadoRamal.CalcularAlternativas(Saida(), x, y, out _));
            return estado;
        }

        [Theory]
        [InlineData(45, "Junção de 45°", "2 tubo(s)")]
        [InlineData(90, "Tê de 90°", "1 tubo(s)")]
        public void EntradaNaPrumadaMostraACotaDaBocaEContaADiagonal(int angulo, string peca, string tubos)
        {
            var trecho = new TrechoColunaRamal(42, 0, 3000, 150, true);
            var coluna = new ColunaPrumadaRamal(3000, 0, Sistema, false, new[] { trecho });
            var destino = DestinoRamal.AvaliarComPrumadas(Saida(), null, null, new[] { coluna }, new Ponto(3000, 0, 0),
                100, true, null, null, false, null, null, (_, a) => a != angulo ? null :
                    new MedidaEntradaPrumadaRamal(100, a == 45 ? 100 : 0, usaReducao: true));
            var estado = new EstadoTracadoRamal();
            estado.AtualizarDestino(destino.PontoMm, destino.Alternativas);
            Assert.True(estado.Fixar());

            string cota = angulo == 45 ? "-30,9 cm" : "-2,9 cm";
            var cartao = TextoTracadoRamal.CartaoNaPrumada(estado, 1000, null);
            Assert.Contains(peca + " com redução na prumada 42", cartao);
            Assert.Contains(cota, cartao);
            Assert.DoesNotContain("ponta livre", cartao);
            var painel = TextoTracadoRamal.PainelParaDestino(estado, 1000, null, false, 42, null,
                false, false, false, null, false);
            Assert.Equal("Prumada fixada", painel.EstadoCurto);
            Assert.Contains("Enter para ligar", painel.Titulo);
            Assert.Equal("Ramal DN 100 · Prumada DN 150", painel.Diametro);
            Assert.Equal(cota, painel.Cota);
            Assert.Equal("290 cm", painel.Comprimento);
            Assert.Equal(cota.TrimStart('-'), painel.Queda);
            Assert.Contains(peca, painel.Detalhe);
            Assert.True(painel.PodeConfirmar);
            var resumo = TextoTracadoRamal.CriadoNaPrumada(estado.Atual, "Peça do catálogo");
            Assert.Contains(tubos + ", 290 cm", resumo);
            Assert.EndsWith("; ligado à prumada 42.", resumo);
        }

        [Fact]
        public void CartaoTrazPosicaoNomeEMedidasDaRota()
        {
            string[] linhas = TextoTracadoRamal.Cartao(Com(3000, 500), null, null).Split('\n');
            Assert.Equal(2, linhas.Length);
            Assert.Equal("1/3 · Desvio a 45° no final", linhas[0]);
            Assert.Contains("1% · desce 3,21 cm · DN 100", linhas[1]);
        }

        [Fact]
        public void CamposDaBarraUsamCentimetrosEPortuguesComOutraCulturaAtiva()
        {
            var anterior = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                var estado = Com(3000, 500);
                var painel = TextoTracadoRamal.Painel(estado, 1000, null, false, null, "Trecho criado.");
                Assert.Equal("Prévia livre", painel.EstadoCurto);
                Assert.Equal("Clique na planta para criar o trecho e seguir.", painel.Instrucao);
                Assert.Equal("Desvio a 45° no final", painel.NomeRota);
                Assert.Equal("1 de 3", painel.OpcaoRota);
                Assert.Equal("DN 100", painel.Diametro);
                Assert.Equal("1%", painel.Inclinacao);
                Assert.Equal("320,71 cm", painel.Comprimento);
                Assert.Equal("3,21 cm", painel.Queda);
                Assert.Equal("-3,21 cm", painel.Cota);
                Assert.Equal("Trecho criado.", painel.UltimoResultado);
                Assert.Null(painel.Detalhe);
                Assert.False(painel.TemImpedimento || painel.Fixado);
                Assert.Equal("0,05 cm", TextoTracadoRamal.Centimetros(0.5));
                Assert.Contains("320,71 cm", TextoTracadoRamal.Cartao(estado, null, null));
            }
            finally { CultureInfo.CurrentCulture = anterior; }
        }

        [Fact]
        public void EstadosOrientamOEncaixeSemExibirMedidasDeUmaRotaRecusada()
        {
            var espera = TextoTracadoRamal.Painel(Com(-500, 0), 0, null, false, null, null, origemLateral: true);
            Assert.Contains("lado da saída", espera.Detalhe);
            var impedido = TextoTracadoRamal.Painel(Com(-500, 0), 0, "Revise a cota.", false, null, null);
            Assert.Equal("Revise o destino", impedido.EstadoCurto);
            Assert.Equal("Mova o cursor para rever o encaixe.", impedido.Instrucao);
            Assert.Equal("Revise a cota.", impedido.Detalhe);
            Assert.True(impedido.TemImpedimento);
            Assert.All(new[] { impedido.NomeRota, impedido.OpcaoRota, impedido.Diametro, impedido.Inclinacao,
                impedido.Comprimento, impedido.Queda, impedido.Cota }, item => Assert.Null(item));
            var estado = Com(3000, 0);
            Assert.True(estado.Fixar());
            var ligado = TextoTracadoRamal.Painel(estado, 0, "Junção de 45°.", false, 123, null, naPrincipal: true, dnPrincipalMm: 150);
            Assert.Equal("Principal fixada", ligado.EstadoCurto);
            Assert.True(ligado.Fixado);
            Assert.Equal("Clique de novo ou pressione Enter para ligar.", ligado.Instrucao);
            Assert.Null(ligado.OpcaoRota);
            Assert.Equal("Junção de 45°.", ligado.Detalhe);
            Assert.Equal("Ramal DN 100 · Principal DN 150", ligado.Diametro);
            var livre = TextoTracadoRamal.Painel(estado, 0, null, false, null, null);
            Assert.Equal("Destino fixado", livre.EstadoCurto);
            Assert.Equal("Clique de novo ou pressione Enter para criar o trecho.", livre.Instrucao);
            var montando = TextoTracadoRamal.Painel(estado, 0, null, true, null, null);
            Assert.Equal("Montando o ramal", montando.EstadoCurto);
            Assert.Null(montando.Instrucao);
        }

        [Fact]
        public void CartaoAcrescentaAPontaCapturadaEAMensagem()
        {
            string[] linhas = TextoTracadoRamal.Cartao(Com(3000, 500), "Aviso da ligação.", 123).Split('\n');
            Assert.Equal(new[] { "Prende na ponta livre do tubo 123", "Aviso da ligação." }, new[] { linhas[2], linhas[3] });
            // Sem rota, só o motivo: nunca um cartão vazio quando há o que dizer.
            Assert.Equal("Motivo.", TextoTracadoRamal.Cartao(Com(-500, 0), "Motivo.", 123));
        }

        [Theory]
        [InlineData(false, false, false, "Clique cria e segue  ·  Botão direito fixa sem prender em ponta  ·  Esc encerra")]
        [InlineData(false, true, false, "Clique fixa a ligação  ·  Botão direito fixa sem prender em ponta  ·  Esc encerra")]
        [InlineData(false, false, true, "Clique cria e segue  ·  Botão direito fixa sem prender em ponta  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
        [InlineData(false, true, true, "Clique fixa a ligação  ·  Botão direito fixa sem prender em ponta  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
        [InlineData(true, false, false, "Clique ou Enter cria e segue  ·  Esc encerra")]
        [InlineData(true, true, false, "Clique ou Enter liga e encerra  ·  Esc encerra")]
        [InlineData(true, false, true, "Clique ou Enter cria e segue  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
        [InlineData(true, true, true, "Clique ou Enter liga e encerra  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
        public void AtalhosCompletosSeguemFixacaoCapturaEAlternativas(bool fixado, bool liga, bool variasRotas, string esperado)
        {
            var estado = Com(3000, variasRotas ? 500 : 0);
            if (fixado) Assert.True(estado.Fixar());
            Assert.Equal(esperado, TextoTracadoRamal.Atalhos(estado, false, liga));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MontagemOcultaAtalhosComESemPontaCapturada(bool liga)
        {
            var estado = Com(3000, 500);
            Assert.True(estado.Fixar());
            Assert.Equal("Montando o ramal…", TextoTracadoRamal.Atalhos(estado, true, liga));
        }

        [Fact]
        public void BarraSemRotaConvidaOuDizOMotivoEExplicaOsBotoesDesabilitados()
        {
            var estado = Com(-500, 0);
            PainelTracadoRamal painel = TextoTracadoRamal.Painel(estado, 0, null, false, null, null);
            Assert.Equal("Clique na planta para criar o trecho e seguir", painel.Titulo);
            Assert.Equal("Indique um destino à frente da ponta selecionada.", painel.Dados);
            Assert.False(painel.PodeAlternar || painel.PodeAjustar || painel.PodeConfirmar);
            Assert.Null(painel.DicaAlternar);
            Assert.Equal("Fixe o destino primeiro: botão direito num ponto livre ou clique numa ligação.", painel.DicaAjustar);
            Assert.Equal(painel.DicaAjustar, painel.DicaConfirmar);
            Assert.Equal("Motivo.", TextoTracadoRamal.Painel(estado, 0, "Motivo.", false, null, null).Dados);
            Assert.StartsWith("Encerrar mantém os trechos já confirmados.", painel.Rodape);
        }

        [Fact]
        public void BarraComRotaTrazMedidasCotaFinalPontaCapturadaEMensagem()
        {
            var estado = Com(3000, 500);
            string[] linhas = TextoTracadoRamal.Painel(estado, 900, "Aviso da ligação.", false, 123, null).Dados.Split('\n');
            Assert.Equal("Desvio a 45° no final · opção 1/3", linhas[0]);
            Assert.Equal("DN 100 · 1% · 320,71 cm", linhas[1]);
            Assert.Equal("Queda 3,21 cm · cota final 6,79 cm", linhas[2]);
            Assert.Equal(new[] { "Presa à ponta livre do tubo 123.", "Aviso da ligação." }, new[] { linhas[3], linhas[4] });
            Assert.Equal(3, TextoTracadoRamal.Painel(estado, 900, null, false, null, null).Dados.Split('\n').Length);
        }

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(true, false, false)]
        [InlineData(true, true, false)]
        [InlineData(true, false, true)]
        public void BarraHabilitaCadaBotaoConformeFixacaoRotasEMontagem(bool fixado, bool liga, bool ocupada)
        {
            var estado = Com(3000, 500);
            if (fixado) Assert.True(estado.Fixar());
            PainelTracadoRamal painel = TextoTracadoRamal.Painel(estado, 0, null, ocupada, liga ? 123 : (int?)null, null);
            Assert.Equal(ocupada ? "Montando o ramal…" : fixado ? "Destino fixado · clique de novo ou Enter para criar"
                : "Clique na planta para criar o trecho e seguir", painel.Titulo);
            Assert.Equal(!ocupada, painel.PodeAlternar);
            Assert.Equal(fixado && !ocupada, painel.PodeAjustar);
            Assert.Equal(fixado && !ocupada, painel.PodeConfirmar);
            Assert.Null(painel.DicaAlternar);
            Assert.Equal(fixado ? null : "Fixe o destino primeiro: botão direito num ponto livre ou clique numa ligação.", painel.DicaAjustar);
            Assert.Equal(liga ? "Liga os dois tubos e encerra: não sobra ponta livre para continuar." : painel.DicaAjustar, painel.DicaConfirmar);
        }

        [Fact]
        public void BarraExplicaARotaUnicaEGuardaOResultadoNoRodape()
        {
            PainelTracadoRamal painel = TextoTracadoRamal.Painel(Com(3000, 0), 0, null, false, null, "Criado: 1 tubo(s).");
            Assert.False(painel.PodeAlternar);
            Assert.Equal("Só há uma rota para este destino.", painel.DicaAlternar);
            Assert.StartsWith("Criado: 1 tubo(s).\nEncerrar mantém", painel.Rodape);
            Assert.Null(TextoTracadoRamal.Painel(Com(3000, 0), 0, null, true, null, null).DicaAlternar);
        }

        [Fact]
        public void FaixaSemRotaOrientaAntesDeAceitarClique()
        {
            Assert.Equal("Aponte um destino na planta  ·  Esc encerra",
                TextoTracadoRamal.Atalhos(new EstadoTracadoRamal(), false, false));
            var recusada = Com(-500, 0);
            Assert.StartsWith("Mova o cursor para rever a rota", TextoTracadoRamal.Atalhos(recusada, false, false));
            Assert.Equal("Montando o ramal…", TextoTracadoRamal.Atalhos(recusada, true, false));
        }

        [Fact]
        public void CartaoAzulComRotaAmbarComAvisoEVermelhoSemRota()
        {
            Assert.Equal(TomTracadoRamal.RotaPronta, TextoTracadoRamal.Tom(Com(3000, 500), null));
            Assert.Equal(TomTracadoRamal.RotaPronta, TextoTracadoRamal.Tom(Com(3000, 500), ""));
            Assert.Equal(TomTracadoRamal.RotaComAviso, TextoTracadoRamal.Tom(Com(3000, 500), "Aviso."));
            Assert.Equal(TomTracadoRamal.SemRota, TextoTracadoRamal.Tom(Com(-500, 0), "Motivo."));
        }

        [Fact]
        public void ResultadoDizTubosComprimentoPecasEALigacao()
        {
            RotaRamal rota = Com(3000, 500).Atual.Rota;
            Assert.Equal("Criado: 2 tubo(s), 320,71 cm; peças: Luva : 100, Curva : 45.",
                TextoTracadoRamal.Criado(rota, "Luva : 100, Curva : 45", null));
            Assert.EndsWith("; ligado à ponta do tubo 123.", TextoTracadoRamal.Criado(rota, "Luva : 100", 123));
        }

        [Fact]
        public void CapturaEConfirmacaoIdentificamABocaSemAnunciarTuboNemLuvaInexistentes()
        {
            var estado = Com(1000, 0);
            Assert.Contains("boca livre da peça 42", TextoTracadoRamal.CartaoParaDestino(estado, null, 42, false, true));
            Assert.True(estado.Fixar());
            var painel = TextoTracadoRamal.PainelParaDestino(estado, 0, null, false, 42, null, false, false, false, null, true);
            Assert.Contains("boca livre da peça 42", painel.Detalhe);
            Assert.Contains("à peça", painel.DicaConfirmar);
            string resumo = TextoTracadoRamal.CriadoParaDestino(estado.Atual.Rota, "", 42, false, true);
            Assert.DoesNotContain("peças:", resumo);
            Assert.Contains("boca da peça 42", resumo);
            Assert.Contains("2°", TextoTracadoRamal.SaidaDePecaDesalinhada(0, 4));
        }

        [Fact]
        public void OrigemRecusadaCitaOLimiteQueARecusou()
        {
            // Ponta plana e ramal a 1,5 %: 0,86°, abaixo de 1° e acima dos 0,81° que a luva une. Citar 1° como limite desmentiria a recusa.
            Assert.False(TracadoRamal.SaidaAlinhada(1, 0, 0, 1.5, out double queda));
            string texto = TextoTracadoRamal.SaidaDesalinhada(queda, 1.5);
            Assert.Contains("(até 0,81°)", texto);
            Assert.DoesNotContain("1°", texto.Replace("0,81°", ""));
            Assert.StartsWith("A ponta escolhida desce", texto);
            Assert.Contains("pedida é 1,5%", texto);
            Assert.True(TracadoRamal.SaidaAlinhada(1, 0, 0, 1.4, out _));
            Assert.StartsWith("A ponta escolhida sobe 1%", TextoTracadoRamal.SaidaDesalinhada(-1, 1));
        }
    }
}
