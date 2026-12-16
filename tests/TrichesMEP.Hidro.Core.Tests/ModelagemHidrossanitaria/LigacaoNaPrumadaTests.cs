using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class LigacaoNaPrumadaTests
    {
        private const double DnPrumada = 100, DnVent = 50;
        private static readonly Ponto B = new Ponto(0.70711, 0, -0.70711);

        private static PecaNaPrumada Peca(double z, Ponto? boca, bool livre = true, double dn = DnVent) =>
            new PecaNaPrumada(1, z, boca, livre, dn, boca.HasValue ? 10 : -1);

        private static double? Altura(params PecaNaPrumada[] pecas) =>
            LigacaoNaPrumada.Altura(1200, 3000, -500, 5000, DnPrumada, pecas);

        [Theory]
        [InlineData("1,20", 1200)]
        [InlineData("1.5", 1500)]
        [InlineData(" 0,30 ", 300)]
        [InlineData("3", 3000)]
        public void LeAlturaComVirgulaOuPonto(string texto, double mm)
        {
            Assert.True(LigacaoNaPrumada.LerAltura(texto, out var altura));
            Assert.Equal(mm, altura, 6);
        }

        [Theory]
        [InlineData("0,29")] [InlineData("3,01")] [InlineData("")] [InlineData("abc")] [InlineData("1,2,0")] [InlineData("NaN")]
        public void RecusaAlturaForaDaFaixaOuInvalida(string texto) =>
            Assert.False(LigacaoNaPrumada.LerAltura(texto, out _));

        [Fact]
        public void PisoEhONivelDoTubo()
        {
            Assert.True(LigacaoNaPrumada.Piso(0, new[] { 0.0, 3000, 6000 }, new[] { 0.0, 3000, 6000 }, -600, 1200, out var piso, out var seg));
            Assert.Equal(0, piso); Assert.Equal(3000, seg);
        }

        [Theory]
        [InlineData(50, 3000)]   // nível auxiliar abaixo da altura pedida não é teto
        [InlineData(1200, 3000)] // nível na altura pedida também não
        [InlineData(1250, 1250)] // logo acima da altura pedida é teto
        public void SoNivelEstritamenteAcimaDaAlturaEhTeto(double nivel, double esperado)
        {
            var lista = new[] { 0.0, nivel, 3000 };
            Assert.True(LigacaoNaPrumada.Piso(0, lista, lista, -600, 1200, out var piso, out var seg));
            Assert.Equal(0, piso); Assert.Equal(esperado, seg);
        }

        [Fact]
        public void PontaAltaIgnoraNivelAuxiliarDoPavimentoDeCima()
        {
            var lista = new[] { 0.0, 3000, 3050, 6000 };
            Assert.True(LigacaoNaPrumada.Piso(0, lista, lista, 2700, 1200, out var piso, out var seg));
            Assert.Equal(3000, piso); Assert.Equal(6000, seg);
        }

        [Fact]
        public void PontaAcimaDaAlturaUsaOPavimentoDeCima()
        {
            Assert.True(LigacaoNaPrumada.Piso(0, new[] { 0.0, 3000, 6000 }, new[] { 0.0, 3000, 6000 }, 2700, 1200, out var piso, out var seg));
            Assert.Equal(3000, piso); Assert.Equal(6000, seg);
        }

        [Fact]
        public void SoPavimentosMarcadosContam()
        {
            Assert.True(LigacaoNaPrumada.Piso(0, new[] { 0.0, 2800, 3000, 6000 }, new[] { 0.0, 3000, 6000 }, 2700, 1200, out var piso, out _));
            Assert.Equal(3000, piso);
        }

        [Fact]
        public void SemPavimentoMarcadoUsaTodosOsNiveis()
        {
            Assert.True(LigacaoNaPrumada.Piso(0, new[] { 0.0, 2800, 6000 }, new double[0], 2700, 1200, out var piso, out var seg));
            Assert.Equal(2800, piso); Assert.Equal(6000, seg);
        }

        [Fact]
        public void SemPavimentoAcimaDaPontaRecusa() =>
            Assert.False(LigacaoNaPrumada.Piso(0, new[] { 0.0 }, new[] { 0.0 }, 2700, 1200, out _, out _));

        [Fact] public void SemPecasFicaNaAlturaPedida() => Assert.Equal(1200, Altura());
        [Fact] public void SobeTresDnAcimaDeUmaPecaAbaixo() => Assert.Equal(1400, Altura(Peca(1100, null)));
        [Fact] public void PecaLogoAcimaEmpurraParaCimaDela() => Assert.Equal(1600, Altura(Peca(1300, null)));
        [Fact] public void DuasPecasEncadeadas() => Assert.Equal(1800, Altura(Peca(1100, null), Peca(1500, null)));

        [Fact]
        public void NuncaDesce() =>
            Assert.Null(LigacaoNaPrumada.Altura(1200, 1700, -500, 5000, DnPrumada, new[] { Peca(1300, null) }));

        [Fact]
        public void SobeAteABaseDaPrumada() =>
            Assert.Equal(1700, LigacaoNaPrumada.Altura(1200, 3000, 1500, 5000, DnPrumada, new PecaNaPrumada[0]));

        [Fact]
        public void RecusaQuandoAPrumadaTerminaAbaixo() =>
            Assert.Null(LigacaoNaPrumada.Altura(1200, 3000, -500, 1100, DnPrumada, new PecaNaPrumada[0]));

        private static PecaNaPrumada Espera(params PecaNaPrumada[] pecas) =>
            LigacaoNaPrumada.Espera(pecas, 1200, 3000, 5000, DnPrumada, DnVent);

        [Fact]
        public void EsperaMaisBaixaAcimaDaAlturaVale()
        {
            var baixa = Peca(1400, B);
            Assert.Same(baixa, Espera(Peca(1800, B), baixa));
        }

        [Fact] public void EsperaAbaixoDaAlturaNaoVale() => Assert.Null(Espera(Peca(900, B)));
        [Fact] public void EsperaAcimaDoLimiteNaoVale() => Assert.Null(Espera(Peca(2900, B)));

        [Fact]
        public void NaoServemDeEspera()
        {
            Assert.False(LigacaoNaPrumada.ServeDeEspera(Peca(1400, new Ponto(1, 0, 0)), DnVent));
            Assert.False(LigacaoNaPrumada.ServeDeEspera(Peca(1400, new Ponto(0.70711, 0, 0.70711)), DnVent));
            Assert.False(LigacaoNaPrumada.ServeDeEspera(Peca(1400, B, dn: 75), DnVent));
            Assert.False(LigacaoNaPrumada.ServeDeEspera(Peca(1400, B, livre: false), DnVent));
            Assert.False(LigacaoNaPrumada.ServeDeEspera(Peca(1400, null), DnVent));
            Assert.True(LigacaoNaPrumada.ServeDeEspera(Peca(1400, B), DnVent));
        }

        private static readonly Ponto Ocupada = new Ponto(0, -0.70711, -0.70711);

        [Fact]
        public void LadoOcupadoPorOutraLigacaoDoPavimento()
        {
            var pecas = new[] { Peca(1300, Ocupada, livre: false) };
            Assert.False(LigacaoNaPrumada.LadoLivre(new Ponto(0, -1, 0), pecas, 0, 3000));
            Assert.True(LigacaoNaPrumada.LadoLivre(new Ponto(-1, 0, 0), pecas, 0, 3000));
            Assert.True(LigacaoNaPrumada.LadoLivre(new Ponto(0, 1, 0), pecas, 0, 3000));
        }

        [Fact]
        public void PecaDeOutroPavimentoNaoOcupa() =>
            Assert.True(LigacaoNaPrumada.LadoLivre(new Ponto(0, -1, 0), new[] { Peca(4000, Ocupada, livre: false) }, 0, 3000));

        private static string Aviso(params PecaNaPrumada[] pecas) =>
            LigacaoNaPrumada.Aviso(pecas, 0, 1200, 3000, DnVent, null);

        [Fact] public void AvisaEsperaAbaixoComACota() => Assert.Contains("0,90 m", Aviso(Peca(900, B)));
        [Fact] public void AvisaBocaLivreQueNaoServe() => Assert.Contains("1,60 m", Aviso(Peca(1600, new Ponto(1, 0, 0))));
        [Fact] public void SemNadaLivreNaoAvisa() => Assert.Null(Aviso());

        [Fact] public void AvisoTruncaACotaDaEspera() => Assert.Contains("0,89 m", Aviso(Peca(895.1, B)));
        [Fact] public void AvisoNaoTruncaParaBaixoPorPontoFlutuante() => Assert.Contains("0,90 m", Aviso(Peca(899.9999999, B)));
        [Fact] public void EsperaAbaixoDoMinimoNaoGeraFrase() => Assert.Null(Aviso(Peca(250, B)));

        [Fact]
        public void AvisoListaAsBocasQueNaoServemEmOrdemEIgnoraAUsada()
        {
            var te1 = Peca(1800, new Ponto(1, 0, 0)); var te2 = Peca(1600, new Ponto(1, 0, 0)); var usada = Peca(2000, new Ponto(1, 0, 0));
            var aviso = LigacaoNaPrumada.Aviso(new[] { te1, te2, usada }, 0, 1200, 3000, DnVent, usada);
            Assert.Contains("a 1,60 m e 1,80 m", aviso);
            Assert.DoesNotContain("2,00", aviso);
        }
    }
}
