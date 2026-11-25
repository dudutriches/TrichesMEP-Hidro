using System;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria.ApoioRamal;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class TracadoRamalTests
    {
        private static readonly Ponto Origem = new Ponto(100, 200, 3500);

        [Fact]
        public void RetaPreservaDestinoEAplicaDeclividadeInformada()
        {
            RotaRamal rota = Calcular(3, 0, 1300, 200, 75, 2.5);

            Assert.Equal(2, rota.PontosMm.Count);
            AssertPonto(rota.PontosMm[0], 100, 200, 3500);
            AssertPonto(rota.PontosMm[1], 1300, 200, 3470);
            Assert.Equal(75, rota.DiametroMm);
            Assert.Equal(2.5, rota.DeclividadePercentual);
            Assert.Equal(1200, rota.ComprimentoHorizontalMm, 8);
            Assert.Equal(30, rota.QuedaMm, 8);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void DesvioEmEixoRotacionadoMantemQuarentaECincoGrausEQuedaContinua(int lado)
        {
            // Coordenadas no referencial da saída: 1400 mm à frente e 400 mm de lado.
            double x = 100 + 0.6 * 1400 - 0.8 * 400 * lado;
            double y = 200 + 0.8 * 1400 + 0.6 * 400 * lado;
            RotaRamal rota = Calcular(3, 4, x, y, 50, 1.75);
            // A virada em planta passa um pouco de 45°, para a curva ter 45° exatos entre os dois trechos inclinados.
            double s = 0.0175, cosseno = CossenoDaVirada(s), seno = Math.Sqrt(1 - cosseno * cosseno);
            double reto = 1400 - 400 * cosseno / seno, diagonal = 400 / seno;

            Assert.Equal(3, rota.PontosMm.Count);
            AssertPonto(rota.PontosMm[1], 100 + .6 * reto, 200 + .8 * reto, 3500 - reto * s);
            AssertPonto(rota.PontosMm[2], x, y, 3500 - (reto + diagonal) * s);
            Assert.Equal(reto + diagonal, rota.ComprimentoHorizontalMm, 8);
            Assert.Equal((reto + diagonal) * s, rota.QuedaMm, 8);
        }

        [Fact]
        public void RetaToleraErroNumericoNaProjecaoDoDestino()
        {
            RotaRamal rota = Calcular(1, 0, 1300, 200.0005, 75, 2.5);

            Assert.Equal(2, rota.PontosMm.Count);
            AssertPonto(rota.PontosMm[1], 1300, 200, 3470);
        }

        [Theory]
        [InlineData(-900, 200)] // atrás da saída
        [InlineData(125, 200)] // reta menor que o comprimento mínimo
        [InlineData(700, 1000)] // destino fora da abertura de 45°
        [InlineData(700, 790)] // primeiro trecho curto
        [InlineData(700, 220)] // diagonal curta
        public void RejeitaTrajetosSemDoisTrechosMontaveisOuUmaRetaValida(double x, double y)
        {
            Assert.False(TracadoRamal.TentarCalcular(new SaidaRamal(Origem, 1, 0, 0, 75, 1, 50), x, y, out var rota, out string motivo));
            Assert.Null(rota);
            Assert.False(string.IsNullOrWhiteSpace(motivo));
        }

        [Theory]
        [InlineData(0, 0, 75, 1, 50)]
        [InlineData(1, 0, 0, 1, 50)]
        [InlineData(1, 0, 75, 0, 50)]
        [InlineData(1, 0, 75, double.PositiveInfinity, 50)]
        [InlineData(1, 0, 75, 1, double.NaN)]
        public void RejeitaEntradasInvalidas(double dx, double dy, double dn, double declividade, double minimo)
        {
            Assert.False(TracadoRamal.TentarCalcular(new SaidaRamal(Origem, dx, dy, 0, dn, declividade, minimo), 1300, 200, out var rota, out string motivo));
            Assert.Null(rota);
            Assert.False(string.IsNullOrWhiteSpace(motivo));
        }

        [Theory]
        [InlineData(1300, 200)] // reta
        [InlineData(1300, 600)] // desvio a 45°
        public void ComRotaTentarCalcularDevolveMotivoNulo(double x, double y)
        {
            Assert.True(TracadoRamal.TentarCalcular(new SaidaRamal(Origem, 1, 0, 0, 75, 1, 50), x, y, out var rota, out string motivo));
            Assert.NotNull(rota);
            Assert.Null(motivo);
        }

        [Theory]
        [InlineData(-500, 0, "atrás")]
        [InlineData(150, 0, "15 cm")] // em linha, curto demais
        [InlineData(3000, 100, "10 cm")] // desvio pequeno demais para a diagonal
        [InlineData(600, 500, "10 cm")] // sem avanço para o trecho reto antes do desvio
        // Junto do limite a medida não pode igualar o limite que ela não atingiu.
        [InlineData(199.7, 0, "Trecho reto de 19,9 cm")]
        [InlineData(3000, 141, "de 14,1 cm: até 2,5 cm o ramal sai reto e a partir de 14,2 cm")]
        [InlineData(3000, 25.3, "Desvio lateral de 2,6 cm")]
        [InlineData(700.3, 500.5, "Faltam 0,1 cm")]
        public void SemRotaOMotivoTrazAMedida(double x, double y, string trecho)
        {
            Assert.Empty(TracadoRamal.CalcularAlternativas(Saida(), x, y, out string motivo));
            Assert.Contains(trecho, motivo);
        }

        [Fact]
        public void MotivoSoExisteSemRotaEVemDeTentarCalcular()
        {
            Assert.NotEmpty(TracadoRamal.CalcularAlternativas(Saida(), 3000, 500, out string motivo));
            Assert.Null(motivo);
            // Sem a projeção de até 25 mm, quem chama TentarCalcular direto recebe o mesmo motivo com a medida.
            Assert.False(TracadoRamal.TentarCalcular(Saida(), 150, 0, out _, out motivo));
            Assert.Contains("Trecho reto de 15 cm: o mínimo é 20 cm", motivo);
            Assert.False(TracadoRamal.TentarCalcular(Saida(dx: 0), 150, 0, out _, out motivo));
            Assert.Empty(TracadoRamal.CalcularAlternativas(Saida(dx: 0), 150, 0, out string semDirecao));
            Assert.Equal(motivo, semDirecao);
        }

        [Fact]
        public void MotivoSemRotaSegueAViradaDaDeclividade()
        {
            // A 5% a virada em planta é de 45,059°: o destino que não cabe a 1% cabe a 5%, e o motivo acompanha.
            Assert.Empty(TracadoRamal.CalcularAlternativas(Saida(), 700.3, 500.5, out _));
            Assert.NotEmpty(TracadoRamal.CalcularAlternativas(Saida(declividade: 5), 700.3, 500.5, out _));
            Assert.Empty(TracadoRamal.CalcularAlternativas(Saida(declividade: 5), 699.4, 500.5, out string motivo));
            Assert.Contains("Faltam 0,1 cm", motivo);
            // O limite do desvio lateral também segue a virada: 141,5 mm não cabem a 5% (141,57) e cabem a 1% (141,43).
            Assert.Empty(TracadoRamal.CalcularAlternativas(Saida(declividade: 5), 3000, 141.5, out motivo));
            Assert.Contains("Desvio lateral de 14,1 cm", motivo);
            Assert.NotEmpty(TracadoRamal.CalcularAlternativas(Saida(), 3000, 141.5, out _));
        }

        [Fact]
        public void RetaAbaixoDoMinimoPorMenosQueAFolgaNumericaAindaVale()
        {
            // O destino vem do Revit em pés: convertido, o trecho que mede o mínimo pode ficar uma fração ínfima abaixo dele.
            Assert.True(TracadoRamal.TentarCalcular(Saida(), 200 - 1e-7, 0, out RotaRamal rota, out _));
            Assert.Equal(2, rota.PontosMm.Count);

            Assert.False(TracadoRamal.TentarCalcular(Saida(), 199.99, 0, out rota, out string motivo));
            Assert.Null(rota);
            Assert.Equal("Trecho reto de 19,9 cm: o mínimo é 20 cm.", motivo);
        }

        [Fact]
        public void DiagonalAbaixoDoMinimoPorMenosQueAFolgaNumericaAindaVale()
        {
            double cosseno = CossenoDaVirada(.01), seno = Math.Sqrt(1 - cosseno * cosseno);
            Assert.True(TracadoRamal.TentarCalcular(Saida(), 3000, (200 - 1e-7) * seno, out RotaRamal rota, out _));
            Assert.Equal(3, rota.PontosMm.Count);

            Assert.False(TracadoRamal.TentarCalcular(Saida(), 3000, 199.99 * seno, out rota, out string motivo));
            Assert.Null(rota);
            Assert.StartsWith("Desvio lateral de 14,1 cm", motivo);
        }

        [Theory]
        [InlineData(-0.01, 1, true, 1)] // ponta que já desce 1 %
        [InlineData(0, 1, true, 0)] // ponta plana, ramal a 1 %: meio grau
        [InlineData(0, 1.4, true, 0)] // limites medidos no Revit: une a 1,4 %...
        [InlineData(0, 1.6, false, 0)] // ...e recusa a 1,6 %
        [InlineData(0, 2, false, 0)] // ponta plana, ramal a 2 %
        [InlineData(0.01, 1.5, false, -1)] // ponta que sobe no sentido da saída
        public void SaidaSoAceitaRamalAlinhadoComAPontaDeOrigem(double eixoZ, double declividade, bool alinhada, double queda)
        {
            Assert.Equal(alinhada, TracadoRamal.SaidaAlinhada(0.6, 0.8, eixoZ, declividade, out double quedaDaOrigem));
            Assert.Equal(queda, quedaDaOrigem, 6);
        }

        [Theory]
        [InlineData(40, .5)]
        [InlineData(50, 2)]
        [InlineData(100, 1)]
        [InlineData(150, 5)]
        public void RotaDeEnsaioTemUmaCurvaDe45GrausParaOsDnsEDeclividadesUsuais(double dn, double declividade)
        {
            var saida = new SaidaRamal(new Ponto(1e5, -2e5, 3000), 3, 4, Sistema, dn, declividade,
                TracadoRamal.ComprimentoMinimoMm(dn, 0.8));
            RotaRamal rota = TracadoRamal.RotaDeEnsaio(saida);
            Assert.Equal(3, rota.PontosMm.Count);
            Assert.Equal(45, AnguloGraus(rota.PontosMm[0], rota.PontosMm[1], rota.PontosMm[2]), 6);
        }

        [Fact]
        public void MenorTrechoSaoDoisDiametrosOuACurvaCurtaDoDocumento()
        {
            Assert.Equal(200, TracadoRamal.ComprimentoMinimoMm(100, 0.8));
            Assert.Equal(3, TracadoRamal.ComprimentoMinimoMm(1, 3));
        }

        private static RotaRamal Calcular(double dx, double dy, double x, double y, double dn, double declividade)
        {
            Assert.True(TracadoRamal.TentarCalcular(new SaidaRamal(Origem, dx, dy, 0, dn, declividade, 50), x, y, out var rota, out string motivo), motivo);
            return rota;
        }

        private static void AssertPonto(Ponto ponto, double x, double y, double z)
        {
            Assert.Equal(x, ponto.X, 8);
            Assert.Equal(y, ponto.Y, 8);
            Assert.Equal(z, ponto.Z, 8);
        }
    }
}
