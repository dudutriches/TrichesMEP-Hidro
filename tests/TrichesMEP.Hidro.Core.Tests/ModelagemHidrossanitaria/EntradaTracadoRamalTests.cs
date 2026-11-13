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
        [InlineData(0x201u, 0x202u, 0x203u)]
        [InlineData(0x204u, 0x205u, 0x206u)]
        public void CliqueFixaUmaVezESegundoCliqueDoDuploNaoConfirma(uint pressionar, uint soltar, uint duplo)
        {
            var entrada = Habilitada();
            Assert.Equal(AcaoTracadoRamal.FixarDestino, entrada.Processar(pressionar, 0, false, false, true, false).Acao);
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

        private static EntradaTracadoRamal Habilitada()
        {
            var entrada = new EntradaTracadoRamal();
            entrada.Habilitar();
            return entrada;
        }
    }
}
