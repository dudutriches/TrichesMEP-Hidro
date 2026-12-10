using System;
using TrichesMEP.Hidro.Core.FerramentasMep;
using TrichesMEP.Hidro.Core.Geometria;
using Xunit;
using static TrichesMEP.Hidro.Core.FerramentasMep.Vetor;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public class PlanoInspecaoTests
    {
        private static Ponto P(double x, double y, double z = 0) => new Ponto(x, y, z);
        private static void Perto(Ponto esperado, Ponto obtido) =>
            Assert.InRange(Norma(Subtrair(obtido, esperado)), 0, 0.000001);

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void MantemTopoEJusanteIndependentementeDaOrdemDosExtremos(bool inverterColuna, bool inverterColetor)
        {
            Ponto pe = P(50, 30, 80), topo = P(50, 30, 2080);
            Ponto livre = P(50, 0, 80), mantida = P(50, -2000, 80);
            var plano = PlanoInspecao.Calcular(inverterColuna ? topo : pe, inverterColuna ? pe : topo,
                inverterColetor ? mantida : livre, inverterColetor ? livre : mantida,
                inverterColetor ? 0 : 1, 200 * Math.Sqrt(2), 3);
            Assert.Equal(inverterColuna ? 0 : 1, plano.IndiceMantidoColuna);
            Perto(P(50, 30, 280), plano.VerticeJoelho);
            Perto(P(50, -170, 80), plano.CentroJuncao);
            Perto(P(0, 1, 0), plano.DirecaoInspecao);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(0.01)]
        [InlineData(0.02)]
        [InlineData(0.04)]
        public void BissectaOsDoisAngulosNoPlanoInclinadoDoColetor(double queda)
        {
            Ponto cruzamento = P(13700, -2200, 1267), rumo = P(0.6, 0.8, -queda);
            Ponto livre = Somar(cruzamento, Escalar(rumo, 600));
            var plano = PlanoInspecao.Calcular(Somar(cruzamento, P(0, 0, 550)), Somar(cruzamento, P(0, 0, 2200)),
                livre, Somar(cruzamento, Escalar(rumo, 2000)), 1, 450, 3);
            Ponto diagonal = Subtrair(plano.CentroJuncao, plano.VerticeJoelho);
            Assert.Equal(450, Norma(diagonal), 8);
            Assert.Equal(cruzamento.X, plano.VerticeJoelho.X, 8);
            Assert.Equal(cruzamento.Y, plano.VerticeJoelho.Y, 8);
            Perto(P(0, 0), Vetorial(Subtrair(plano.CentroJuncao, cruzamento), rumo));
            Perto(Escalar(Unitario(rumo), -1), plano.DirecaoInspecao);
            double noJoelho = Math.Acos(Produto(Unitario(diagonal), P(0, 0, -1))) * 180 / Math.PI;
            double naJuncao = Math.Acos(Produto(Unitario(diagonal), Unitario(rumo))) * 180 / Math.PI;
            Assert.Equal(noJoelho, naJuncao, 8);
            Assert.InRange(noJoelho, 45 - PlanoInspecao.ToleranciaAngularGraus, 45.000001);
            Assert.True(plano.VerticeJoelho.Z > cruzamento.Z);
            Assert.True(Produto(Subtrair(plano.CentroJuncao, cruzamento), rumo) > 0);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SondaCurtaEMontagemConservamABissetrizComDesvioDeUmDecimoDeMilimetro(bool inverter)
        {
            Ponto pe = P(0, 0, 500), topo = P(0.012, 0.016, 3500);
            Ponto livre = P(0, 0.102), mantida = P(2500, 0.102, -50);
            Ponto jusante = Unitario(Subtrair(mantida, livre));
            PlanoInspecao Calcular(double vao) => PlanoInspecao.Calcular(inverter ? topo : pe, inverter ? pe : topo,
                inverter ? mantida : livre, inverter ? livre : mantida, inverter ? 0 : 1, vao, 2.54);
            Ponto DirecaoDaDiagonal(PlanoInspecao plano) => Unitario(Subtrair(plano.CentroJuncao, plano.VerticeJoelho));
            Ponto Medir(double vao)
            {
                var plano = Calcular(vao);
                Assert.Equal(inverter ? 0 : 1, plano.IndiceMantidoColuna);
                Perto(Escalar(jusante, -1), plano.DirecaoInspecao);
                Assert.Equal(vao, Norma(Subtrair(plano.CentroJuncao, plano.VerticeJoelho)), 8);
                // O coletor continua na reta original, e o tubo da coluna parte do mesmo topo fixo.
                Perto(P(0, 0), Vetorial(jusante, Subtrair(plano.CentroJuncao, mantida)));
                Ponto descidaReal = Unitario(Subtrair(plano.VerticeJoelho, topo));
                Ponto diagonal = DirecaoDaDiagonal(plano);
                Assert.Equal(Produto(diagonal, descidaReal), Produto(diagonal, jusante), 9);
                double desvioColuna = Norma(Vetorial(Subtrair(plano.VerticeJoelho, pe), Unitario(Subtrair(topo, pe))));
                Assert.InRange(desvioColuna, 0, 0.5);
                return diagonal;
            }
            Perto(Medir(5.08), Medir(250));
        }

        [Theory]
        [InlineData(0.4999, true)]
        [InlineData(0.5000, true)]
        [InlineData(0.5001, false)]
        public void LimitaOAfastamentoEntreOsDoisEixosAmeioMilimetro(double afastamento, bool aceito)
        {
            PlanoInspecao Calcular() => PlanoInspecao.Calcular(P(0, 0), P(0, 0, 2000),
                P(0, afastamento), P(1000, afastamento), 1, 200, 3);
            if (aceito) Assert.NotNull(Calcular());
            else Assert.Throws<InvalidOperationException>(() => Calcular());
        }

        [Theory]
        [InlineData(45)]
        [InlineData(117)]
        [InlineData(161)]
        public void MantemOLimiteDeMeioMilimetroComRotacaoETranslacao(double graus)
        {
            double angulo = graus * Math.PI / 180;
            var eixo = P(Math.Cos(angulo), Math.Sin(angulo));
            var normal = P(-eixo.Y, eixo.X);
            var baseColuna = P(135000, 87000, 6000);
            var topo = Somar(baseColuna, P(0, 0, 3000));
            foreach (double distancia in new[] { 0.5, 0.5001 })
            {
                var desvio = Escalar(normal, distancia);
                var topoInclinado = Somar(topo, desvio);
                bool aceito = distancia == 0.5;
                Assert.Equal(aceito, PlanoInspecao.EhColuna(baseColuna, topoInclinado));
                Assert.Equal(aceito, PlanoInspecao.EhColuna(topoInclinado, baseColuna));
                var inicio = Somar(baseColuna, desvio);
                var fim = Somar(inicio, Escalar(eixo, 2000));
                PlanoInspecao Calcular() => PlanoInspecao.Calcular(baseColuna, topo, inicio, fim, 1, 200, 3);
                if (aceito) Assert.NotNull(Calcular());
                else Assert.Throws<InvalidOperationException>(() => Calcular());
            }
        }

        [Theory]
        [InlineData(0.020, 3000, true)]
        [InlineData(0.501, 3000, false)]
        [InlineData(0.4, 5, false)]
        [InlineData(0, 0, false)]
        [InlineData(100, 0, false)]
        [InlineData(double.NaN, 3000, false)]
        public void ClassificaColunaPelaDerivaEmQualquerOrdem(double x, double z, bool coluna)
        {
            Ponto inicio = P(0, 0), fim = P(x, 0, z);
            Assert.Equal(coluna, PlanoInspecao.EhColuna(inicio, fim));
            Assert.Equal(coluna, PlanoInspecao.EhColuna(fim, inicio));
        }

        [Theory]
        [InlineData(15, 0, 1000, 0)]  // coluna inclinada
        [InlineData(0, 20, 1000, 0)]  // eixos fora do mesmo plano
        [InlineData(0, 0, 1000, 10)]  // subida para jusante
        [InlineData(0, 0, 1000, -50)] // queda superior a 2,4° (4,19%)
        [InlineData(0, 0, 0, -100)]   // eixo vertical no lugar da passagem do coletor
        public void RecusaEixosIncompativeis(double desvioTopo, double yColetor, double xFinal, double zFinal)
        {
            Assert.Throws<InvalidOperationException>(() => PlanoInspecao.Calcular(
                P(0, 0), P(desvioTopo, 0, 2000), P(0, yColetor), P(xFinal, yColetor, zFinal), 1, 300, 3));
        }

        [Theory]
        [InlineData(200, 1200, 400)] // joelho acima do topo
        [InlineData(1200, 200, 400)] // junção além da ponta mantida
        [InlineData(1200, 1200, 3)]  // diagonal curta demais para criar tubo
        public void RecusaOEncaixeQueUltrapassaUmaPontaMantidaOuNaoTemComprimento(double topo, double jusante, double vao)
        {
            Assert.Throws<InvalidOperationException>(() => PlanoInspecao.Calcular(
                P(0, 0), P(0, 0, topo), P(0, 0), P(jusante, 0), 1, vao, 3));
        }
    }
}
