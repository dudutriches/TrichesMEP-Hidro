using System;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class SaidaVentilacaoRamalTests
    {
        private const double Tol = 1e-6;
        private static double Dot(Ponto a, Ponto b) => a.X*b.X + a.Y*b.Y + a.Z*b.Z;
        private static double Mod(Ponto a) => Math.Sqrt(Dot(a, a));
        private static double H(Ponto a) => Math.Sqrt(a.X*a.X + a.Y*a.Y);
        private static double Ang(Ponto a, Ponto b) => Math.Acos(Dot(a, b)/(Mod(a)*Mod(b)))*180/Math.PI;
        private static Ponto Unit(double x, double y, double z) { double m = Math.Sqrt(x*x+y*y+z*z); return new Ponto(x/m, y/m, z/m); }
        private static void Igual(Ponto esperado, Ponto real)
        {
            Assert.Equal(esperado.X, real.X, 6); Assert.Equal(esperado.Y, real.Y, 6); Assert.Equal(esperado.Z, real.Z, 6);
        }

        private static void RegrasDaSaida(Ponto eixo, SaidaVentilacaoRamal s)
        {
            Assert.Equal(1, Mod(s.Boca), 9);
            Assert.Equal(1, Mod(s.Final), 9);
            Assert.True(Math.Abs(Dot(s.Boca, eixo)) < Tol, "boca perpendicular ao ramal");
            Assert.Equal(45, Ang(s.Boca, s.Final), 6);
            Assert.Equal(0.01, s.Final.Z/H(s.Final), 9);
            Assert.True(Math.Abs(s.Final.X*eixo.X + s.Final.Y*eixo.Y) < Tol, "tubo final perpendicular ao ramal em planta");
        }

        [Fact]
        public void RamalEmNivelSaiA45MaisUmPorCentoComJoelhoDe45()
        {
            var eixo = new Ponto(1, 0, 0);
            var s = SaidaVentilacaoRamal.Tracar(eixo, new Ponto(0, 0, 0), 1, 200);
            RegrasDaSaida(eixo, s);
            Assert.Equal(45 + Math.Atan(0.01)*180/Math.PI, Math.Asin(s.Boca.Z)*180/Math.PI, 6);
            Igual(new Ponto(s.Boca.X*200, s.Boca.Y*200, s.Boca.Z*200), s.JoelhoMm);
            Igual(new Ponto(s.JoelhoMm.X+s.Final.X*150, s.JoelhoMm.Y+s.Final.Y*150, s.JoelhoMm.Z+s.Final.Z*150), s.PontaMm);
            Igual(new Ponto(0, 0, 0), s.TeMm);
        }

        [Fact]
        public void LadoPositivoFicaAEsquerdaDoEixo()
        {
            var eixo = new Ponto(1, 0, 0);
            var esquerda = SaidaVentilacaoRamal.Tracar(eixo, new Ponto(0, 0, 0), 1, 200);
            var direita = SaidaVentilacaoRamal.Tracar(eixo, new Ponto(0, 0, 0), -1, 200);
            Assert.True(esquerda.Boca.Y > 0 && esquerda.Final.Y > 0);
            Assert.True(direita.Boca.Y < 0 && direita.Final.Y < 0);
            Assert.Equal(esquerda.Boca.Z, direita.Boca.Z, 9);
            Assert.Equal(-esquerda.Boca.Y, direita.Boca.Y, 9);
        }

        [Fact]
        public void RamalComDeclividadeMantemAsMesmasRegras()
        {
            var eixo = Unit(1, 0, -0.02);
            RegrasDaSaida(eixo, SaidaVentilacaoRamal.Tracar(eixo, new Ponto(500, 300, 2800), -1, 200));
        }

        [Fact]
        public void EixoInvertidoContinuaSubindo()
        {
            var eixo = Unit(-1, 0, 0.01);
            var s = SaidaVentilacaoRamal.Tracar(eixo, new Ponto(0, 0, 0), 1, 200);
            Assert.True(s.Final.Z > 0);
            RegrasDaSaida(eixo, s);
        }

        [Fact]
        public void EixoInclinadoDemaisEhRecusado()
        {
            var p = new Ponto(0, 0, 0);
            Assert.Throws<ArgumentException>(() => SaidaVentilacaoRamal.Tracar(new Ponto(0, 0, 1), p, 1, 200));
            Assert.Throws<ArgumentException>(() => SaidaVentilacaoRamal.Tracar(Unit(1, 0, 1), p, 1, 200));
            Assert.Throws<ArgumentException>(() => SaidaVentilacaoRamal.Tracar(new Ponto(1, 0, 0), p, 0, 200));
            Assert.Throws<ArgumentException>(() => SaidaVentilacaoRamal.Tracar(new Ponto(1, 0, 0), p, 1, 0));
        }

        [Theory]
        [InlineData(100, 50.0)]
        [InlineData(75, 50.0)]
        [InlineData(99.8, 50.0)]
        [InlineData(50, 50.0)]
        [InlineData(40, 40.0)]
        [InlineData(150, null)]
        [InlineData(60, null)]
        public void DnDaVentilacao(double dnRamal, double? esperado)
        {
            Assert.Equal(esperado, SaidaVentilacaoRamal.DnVentilacao(dnRamal));
        }

        // Ensaio de 25/11: a família de junção do UnMEP, forçada a 90° pelo Revit, passa por tê na geometria.
        [Theory]
        [InlineData("UnMEP_CON_ESGPLUV_SN_Juncao", true)]
        [InlineData("UnMEP_CON_ESGPLUV_SN_Juncao Invertida", true)]
        [InlineData("Junção 45 PVC", true)]
        [InlineData("Wye - PVC - DWV", true)]
        [InlineData("UnMEP_CON_ESGPLUV_SN_Te_Juncao", false)]
        [InlineData("UnMEP_CON_ESGPLUV_SN_Te", false)]
        [InlineData("Tê 90 PVC Esgoto", false)]
        [InlineData("Tee - Generic", false)]
        [InlineData("TE ESGOTO", false)]
        public void JuncaoYPeloNomeDaFamilia(string familia, bool esperado)
        {
            Assert.Equal(esperado, SaidaVentilacaoRamal.EhJuncaoY(familia));
        }
    }
}
