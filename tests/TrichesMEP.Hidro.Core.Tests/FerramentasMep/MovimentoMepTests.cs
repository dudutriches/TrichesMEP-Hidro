using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public sealed class MovimentoMepTests
    {
        private static int _proximoId;

        // Os dois conectores de ponta de um tubo, direção para fora, DN 100.
        private static IReadOnlyList<ConectorMep> Tubo3d(double x0, double y0, double z0, double x1, double y1, double z1)
        {
            var d = Vetor.Unitario(new Ponto(x1 - x0, y1 - y0, z1 - z0));
            return new[]
            {
                new ConectorMep(++_proximoId, new Ponto(x0, y0, z0), Vetor.Escalar(d, -1), 100, false, "Piping", "Round"),
                new ConectorMep(++_proximoId, new Ponto(x1, y1, z1), d, 100, false, "Piping", "Round"),
            };
        }

        private static IReadOnlyList<ConectorMep> Tubo(double x0, double y0, double x1, double y1) => Tubo3d(x0, y0, 0, x1, y1, 0);

        private static ParDeConectores Par(IReadOnlyList<ConectorMep> fixo, IReadOnlyList<ConectorMep> movel, double tolerancia, bool opostos) =>
            EscolhaDePar.Escolher(fixo, movel, tolerancia, opostos).Par;

        private static void AssertPonto(double x, double y, double z, Ponto p)
        {
            Assert.Equal(x, p.X, 3);
            Assert.Equal(y, p.Y, 3);
            Assert.Equal(z, p.Z, 3);
        }

        [Fact]
        public void ParaleloAfastado400TransladaAtePontaDoFixo() // C02
        {
            AssertPonto(-500, -400, 0, MovimentoMep.Translacao(Par(Tubo(0, 0, 1500, 0), Tubo(2000, 400, 3500, 400), 10, true)));
        }

        [Fact]
        public void FixoComDeclividadeLevaACotaDaPonta() // C04
        {
            AssertPonto(-500, 0, -15, MovimentoMep.Translacao(Par(Tubo3d(0, 0, 0, 1500, 0, -15), Tubo(2000, 0, 3500, 0), 10, true)));
        }

        [Fact]
        public void MovelAQuinzeGrausGiraMenosQuinzeEmZ() // C07
        {
            var par = Par(Tubo(0, 0, 1500, 0), Tubo(2000, 300, 3352, 662), 10, false);
            var r = MovimentoMep.ParaOpor(par);
            AssertPonto(0, 0, 1, r.Eixo);
            Assert.Equal(-15 * Math.PI / 180, r.Radianos, 3);
            AssertPonto(2000, 300, 0, r.PivoMm);
            AssertPonto(-1, 0, 0, Vetor.Girar(par.Movel.Direcao, r.Eixo, r.Radianos));
        }

        [Fact]
        public void JaOpostosNaoGiram()
        {
            Assert.Equal(0, MovimentoMep.ParaOpor(Par(Tubo(0, 0, 1500, 0), Tubo(2000, 0, 3500, 0), 10, true)).Radianos, 9);
        }

        [Theory]
        [InlineData(1500, 0, 3000, 0, false, false)]
        // O arredondamento do Revit na origem do conector não é movimento.
        [InlineData(1500.004, 0, 3000, 0, false, false)]
        [InlineData(1500.1, 0, 3000, 0, true, true)]
        [InlineData(1500, 40, 3000, 40, true, true)]
        // Encostado e torto: só quem alinha gira o móvel.
        [InlineData(1500, 0, 3000, 30, false, true)]
        public void SoSaiDoLugarOMovelAfastadoOuTorto(double x0, double y0, double x1, double y1, bool aoConectar, bool aoAlinhar)
        {
            var par = Par(Tubo(0, 0, 1500, 0), Tubo(x0, y0, x1, y1), 10, true);
            Assert.Equal((aoConectar, aoAlinhar), (MovimentoMep.SaiDoLugar(par, alinhar: false), MovimentoMep.SaiDoLugar(par, alinhar: true)));
        }

        private static ParDeConectores ParDeDirecoes(Ponto direcaoFixo, Ponto direcaoMovel) => new ParDeConectores(
            new ConectorMep(1, new Ponto(0, 0, 0), direcaoFixo, 100, false, "Piping", "Round"),
            new ConectorMep(2, new Ponto(500, 0, 0), direcaoMovel, 100, false, "Piping", "Round"), 500, 1);

        [Fact]
        public void MesmoSentidoDaMeiaVoltaEmZ()
        {
            var r = MovimentoMep.ParaOpor(ParDeDirecoes(new Ponto(1, 0, 0), new Ponto(1, 0, 0)));
            AssertPonto(0, 0, 1, r.Eixo);
            Assert.Equal(Math.PI, r.Radianos, 9);

            var vertical = MovimentoMep.ParaOpor(ParDeDirecoes(new Ponto(0, 0, 1), new Ponto(0, 0, 1)));
            Assert.Equal(0, Vetor.Produto(vertical.Eixo, new Ponto(0, 0, 1)), 9);
            Assert.Equal(1, Vetor.Norma(vertical.Eixo), 9);
            Assert.Equal(Math.PI, vertical.Radianos, 9);
        }

        [Fact]
        public void RamalNaBocaDeBaixoDaPrumadaGiraNoventaGrausEmY() // uso real de 18/12, Alinhar 3D
        {
            // Par do plugin de referência em 18/12: boca livre da prumada para baixo, a do ramal para −X, 214,4 mm entre elas.
            var par = Par(Tubo3d(0, 0, 1500, 0, 0, 0), Tubo3d(185.4, 7.9, -107.3, 1685.4, 7.9, -107.3), 5, false);
            Assert.Equal(214.4, par.DistanciaMm, 1);
            Assert.Equal(0, par.Alinhamento, 9);
            var r = MovimentoMep.ParaOpor(par);
            AssertPonto(0, 1, 0, r.Eixo);
            Assert.Equal(Math.PI / 2, r.Radianos, 9);
            AssertPonto(185.4, 7.9, -107.3, r.PivoMm);
            AssertPonto(0, 0, 1, Vetor.Girar(par.Movel.Direcao, r.Eixo, r.Radianos));
            var translacao = MovimentoMep.Translacao(par);
            AssertPonto(-185.4, -7.9, 107.3, translacao);
            // A ponta distante desce 1500 mm abaixo da boca da prumada. No uso real ela estava ligada a um joelho.
            AssertPonto(0, 0, -1500, Vetor.Somar(r.AplicarEmPonto(new Ponto(1685.4, 7.9, -107.3)), translacao));
        }
    }
}
