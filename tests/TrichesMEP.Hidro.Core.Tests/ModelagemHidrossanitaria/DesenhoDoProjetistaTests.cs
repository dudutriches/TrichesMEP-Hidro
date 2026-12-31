using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    // Banheiro sintético, com o escoamento no X e a boca do coletor na origem. A caixa sai para o coletor e entra a 45° na junção.
    public class DesenhoDoProjetistaTests
    {
        private const string Nome = "Junção na boca do coletor";
        // Queda que o desenho pede: 2% até a face da porta lateral, 1% × cos 45° nela e 1% da junção à boca.
        private static readonly double QuedaPedida = (130 + 336 - 98.3) * .02 + 98.3 * .01 * Math.Sqrt(.5) + 62.5 * .01;

        private static Ponto P(double x, double y, double z, double graus, int lado)
        {
            double r = graus * Math.PI / 180; y *= lado;
            return new Ponto(x * Math.Cos(r) - y * Math.Sin(r), x * Math.Sin(r) + y * Math.Cos(r), z);
        }

        private static (PecaSanitaria[] Pecas, DestinoSanitario Destino) Banheiro(double queda, double graus = 0, int lado = 1, double dnCaixa = 50)
        {
            double d = 336 * Math.Sqrt(.5), n = Math.Sqrt(1.0001);
            var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, P(-62.5 - d, 130 + d, 0, graus, lado), dnCaixa)
                { DirecaoSaida = P(0, -1, 0, graus, lado) };
            var bacia = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, P(-509.5, 0, 350, graus, lado), 100) { DirecaoSaida = new Ponto(0, 0, -1) };
            return (new[] { bacia, caixa }, new DestinoSanitario(3, 0, TipoTrechoSanitario.Esgoto, new Ponto(0, 0, -queda),
                P(-1 / n, 0, .01 / n, graus, lado), 100));
        }

        private static double Horizontal(Ponto a, Ponto b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static AlternativaSanitaria Desenho(IEnumerable<AlternativaSanitaria> opcoes) => opcoes.Single(o => o.Nome.StartsWith(Nome));

        [Theory]
        [InlineData(0, 1)]
        [InlineData(0, -1)]
        [InlineData(90, 1)]
        [InlineData(217, -1)]
        public void ComQuedaPoeAJuncaoNaBocaDentroDaNorma(double graus, int lado)
        {
            var (pecas, destino) = Banheiro(QuedaPedida + .01, graus, lado);
            var opcao = Desenho(PlanejadorSanitario.Gerar(pecas, new[] { destino }));
            Assert.Equal(new[] { destino }, opcao.DestinosAtendidos);
            Assert.Null(opcao.AvisoDeQueda);
            ConferirRede(opcao, destino.PontoMm);
            var topologia = TopologiaConexoesSanitarias.Analisar(opcao.Trechos);
            var juncao = Assert.Single(topologia.Nos, no => no.Tipo == TipoConexaoSanitaria.Juncao && !no.Ventilacao);
            Assert.Equal(62.5, Horizontal(juncao.PontoMm, destino.PontoMm), 3);
            Assert.Equal(1, opcao.Trechos.Count(t => t.VentilaPecaId == 2));
        }

        // Com queda de sobra, o ramal desce por igual até o centro: não há quebra entre os tubos nem a marca da porta lateral.
        [Fact]
        public void ComQuedaDeSobraNaoQuebraOTuboAntesDaJuncao()
        {
            var (pecas, destino) = Banheiro(QuedaPedida + 10);
            var opcao = Desenho(PlanejadorSanitario.Gerar(pecas, new[] { destino }));
            ConferirRede(opcao, destino.PontoMm);
            var caixa = opcao.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId == 1).ToList();
            Assert.DoesNotContain(caixa, t => t.EntradaLateralPelaPeca);
            Assert.All(caixa, t => Assert.Equal(caixa[0].DeclividadePercentual.Value, t.DeclividadePercentual.Value, 6));
        }

        // Bacia longe da junção: o tê desce no ramal da caixa até caber nos 2.400 mm que a bacia admite.
        [Fact]
        public void OTeRespeitaADistanciaDaBacia()
        {
            double d = 1500 * Math.Sqrt(.5), queda = (1500 - 98.3) * .02 + 98.3 * .01 * Math.Sqrt(.5) + .625 + .01;
            var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, new Ponto(-62.5 - d, d, 0), 50)
                { DirecaoSaida = new Ponto(Math.Sqrt(.5), -Math.Sqrt(.5), 0) };
            var bacia = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(-1362.5, 0, 280), 100) { DirecaoSaida = new Ponto(0, 0, -1) };
            var destino = Banheiro(queda).Destino;
            var opcao = Desenho(PlanejadorSanitario.Gerar(new[] { bacia, caixa }, new[] { destino }));
            ConferirRede(opcao, destino.PontoMm);
            var te = opcao.Trechos.Single(t => t.VentilaPecaId == 2).InicioMm;
            Assert.True(Horizontal(caixa.SaidaMm, te) > 700);
        }

        [Fact]
        public void SemQuedaDesenhaNaDeclividadeMinimaEDizQuantoFalta()
        {
            var (pecas, destino) = Banheiro(QuedaPedida - 2.65);
            var opcoes = PlanejadorSanitario.Gerar(pecas, new[] { destino });
            var opcao = Desenho(opcoes);
            Assert.Same(opcao, opcoes.Last());
            Assert.Equal(2.65, opcao.QuedaFaltanteMm, 6);
            Assert.Empty(opcao.DestinosAtendidos);
            Assert.Equal(new[] { destino }, opcao.DestinosSelecionados);
            Assert.StartsWith("Faltam 2,7 mm de queda", opcao.AvisoDeQueda);
            Assert.Equal(opcao.AvisoDeQueda, opcao.Pendencias[0]);
            ConferirRede(opcao, new Ponto(0, 0, destino.PontoMm.Z - 2.65));
            Assert.All(opcoes.Where(o => o != opcao), o => Assert.DoesNotContain(opcao.AvisoDeQueda, o.Pendencias));
        }

        // Nem a reta a 1% cabe: antes, só a recusa. Ela continua, junto das pendências do desenho.
        [Fact]
        public void AbaixoDaRetaA1PorCentoODesenhoLevaOMotivoDaRecusa()
        {
            var (pecas, destino) = Banheiro(2);
            var opcao = Assert.Single(PlanejadorSanitario.Gerar(pecas, new[] { destino }));
            Assert.Equal(QuedaPedida - 2, opcao.QuedaFaltanteMm, 6);
            Assert.Contains(opcao.Pendencias, p => p.Contains("falta queda mesmo em linha reta a 1%"));
        }

        [Fact]
        public void FaltaGrandeOuCaixaDeOutroDnFicamComARecusa()
        {
            var (pecas, destino) = Banheiro(QuedaPedida - 51);
            Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(pecas, new[] { destino }));
            (pecas, destino) = Banheiro(QuedaPedida - 2, dnCaixa: 75);
            string recusa = null;
            IReadOnlyList<AlternativaSanitaria> opcoes = Array.Empty<AlternativaSanitaria>();
            try { opcoes = PlanejadorSanitario.Gerar(pecas, new[] { destino }); } catch (ArgumentException e) { recusa = e.Message; }
            Assert.True(recusa != null || opcoes.Count > 0);
            Assert.DoesNotContain(opcoes, o => o.Nome.StartsWith(Nome));
        }

        [Theory]
        [InlineData(5, true)]
        [InlineData(-2, false)]
        public void NaListaODesenhoVemPrimeiroQuandoCabeEPorUltimoQuandoFaltaQueda(double folga, bool cabe)
        {
            var (pecas, destino) = Banheiro(QuedaPedida + folga);
            var opcoes = GeradorImplantacoes.Gerar(pecas, new ContextoImplantacao { Destinos = new[] { destino } });
            Assert.StartsWith("Implantação atual · " + Nome, (cabe ? opcoes.First() : opcoes.Last()).Nome);
            Assert.Equal(!cabe, opcoes.Last().Rede.AvisoDeQueda != null);
        }

        [Fact]
        public void AsAlcasDeVentilacaoGuardamOAviso()
        {
            var (pecas, destino) = Banheiro(QuedaPedida - 2);
            var opcao = Desenho(PlanejadorSanitario.Gerar(pecas, new[] { destino }));
            var alcas = EncaminhamentoVentilacao.ProporComSaidas(opcao, 900, Array.Empty<ColunaVentilacao>());
            Assert.NotEmpty(alcas);
            Assert.All(alcas, a =>
            {
                Assert.Equal(opcao.AvisoDeQueda, a.AvisoDeQueda);
                Assert.Same(destino, a.DestinoSemQueda);
            });
        }

        private static void ConferirRede(AlternativaSanitaria opcao, Ponto fim)
        {
            Assert.Empty(TopologiaConexoesSanitarias.Analisar(opcao.Trechos).Pendencias);
            Assert.Null(PlanejadorSanitario.ConferirTomadas(opcao.Trechos));
            var chegada = opcao.Trechos.Last(t => t.Tipo == TipoTrechoSanitario.Esgoto && !t.PecaId.HasValue).FimMm;
            Assert.True(Horizontal(chegada, fim) < 1e-6 && Math.Abs(chegada.Z - fim.Z) < 1e-6);
            foreach (var t in opcao.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Esgoto && Horizontal(t.InicioMm, t.FimMm) > 1))
            {
                Assert.True(t.InicioMm.Z > t.FimMm.Z);
                Assert.True(t.DeclividadeAteAFace >= DeclividadeRamal.MinimoUsual(t.DnMm) - 1e-6, $"DN {t.DnMm} a {t.DeclividadeAteAFace}%");
            }
        }

        [Theory]
        [InlineData(1750, 200, 336, 0)]
        [InlineData(1750, 200, 125, -450)]
        [InlineData(1553, 104, 125, -450)] // Só cabe entre 1553 e 1555,83 mm.
        public void EncaixaTresRumosComPrimeiroTrechoAcimaDeUmMetroEMeio(double primeiro, double meio, double ultimo, double yBacia)
        {
            double s = Math.Sqrt(.5);
            double xCaixa = -62.5 - (primeiro + ultimo) * s - meio;
            double yCaixa = (ultimo - primeiro) * s;
            double queda = (primeiro + meio + ultimo) * .02 + 5;
            var caixa = new PecaSanitaria(1, TipoPecaSanitaria.CaixaSifonada, new Ponto(xCaixa, yCaixa, 0), 50)
                { DirecaoSaida = new Ponto(s, s, 0) };
            var bacia = new PecaSanitaria(2, TipoPecaSanitaria.Bacia, new Ponto(-509.5, yBacia, 350), 100)
                { DirecaoSaida = new Ponto(0, 0, -1) };
            var destino = Banheiro(queda).Destino;

            var opcao = Desenho(PlanejadorSanitario.Gerar(new[] { bacia, caixa }, new[] { destino }));
            Assert.Null(opcao.AvisoDeQueda);
            Assert.Equal(new[] { destino }, opcao.DestinosAtendidos);
            ConferirRede(opcao, destino.PontoMm);
            // Fora do eixo da bacia, o espelho curto não cabe. O tê divide o primeiro rumo.
            if (yBacia != 0)
            {
                var tubos = opcao.Trechos.Where(t => t.Tipo == TipoTrechoSanitario.Esgoto && t.PecaId == 1).ToArray();
                Assert.Equal(primeiro, Horizontal(caixa.SaidaMm, tubos[1].FimMm), 6);
            }
        }
    }
}
