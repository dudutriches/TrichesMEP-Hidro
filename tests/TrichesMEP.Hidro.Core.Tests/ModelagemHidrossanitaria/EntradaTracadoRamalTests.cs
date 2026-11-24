using System;
using System.Linq;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class EntradaTracadoRamalTests
    {
        [Fact]
        public void TudoOQueASessaoTomaEstaNaListaQueOHookConfereAoEncerrar()
        {
            // O hook pergunta ao Windows quais destas identidades ainda estão pressionadas quando a sessão encerra.
            // Uma tecla ou botão que a política passasse a tomar sem entrar na lista não seria escoado.
            var tomadas = Enumerable.Range(1, 254)
                .Where(tecla => Toma(0x100, tecla)).ToList();
            if (Toma(0x201, 0)) tomadas.Add(EntradaTracadoRamal.BotaoEsquerdo);
            if (Toma(0x204, 0)) tomadas.Add(EntradaTracadoRamal.BotaoDireito);
            Assert.Equal(EntradaTracadoRamal.Identidades.OrderBy(i => i), tomadas.OrderBy(i => i));

            foreach (uint mensagem in Enumerable.Range(0x100, 0x110).Select(m => (uint)m))
            {
                bool tecla = mensagem == 0x100 || mensagem == 0x101 || mensagem == 0x104 || mensagem == 0x105;
                bool botao = mensagem >= 0x201 && mensagem <= 0x206;
                Assert.Equal(tecla, EntradaTracadoRamal.Teclado(mensagem));
                Assert.Equal(botao, EntradaTracadoRamal.Botao(mensagem));
            }
        }

        private static bool Toma(uint mensagem, int tecla)
        {
            var entrada = new EntradaTracadoRamal();
            entrada.Habilitar();
            return entrada.Processar(mensagem, tecla, false, false, true, false).Consumir;
        }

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
        public void EscNoEscopoEncerraMesmoComAEntradaSuspensa()
        {
            // Antes do primeiro Idling, depois da tecla de outra ferramenta e depois do clique na barra (fora da vista),
            // a entrada fica suspensa: cliques e atalhos voltam ao Revit, o Esc continua da sessão.
            var suspensoes = new Action<EntradaTracadoRamal>[]
            {
                e => { },
                e => { e.Habilitar(); e.Processar(0x100, 65, false, false, true, false); },
                e => { e.Habilitar(); e.Processar(0x201, 0, false, false, false, false); },
            };
            foreach (var suspender in suspensoes)
            {
                var entrada = new EntradaTracadoRamal();
                suspender(entrada);
                Assert.False(entrada.Habilitada);
                foreach (var (mensagem, tecla) in new[] { (0x100u, 13), (0x100u, 32), (0x201u, 0), (0x204u, 0) })
                    Assert.False(entrada.Processar(mensagem, tecla, false, false, true, false).Consumir);
                var esc = entrada.Processar(0x100, 27, false, false, true, false);
                Assert.True(esc.Consumir);
                Assert.Equal(AcaoTracadoRamal.Cancelar, esc.Acao);
                // A repetição e a soltura desse Esc também não chegam ao Revit.
                var repetido = entrada.Processar(0x100, 27, true, false, true, false);
                Assert.True(repetido.Consumir);
                Assert.Equal(AcaoTracadoRamal.Nenhuma, repetido.Acao);
                Assert.True(entrada.Processar(0x101, 27, false, false, true, false).Consumir);
                Assert.False(entrada.Processar(0x101, 27, false, false, true, false).Consumir);
                Assert.False(entrada.Habilitada);
            }
        }

        [Theory]
        [InlineData(false, true, false, false)] // fora da vista e da barra
        [InlineData(true, true, true, false)] // campo editável
        [InlineData(true, true, false, true)] // com Ctrl, Alt, Shift ou Windows
        [InlineData(true, false, false, false)] // repetição de um Esc que começou fora da sessão
        public void EscQueNaoEDaSessaoSegueNativoComAEntradaSuspensa(bool noEscopo, bool novo, bool editavel, bool modificador)
        {
            var entrada = new EntradaTracadoRamal();
            Assert.False(entrada.Processar(0x100, 27, !novo, modificador, noEscopo, editavel).Consumir);
            Assert.False(entrada.Processar(0x101, 27, false, modificador, noEscopo, editavel).Consumir);
            Assert.False(entrada.Processar(0x104, 27, false, false, true, false).Consumir); // Esc de sistema, com Alt
            Assert.False(entrada.Habilitada);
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
            Assert.True(entrada.Escoando, "a espera fechou com o botão seguro ou na soltura dele");
            VarrerEntradaQueNaoFechaAEspera(entrada, false, 1120);
            Assert.True(entrada.Escoar(0x203, 0, false, t => true, 1150).Consumir);
            Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1250).Consumir);
            Assert.False(entrada.Escoando);
        }

        [Fact]
        public void RestoDoCliqueEscoaLogoDepoisDeCadaAtalhoCurtoEToqueDoConjunto()
        {
            // A varredura usa uma entrada só, e o resto do clique vem uma vez, depois dela. Aqui, cada atalho curto e cada
            // toque do conjunto da varredura vêm numa entrada nova, encerrada no primeiro clique de um duplo, com o botão
            // ainda seguro e já solto, seguidos de nada, de uma das mensagens de mouse da varredura ou do toque de uma
            // tecla, e logo do resto do clique. As teclas são as que abrem, fecham, acionam ou percorrem um menu, as dicas
            // de tecla ou o foco: F1, as letras, os dígitos, Esc, Enter, espaço, Tab, setas, Home, End, F10, Alt, Windows e
            // aplicativo. Quem guarda o atalho e decide no evento seguinte, como num menu aberto pelo Alt, pelo F10, pelo
            // Alt+espaço, pela tecla de aplicativo, pelo Shift+F10 ou pela tecla Windows, que tomaria o segundo toque,
            // recebe assim cada um deles. Um atalho como sonda, como o Alt+Tab, fica fora: seria cada atalho depois de cada
            // atalho. Outro botão do mouse seguro fica só com a varredura: a espera do segundo toque não lê o estado dos
            // botões.
            int[] teclas = new[] { 0x70, 0x1B, 0x0D, 0x20, 0x09, 0x25, 0x26, 0x27, 0x28, 0x24, 0x23, 0x79, 0xA4, 0x5B, 0x5D }
                .Concat(Enumerable.Range(0x41, 26)).Concat(Enumerable.Range(0x30, 10)).ToArray();
            int[] seguintes = new[] { 0 }.Concat(teclas).Concat(Mouse.Select(m => (int)m)).ToArray(); // 0: nada
            foreach (bool botaoSeguro in new[] { true, false })
                foreach (int[] ordem in Ordens)
                    foreach (int atalho in Atalhos(ordem))
                        foreach (bool lifo in new[] { true, false })
                            foreach (int depois in seguintes)
                            {
                                var entrada = Habilitada();
                                entrada.Processar(0x201, 0, false, false, true, false, 1000);
                                entrada.Encerrar(new[] { 1 }, 500);
                                if (!botaoSeguro) Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1080).Consumir);
                                var pressionadas = new bool[256];
                                pressionadas[1] = botaoSeguro;
                                bool altSozinho = false;
                                uint tempo = botaoSeguro ? 1040u : 1120u;
                                TocarAtalho(entrada, pressionadas, ref altSozinho, ordem, atalho, lifo, tempo);
                                if (depois >= 0x200) ConferirQueNaoFechaAEspera(entrada, (uint)depois, 0, false, t => pressionadas[t], tempo);
                                else if (depois != 0)
                                    foreach (bool pressao in new[] { true, false }) MudarTeclaFisica(entrada, pressionadas, ref altSozinho, depois, pressao, tempo);
                                bool escoou = (!botaoSeguro || entrada.Escoar(0x202, 0, false, t => false, 1080).Consumir && entrada.Escoando)
                                    && entrada.Escoar(0x203, 0, false, t => true, 1150).Consumir
                                    && entrada.Escoar(0x202, 0, false, t => false, 1250).Consumir && !entrada.Escoando;
                                if (!escoou)
                                    Assert.Fail(string.Format("o resto do clique chegou ao Revit depois de [{0}], atalho {1:X}, soltura {2}, {3}, botão {4}",
                                        string.Join(",", ordem.Select(t => t.ToString("X"))), atalho, lifo ? "inversa" : "na ordem",
                                        depois == 0 ? "nada" : (depois >= 0x200 ? "mouse " : "tecla ") + depois.ToString("X"), botaoSeguro ? "seguro" : "solto"));
                            }
        }

        [Fact]
        public void PressaoNovaDoBotaoLogoDepoisDeCadaAtalhoCurtoEToqueFechaAEspera()
        {
            // A pressão nova do botão esquerdo é do Revit e fecha a espera, mesmo logo depois de um atalho ou de um toque
            // que abre um menu: o segundo toque que vier depois é par dela, não do clique da sessão. Com o botão ainda
            // seguro não há pressão nova.
            foreach (int[] ordem in Ordens)
                foreach (int atalho in Atalhos(ordem))
                    foreach (bool lifo in new[] { true, false })
                    {
                        var entrada = Habilitada();
                        entrada.Processar(0x201, 0, false, false, true, false, 1000);
                        entrada.Encerrar(new[] { 1 }, 500);
                        Assert.True(entrada.Escoar(0x202, 0, false, t => false, 1080).Consumir);
                        var pressionadas = new bool[256];
                        bool altSozinho = false;
                        TocarAtalho(entrada, pressionadas, ref altSozinho, ordem, atalho, lifo, 1120);
                        bool doRevit = !entrada.Escoar(0x201, 0, false, t => t == 1, 1200).Consumir && !entrada.Escoando
                            && !entrada.Escoar(0x202, 0, false, t => false, 1250).Consumir
                            && !entrada.Escoar(0x203, 0, false, t => true, 1300).Consumir
                            && !entrada.Escoar(0x202, 0, false, t => false, 1350).Consumir;
                        if (!doRevit)
                            Assert.Fail(string.Format("o clique novo depois de [{0}], atalho {1:X}, soltura {2}, não fechou a espera ou não chegou ao Revit",
                                string.Join(",", ordem.Select(t => t.ToString("X"))), atalho, lifo ? "inversa" : "na ordem"));
                    }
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

        // Manda o movimento, as rodas, a soltura dos outros botões e cada tecla em pressão e soltura, comum e de sistema,
        // com e sem o bit 30, com e sem a própria tecla pressionada. Repete isso sob cada combinação das teclas físicas
        // de Shift, Ctrl, Alt e Windows, pressionadas antes, na ordem da lista e na inversa, e soltas depois, da última
        // para a primeira, e com outro botão do mouse seguro. Sem a tecla Windows, que o sistema usa nos atalhos dele,
        // toca F1, 1 e F antes de soltá-las e, depois da soltura, faz um atalho curto com cada tecla do laço que não é de
        // Shift, Ctrl, Alt ou Windows: pressiona de novo as teclas do conjunto, toca a tecla e solta as do conjunto, da
        // última para a primeira e na ordem da pressão, como no AltGr, que solta o Ctrl antes do Alt. Por fim, com ou sem
        // a tecla Windows, toca só o conjunto: pressiona as teclas e as solta, nas duas ordens, sem outra tecla no meio,
        // como no Alt tocado sozinho, que ativa o menu, e na tecla Windows, que abre o Iniciar. Quem fecha a espera no fim
        // de um atalho, na soltura física do modificador, recebe assim as mensagens de tecla que o Windows entrega no fim
        // de uma retenção longa, de um atalho curto com cada tecla e do toque do conjunto, nas duas ordens. A combinação
        // não junta as duas teclas de Shift, de Ctrl ou de Alt: com as duas seguras, a segunda pressão chega com o bit 30,
        // porque o código genérico já estava seguro, e no Shift o Windows não entrega a primeira soltura; o laço de
        // teclas já manda essas formas.
        // As teclas seguras vêm por último no laço, com as solturas antes das pressões: quem segue o modificador pela
        // mensagem o vê seguro durante as outras teclas e de novo até a soltura física. O estado segue o GetKeyState:
        // com Shift, Ctrl ou Alt seguro, o código do lado e o genérico aparecem juntos; o Windows não tem código
        // genérico. A varredura inclui combinações que a entrada física não produz, como a soltura sem o bit 30, mas
        // que uma mensagem postada pode trazer; nenhuma é consumida nem fecha a espera.
        private static void VarrerEntradaQueNaoFechaAEspera(EntradaTracadoRamal entrada, bool botaoSeguro, uint tempo)
        {
            int[][] outrosBotoes = { new int[0], new[] { 2 }, new[] { 4 }, new[] { 5 }, new[] { 6 }, new[] { 2, 4, 5, 6 } };
            foreach (int[] ordem in Ordens)
                foreach (int[] botoes in outrosBotoes)
                {
                    var pressionadas = new bool[256];
                    bool altSozinho = false;
                    pressionadas[1] = botaoSeguro;
                    foreach (int botao in botoes) pressionadas[botao] = true;
                    Predicate<int> estado = t => pressionadas[t];
                    foreach (int fisica in ordem) MudarTeclaFisica(entrada, pressionadas, ref altSozinho, fisica, true, tempo);
                    foreach (uint mouse in Mouse) ConferirQueNaoFechaAEspera(entrada, mouse, 0, false, estado, tempo);
                    foreach (int k in Enumerable.Range(3, 252).OrderBy(t => pressionadas[t]).ToArray())
                    {
                        if (k >= 4 && k <= 6) continue; // VK 4 a 6 são botões do mouse
                        bool segura = pressionadas[k];
                        foreach (uint mensagem in segura ? new uint[] { 0x101, 0x105, 0x100, 0x104 } : new uint[] { 0x100, 0x101, 0x104, 0x105 })
                            foreach (bool repetida in new[] { false, true })
                                foreach (bool propria in new[] { false, true })
                                {
                                    pressionadas[k] = segura || propria;
                                    ConferirQueNaoFechaAEspera(entrada, mensagem, k, repetida, estado, tempo);
                                }
                        pressionadas[k] = segura;
                    }
                    bool windows = pressionadas[0x5B] || pressionadas[0x5C];
                    int[] atalhos = windows ? new int[0] : new[] { 0x70, 0x31, 0x46 };
                    foreach (int atalho in atalhos)
                        foreach (bool pressao in new[] { true, false }) MudarTeclaFisica(entrada, pressionadas, ref altSozinho, atalho, pressao, tempo);
                    foreach (int fisica in Enumerable.Reverse(ordem)) MudarTeclaFisica(entrada, pressionadas, ref altSozinho, fisica, false, tempo);
                    foreach (int atalho in Atalhos(ordem))
                        foreach (bool lifo in new[] { true, false })
                            TocarAtalho(entrada, pressionadas, ref altSozinho, ordem, atalho, lifo, tempo);
                }
        }

        // Cada combinação das teclas físicas de Shift, Ctrl, Alt e Windows, sem as duas teclas de Shift, de Ctrl ou de
        // Alt, na ordem da lista e na inversa.
        private static readonly int[][] Ordens = Enumerable.Range(0, 256).Where(c => (c & c >> 1 & 0x15) == 0)
            .Select(c => new[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C }.Where((t, i) => (c >> i & 1) != 0).ToArray())
            .SelectMany(t => new[] { t, Enumerable.Reverse(t).ToArray() }).ToArray();
        // O movimento, as rodas e a soltura dos outros botões.
        private static readonly uint[] Mouse = { 0x200, 0x20A, 0x20E, 0x205, 0x208, 0x20C };
        // As teclas do laço que não são de Shift, Ctrl, Alt ou Windows.
        private static readonly int[] Curtos = Enumerable.Range(3, 252).Where(t => (t < 4 || t > 6) && (t < 0x10 || t > 0x12)
            && t != 0x5B && t != 0x5C && (t < 0xA0 || t > 0xA5)).ToArray();

        // O atalho curto com cada tecla que não é de Shift, Ctrl, Alt ou Windows, só sem a tecla Windows, que o sistema
        // usa nos atalhos dele, e o toque do conjunto sozinho, como 0.
        private static int[] Atalhos(int[] ordem) =>
            (ordem.Contains(0x5B) || ordem.Contains(0x5C) ? new int[0] : Curtos).Concat(new[] { 0 }).ToArray();

        // Pressiona as teclas do conjunto na ordem dada, toca a tecla do atalho, se houver, e solta as do conjunto, da
        // última para a primeira ou na ordem da pressão.
        private static void TocarAtalho(EntradaTracadoRamal entrada, bool[] pressionadas, ref bool altSozinho, int[] ordem, int atalho, bool lifo, uint tempo)
        {
            foreach (int fisica in ordem) MudarTeclaFisica(entrada, pressionadas, ref altSozinho, fisica, true, tempo);
            if (atalho != 0)
                foreach (bool pressao in new[] { true, false }) MudarTeclaFisica(entrada, pressionadas, ref altSozinho, atalho, pressao, tempo);
            foreach (int fisica in lifo ? Enumerable.Reverse(ordem) : ordem)
                MudarTeclaFisica(entrada, pressionadas, ref altSozinho, fisica, false, tempo);
        }

        // Pressiona ou solta uma tecla física, de Shift, Ctrl, Alt, Windows ou de um atalho, com a mensagem que o Windows
        // entrega nas sequências da varredura. A mensagem traz o código genérico de Shift, Ctrl e Alt (o Windows vem pelo
        // código do lado), e o estado mostra o do lado e o genérico juntos. Ela é de sistema no F10, sempre, e com o Alt
        // seguro e o Ctrl solto, já contando esta tecla; com o Ctrl seguro, como no AltGr, é comum. A soltura do Alt segue
        // outra regra: é de sistema quando o Alt foi pressionado sem o Ctrl e nenhuma mensagem de sistema veio depois, e
        // altSozinho guarda isso entre as chamadas. Assim, o Alt pressionado antes do Ctrl e solto antes dele, depois de
        // uma tecla comum, chega por WM_SYSKEYUP; pressionado depois do Ctrl, como no Ctrl+Alt+N, chega por WM_KEYUP, e o
        // Alt de um atalho que já mandou uma tecla de sistema também chega por WM_KEYUP.
        private static void MudarTeclaFisica(EntradaTracadoRamal entrada, bool[] pressionadas, ref bool altSozinho, int fisica, bool pressao, uint tempo)
        {
            pressionadas[fisica] = pressao;
            for (int g = 0; g < 3; g++) pressionadas[16 + g] = pressionadas[0xA0 + 2 * g] || pressionadas[0xA1 + 2 * g];
            int tecla = fisica >= 0xA0 && fisica <= 0xA5 ? 16 + (fisica - 0xA0) / 2 : fisica;
            bool sistema = tecla == 18 && !pressao ? altSozinho : fisica == 0x79 || !pressionadas[17] && pressionadas[18];
            altSozinho = tecla == 18 && pressao ? sistema : altSozinho && !sistema;
            uint mensagem = (sistema ? 0x104u : 0x100u) + (pressao ? 0u : 1u);
            ConferirQueNaoFechaAEspera(entrada, mensagem, tecla, !pressao, t => pressionadas[t], tempo);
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
