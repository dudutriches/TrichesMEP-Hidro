using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria.ApoioRamal;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    public class CapturaPrumadaRamalTests
    {
        private static readonly MedidaEntradaPrumadaRamal Te = new MedidaEntradaPrumadaRamal(80, 5);
        private static readonly MedidaEntradaPrumadaRamal Juncao = new MedidaEntradaPrumadaRamal(150, 150, true);

        private static ColunaPrumadaRamal Coluna(double x = 2000, double y = 0, double dn = 100, int sistema = Sistema,
            bool ventilacao = false, bool editavel = true, double inicio = 0, double fim = 2000, double[] tomadas = null) =>
            new ColunaPrumadaRamal(x, y, sistema, ventilacao,
                new[] { new TrechoColunaRamal(21, inicio, fim, dn, editavel, tomadas, entrada90: Te) });

        private static DestinoRamal Apontar(ColunaPrumadaRamal coluna, SaidaRamal saida = null, PontaLivreRamal ponta = null,
            TrechoPrincipalRamal principal = null, bool contra = false, bool capturar = true, Ponto? cursor = null,
            Func<TrechoColunaRamal, int, MedidaEntradaPrumadaRamal> medir = null, DerivacaoRamal lateral = null, string restricao = null) =>
            DestinoRamal.AvaliarComPrumadas(saida ?? Saida(), ponta == null ? null : new[] { ponta },
                principal == null ? null : new[] { principal }, new[] { coluna }, cursor ?? new Ponto(coluna.XMm, coluna.YMm, 0),
                100, capturar, restricao, null, contra, lateral, null, medir);

        [Theory]
        [InlineData(1, 0)]
        [InlineData(2, 0)]
        [InlineData(1, 900)]
        [InlineData(2, -900)]
        public void RotasMantemDeclividadeAteOJoelhoOuABocaDoTe(double queda, double y)
        {
            var trecho = new TrechoColunaRamal(42, -1000, 2000, 150, true, entrada45: Juncao, entrada90: Te);
            var d = Apontar(new ColunaPrumadaRamal(3000, y, Sistema, false, new[] { trecho }), Saida(queda));
            Assert.Null(d.SemRota);
            Assert.Equal(y == 0 ? 2 : 6, d.Alternativas.Count);
            Assert.Equal(d.Alternativas.Count, d.Alternativas.Select(a => a.Id).Distinct().Count());
            for (int i = 0; i < d.Alternativas.Count; i++)
            {
                var rota = d.Alternativas[i].Rota;
                var p = d.Alternativas[i].ChegadaPrumada;
                Assert.Equal(42, p.TuboId);
                Assert.Equal(i % 2 == 0 ? 45 : 90, p.AnguloNominalGraus);
                Assert.Equal(3000, p.CentroMm.X);
                Assert.Equal(y, p.CentroMm.Y);
                Assert.Equal(queda, rota.DeclividadePercentual);
                var pontos = rota.PontosMm;
                for (int j = 1; j < pontos.Count; j++)
                {
                    double h = Horizontal(pontos[j - 1], pontos[j]);
                    Assert.True(h >= 200 - 1e-6);
                    Assert.Equal(h * queda / 100, pontos[j - 1].Z - pontos[j].Z, 7);
                    if (j >= 2) Assert.Equal(45, AnguloGraus(pontos[j - 2], pontos[j - 1], pontos[j]), 7);
                }
                var fim = pontos.Last();
                var anterior = pontos[pontos.Count - 2];
                double zNoEixo = 1000 - (rota.ComprimentoHorizontalMm + Horizontal(fim, p.CentroMm)) * queda / 100;
                Assert.Equal(Horizontal(anterior, fim) + Horizontal(fim, p.CentroMm), Horizontal(anterior, p.CentroMm), 7);
                if (p.AnguloNominalGraus == 45)
                {
                    Assert.True(p.UsaReducao);
                    Assert.Equal(fim, p.VerticeMm.Value);
                    double d45 = 400 / Math.Sqrt(2);
                    Assert.Equal(150 + d45, Horizontal(fim, p.CentroMm), 7);
                    Assert.Equal(d45, p.ProjecaoDiagonalMm, 7);
                    Assert.Equal(zNoEixo + (150 + d45) * queda / 100, fim.Z, 7);
                    Assert.Equal(fim.Z - d45, p.ZBocaMm, 7);
                    Assert.Equal(150, Horizontal(p.BocaMm, p.CentroMm), 7);
                    Assert.Equal(p.ZBocaMm - 150, p.ZCentroCorteMm, 7);
                    Assert.True(p.ZCentroCorteMm < zNoEixo);
                }
                else
                {
                    Assert.False(p.UsaReducao);
                    Assert.Null(p.VerticeMm);
                    Assert.Equal(fim, p.BocaMm);
                    Assert.Equal(80, Horizontal(p.BocaMm, p.CentroMm), 7);
                    Assert.Equal(zNoEixo + 80 * queda / 100, p.ZBocaMm, 7);
                    Assert.Equal(p.ZBocaMm - 5, p.ZCentroCorteMm, 7);
                }
            }
        }

        [Fact]
        public void AproximacaoCurtaOuSemCurvaUsaTeSemForcarUmaDiagonal()
        {
            MedidaEntradaPrumadaRamal Medir(TrechoColunaRamal t, int angulo) => Juncao;
            var curta = Apontar(Coluna(x: 400), medir: Medir);
            Assert.Equal(90, Assert.Single(curta.Alternativas).ChegadaPrumada.AnguloNominalGraus);
            var semCurva = Apontar(Coluna(), restricao: "Catálogo sem curva.", medir: NaoMedir);
            Assert.Equal(90, Assert.Single(semCurva.Alternativas).ChegadaPrumada.AnguloNominalGraus);
            Assert.Contains("curto", Apontar(Coluna(x: 275), medir: Medir).SemRota);
            Assert.Contains("ao lado", Apontar(Coluna(y: 10), medir: NaoMedir).SemRota);
            Assert.Contains("2°", Apontar(Coluna(), Saida(4), medir: NaoMedir).SemRota);
        }

        private static MedidaEntradaPrumadaRamal NaoMedir(TrechoColunaRamal t, int angulo) =>
            throw new InvalidOperationException("A captura não deveria chegar ao catálogo.");

        [Fact]
        public void EsperaEPontaDeTuboCompativeisVencemOCorteMesmoComEixoMaisPerto()
        {
            var ponta = Ponta(2015, 0, 979.85);
            var espera = PontaLivreRamal.DePeca(32, 1, ponta.PosicaoMm, ponta.Direcao, 100, Sistema, DirecaoFluxoBoca.Entrada);
            foreach (var p in new[] { espera, ponta })
            {
                var d = Apontar(Coluna(), ponta: p, medir: NaoMedir);
                Assert.Same(p, d.PontaApontada);
                Assert.Null(d.Prumada);
                Assert.NotEmpty(d.Alternativas);
            }
            var isca = Ponta(2015, 0, 979.85, dn: 50);
            Assert.NotNull(Apontar(Coluna(), ponta: isca).Prumada);
            Assert.Same(isca, Apontar(Coluna(), ponta: isca, cursor: isca.PosicaoMm, medir: NaoMedir).PontaApontada);
            var vertical = new PontaLivreRamal(21, 1, new Ponto(2000, 0, 2000), new Ponto(0, 0, 1), 100, Sistema);
            Assert.NotNull(Apontar(Coluna(), ponta: vertical).Prumada);
            var livre = Apontar(Coluna(), ponta: ponta, capturar: false, medir: NaoMedir);
            Assert.Null(livre.Prumada);
            Assert.Null(livre.PontaApontada);
            Assert.Null(Assert.Single(livre.Alternativas).ChegadaPrumada);
            Assert.Null(Apontar(Coluna(), cursor: new Ponto(2101, 0, 0), medir: NaoMedir).Prumada);
        }

        [Fact]
        public void CorpoMaisPertoVenceEEmEmpateValeOLigavel()
        {
            var acima = new Ponto(2000.1, -1000, 990);
            var abaixo = new Ponto(1999.9, 1000, 970);
            var principal = new TrechoPrincipalRamal(11, acima, abaixo, 100, Sistema);
            var outro = new TrechoPrincipalRamal(12, acima, abaixo, 100, 8);
            var cursor = new Ponto(2000, 0, 0);
            Assert.NotNull(Apontar(Coluna(x: 2020), principal: principal).Prumada);
            Assert.NotNull(Apontar(Coluna(x: 2020), principal: principal, cursor: cursor, medir: NaoMedir).Principal);
            Assert.NotNull(Apontar(Coluna(dn: 50), principal: principal, medir: NaoMedir).Principal);
            Assert.NotNull(Apontar(Coluna(x: 2000.0005), principal: principal, medir: NaoMedir).Principal);
            Assert.NotNull(Apontar(Coluna(x: 2000.0005), principal: outro, cursor: cursor).Prumada);
            Assert.NotNull(Apontar(Coluna(x: 2000.01), principal: outro, cursor: cursor, medir: NaoMedir).Principal);
        }

        [Fact]
        public void SaidaLateralUsaOAnguloQueAtingeOCentroDaColuna()
        {
            var origem = new TrechoPrincipalRamal(18, new Ponto(-2000, 0, 1020), new Ponto(2000, 0, 980), 100, Sistema)
                .Projetar(0, 0, 200);
            var saida = origem.SaidaPara(0, 1, 1, 200, 90);
            var d = Apontar(Coluna(2000 * saida.DirecaoX, 2000 * saida.DirecaoY), saida, lateral: origem);
            Assert.Equal(90, d.AnguloNaOrigem);
            Assert.NotNull(Assert.Single(d.Alternativas).ChegadaPrumada);
            Assert.Contains("Saída", d.AvisoPara(d.Alternativas[0], origem.TuboId));
        }

        [Fact]
        public void RecusasHidraulicasEDeEdicaoNaoMedemCatalogo()
        {
            Assert.Contains("outro sistema", Apontar(Coluna(sistema: 8), medir: NaoMedir).SemRota);
            Assert.Contains("DN 75, menor que o ramal DN 100", Apontar(Coluna(dn: 75), medir: NaoMedir).SemRota);
            Assert.Contains("Conectar Prumada", Apontar(Coluna(ventilacao: true), medir: NaoMedir).SemRota);
            Assert.Contains("Desmarque Contra o escoamento", Apontar(Coluna(), contra: true, medir: NaoMedir).SemRota);
            Assert.Contains("fora de grupo", Apontar(Coluna(editavel: false), medir: NaoMedir).SemRota);
        }

        [Theory]
        [InlineData(1000, 2000, "abaixo da base", 1205)]
        [InlineData(0, 950, "acima do topo", 755)]
        [InlineData(800, 2000, "2 × DN", 1005)]
        [InlineData(0, 1100, "2 × DN", 905)]
        public void RecusaDeCotaMostraABocaRealEARecepcaoMaisProxima(double inicio, double fim, string motivo, double alvo)
        {
            var d = Apontar(Coluna(inicio: inicio, fim: fim));
            Assert.Empty(d.Alternativas);
            Assert.Contains(motivo, d.SemRota);
            Assert.Equal(980.8, d.Prumada.ZChegadaMm.Value, 7);
            Assert.Equal(alvo, d.Prumada.ZAlvoColunaMm.Value, 7);
        }

        [Fact]
        public void AceitaLimitesDeDoisDnETresDnERecusaTomadaAteMesmoComExtremidadesLivres()
        {
            Assert.Single(Apontar(Coluna(inicio: 775.8, fim: 1175.8)).Alternativas);
            Assert.Single(Apontar(Coluna(tomadas: new[] { 675.8 })).Alternativas);
            var ocupada = Apontar(Coluna(tomadas: new[] { 800d, 1200d }));
            Assert.Contains("3 × DN", ocupada.SemRota);
            Assert.Equal(505, ocupada.Prumada.ZAlvoColunaMm.Value, 7);
        }

        [Theory]
        [InlineData(75, true, "DN 75")]
        [InlineData(100, false, "desafixado")]
        public void MotivoDaRecusaConsideraOSegmentoNaAlturaDoRamal(double dn, bool editavel, string motivo)
        {
            var distante = new TrechoColunaRamal(11, 3000, 5000, 100, true, entrada90: Te);
            var naCota = new TrechoColunaRamal(12, 0, 2000, dn, editavel, entrada90: Te);
            var coluna = new ColunaPrumadaRamal(2000, 0, Sistema, false, new[] { distante, naCota });
            Assert.Contains(motivo, Apontar(coluna).SemRota);
            var curto = Apontar(Coluna(inicio: 900, fim: 1200));
            Assert.Contains("2 × DN", curto.SemRota);
            Assert.Equal(900, curto.Prumada.ZAlvoColunaMm.Value);
        }

        [Fact]
        public void NaoMedeOutrosPavimentosSeOProprioAtende()
        {
            var distante = new TrechoColunaRamal(11, -3000, 0, 100, true);
            var naCota = new TrechoColunaRamal(12, 0, 2000, 100, true);
            var coluna = new ColunaPrumadaRamal(2000, 0, Sistema, false, new[] { distante, naCota });
            MedidaEntradaPrumadaRamal Medir(TrechoColunaRamal t, int angulo)
            {
                Assert.Equal(12, t.TuboId);
                return angulo == 45 ? Juncao : Te;
            }
            Assert.Equal(2, Apontar(coluna, medir: Medir).Alternativas.Count);
        }

        [Fact]
        public void SegmentosDoMesmoEixoAceitamJuncaoNaParteInferiorOuTeNoTrechoVisivel()
        {
            var acima = new TrechoColunaRamal(2, 760, 2000, 100, true);
            var abaixo = new TrechoColunaRamal(1, 0, 760, 100, true);
            var coluna = new ColunaPrumadaRamal(2000, 0, Sistema, false, new[] { acima, abaixo });
            MedidaEntradaPrumadaRamal Medida(TrechoColunaRamal t, int angulo) => angulo == 45 ? Juncao : Te;
            var d = Apontar(coluna, medir: Medida);
            Assert.Equal(new[] { 1, 2 }, d.Alternativas.Select(a => a.ChegadaPrumada.TuboId));
            Assert.Null(d.Prumada.ZAlvoColunaMm);

            var soTe = Apontar(coluna, medir: (t, a) => a == 45 ? new MedidaEntradaPrumadaRamal("Sem junção.") : Te);
            Assert.Equal(2, Assert.Single(soTe.Alternativas).ChegadaPrumada.TuboId);
            Assert.Contains("Sem peça", Apontar(coluna, medir: (t, a) => new MedidaEntradaPrumadaRamal("Sem peça.")).SemRota);
        }
    }
}
