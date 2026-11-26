using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public sealed class GiroDeConexaoTests
    {
        private static ConectorMep C(int id, double x, double y, double z, double dx, double dy, double dz, bool ligado) =>
            new ConectorMep(id, new Ponto(x, y, z), new Ponto(dx, dy, dz), 100, ligado, "Piping", "Round");

        private static void AssertPonto(double x, double y, double z, Ponto p)
        {
            Assert.Equal(x, p.X, 3);
            Assert.Equal(y, p.Y, 3);
            Assert.Equal(z, p.Z, 3);
        }

        [Fact]
        public void UmaPontaLigadaDaOEixoDela() // medido: eixo (-1,0,0) no conector ligado
        {
            var e = GiroDeConexao.Eixo(new[] { C(1, 1441, 0, 0, -1, 0, 0, ligado: true), C(2, 1500, 59, 0, 0, 1, 0, ligado: false) });
            Assert.Equal(MotivoSemEixo.Nenhum, e.Motivo);
            AssertPonto(1441, 0, 0, e.OrigemMm);
            AssertPonto(-1, 0, 0, e.Direcao);
        }

        [Theory] // planta: a vista olha de +Z; cotovelo no topo de um tubo de queda tem o eixo em -Z
        [InlineData(0, 0, 1, 0, 0, 1)]
        [InlineData(0, 0, -1, 0, 0, 1)]
        [InlineData(1, 0, 0, 1, 0, 0)] // vista paralela ao eixo mantém
        public void EixoApontaParaQuemOlhaAVista(double ex, double ey, double ez, double rx, double ry, double rz)
        {
            var eixo = GiroDeConexao.OrientarPelaVista(new Ponto(ex, ey, ez), new Ponto(0, 0, 1));
            AssertPonto(rx, ry, rz, eixo);
            // anti-horário na tela da planta: +X vai para +Y
            if (ez != 0) AssertPonto(0, 1, 0, Vetor.Girar(new Ponto(1, 0, 0), eixo, System.Math.PI / 2));
        }

        [Fact]
        public void DuasPontasLigadasFicaTravada()
        {
            var e = GiroDeConexao.Eixo(new[] { C(1, 1441, 0, 0, -1, 0, 0, ligado: true), C(2, 1500, 59, 0, 0, 1, 0, ligado: true) });
            Assert.Equal(MotivoSemEixo.Travada, e.Motivo);
            Assert.Equal("A conexão tem as duas pontas ligadas e não pode girar. Desligue uma das pontas e tente de novo.",
                GiroDeConexao.Texto(e.Motivo));
        }

        [Fact]
        public void SemPontaLigadaRecusa()
        {
            var e = GiroDeConexao.Eixo(new[] { C(1, 1441, 0, 0, -1, 0, 0, ligado: false), C(2, 1500, 59, 0, 0, 1, 0, ligado: false) });
            Assert.Equal(MotivoSemEixo.Solta, e.Motivo);
            Assert.Equal("A conexão não está ligada a nenhum tubo, então não há eixo para girar.", GiroDeConexao.Texto(e.Motivo));
            Assert.Null(GiroDeConexao.Texto(MotivoSemEixo.Nenhum));
        }

        [Theory]
        [InlineData("90", 90)]
        [InlineData("-45", -45)]
        [InlineData("22,5", 22.5)]
        [InlineData(" 360 ", 360)]
        [InlineData("-360", -360)]
        public void AnguloDentroDaFaixaELido(string texto, double esperado)
        {
            Assert.True(GiroDeConexao.TentarLerGraus(texto, out double graus));
            Assert.Equal(esperado, graus, 9);
        }

        [Theory]
        [InlineData("360,1")]
        [InlineData("-400")]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("abc")]
        [InlineData("NaN")]
        public void AnguloForaDaFaixaOuInvalidoRecusa(string texto) => Assert.False(GiroDeConexao.TentarLerGraus(texto, out _));
    }
}
