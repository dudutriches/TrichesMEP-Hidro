using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class ReaproveitamentoRamalTests
    {
        private readonly DerivacaoRamal _principal = new TrechoPrincipalRamal(75,
            new Ponto(-2200, 0, 1044), new Ponto(2200, 0, 956), 75, 7).Projetar(0, 0, 300);

        private UltimoTrechoRamal Tubo(double acrescimoDeCota, double faltaEmPlanta)
        {
            var direcao = _principal.SaidaPara(0, -100, 2, 100, 45);
            const double distanciaFixa = 1120.33;
            Ponto Em(double d) => new Ponto(-d * direcao.DirecaoX, -d * direcao.DirecaoY, 1000 + d * .02 + acrescimoDeCota);
            return new UltimoTrechoRamal(50, 1, Em(distanciaFixa), Em(faltaEmPlanta),
                new Ponto(direcao.DirecaoX, direcao.DirecaoY, -.02), 50, 7, 100, 88, 3);
        }

        [Theory]
        [InlineData(38.43, "prolonga")]
        [InlineData(-38.43, "encurta")]
        public void ReaproveitaTodoOTrechoSemCriarUmPedacoCurto(double falta, string mensagem)
        {
            var tubo = Tubo(0, falta);
            var plano = ReaproveitamentoRamal.Avaliar(tubo, _principal, 2);
            var reta = Assert.Single(plano.Alternativas.Where(a => a.EhReta));
            Assert.Null(plano.Recusa);
            Assert.Equal(tubo.FixaMm.X, reta.Rota.PontosMm[0].X);
            Assert.Equal(tubo.FixaMm.Z, reta.Rota.PontosMm[0].Z);
            Assert.Equal(_principal.PontoMm.Z, reta.Rota.PontosMm.Last().Z, 6);
            Assert.Contains(mensagem, plano.AvisoPara(reta));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(109.44)]
        public void ReaproveitaRamalDeDoisPorCentoEncaixadoNaBocaNiveladaMasNaoEmLuva(double altura)
        {
            var t = Tubo(altura, 38.43);
            var eixo = new Ponto(t.DirecaoDaLigacao.X, t.DirecaoDaLigacao.Y, 0);
            ReaproveitamentoRamal Plano(bool peca) => ReaproveitamentoRamal.Avaliar(
                new UltimoTrechoRamal(t.TuboId, t.PortaLivre, t.FixaMm, t.LivreMm, eixo, t.DiametroMm,
                    t.SistemaId, t.ComprimentoMinimoMm, t.VizinhoId, t.PortaVizinha, peca), _principal, 2);

            Assert.Empty(Plano(false).Alternativas);
            var plano = Plano(true);
            Assert.Null(plano.Recusa);
            if (altura == 0) Assert.Contains(plano.Alternativas, a => a.EhReta);
            else Assert.Equal(ReaproveitamentoRamal.IdDesvioVertical, Assert.Single(plano.Alternativas).Id);
        }

        [Fact]
        public void DesvioVerticalNoCruzamentoECalculadoAPartirDaPontaFixa()
        {
            var plano = ReaproveitamentoRamal.Avaliar(Tubo(109.44, 38.43), _principal, 2);
            Assert.Equal(ReaproveitamentoRamal.IdDesvioVertical, Assert.Single(plano.Alternativas).Id);
            Assert.InRange(plano.DeclividadeNecessariaPercentual, 11.76, 11.78);
            Assert.Null(plano.Recusa);
        }

        [Theory]
        [InlineData(-240.6, "Eleve a tubulação afluente em cerca de 24,1 cm.")]
        [InlineData(35, "Baixe a tubulação afluente em cerca de 2 cm ou escolha outro percurso.")]
        public void QuandoARetaNaoFechaIndicaOAjusteDeCotaPeloEixo(double acrescimo, string orientacao)
        {
            var plano = ReaproveitamentoRamal.Avaliar(Tubo(acrescimo, 38.43), _principal, 2);
            Assert.Empty(plano.Alternativas);
            Assert.StartsWith(orientacao, plano.Recusa);
            Assert.Contains("reta da ponta fixa até o eixo da principal", plano.Recusa);
            Assert.Contains("boca da conexão", plano.Recusa);
            Assert.DoesNotContain("%", plano.Recusa);
        }

        [Fact]
        public void OutraPontaLivrePodePivotarSemMoverSuaPosicao()
        {
            var eixo = _principal.SaidaPara(0, -100, 4, 100, 45);
            var fixa = new Ponto(-1400 * eixo.DirecaoX, -1400 * eixo.DirecaoY, 1056);
            var desviado = new UltimoTrechoRamal(50, 1, fixa, new Ponto(fixa.X + 900, fixa.Y, fixa.Z - 18),
                new Ponto(1, 0, -.02), 50, 7, 100);
            var plano = ReaproveitamentoRamal.Avaliar(desviado, _principal, 2);
            var reta = Assert.Single(plano.Alternativas.Where(a => a.EhReta));
            Assert.Equal(4, reta.Rota.DeclividadePercentual, 6);
            Assert.Equal(fixa.X, reta.Rota.PontosMm[0].X);
            Assert.Equal(fixa.Z, reta.Rota.PontosMm[0].Z);
        }
    }
}
