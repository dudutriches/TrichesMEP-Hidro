using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.ModelagemHidrossanitaria
{
    // A prumada fica na origem, sem espera. O catálogo de mentira faz o papel do ensaio no Revit: devolve a boca a uma distância fixa do centro da
    // junção e guarda o que montou.
    public class JuncaoNovaNaPrumadaTests
    {
        private sealed class Catalogo
        {
            internal double? Boca45Mm = 134, BocaDoTeMm = 75;
            internal TipoTrechoSanitario Rede = TipoTrechoSanitario.Esgoto;
            // O que o Revit entrega, a partir da boca prevista para aquela posição. Nulo quando a montagem falha.
            internal Func<DestinoSanitario, DestinoSanitario> Montar = prevista => prevista;
            internal readonly List<(int Trecho, double ZMm, Ponto Direcao)> Montagens = new List<(int, double, Ponto)>();

            internal (DestinoSanitario Boca, string Motivo) Ensaiar(TrechoDaPrumada trecho, double zMm, Ponto direcao)
            {
                Montagens.Add((trecho.ElementoId, zMm, direcao));
                double? distancia = direcao.Z > 0 ? Boca45Mm : BocaDoTeMm;
                if (!distancia.HasValue) return (null, "O catálogo não ofereceu derivação direta no DN do ramal.");
                var eixo = trecho.BaseMm;
                double d = distancia.Value;
                var boca = Montar(new DestinoSanitario(trecho.ElementoId, 0, Rede,
                    new Ponto(eixo.X + d * direcao.X, eixo.Y + d * direcao.Y, zMm + d * direcao.Z), direcao, 100));
                return (boca, boca == null ? "O Revit não aceitou a divisão da prumada nessa cota." : null);
            }
        }

        private static Ponto Rumo(double graus) => new Ponto(Math.Cos(graus * Math.PI / 180), Math.Sin(graus * Math.PI / 180), 0);
        private static double Graus(Ponto direcao) => Math.Atan2(direcao.Y, direcao.X) * 180 / Math.PI;
        private static double Diferenca(double a, double b) => Math.IEEERemainder(a - b, 360);

        private static PecaSanitaria Bacia(int id, double x, double y) =>
            new PecaSanitaria(id, TipoPecaSanitaria.Bacia, new Ponto(x, y, 0), 100) { DirecaoSaida = new Ponto(0, 0, -1) };
        private static PecaSanitaria Caixa(int id, double x, double y, double graus) =>
            new PecaSanitaria(id, TipoPecaSanitaria.CaixaSifonada, new Ponto(x, y, -250), 50) { DirecaoSaida = Rumo(graus) };

        // As peças estão a -11,3° da prumada. O ramal não chega ao tê a -15° nem a -60°, e chega a 30° e a 75°.
        private static readonly PecaSanitaria[] SemChegadaNoRumoMaisPerto = { Bacia(7, 1500, -400), Caixa(8, 500, 0, 210) };
        private static readonly PecaSanitaria[] SemEspacoEntreAsPecas = { Bacia(7, 1300, -300), Caixa(8, 1500, 100, 180),
            new PecaSanitaria(9, TipoPecaSanitaria.Lavatorio, new Ponto(1000, 100, -200), 40) { DirecaoSaida = Rumo(180) } };

        // A mesma peça com a obra girada em torno da origem e depois movida.
        private static PecaSanitaria Levar(PecaSanitaria p, double graus, double x, double y)
        {
            Ponto g = Rumo(graus), d = p.DirecaoSaida.Value;
            return new PecaSanitaria(p.Id, p.Tipo, new Ponto(x + p.SaidaMm.X * g.X - p.SaidaMm.Y * g.Y, y + p.SaidaMm.X * g.Y + p.SaidaMm.Y * g.X,
                p.SaidaMm.Z), p.DnMm) { DirecaoSaida = new Ponto(d.X * g.X - d.Y * g.Y, d.X * g.Y + d.Y * g.X, d.Z) };
        }

        private static DestinoSanitario Acima(DestinoSanitario b, double mm) => new DestinoSanitario(b.ElementoId, b.ConectorId, b.Rede,
            new Ponto(b.PontoMm.X, b.PontoMm.Y, b.PontoMm.Z + mm), b.DirecaoExterna, b.DnMm);

        private static TrechoDaPrumada Tubo(double zBase = -2800, double zTopo = 2800, double zMinimo = -1400, int id = 1, Ponto eixo = default) =>
            new TrechoDaPrumada(id, new Ponto(eixo.X, eixo.Y, zBase), zTopo, 100, zMinimo, 0, true);

        private static DestinoSanitario Procurar(PecaSanitaria[] pecas, Catalogo catalogo, params TrechoDaPrumada[] coluna) =>
            Procurar(pecas, catalogo, out _, coluna);
        private static DestinoSanitario Procurar(PecaSanitaria[] pecas, Catalogo catalogo, out string motivo, params TrechoDaPrumada[] coluna) =>
            EntradaNaPrumada.Procurar(coluna.Length == 0 ? new[] { Tubo() } : coluna, pecas, TipoTrechoSanitario.Esgoto, 100, catalogo.Ensaiar, out motivo);

        // A caixa chega à prumada, a 1%, na cota -270,22. Com 2 DN para o corpo da junção, o centro dela é pedido 200 mm abaixo.
        private static readonly PecaSanitaria[] BaciaECaixa = { Bacia(7, 1500, 400), Caixa(8, 2000, -300, 180) };
        private static readonly double AlturaPedida = -250 - Math.Sqrt(2000 * 2000 + 300 * 300) / 100 - 200;

        private static IEnumerable<double> RumosMontados(Catalogo catalogo) => catalogo.Montagens.Select(m => Math.Round(Graus(m.Direcao), 6));

        // O rumo da primeira boca ensaiada, em graus.
        private static double PrimeiroRumo(params PecaSanitaria[] pecas)
        {
            var catalogo = new Catalogo();
            Procurar(pecas, catalogo);
            return Graus(catalogo.Montagens[0].Direcao);
        }

        [Theory]
        // As peças ficam a 1,6° do eixo X. O traçado só anda em múltiplos de 45° a partir da saída da caixa.
        [InlineData(180, 0)]
        [InlineData(197, 17)]
        [InlineData(150, 15)]
        [InlineData(-20, -20)]
        [InlineData(70, -20)]
        public void ABocaApontaParaORumoDoTracadoMaisPertoDasPecas(double saidaDaCaixa, double rumo) =>
            Assert.Equal(rumo, PrimeiroRumo(Bacia(7, 1500, 400), Caixa(8, 2000, -300, saidaDaCaixa)), 6);

        [Fact]
        public void OLavatorioQueEntraNaCaixaNaoDaRumo()
        {
            // As três peças ficam a 1,9° do eixo X. O lavatório sai a 182°, e o rumo dele seria 2°. Ele termina na caixa, que sai a 197°.
            var lavatorio = new PecaSanitaria(9, TipoPecaSanitaria.Lavatorio, new Ponto(2600, 100, 300), 40) { DirecaoSaida = Rumo(182) };
            var caixa = Caixa(8, 2000, -300, 197);
            Assert.Equal(2, PrimeiroRumo(Bacia(7, 1500, 400), caixa, lavatorio), 6);
            caixa.Entradas = new[] { new EntradaCaixaSanitaria(new Ponto(2060, -240, -200), 40) };
            Assert.Equal(17, PrimeiroRumo(Bacia(7, 1500, 400), caixa, lavatorio), 6);
        }

        [Fact]
        public void ADirecaoDasPecasContaTambemComALigadaNaCaixa()
        {
            // As três peças ficam a 24,4°. Sem o lavatório, a bacia e a caixa ficariam a 9,7°, e a boca iria para 0°.
            var lavatorio = new PecaSanitaria(9, TipoPecaSanitaria.Lavatorio, new Ponto(2000, 1900, 300), 40) { DirecaoSaida = Rumo(270) };
            var caixa = Caixa(8, 2000, 0, 180);
            caixa.Entradas = new[] { new EntradaCaixaSanitaria(new Ponto(2000, 75, -200), 40) };
            Assert.Equal(45, PrimeiroRumo(Bacia(7, 1500, 600), caixa, lavatorio), 6);
        }

        [Fact]
        public void SoComSaidasVerticaisABocaSegueOAlinhamentoDasPecas()
        {
            // O alinhamento das bacias está a 30,96°, e as peças, a 6,84°. O eixo X do modelo está mais perto, mas não gira com a obra.
            double alinhamento = Math.Atan2(360, 600) * 180 / Math.PI;
            Assert.Equal(alinhamento - 45, PrimeiroRumo(Bacia(7, 1200, 0), Bacia(8, 1800, 360)), 6);
            // Uma bacia só não tem alinhamento, e o traçado fica com o eixo X.
            Assert.Equal(0, PrimeiroRumo(Bacia(7, 1500, 200)), 6);
        }

        [Fact]
        public void ComDoisRumosAMesmaDistanciaValeOAntiHorarioEmQualquerGiroDaObra()
        {
            for (int giro = 0; giro < 360; giro += 5)
                Assert.Equal(0, Diferenca(giro + 22.5,
                    PrimeiroRumo(Levar(Bacia(7, 1000, 700), giro, 0, 0), Levar(Caixa(8, 1200, -700, 157.5), giro, 0, 0))), 6);
        }

        [Theory]
        [InlineData(37)]
        [InlineData(118)]
        [InlineData(205)]
        [InlineData(301)]
        public void GirarEMoverAObraGiraEMoveOEnsaio(double giro)
        {
            Catalogo aqui = new Catalogo { Boca45Mm = null }, la = new Catalogo { Boca45Mm = null };
            Procurar(SemChegadaNoRumoMaisPerto, aqui);
            Procurar(SemChegadaNoRumoMaisPerto.Select(p => Levar(p, giro, 12345, -6789)).ToArray(), la, Tubo(eixo: new Ponto(12345, -6789, 0)));
            Assert.Equal(aqui.Montagens.Count, la.Montagens.Count);
            foreach (var (antes, depois) in aqui.Montagens.Zip(la.Montagens, (a, b) => (a, b)))
            {
                Assert.Equal(antes.ZMm, depois.ZMm, 6);
                Assert.Equal(0, Diferenca(Graus(antes.Direcao) + giro, Graus(depois.Direcao)), 6);
            }
        }

        [Theory]
        // Com a boca a 100, 134 e 200 mm do centro, o ramal chega com a junção 112, 136 e 182 mm abaixo da altura pedida. Ela desce de 25 em 25 mm.
        [InlineData(100, 125)]
        [InlineData(134, 150)]
        [InlineData(200, 200)]
        public void AJuncaoA45DesceAteORamalChegar(double centroABoca, double desce)
        {
            var catalogo = new Catalogo { Boca45Mm = centroABoca };
            var boca = Procurar(BaciaECaixa, catalogo);
            Assert.Equal(AlturaPedida - desce + centroABoca * Math.Sqrt(.5), boca.PontoMm.Z, 6);
            Assert.Equal(new[] { 0, desce }, catalogo.Montagens.Select(m => Math.Round(AlturaPedida - m.ZMm, 6)));
        }

        [Theory]
        // Uma emenda corta o tubo, e a junção mantém 2 DN sob o centro. A 0°, a de 45° precisa descer 150 mm, e a -45°, 125 mm.
        [InlineData(351, 2000, true, 0, 150)]
        [InlineData(350, 2000, true, -45, 125)]
        [InlineData(325, 2000, false, 0, 0)]
        [InlineData(201, 2000, false, 0, 0)]
        // O pavimento acaba antes do tubo. O centro fica pelo menos 1 mm acima do limite.
        [InlineData(2000, 151, true, 0, 150)]
        [InlineData(2000, 150, true, -45, 125)]
        [InlineData(2000, 125, false, 0, 0)]
        public void SemTuboParaDescerA45ValeOTeNaAlturaPedida(double tuboAbaixo, double pavimentoAbaixo, bool a45, double rumo, double desce)
        {
            var catalogo = new Catalogo();
            var boca = Procurar(BaciaECaixa, catalogo, out string motivo,
                Tubo(zBase: AlturaPedida - tuboAbaixo, zMinimo: AlturaPedida - pavimentoAbaixo));
            Assert.Null(motivo);
            Assert.Equal((a45, rumo), (boca.DirecaoExterna.Z > 0, Math.Round(Graus(boca.DirecaoExterna), 6)));
            // Uma montagem para medir a junção a 45°, e a segunda já é a que fica.
            Assert.Equal(new[] { 0, desce }, catalogo.Montagens.Select(m => Math.Round(AlturaPedida - m.ZMm, 6)));
        }

        // Sem tê que sirva, a junção a 45° que falhou tenta de novo 1 DN abaixo, antes da recusa. Se ela falhar também ali, a causa é a peça.
        [Theory]
        [InlineData(10, true, "0 0 100 150")]
        [InlineData(110, false, "0 0 100")]
        public void AntesDaRecusaAJuncaoQueFalhouTentaMaisAbaixo(double falhaAteMm, bool achou, string descidas)
        {
            var catalogo = new Catalogo { BocaDoTeMm = null };
            catalogo.Montar = b => AlturaPedida - (b.PontoMm.Z - catalogo.Boca45Mm.Value * Math.Sqrt(.5)) < falhaAteMm ? null : b;
            Assert.Equal(achou, Procurar(BaciaECaixa, catalogo, out string motivo) != null);
            Assert.Equal(achou ? null : "O catálogo não ofereceu derivação direta no DN do ramal.", motivo);
            Assert.Equal(descidas, string.Join(" ", catalogo.Montagens.Select(m => Math.Round(AlturaPedida - m.ZMm))));
        }

        [Fact]
        public void ABocaQueORamalAlcancaTemRotaNoPlanejador()
        {
            var lavatorio = new PecaSanitaria(9, TipoPecaSanitaria.Lavatorio, new Ponto(2300, 600, -200), 40) { DirecaoSaida = Rumo(180) };
            foreach (var pecas in new[] { new[] { Bacia(7, 1500, 300), Bacia(8, 2300, 300) }, BaciaECaixa.Append(lavatorio).ToArray() })
            {
                var boca = Procurar(pecas, new Catalogo());
                Assert.True(boca.DirecaoExterna.Z > 0);
                Assert.All(PlanejadorSanitario.Gerar(pecas, new[] { boca }), a => Assert.Same(boca, Assert.Single(a.DestinosAtendidos)));
            }
        }

        [Fact]
        public void SemADirecaoDasSaidasABocaSegueOAlinhamentoEDesce()
        {
            // As peças e a prumada do ensaio nativo, em pés: uma bacia, uma caixa e um tubo liso.
            const double pe = 304.8;
            PecaSanitaria[] pecas = { new PecaSanitaria(101, TipoPecaSanitaria.Bacia, new Ponto(4 * pe, 1.7 * pe, 0), 100),
                new PecaSanitaria(102, TipoPecaSanitaria.CaixaSifonada, new Ponto(4 * pe, 2.7 * pe, 0), 50) };
            Assert.NotNull(Procurar(pecas, new Catalogo(), Tubo(zBase: -4.32 * pe, zTopo: 5.15 * pe)));
        }

        [Fact]
        public void SemChegadaNoRumoMaisPertoABocaVaiParaOProximoQueChega()
        {
            var catalogo = new Catalogo { Boca45Mm = null };
            Assert.Equal(30, Graus(Procurar(SemChegadaNoRumoMaisPerto, catalogo).DirecaoExterna), 6);
            // Uma montagem que o catálogo recusa, uma que mede o tê e uma no rumo achado.
            Assert.Equal(new[] { -15, -15, 30d }, RumosMontados(catalogo));
        }

        [Fact]
        public void ABocaMontadaValeMaisQueAPrevista()
        {
            // A 30°, o Revit entrega a boca 250 mm acima da prevista, mais alta que a chegada do ramal.
            var catalogo = new Catalogo { Boca45Mm = null, Montar = b => Math.Abs(Graus(b.DirecaoExterna) - 30) < 1 ? Acima(b, 250) : b };
            Assert.Equal(75, Graus(Procurar(SemChegadaNoRumoMaisPerto, catalogo).DirecaoExterna), 6);
            Assert.Equal(new[] { -15, -15, 30, 75d }, RumosMontados(catalogo));
        }

        [Fact]
        public void SeAMontagemFalhaNosRumosQueChegamARecusaEDoRevit()
        {
            var catalogo = new Catalogo { Boca45Mm = null, Montar = b => Graus(b.DirecaoExterna) < 0 ? b : null };
            Assert.Null(Procurar(SemChegadaNoRumoMaisPerto, catalogo, out string motivo));
            Assert.Equal("O Revit não aceitou a divisão da prumada nessa cota.", motivo);
            // A última é a segunda tentativa da junção a 45°, antes da recusa.
            Assert.Equal(new[] { -15, -15, 30, 75, -15d }, RumosMontados(catalogo));
        }

        [Fact]
        public void ABocaPodeFicarAEsquadroDasPecasMasNaoDeCostasParaElas()
        {
            // As caixas estão a 0°, e só a 90° o ramal chega.
            var boca = Procurar(new[] { Caixa(7, 700, 100, 315), Caixa(8, 1400, -100, 0) }, new Catalogo { Boca45Mm = null });
            Assert.Equal(90, Graus(boca.DirecaoExterna), 6);
            // As caixas estão a -12,3°. A 225° o ramal chegaria, e ali a boca aponta para o outro lado da prumada.
            Assert.Null(Procurar(new[] { Caixa(7, 1000, -800, 45), Caixa(8, 1300, 300, 45) }, new Catalogo { Boca45Mm = null }));
        }

        [Fact]
        public void OEixoDoModeloSoEntraDepoisDoAlinhamentoDasPecas()
        {
            // Sozinha, a rede de gordura só tem o eixo X no traçado. As pias saem para baixo, alinhadas a -30,96°.
            PecaSanitaria Pia(int id, double x, double y) =>
                new PecaSanitaria(id, TipoPecaSanitaria.PiaCozinha, new Ponto(x, y, 0), 50) { DirecaoSaida = new Ponto(0, 0, -1) };
            var catalogo = new Catalogo { Boca45Mm = null, Rede = TipoTrechoSanitario.Gordura };
            var boca = EntradaNaPrumada.Procurar(new[] { new TrechoDaPrumada(1, new Ponto(0, 0, -2800), 2800, 150, -1400, 0, true) },
                new[] { Pia(7, 1500, 300), Pia(8, 2100, -60) }, TipoTrechoSanitario.Gordura, 100, catalogo.Ensaiar, out _);
            Assert.Equal(0, Graus(boca.DirecaoExterna), 6);
            Assert.Equal(new[] { 14.036243, 14.036243, 0 }, RumosMontados(catalogo));
        }

        [Fact]
        public void APerguntaDaChegadaValeParaASelecaoInteira()
        {
            // Só a bacia é da rede desta prumada, e a boca aponta para ela. A pia segue para a caixa de gordura.
            var pia = new PecaSanitaria(9, TipoPecaSanitaria.PiaCozinha, new Ponto(1500, 1500, -200), 50) { DirecaoSaida = Rumo(180) };
            var catalogo = new Catalogo { Boca45Mm = null };
            Assert.NotNull(Procurar(new[] { Bacia(7, 1500, 200), pia }, catalogo));
            Assert.Equal(new[] { 0, 0d }, RumosMontados(catalogo));
        }

        [Fact]
        public void QuandoAJuncaoCabeEORamalNaoChegaARecusaDizACausa()
        {
            var catalogo = new Catalogo();
            Assert.Null(Procurar(SemEspacoEntreAsPecas, catalogo, out string motivo));
            Assert.StartsWith("A junção cabe na prumada, mas o ramal não chega a ela. ", motivo);
            Assert.Contains("sem espaço para aproximar os eixos das duas bocas com curvas de 45°", motivo);
            // Uma junção de cada tipo, para medir a boca.
            Assert.Equal(2, catalogo.Montagens.Count);
            // O conselho da recusa vale nesta cena: com a bacia 400 mm para o lado, o ramal chega.
            Assert.EndsWith(" Com uma peça em outro lugar, pode haver rota.", motivo);
            Assert.NotNull(Procurar(SemEspacoEntreAsPecas.Skip(1).Prepend(Bacia(7, 1300, -700)).ToArray(), catalogo));
        }

        [Fact]
        public void ARecusaEADoRumoMaisPertoDasPecas()
        {
            // Com o tê na altura pedida, falta queda em todos os rumos, e mais no último.
            PecaSanitaria[] bacias = { Bacia(7, 1500, 300), Bacia(8, 2300, 300) };
            DestinoSanitario primeira = null;
            Assert.Null(Procurar(bacias, new Catalogo { Boca45Mm = null, Montar = b => primeira = primeira ?? b }, out string motivo));
            string doTracado = Assert.Throws<ArgumentException>(() => PlanejadorSanitario.Gerar(bacias, new[] { primeira })).Message;
            Assert.Contains("cm de queda neste traçado", doTracado);
            Assert.Contains(doTracado, motivo);
        }

        [Fact]
        public void SemTuboParaAJuncaoARecusaDizOQueFalta()
        {
            var catalogo = new Catalogo();
            Assert.Null(Procurar(BaciaECaixa, catalogo, out string motivo, Tubo(zBase: AlturaPedida - 100)));
            Assert.Contains("a prumada precisa de um tubo sem emenda", motivo);
            Assert.Empty(catalogo.Montagens);
        }

        [Fact]
        public void OTuboPedidoNaRecusaRecebeORamal()
        {
            // As duas saem na cota zero. Com o meio do tubo na altura pedida, a junção a 45° não teria para onde descer, e faltaria queda até o tê.
            PecaSanitaria[] bacias = { Bacia(7, 1500, 400), Bacia(8, 2100, -300) };
            Assert.Null(Procurar(bacias, new Catalogo(), out string motivo, Tubo(zBase: -300, zTopo: -50)));
            var mm = Regex.Matches(motivo, @"(\d+) cm").Cast<Match>().Select(m => 10 * double.Parse(m.Groups[1].Value)).ToArray();
            Assert.Equal(3, mm.Length);
            Assert.All(mm.Skip(1), meio =>
                Assert.NotNull(Procurar(bacias, new Catalogo(), Tubo(zBase: -meio - mm[0] / 2, zTopo: -meio + mm[0] / 2))));
        }

        [Fact]
        public void QuandoNadaMontaARecusaEDoCatalogo()
        {
            Assert.Null(Procurar(BaciaECaixa, new Catalogo { Boca45Mm = null, BocaDoTeMm = null }, out string motivo));
            Assert.Equal("O catálogo não ofereceu derivação direta no DN do ramal.", motivo);
        }

        [Fact]
        public void QuemJaTinhaRotaFicaNaMesmaBoca()
        {
            // A média das peças já cai no rumo do traçado, e a primeira montagem do tê recebe o ramal.
            var catalogo = new Catalogo { Boca45Mm = null };
            var boca = Procurar(new[] { Bacia(7, 1500, 300), Caixa(8, 2000, -300, 180) }, catalogo, out string motivo);
            Assert.Null(motivo);
            Assert.Equal(new Ponto(75, 0, AlturaPedida), boca.PontoMm);
            Assert.Equal(new Ponto(1, 0, 0), boca.DirecaoExterna);
            Assert.Equal(2, catalogo.Montagens.Count);
        }

        [Theory]
        [InlineData(25)]
        [InlineData(140)]
        public void ComAsPecasEmVoltaDaPrumadaABocaSegueOEixoDelas(double graus)
        {
            var p = Rumo(graus);
            Assert.Equal(0, Diferenca(graus + 180, PrimeiroRumo(Bacia(7, 900 * p.X, 900 * p.Y), Bacia(8, -900 * p.X, -900 * p.Y))), 6);
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(40, false)]
        [InlineData(0, true)]
        public void EncontraTeNaPrumadaQuandoParSoChegaComJuncaoAntecipadaERecusaSemQueda(double yBacia, bool comPia)
        {
            double d = 336 * Math.Sqrt(.5);
            var pecas = new[]
            {
                new PecaSanitaria(7, TipoPecaSanitaria.Bacia, new Ponto(584.5, yBacia, 350), 100) { DirecaoSaida = new Ponto(0, 0, -1) },
                new PecaSanitaria(8, TipoPecaSanitaria.CaixaSifonada, new Ponto(137.5 + d, 130 + d, 0), 50) { DirecaoSaida = new Ponto(0, -1, 0) }
            };
            if (comPia)
                pecas = pecas.Append(new PecaSanitaria(9, TipoPecaSanitaria.PiaCozinha, new Ponto(10000, 10000, 0), 50)
                    { DirecaoSaida = new Ponto(1, 0, 0) }).ToArray();
            var catalogo = new Catalogo { Boca45Mm = null, BocaDoTeMm = 75 };
            var boca = Procurar(pecas, catalogo, out string motivo, Tubo(zMinimo: -11));
            Assert.NotNull(boca);
            Assert.Null(motivo);
            Assert.Contains(PlanejadorSanitario.Gerar(pecas, new[] { boca }), a => a.DestinosAtendidos.Contains(boca));

            var catalogoAlto = new Catalogo { Boca45Mm = null, BocaDoTeMm = 75 };
            var bocaSemQueda = Procurar(pecas, catalogoAlto, out _, Tubo(zBase: -4, zTopo: 2800, zMinimo: -4));
            Assert.Null(bocaSemQueda);
            // Com espaço para o tê, o desenho sem queda ainda não atende à boca.
            Assert.Null(Procurar(pecas, new Catalogo { Boca45Mm = null }, Tubo(zMinimo: -8)));
        }

        [Fact]
        public void NaoConfundeRamalLivreComChegadaABocaDeOutraRede()
        {
            var catalogo = new Catalogo { Boca45Mm = null, Rede = TipoTrechoSanitario.Gordura };
            Assert.Null(Procurar(BaciaECaixa, catalogo));
        }
    }
}
