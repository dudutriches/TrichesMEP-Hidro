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

        [Fact]
        public void CartaoTrazPosicaoNomeEMedidasDaRota()
        {
            string[] linhas = TextoTracadoRamal.Cartao(Com(3000, 500), null, null).Split('\n');
            Assert.Equal(2, linhas.Length);
            Assert.Equal("1/3 · Desvio a 45° no final", linhas[0]);
            Assert.Contains("1% · desce 32 mm · DN 100", linhas[1]);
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
        [InlineData(false, false, false, "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  Esc encerra")]
        [InlineData(false, true, false, "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  Esc encerra")]
        [InlineData(false, false, true, "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
        [InlineData(false, true, true, "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  Espaço troca a rota (1/3)  ·  Esc encerra")]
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
            Assert.Equal("Clique na planta para fixar o destino", painel.Titulo);
            Assert.Equal("Indique um destino à frente da ponta selecionada.", painel.Dados);
            Assert.False(painel.PodeAlternar || painel.PodeAjustar || painel.PodeConfirmar);
            Assert.Null(painel.DicaAlternar);
            Assert.Equal("Clique na planta para fixar o destino primeiro.", painel.DicaAjustar);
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
            Assert.Equal($"DN 100 · 1% · {3.207:0.###} m", linhas[1]);
            Assert.Equal($"Queda {32.1:0.#} mm · cota final {67.9:0.#} mm", linhas[2]);
            Assert.Equal(new[] { "Presa à ponta livre do tubo 123: confirmar liga os dois.", "Aviso da ligação." }, new[] { linhas[3], linhas[4] });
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
                : "Clique na planta para fixar o destino", painel.Titulo);
            Assert.Equal(!ocupada, painel.PodeAlternar);
            Assert.Equal(fixado && !ocupada, painel.PodeAjustar);
            Assert.Equal(fixado && !ocupada, painel.PodeConfirmar);
            Assert.Null(painel.DicaAlternar);
            Assert.Equal(fixado ? null : "Clique na planta para fixar o destino primeiro.", painel.DicaAjustar);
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
        public void CartaoVerdeComRotaAmbarComAvisoEVermelhoSemRota()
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
            Assert.Equal($"Criado: 2 tubo(s), {3.21:0.00} m; peças: Luva : 100, Curva : 45.",
                TextoTracadoRamal.Criado(rota, "Luva : 100, Curva : 45", null));
            Assert.EndsWith("; ligado à ponta do tubo 123.", TextoTracadoRamal.Criado(rota, "Luva : 100", 123));
        }

        [Fact]
        public void OrigemRecusadaCitaOLimiteQueARecusou()
        {
            // Ponta plana e ramal a 1,5 %: 0,86°, abaixo de 1° e acima dos 0,81° que a luva une. Citar 1° como limite desmentiria a recusa.
            Assert.False(TracadoRamal.SaidaAlinhada(1, 0, 0, 1.5, out double queda));
            string texto = TextoTracadoRamal.SaidaDesalinhada(queda, 1.5);
            Assert.Contains($"(até {0.81:0.##}°)", texto);
            Assert.DoesNotContain("1°", texto.Replace($"{0.81:0.##}°", ""));
            Assert.StartsWith("A ponta escolhida desce", texto);
            Assert.Contains($"pedida é {1.5:0.##}%", texto);
            Assert.True(TracadoRamal.SaidaAlinhada(1, 0, 0, 1.4, out _));
            Assert.StartsWith("A ponta escolhida sobe 1%", TextoTracadoRamal.SaidaDesalinhada(-1, 1));
        }
    }
}
