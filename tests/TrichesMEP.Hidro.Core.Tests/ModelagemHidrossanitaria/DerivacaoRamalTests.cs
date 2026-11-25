using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class DerivacaoRamalTests
    {
        private static TrechoPrincipalRamal Principal(int id = 42, double dn = 100, int sistema = 7, double cota = 1000) =>
            new TrechoPrincipalRamal(id, new Ponto(-2000, 0, cota + 20), new Ponto(2000, 0, cota - 20), dn, sistema);

        [Fact]
        public void ProjetaEmPlantaELeACotaDoEixoSemDeslocarOCorteParaCaber()
        {
            var tubo = Principal();
            var d = tubo.Projetar(500, 35, 200);
            Assert.Equal(500, d.PontoMm.X, 8);
            Assert.Equal(0, d.PontoMm.Y, 8);
            Assert.Equal(995, d.PontoMm.Z, 8);
            Assert.Equal(1, tubo.DeclividadePercentual, 8);
            Assert.Null(tubo.Projetar(1900, 0, 200));
            Assert.Null(tubo.Projetar(2100, 0, 0));
            Assert.Null(new TrechoPrincipalRamal(1, default, new Ponto(0, 0, 1000), 100, 7).Projetar(0, 0, 0));
        }

        [Theory]
        [InlineData(45, 200)]
        [InlineData(45, -200)]
        [InlineData(90, 200)]
        [InlineData(90, -200)]
        public void SaidaEscolheLadoDoCursorEConservaAnguloReal(double nominal, double cursorY)
        {
            var d = Principal().Projetar(0, 0, 200);
            var saida = d.SaidaPara(0, cursorY, 3, 200, nominal);
            Assert.Equal(Math.Sign(cursorY), Math.Sign(saida.DirecaoY));
            Assert.Equal(3, saida.DeclividadePercentual);
            Assert.Equal(d.SistemaId, saida.SistemaId);
            Assert.Equal(d.DiametroMm, saida.DiametroMm);
            Assert.Equal(nominal, ApoioRamal.AnguloGraus(new Ponto(-1, 0, 0.01), default,
                new Ponto(saida.DirecaoX, saida.DirecaoY, -0.03)), 8);
            var invertida = new TrechoPrincipalRamal(42, d.Trecho.FimMm, d.Trecho.InicioMm, 100, 7).Projetar(0, 0, 200);
            Assert.Equal(saida.DirecaoX, invertida.SaidaPara(0, cursorY, 3, 200, nominal).DirecaoX, 8);
        }

        // O eixo do coletor está na cota 1000. O ramo percorre um metro e tem a direção nominal
        // para o giro informado. Sua altura inicial determina o fechamento exigido.
        private static SaidaRamal Reta(double nominal, double giroParaPercentual, double pedida, double altura)
        {
            var direcao = Principal().Projetar(0, 0, 200).SaidaPara(0, 1000, giroParaPercentual, 100, nominal);
            return new SaidaRamal(new Ponto(-1000 * direcao.DirecaoX, -1000 * direcao.DirecaoY, 1000 + altura),
                direcao.DirecaoX, direcao.DirecaoY, 7, 50, pedida, 100);
        }

        [Theory]
        [InlineData(45, 2, 2)]
        [InlineData(45, 2, 2.9)]
        [InlineData(90, 2, 2.9)]
        [InlineData(45, 6, 6)]
        public void GiraAPecaEEncontraAQuedaQueFechaSemMoverOsTubos(double graus, double pedida, double necessaria)
        {
            var saida = Reta(graus, necessaria, pedida, 10 * necessaria);
            var d = Principal().Projetar(0, 0, 200);
            var c = CapturaPrincipalRamal.Avaliar(saida, d);
            Assert.Null(c.Recusa);
            var a = Assert.Single(c.Alternativas);
            Assert.Equal(graus, c.AnguloNominal(a));
            Assert.Equal(necessaria, a.Rota.DeclividadePercentual, 8);
            Assert.Equal(0, c.ElevarAfluenteMm);
            Assert.Contains("giro", c.AvisoPara(a));
            Assert.Equal(1000, a.Rota.PontosMm.Last().Z, 8);
            Assert.Equal(saida.OrigemMm.Z, a.Rota.PontosMm[0].Z);
        }

        [Fact]
        public void CurvaEJuncaoMantem45GrausNoEspacoAoAumentarAQueda()
        {
            var d = Principal().Projetar(0, 0, 200);
            const double percentual = 2.6, s = percentual / 100;
            var chegada = d.SaidaPara(0, 100, percentual, 100);
            double cx = chegada.DirecaoX, cy = chegada.DirecaoY;
            double cos = ApoioRamal.CossenoDaVirada(s), sin = Math.Sqrt(1 - cos * cos);
            double ox = cx * cos - cy * sin, oy = cy * cos + cx * sin;
            var saida = new SaidaRamal(new Ponto(-800 * ox - 600 * cx, -800 * oy - 600 * cy, 1000 + 1400 * s),
                ox, oy, 7, 50, 2, 100);
            var c = CapturaPrincipalRamal.Avaliar(saida, d);
            var a = Assert.Single(c.Alternativas.Where(r => r.Rota.PontosMm.Count == 3 && c.AnguloNominal(r) == 45));
            var p = a.Rota.PontosMm;
            Assert.Equal(45, ApoioRamal.AnguloGraus(p[0], p[1], p[2]), 7);
            Assert.Equal(45, ApoioRamal.AnguloGraus(p[1], p[2], new Ponto(100, 0, p[2].Z - 1)), 7);
            Assert.Equal(1000, p[2].Z, 6);
            Assert.Equal(percentual, a.Rota.DeclividadePercentual, 6);
        }

        [Fact]
        public void QuandoFaltaQuedaRecomendaSubirSomenteAAfluenteNaMedidaNecessaria()
        {
            var c = CapturaPrincipalRamal.Avaliar(Reta(45, 2, 2, 5), Principal().Projetar(0, 0, 200));
            Assert.Empty(c.Alternativas);
            Assert.Equal(15, c.ElevarAfluenteMm, 7);
            Assert.StartsWith("Eleve a tubulação afluente em cerca de 1,5 cm.", c.Recusa);
            Assert.Contains("eixo da principal", c.Recusa);
            Assert.Contains("boca da conexão", c.Recusa);
        }

        [Fact]
        public void EntreDoisCorposAQuedaPodeAumentarSeAsDuasJuncoesConservaremSeusAngulos()
        {
            var saida = Reta(45, 4, 1, 40);
            Ponto o = saida.OrigemMm;
            var montante = new TrechoPrincipalRamal(73, new Ponto(o.X - 2000, o.Y, o.Z + 20),
                new Ponto(o.X + 2000, o.Y, o.Z - 20), 50, 7);
            var origem = montante.Projetar(o.X, o.Y, 200);
            var alvo = Principal().Projetar(0, 0, 200);
            var c = CapturaPrincipalRamal.Avaliar(saida, alvo, origemLateral: origem);
            Assert.Null(c.Recusa);
            Assert.Equal(4, Assert.Single(c.Alternativas).Rota.DeclividadePercentual, 8);
            Assert.Empty(CapturaPrincipalRamal.Avaliar(saida, alvo, origemLateral: origem, anguloOrigemGraus: 90).Alternativas);
            Assert.Contains("outro tubo", CapturaPrincipalRamal.Avaliar(saida, origem, origemLateral: origem).Recusa);
        }

        [Theory]
        [InlineData(4.8, 5, 70)]
        [InlineData(6, 6, 75)]
        [InlineData(1, 2.4, 45)]
        public void ExcessoDeQuedaRespeitaOTetoEAQuebraDaLuva(double pedida, double compativel, double altura)
        {
            var c = CapturaPrincipalRamal.Avaliar(Reta(45, compativel, pedida, altura), Principal().Projetar(0, 0, 200));
            Assert.Empty(c.Alternativas);
            Assert.Equal(0, c.ElevarAfluenteMm);
            Assert.StartsWith("Baixe a tubulação afluente em cerca de ", c.Recusa);
            Assert.Contains("cm ou escolha outro percurso.", c.Recusa);
        }

        [Fact]
        public void CapturaExigeRaioSistemaBitolaEspacoESentido()
        {
            var saida = Reta(45, 2, 2, 20);
            Assert.Null(CapturaPrincipalRamal.NoCursor(saida, new[] { Principal() }, 0, 52, 50));
            Assert.Contains("extremidade", CapturaPrincipalRamal.NoCursor(saida, new[] { Principal() }, 1995, 0, 50).Recusa);
            Assert.Contains("menor", CapturaPrincipalRamal.NoCursor(saida, new[] { Principal(dn: 40) }, 0, 0, 50).Recusa);
            var empilhados = new[] { Principal(41, sistema: 8), Principal(42) };
            Assert.Equal(42, CapturaPrincipalRamal.NoCursor(saida, empilhados, 0, 0, 50).Derivacao.TuboId);
            var plano = new TrechoPrincipalRamal(43, new Ponto(-1000, 0, 1000), new Ponto(1000, 0, 1000), 100, 7);
            Assert.Contains("sentido", CapturaPrincipalRamal.NoCursor(saida, new[] { plano }, 0, 0, 50).Recusa);
            var contra = new SaidaRamal(new Ponto(-saida.OrigemMm.X, -saida.OrigemMm.Y, saida.OrigemMm.Z),
                -saida.DirecaoX, -saida.DirecaoY, 7, 50, 2, 100);
            Assert.Empty(CapturaPrincipalRamal.Avaliar(contra, Principal().Projetar(0, 0, 200)).Alternativas);
        }
    }
}
