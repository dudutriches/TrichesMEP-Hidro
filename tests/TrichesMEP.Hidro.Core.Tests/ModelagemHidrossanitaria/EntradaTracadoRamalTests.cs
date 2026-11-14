using System;
using System.Linq;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class EntradaTracadoRamalTests
    {
        [Fact]
        public void IniciaDesabilitadaAteOPrimeiroIdle()
        {
            var entrada = new EntradaTracadoRamal();
            Assert.False(entrada.Processar(0x100, 13, false, false, true, false).Consumir);
            entrada.Habilitar();
            Assert.Equal(AcaoTracadoRamal.Confirmar, entrada.Processar(0x100, 13, false, false, true, false).Acao);
        }

        [Theory]
        [InlineData(32, AcaoTracadoRamal.Alternar)]
        [InlineData(13, AcaoTracadoRamal.Confirmar)]
        [InlineData(27, AcaoTracadoRamal.Cancelar)]
        public void AtalhoProduzUmaIntencaoPorPressaoEConsomeSeuKeyUp(int tecla, AcaoTracadoRamal acao)
        {
            var entrada = Habilitada();
            var primeiro = entrada.Processar(0x100, tecla, false, false, true, false);
            Assert.True(primeiro.Consumir);
            Assert.Equal(acao, primeiro.Acao);
            var repetido = entrada.Processar(0x100, tecla, true, false, true, false);
            Assert.True(repetido.Consumir);
            Assert.Equal(AcaoTracadoRamal.Nenhuma, repetido.Acao);
            var solto = entrada.Processar(0x101, tecla, false, false, true, false);
            Assert.True(solto.Consumir);
            Assert.Equal(AcaoTracadoRamal.Nenhuma, solto.Acao);
            Assert.False(entrada.Processar(0x101, tecla, false, false, true, false).Consumir);
        }

        [Theory]
        [InlineData(0x201u, 0x202u, 0x203u, AcaoTracadoRamal.FixarDestino)]
        [InlineData(0x204u, 0x205u, 0x206u, AcaoTracadoRamal.FixarPontoLivre)] // botão direito ignora a captura
        public void CliqueFixaUmaVezESegundoCliqueDoDuploNaoConfirma(uint pressionar, uint soltar, uint duplo, AcaoTracadoRamal acao)
        {
            var entrada = Habilitada();
            Assert.Equal(acao, entrada.Processar(pressionar, 0, false, false, true, false).Acao);
            Assert.True(entrada.Processar(soltar, 0, false, false, true, false).Consumir);
            var segundo = entrada.Processar(duplo, 0, false, false, true, false);
            Assert.True(segundo.Consumir);
            Assert.Equal(AcaoTracadoRamal.Nenhuma, segundo.Acao);
            Assert.True(entrada.Processar(soltar, 0, false, false, true, false).Consumir);
        }

        [Theory]
        [InlineData(0x201u, 0, false, false, false)] // clique fora da vista
        [InlineData(0x100u, 32, false, false, false)] // teclado fora da vista
        [InlineData(0x100u, 32, false, true, true)] // campo editável
        [InlineData(0x100u, 32, true, true, false)] // Ctrl/Alt/Shift/Windows
        [InlineData(0x100u, 65, false, true, false)] // outro comando de teclado
        [InlineData(0x104u, 13, false, true, false)] // combinação do sistema
        public void EntradaAlheiaPermaneceNativaESuspendeAteIdle(uint mensagem, int tecla, bool modificador, bool noEscopo, bool editavel)
        {
            var entrada = Habilitada();
            Assert.False(entrada.Processar(mensagem, tecla, false, modificador, noEscopo, editavel).Consumir);
            Assert.False(entrada.Habilitada);
            Assert.False(entrada.Processar(0x100, 13, false, false, true, false).Consumir);
            entrada.Habilitar();
            Assert.Equal(AcaoTracadoRamal.Confirmar, entrada.Processar(0x100, 13, false, false, true, false).Acao);
        }

        [Fact]
        public void MovimentoPanERodaNaoSaoInterceptadosNemDesabilitamAtalhos()
        {
            var entrada = Habilitada();
            foreach (uint mensagem in new uint[] { 0x200, 0x207, 0x208, 0x209, 0x20A, 0x20E })
                Assert.False(entrada.Processar(mensagem, 0, false, false, true, false).Consumir);
            Assert.True(entrada.Habilitada);
            Assert.Equal(AcaoTracadoRamal.Alternar, entrada.Processar(0x100, 32, false, false, true, false).Acao);
        }

        [Fact]
        public void NaoCapturaSolturaOuRepeticaoDeEntradaQueComecouAntesDaSessao()
        {
            var entrada = Habilitada();
            Assert.False(entrada.Processar(0x101, 13, false, false, true, false).Consumir);
            Assert.False(entrada.Processar(0x100, 13, true, false, true, false).Consumir);
            Assert.False(entrada.Processar(0x202, 0, false, false, true, false).Consumir);
            entrada.Processar(0x100, 13, false, false, true, false);
            entrada.Suspender();
            entrada.Habilitar();
            Assert.False(entrada.Processar(0x101, 13, false, false, true, false).Consumir);
        }

        [Fact]
        public void TeclaPressionadaNoEncerramentoEscoaRepeticaoESoltura()
        {
            var entrada = Habilitada();
            entrada.Processar(0x100, 13, false, false, true, false);
            entrada.Encerrar(new[] { 13 });
            Assert.False(entrada.Habilitada);
            Assert.True(entrada.Escoando);
            Assert.True(entrada.Escoar(0x100, 13, true, t => true).Consumir); // repetição não chega ao Revit
            Assert.False(entrada.Escoar(0x200, 0, false, t => true).Consumir); // movimento segue nativo
            Assert.False(entrada.Escoar(0x100, 32, true, t => true).Consumir); // outra tecla segue nativa
            Assert.True(entrada.Escoando);
            var soltura = entrada.Escoar(0x101, 13, false, t => true);
            Assert.True(soltura.Consumir);
            Assert.Equal(AcaoTracadoRamal.Nenhuma, soltura.Acao);
            Assert.False(entrada.Escoando);
            Assert.False(entrada.Escoar(0x100, 13, false, t => false).Consumir);
        }

        [Fact]
        public void EscoamentoTerminaComNovaPressaoOuSolturaPerdida()
        {
            var entrada = new EntradaTracadoRamal();
            entrada.Encerrar(new[] { 13, 27 });
            Assert.False(entrada.Escoar(0x100, 13, false, t => true).Consumir); // nova pressão pertence ao Revit
            Assert.True(entrada.Escoando); // Esc continua pressionado
            Assert.False(entrada.Escoar(0x200, 0, false, t => false).Consumir); // soltura entregue a outra janela
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void EncerrarSemTeclaPressionadaNaoEscoa()
        {
            var entrada = Habilitada();
            entrada.Encerrar(new int[0]);
            Assert.False(entrada.Escoando);
            Assert.False(entrada.Escoar(0x100, 13, true, t => true).Consumir);
        }

        [Fact]
        public void CliqueQueEncerraEscoaSuaSolturaEOSegundoToqueDoDuplo()
        {
            var entrada = Habilitada();
            Assert.Equal(AcaoTracadoRamal.FixarDestino, entrada.Processar(0x201, 0, false, false, true, false, 1000).Acao);
            entrada.Encerrar(new[] { 1 }, 500); // a sessão encerrou com o botão ainda pressionado
            Assert.True(entrada.Escoando);
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1100).Consumir);
            Assert.True(entrada.Escoando);
            Assert.True(entrada.Escoar(0x203, 0, false, t => true, 1200).Consumir); // no Revit seria um clique duplo nativo
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1300).Consumir);
            Assert.False(entrada.Escoando);
            Assert.False(entrada.Escoar(0x201, 0, false, t => true, 1400).Consumir); // clique novo é do Revit
        }

        [Fact]
        public void SegundoToqueDoDuploEscoaMesmoComASolturaConsumidaAntesDeEncerrar()
        {
            var entrada = Habilitada();
            entrada.Processar(0x201, 0, false, false, true, false, 1000);
            Assert.True(entrada.Processar(0x202, 0, false, false, true, false, 1100).Consumir);
            entrada.Encerrar(new int[0], 500);
            Assert.True(entrada.Escoando);
            Assert.True(entrada.Escoar(0x203, 0, false, t => true, 1200).Consumir);
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1300).Consumir);
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void PrazoDoDuploSoVenceComEntradaPosteriorAoPrazo()
        {
            var entrada = Encerrada();
            // Mensagem postada, como o WM_CHAR do TranslateMessage, chega antes da entrada que ficou na fila durante a
            // montagem; WM_TIMER não é entrada. Nenhuma das duas fecha o prazo.
            Assert.False(entrada.Escoar(0x113, 0, false, t => false, 9000).Consumir);
            Assert.False(entrada.Escoar(0x102, 13, false, t => false, 9000).Consumir);
            Assert.True(entrada.Escoando);
            Assert.False(entrada.Escoar(0x200, 0, false, t => false, 1500).Consumir); // no limite do prazo
            Assert.True(entrada.Escoando);
            Assert.False(entrada.Escoar(0x200, 0, false, t => false, 1501).Consumir);
            Assert.False(entrada.Escoando);
            Assert.False(entrada.Escoar(0x203, 0, false, t => true, 1502).Consumir);
        }

        [Fact]
        public void CliqueDoRevitDepoisDeEncerrarFechaOPrazoDoDuplo()
        {
            var entrada = Encerrada();
            Assert.False(entrada.Escoar(0x201, 0, true, t => true, 1200).Consumir);
            Assert.False(entrada.Escoando);
            Assert.False(entrada.Escoar(0x203, 0, false, t => true, 1300).Consumir); // duplo do próprio Revit
        }

        [Fact]
        public void BotaoSoEscoaSeASessaoTomouAPressao()
        {
            var entrada = Habilitada();
            Assert.False(entrada.Processar(0x201, 0, false, false, false, false, 1000).Consumir); // fora da vista
            entrada.Encerrar(new[] { 1, 2 }, 500); // pressionados num gesto que o Revit recebeu
            Assert.False(entrada.Escoando);
            Assert.False(entrada.Escoar(0x202, 0, false, t => false, 1100).Consumir);
            Assert.False(entrada.Escoar(0x203, 0, false, t => true, 1200).Consumir);
        }

        [Fact]
        public void BotaoDireitoTomadoEscoaSuaSolturaSemMenuDoRevit()
        {
            var entrada = Habilitada();
            Assert.Equal(AcaoTracadoRamal.FixarPontoLivre, entrada.Processar(0x204, 0, false, false, true, false, 1000).Acao);
            entrada.Encerrar(new[] { 2 }, 500);
            Assert.True(entrada.Escoar(0x205, 0, false, t => false, 1100).Consumir);
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void SemJanelaDoDuploOEncerramentoNaoEsperaOSegundoToque()
        {
            var entrada = Habilitada();
            entrada.Processar(0x201, 0, false, false, true, false, 1000);
            entrada.Processar(0x202, 0, false, false, true, false, 1100);
            entrada.Encerrar(new int[0]); // hook falhou ou já removido: nada a escoar
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void EntradaDentroDoPrazoMantemAEsperaDoSegundoToque()
        {
            var entrada = Habilitada();
            entrada.Processar(0x201, 0, false, false, true, false, 1000);
            entrada.Encerrar(new[] { 1 }, 500);
            // Tecla e mouse entre os toques seguem com o Revit e não fecham a espera: o Windows não desfaz o duplo pelo
            // teclado. A espera só fecha no segundo toque, numa pressão nova do botão esquerdo ou na primeira mensagem de
            // teclado ou de mouse depois do prazo.
            VarrerEntradaQueNaoFechaAEspera(entrada, true, 1040); // o mouse treme ou uma tecla vem com o botão seguro
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1080).Consumir);
            Assert.True(entrada.Escoando, "a espera fechou antes da soltura do botão");
            VarrerEntradaQueNaoFechaAEspera(entrada, false, 1120);
            Assert.True(entrada.Escoar(0x203, 0, false, t => true, 1150).Consumir);
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1250).Consumir);
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void PressaoNovaDeBotaoEmEscoamentoNaoViraRepeticaoPeloBit30()
        {
            var entrada = Habilitada();
            entrada.Processar(0x204, 0, false, false, true, false, 1000);
            entrada.Encerrar(new[] { 2 }, 500);
            // No mouse, o bit 30 do lParam é o bit 14 do y: liga com o cursor acima da janela que tem a captura.
            Assert.False(entrada.Escoar(0x204, 0, true, t => true, 1100).Consumir);
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void SegundoToqueEscoaSuaSolturaMesmoComOEstadoDoBotaoAtrasado()
        {
            var entrada = Encerrada();
            Assert.True(entrada.Escoar(0x203, 0, false, t => false, 1200).Consumir); // estado ainda sem esta pressão
            Assert.True(entrada.Escoando);
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1300).Consumir);
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void PrazoDoDuploAtravessaAVoltaDoContador()
        {
            var entrada = Habilitada();
            entrada.Processar(0x201, 0, false, false, true, false, 0xFFFFFF00);
            entrada.Encerrar(new[] { 1 }, 500);
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 0xFFFFFF80).Consumir);
            Assert.True(entrada.Escoar(0x203, 0, false, t => true, 0x10).Consumir); // o tempo da mensagem voltou a zero
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 0x60).Consumir);
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void PrazoDoDuploVenceDepoisDaVoltaDoContador()
        {
            var entrada = Habilitada();
            entrada.Processar(0x201, 0, false, false, true, false, 0xFFFFFF00);
            entrada.Processar(0x202, 0, false, false, true, false, 0xFFFFFF80);
            entrada.Encerrar(new int[0], 500);
            Assert.False(entrada.Escoar(0x200, 0, false, t => false, 0xF4).Consumir); // 500 ms depois do clique
            Assert.True(entrada.Escoando);
            Assert.False(entrada.Escoar(0x200, 0, false, t => false, 0xF5).Consumir);
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void SolturaDoCliqueQueEncerraDepoisDoPrazoDoDuploAindaEscoa()
        {
            var entrada = Habilitada();
            entrada.Processar(0x201, 0, false, false, true, false, 1000);
            entrada.Encerrar(new[] { 1 }, 500); // clique lento: a soltura é a primeira entrada depois do prazo
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1600).Consumir);
            Assert.False(entrada.Escoando);
        }

        // Manda o movimento, as rodas e cada tecla em pressão e soltura, comum e de sistema, com e sem o bit 30, com e
        // sem a própria tecla pressionada, sob cada combinação de Shift, Ctrl, Alt e Windows. A varredura inclui
        // combinações que o hook não entrega, como a soltura sem o bit 30; nenhuma é consumida nem fecha a espera.
        private static void VarrerEntradaQueNaoFechaAEspera(EntradaTracadoRamal entrada, bool botaoSeguro, uint tempo)
        {
            int[] modificadores = { 16, 17, 18, 0x5B, 0x5C };
            for (int conjunto = 0; conjunto < 1 << modificadores.Length; conjunto++)
            {
                var pressionadas = new bool[256];
                pressionadas[1] = botaoSeguro;
                for (int i = 0; i < modificadores.Length; i++) pressionadas[modificadores[i]] = (conjunto >> i & 1) != 0;
                Predicate<int> estado = t => pressionadas[t];
                foreach (uint mouse in new uint[] { 0x200, 0x20A, 0x20E })
                    ConferirQueNaoFechaAEspera(entrada, mouse, 0, false, estado, tempo);
                for (int k = 3; k <= 254; k++)
                {
                    if (k >= 4 && k <= 6) continue; // VK 4 a 6 são botões do mouse
                    foreach (uint mensagem in new uint[] { 0x100, 0x101, 0x104, 0x105 })
                        foreach (bool repetida in new[] { false, true })
                            foreach (bool propria in new[] { false, true })
                                ConferirQueNaoFechaAEspera(entrada, mensagem, k, repetida, t => propria && t == k || estado(t), tempo);
                }
            }
        }

        private static void ConferirQueNaoFechaAEspera(EntradaTracadoRamal entrada, uint mensagem, int tecla, bool repetida, Predicate<int> estado, uint tempo)
        {
            bool consumiu = entrada.Escoar(mensagem, tecla, repetida, estado, tempo).Consumir;
            // Com o botão seguro, a soltura dele ainda escoa e esconde a espera; ela é conferida depois da soltura.
            if (consumiu || !estado(1) && !entrada.Escoando)
                Assert.Fail(string.Format("mensagem {0:X} tecla {1} repetida {2} pressionadas [{3}]: {4}", mensagem, tecla, repetida,
                    string.Join(",", Enumerable.Range(1, 254).Where(t => estado(t))), consumiu ? "consumida" : "fechou a espera"));
        }

        private static EntradaTracadoRamal Encerrada()
        {
            var entrada = Habilitada();
            entrada.Processar(0x201, 0, false, false, true, false, 1000);
            entrada.Processar(0x202, 0, false, false, true, false, 1100);
            entrada.Encerrar(new int[0], 500);
            return entrada;
        }

        private static EntradaTracadoRamal Habilitada()
        {
            var entrada = new EntradaTracadoRamal();
            entrada.Habilitar();
            return entrada;
        }
    }
}
