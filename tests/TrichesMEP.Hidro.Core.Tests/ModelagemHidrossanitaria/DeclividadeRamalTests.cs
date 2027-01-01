using System;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class DeclividadeRamalTests
    {
        [Theory]
        [InlineData(0.375)]
        [InlineData(1.75)]
        public void ManterUsaAQuedaPorDistanciaHorizontalSemArredondar(double queda)
        {
            double horizontal = 1 / Math.Sqrt(1 + Math.Pow(queda / 100, 2));
            var eixo = new Ponto(0.6 * horizontal, 0.8 * horizontal, -horizontal * queda / 100);
            Assert.True(DeclividadeRamal.TentarManter(eixo, out double percentual, out string motivo));
            Assert.Null(motivo);
            Assert.Equal(queda, percentual, 12);
        }

        [Theory]
        [InlineData(1, 0, "horizontal")]
        [InlineData(1, 0.01, "sobe")]
        [InlineData(0, -1, "direção")]
        [InlineData(double.NaN, 0, "direção")]
        public void ManterRecusaGeometriaSemQuedaNaSaida(double x, double z, string motivoEsperado)
        {
            Assert.False(DeclividadeRamal.TentarManter(new Ponto(x, 0, z), out _, out string motivo));
            Assert.Contains(motivoEsperado, motivo);
        }

        [Theory]
        [InlineData(0, 100, true)] // nivelado: a luva aceita 1%
        [InlineData(0, 75, false)] // 2% passaria do limite de alinhamento da luva
        [InlineData(0.01, 100, false)] // ponta alta: o caminho é traçar contra o escoamento
        [InlineData(-0.01, 100, false)] // já tem queda para manter
        public void SoPedeInclinacaoNaPontaNiveladaQueAceitaOMinimoUsual(double z, double dn, bool pode) =>
            Assert.Equal(pode, DeclividadeRamal.PodeInformarNaPonta(new Ponto(1, 0, z), dn));

        [Theory]
        [InlineData(50, true, 1)]
        [InlineData(100, true, 1)]
        [InlineData(50, false, 2)]
        [InlineData(100, false, 1)]
        public void TuboNiveladoSugereAcliveSomenteNaVentilacao(double dn, bool ventilacao, double percentual)
        {
            var opcoes = OpcoesTracadoRamal.ParaTuboNivelado(dn, ventilacao);
            Assert.Equal(dn, opcoes.DiametroMm);
            Assert.Equal(percentual, opcoes.DeclividadePercentual);
            Assert.Equal(ventilacao, opcoes.ContraEscoamento);
        }

        [Fact]
        public void PontaPlanaDn50AceitaUmPorCentoMesmoQuandoDoisDesalinhamALuva()
        {
            var eixo = new Ponto(1, 0, 0);
            Assert.True(DeclividadeRamal.PontaNivelada(eixo));
            Assert.False(DeclividadeRamal.PodeInformarNaPonta(eixo, 50));
            Assert.True(TracadoRamal.SaidaAlinhada(1, 0, 0, TracadoAtePrumada.AclivePercentual, out _));
            Assert.False(DeclividadeRamal.PontaNivelada(new Ponto(1, 0, 0.01)));
            Assert.False(DeclividadeRamal.PontaNivelada(new Ponto(0, 0, 1)));
        }

        [Theory]
        [InlineData(1, 75, true, true)]
        [InlineData(1, 75, false, false)]
        [InlineData(1, 150, true, false)]
        [InlineData(1.5, 100, false, true)]
        [InlineData(0, 100, false, false)]
        [InlineData(double.NaN, 100, false, false)]
        [InlineData(double.PositiveInfinity, 100, true, false)]
        [InlineData(1, double.NaN, true, false)]
        public void AjusteDaBarraRespeitaDiametroDaOrigemEExigeQuedaFinita(double queda, double dn, bool corpo, bool aceita)
        {
            var opcoes = new OpcoesTracadoRamal(queda, dn, false);
            Assert.Equal(aceita, opcoes.ValidarAjuste(100, corpo) == null);
        }

        [Theory]
        [InlineData(40, 2)]
        [InlineData(75, 2)]
        [InlineData(100, 1)]
        [InlineData(150, 1)]
        public void MinimoUsualEDoisPorCentoAteDn75EUmDepois(double dn, double minimo)
        {
            Assert.Equal(minimo, DeclividadeRamal.MinimoUsual(dn));
            Assert.Contains($"DN {dn:0.##}", DeclividadeRamal.Sugestao(dn));
        }

        [Fact]
        public void MinimoUsualTrataComoDn75ODiametroDentroDaToleranciaDeDn()
        {
            Assert.Equal(2, DeclividadeRamal.MinimoUsual(75.05));
            Assert.Equal(1, DeclividadeRamal.MinimoUsual(75.2));
        }

        [Theory]
        [InlineData("1,5", 1.5)]
        [InlineData("1.5", 1.5)]
        [InlineData(" 2 ", 2)]
        [InlineData("1e0", 1)]
        public void LeVirgulaOuPontoEmQualquerFormatoRegional(string texto, double esperado)
        {
            Assert.True(DeclividadeRamal.TentarLer(texto, out double valor));
            Assert.Equal(esperado, valor);
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("dois")]
        [InlineData("0")]
        [InlineData("-1")]
        [InlineData("NaN")]
        [InlineData("1e999")]
        public void RecusaTextoQueNaoEUmPercentualPositivo(string texto)
        {
            Assert.False(DeclividadeRamal.TentarLer(texto, out _));
        }

        [Fact]
        public void AvisoAbaixoDoUsualCitaOMinimoDoDnEOValorPedido()
        {
            string aviso = DeclividadeRamal.AbaixoDoUsual(0.5, 100);
            Assert.StartsWith("Abaixo de 1%, o mínimo usual para DN 100.", aviso);
            Assert.Contains("usar 0,5% assim mesmo", aviso);
            Assert.StartsWith("Abaixo de 2%", DeclividadeRamal.AbaixoDoUsual(1, 50));
        }
    }
}
