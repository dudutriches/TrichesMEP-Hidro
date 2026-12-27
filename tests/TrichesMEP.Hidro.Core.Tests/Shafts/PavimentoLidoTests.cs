using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class PavimentoLidoTests
    {
        [Fact]
        public void OsVaziosEntrePaineisContinuamValendoNoPisoENoTeto()
        {
            var paineis = Enumerable.Range(0, 12).SelectMany(i => new[]
            {
                PredioFicticio.Bloco($"L{i}", CategoriaDoPrisma.Laje, 3000 * i, 0, 3000 * i + 900, 800, 3000, 3150),
                PredioFicticio.Bloco($"P{i}", CategoriaDoPrisma.Laje, 3000 * i, 0, 3000 * i + 900, 800, -150, 0)
            });
            var predio = new PavimentoLido(0, 3150, paineis.ToList());
            Assert.True(predio.SobOTeto(new Ponto(-49, 400, 0)));
            Assert.True(predio.SobreOPiso(new Ponto(2951, 400, 0)));
            Assert.False(predio.SobOTeto(new Ponto(-50, 400, 0)));
            Assert.False(predio.SobreOPiso(new Ponto(2950, 400, 0)));
            Assert.False(predio.SobreOPiso(new Ponto(2000, 400, 0)));
        }

        // Só este elemento, num pavimento fora da cota zero: os limites contam a partir do nível.
        private static PavimentoLido SoCom(CategoriaDoPrisma categoria, double fundoMm, double topoMm)
        {
            const double nivelMm = 6300;
            return new PavimentoLido(nivelMm, nivelMm + 3150,
                new[] { PredioFicticio.Bloco("X1", categoria, 0, 0, 300, 300, nivelMm + fundoMm, nivelMm + topoMm) });
        }

        [Fact]
        public void SeparaTetoPisoEEscada()
        {
            // viga do teto 2800-3150, viga do piso -500-0, viga de escada 1650-1850
            PavimentoLido p = PredioFicticio.ComVigas((2800, 3150), (-500, 0), (1650, 1850));
            Assert.Equal(2800, Assert.Single(p.VigasDoTeto).FundoMm);
            Assert.Equal(-500, Assert.Single(p.VigasDoPiso).FundoMm);
            Assert.Equal(3000, Assert.Single(p.LajesDoTeto).FundoMm);
            Assert.Equal(-150, Assert.Single(p.LajesDoPiso).FundoMm);
        }

        [Fact]
        public void VigaDeTransicaoContaNoTeto()
        {
            Assert.Equal(1650, Assert.Single(PredioFicticio.ComVigas((1650, 3900)).VigasDoTeto).FundoMm);
        }

        [Fact]
        public void VigaInvertidaContaNoPiso()
        {
            Assert.Equal(-150, Assert.Single(PredioFicticio.ComVigas((-150, 800)).VigasDoPiso).FundoMm);
        }

        [Fact]
        public void PilarQueTerminaNoPisoNaoContaNoAnalisado()
        {
            PavimentoLido p = PredioFicticio.ComElemento(CategoriaDoPrisma.Pilar, -3000, 0);
            Assert.Equal("P1", Assert.Single(p.Da(CategoriaDoPrisma.Pilar)).Referencia);
            Assert.Equal("P1", Assert.Single(p.Apoios).Referencia);
        }

        [Fact]
        public void PilarQueNasceNaVigaNaoEhApoio()
        {
            PavimentoLido p = PredioFicticio.ComElemento(CategoriaDoPrisma.Pilar, 2800, 6000);
            Assert.Contains(p.EstruturaNoTeto, e => e.Referencia == "X1");
            Assert.Equal("P1", Assert.Single(p.Da(CategoriaDoPrisma.Pilar)).Referencia);
            Assert.Equal("P1", Assert.Single(p.Apoios).Referencia);
        }

        [Fact]
        public void MuretaNaoEhApoio()
        {
            PavimentoLido p = PredioFicticio.ComElemento(CategoriaDoPrisma.ParedeLeve, 0, 1100);
            Assert.Equal("X1", Assert.Single(p.Da(CategoriaDoPrisma.ParedeLeve)).Referencia);
            Assert.Equal("P1", Assert.Single(p.Apoios).Referencia);
        }

        [Fact]
        public void NaoClassificadoNoTetoConta()
        {
            PavimentoLido p = PredioFicticio.ComElemento(CategoriaDoPrisma.NaoClassificado, 2700, 3100);
            Assert.Contains(p.EstruturaNoTeto, e => e.Referencia == "X1");
        }

        [Theory]
        [InlineData(1650, 2100, true, false)] // o teto começa a 2/3 de 3150
        [InlineData(1650, 2099, false, false)]
        [InlineData(3649, 3900, true, false)]
        [InlineData(3650, 3900, false, false)]
        [InlineData(-900, -500, false, true)]
        [InlineData(-900, -501, false, false)]
        [InlineData(499, 800, false, true)]
        [InlineData(500, 800, false, false)]
        public void LimitesDoTetoEDoPiso(double fundoMm, double topoMm, bool noTeto, bool noPiso)
        {
            PavimentoLido p = SoCom(CategoriaDoPrisma.Viga, fundoMm, topoMm);
            Assert.Equal(noTeto, p.VigasDoTeto.Any());
            Assert.Equal(noPiso, p.VigasDoPiso.Any());
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Pilar, 0, 3000, true, true)]
        [InlineData(CategoriaDoPrisma.ParedeEstrutural, 0, 3000, true, true)]
        [InlineData(CategoriaDoPrisma.ParedeLeve, 0, 3000, false, true)]
        [InlineData(CategoriaDoPrisma.Viga, 0, 3000, true, false)]
        [InlineData(CategoriaDoPrisma.NaoClassificado, 0, 3000, true, false)]
        [InlineData(CategoriaDoPrisma.Escada, 0, 3000, false, false)]
        [InlineData(CategoriaDoPrisma.Pilar, -3000, 100, false, false)]
        [InlineData(CategoriaDoPrisma.Pilar, -3000, 101, true, false)]
        [InlineData(CategoriaDoPrisma.Pilar, 3149, 6000, true, false)]
        [InlineData(CategoriaDoPrisma.Pilar, 3150, 6000, false, false)]
        [InlineData(CategoriaDoPrisma.Pilar, 499, 2100, true, true)]
        [InlineData(CategoriaDoPrisma.Pilar, 500, 2100, true, false)]
        [InlineData(CategoriaDoPrisma.Pilar, 0, 2099, true, false)]
        public void EstruturaEApoioDependemDaCategoriaEDaAltura(CategoriaDoPrisma categoria, double fundoMm, double topoMm,
            bool estrutura, bool apoio)
        {
            PavimentoLido p = SoCom(categoria, fundoMm, topoMm);
            Assert.Equal(estrutura, p.EstruturaNoTeto.Any());
            Assert.Equal(apoio, p.Apoios.Any());
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Pilar, -3000, 100, false)]
        [InlineData(CategoriaDoPrisma.Pilar, -3000, 101, true)]
        [InlineData(CategoriaDoPrisma.Pilar, 2649, 6000, true)]
        [InlineData(CategoriaDoPrisma.Pilar, 2650, 6000, false)]
        [InlineData(CategoriaDoPrisma.Forro, 3149, 3200, true)]
        [InlineData(CategoriaDoPrisma.Forro, 3150, 3200, false)]
        [InlineData(CategoriaDoPrisma.Piso, -600, -500, true)]
        [InlineData(CategoriaDoPrisma.Piso, -600, -501, false)]
        [InlineData(CategoriaDoPrisma.Piso, 400, 500, true)]
        [InlineData(CategoriaDoPrisma.Piso, 400, 501, false)]
        public void AlturaDoPavimentoDependeDaCategoria(CategoriaDoPrisma categoria, double fundoMm, double topoMm, bool conta)
        {
            Assert.Equal(conta, SoCom(categoria, fundoMm, topoMm).Da(categoria).Any());
        }

        [Fact]
        public void VaoEntrePaineisFicaSobOTeto()
        {
            PavimentoLido p = PredioFicticio.LajeEmPaineis();
            Assert.True(p.SobOTeto(new Ponto(5000, 1000, 0))); // na viga, a 100 mm dos dois painéis
            Assert.True(p.SobOTeto(new Ponto(-40, 1000, 0)));
            Assert.False(p.SobOTeto(new Ponto(-50, 1000, 0))); // a faixa junto à borda acaba antes dos 50 mm
            Assert.False(p.SobOTeto(new Ponto(-60, 1000, 0)));
        }

        [Fact]
        public void SobreOPisoRepeteARegraDoTeto()
        {
            // O teto de um pavimento é o piso do pavimento de cima.
            var p = new PavimentoLido(3150, 6300, PredioFicticio.LajeEmPaineis().Elementos);
            Assert.True(p.SobreOPiso(new Ponto(5000, 1000, 0)));
            Assert.True(p.SobreOPiso(new Ponto(-40, 1000, 0)));
            Assert.False(p.SobreOPiso(new Ponto(-50, 1000, 0)));
            Assert.False(p.SobreOPiso(new Ponto(-60, 1000, 0)));
        }

        [Fact]
        public void AberturaNaLajeContinuaSobOTeto()
        {
            var p = new PavimentoLido(0, 3150, new[] { PredioFicticio.LajeComFuro() });
            Assert.True(p.SobOTeto(new Ponto(1500, 1500, 0)));
            Assert.False(p.SobOTeto(new Ponto(-1500, 1500, 0)));
        }

        private static Prisma Suposta(double x0, double y0, double x1, double y1, double fundoMm = 3150, double topoMm = 3250) =>
            PredioFicticio.Bloco("S1", CategoriaDoPrisma.LajeSuposta, x0, y0, x1, y1, fundoMm, topoMm);

        [Fact]
        public void SemLajeLidaOPisoQuePodeSerLajeEhALaje()
        {
            Prisma teto = PredioFicticio.Bloco("L1", CategoriaDoPrisma.LajeSuposta, 0, 0, 10000, 8000, 3000, 3150);
            Prisma piso = PredioFicticio.Bloco("L0", CategoriaDoPrisma.LajeSuposta, 0, 0, 10000, 8000, -150, 0);
            PavimentoLido p = PredioFicticio.Com(teto, piso);
            Assert.Equal(teto, Assert.Single(p.LajesDoTeto));
            Assert.Equal(piso, Assert.Single(p.LajesDoPiso));
        }

        /// <summary>A laje do teto vai até x = 10000, e o piso que pode ser laje passa dela. Os 50 mm do vão entre painéis contam
        /// como cobertos.</summary>
        [Theory]
        [InlineData(0, 11100, false)] // 90,1% coberto
        [InlineData(8200, 10200, false)] // 90% exatos
        [InlineData(0, 11200, true)] // 89,3%
        [InlineData(10100, 12000, true)]
        [InlineData(8130, 10130, false)] // o contrapiso de um banheiro, 130 mm além da borda
        [InlineData(8300, 10300, true)]
        public void PisoCom90PorCentoSobreALajeNaoEhLaje(double oesteMm, double lesteMm, bool conta)
        {
            Prisma suposta = Suposta(oesteMm, 1000, lesteMm, 2500);
            PavimentoLido p = PredioFicticio.Com(suposta);
            Assert.Equal(conta, p.LajesDoTeto.Contains(suposta));
            Assert.Equal(conta, p.SobOTeto(new Ponto(lesteMm - 60, 1500, 0))); // o contorno acompanha
        }

        /// <summary>Nenhum centro da malha de 100 mm cai na faixa de 30 mm: respondem os cantos dela.</summary>
        [Theory]
        [InlineData(2010, false)]
        [InlineData(12010, true)]
        public void FaixaMaisEstreitaQueAMalhaTambemEhConferida(double oesteMm, bool conta)
        {
            Prisma faixa = Suposta(oesteMm, 1000, oesteMm + 30, 2500);
            Assert.Equal(conta, PredioFicticio.Com(faixa).LajesDoTeto.Contains(faixa));
        }

        /// <summary>A laje do teto vai de 3000 a 3150. O acabamento fica sobre ela; o que passa por baixo é outra peça, e o tubo
        /// bateria nela.</summary>
        [Theory]
        [InlineData(3150, false)]
        [InlineData(3000, false)]
        [InlineData(2999, true)]
        public void PisoQuePassaPorBaixoDaLajeContaMesmoCoberto(double fundoMm, bool conta)
        {
            Prisma suposta = Suposta(1000, 1000, 4000, 4000, fundoMm, fundoMm + 80);
            Assert.Equal(conta, PredioFicticio.Com(suposta).LajesDoTeto.Contains(suposta));
        }

        /// <summary>A laje do teto tem uma abertura de 1 m, de (1000, 1000) a (2000, 2000).</summary>
        [Theory]
        [InlineData(500, 3000, 3000, false)] // o contrapiso do banheiro passa por cima da abertura
        [InlineData(1100, 1900, 1900, true)] // a peça dentro dela
        [InlineData(900, 2100, 2100, true)] // e a que se apoia nas bordas dela
        [InlineData(1000, 2000, 3000, true)] // metade exata na abertura
        [InlineData(1000, 2000, 3100, false)]
        public void AcabamentoSobreAAberturaNaoEhLajeEAPecaQueAFechaEh(double deMm, double lesteMm, double norteMm, bool conta)
        {
            Prisma suposta = Suposta(deMm, deMm, lesteMm, norteMm);
            Assert.Equal(conta, PredioFicticio.Com(PredioFicticio.LajeComFuro(), suposta).LajesDoTeto.Contains(suposta));
        }

        /// <summary>Com 150 mm de apoio de cada lado, a peça que fecha uma abertura de 1 m tem 59% dela na abertura.</summary>
        [Theory]
        [InlineData(3000)]
        [InlineData(3020)]
        [InlineData(3050)]
        public void PecaQueFechaAAberturaEhLajeEmQualquerPosicaoDaMalha(double cantoMm)
        {
            Prisma peca = Suposta(cantoMm - 150, cantoMm - 150, cantoMm + 1150, cantoMm + 1150, 3000, 3150);
            Assert.Contains(peca, PredioFicticio.Com(PredioFicticio.LajeComFuro(1000, cantoMm), peca).LajesDoTeto);
        }

        [Fact]
        public void OQuePassaDaBordaDaLajeSomaComOQueEstaNaAbertura()
        {
            // 48% na abertura e 8% além da borda: sozinho, nenhum dos dois faria dela uma laje
            Prisma peca = Suposta(-100, 200, 1200, 1800);
            Assert.Contains(peca, PredioFicticio.Com(PredioFicticio.LajeComFuro(1000, 200), peca).LajesDoTeto);
        }

        [Fact]
        public void PaineisEntreVigasCobremOContrapisoInteiro()
        {
            // a viga de 200 mm entre os painéis conta como laje: sem ela, este contrapiso teria só 80% coberto
            Prisma suposta = Suposta(4500, 1000, 5500, 2500);
            List<Prisma> elementos = PredioFicticio.LajeEmPaineis().Elementos.Append(suposta).ToList();
            Assert.DoesNotContain(suposta, new PavimentoLido(0, 3150, elementos).LajesDoTeto);
            Assert.DoesNotContain(suposta, new PavimentoLido(3150, 6300, elementos).LajesDoPiso); // no pavimento de cima, é o piso
        }

        [Fact]
        public void VaoEstreitoEntrePaineisCobreOContrapisoInteiro()
        {
            // sem o vão de 40 mm, também seriam 80%
            Prisma suposta = Suposta(4700, 1000, 5200, 2500);
            Assert.DoesNotContain(suposta, PredioFicticio.Com(
                PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 4930, 8000, 3000, 3150),
                PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, 4970, 0, 10000, 8000, 3000, 3150), suposta).LajesDoTeto);
        }

        [Fact]
        public void LajeQuePassaPorCimaNaoCobreOPiso()
        {
            // a de oeste cobre 60% dele, e a de leste passa por cima do resto
            Prisma suposta = Suposta(1000, 1000, 2000, 2500, 3050, 3130);
            Assert.Contains(suposta, PredioFicticio.Com(
                PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 1600, 8000, 3000, 3150),
                PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, 1600, 0, 10000, 8000, 3100, 3250), suposta).LajesDoTeto);
        }

        /// <summary>O painel do meio do teto não chegou à leitura, e o forro continua embaixo dele, com 8 m de um lado a outro.
        /// </summary>
        [Theory]
        [InlineData(1000, 0)] // até 500 mm de cada lado, pode ser só a folga entre o forro e a borda da laje
        [InlineData(1200, 1.6)]
        [InlineData(3000, 16)]
        public void ForroLongeDasLajesEmM2(double vaoMm, double esperadoM2)
        {
            PavimentoLido p = SemOMeioDoTeto(vaoMm);
            Assert.Equal(esperadoM2, p.ForroSemLaje().AreaM2, 6);
            // um segundo forro no mesmo lugar não conta outra vez; fora da envoltória das lajes, nenhum conta
            Prisma F2(double x0, double x1) => PredioFicticio.Bloco("F2", CategoriaDoPrisma.Forro, x0, 0, x1, 8000, 2700, 2750);
            foreach (Prisma outro in new[] { F2(0, 10000), F2(12000, 14000) })
                Assert.Equal(esperadoM2, new PavimentoLido(0, 3150, p.Elementos.Append(outro).ToList()).ForroSemLaje().AreaM2, 6);
            // a viga lida no vão também é estrutura
            Prisma viga = PredioFicticio.Bloco("V9", CategoriaDoPrisma.Viga, 6500 - vaoMm / 2, 0, 6500 + vaoMm / 2, 8000, 2800, 3150);
            Assert.Equal(0, new PavimentoLido(0, 3150, p.Elementos.Append(viga).ToList()).ForroSemLaje().AreaM2);
        }

        /// <summary>O nome é o do elemento, e não o da parte. O forro todo sob laje não entra, nem o segundo no mesmo lugar.</summary>
        [Fact]
        public void ForroSemLajeDizQuaisSao()
        {
            Prisma Forro(string referencia, double x0, double x1) =>
                PredioFicticio.Bloco(referencia, CategoriaDoPrisma.Forro, x0, 0, x1, 8000, 2500, 2550);
            // o painel que falta vai de 5000 a 8000
            var (areaM2, forros) = new PavimentoLido(0, 3150, SemOMeioDoTeto(3000).Elementos
                .Where(e => e.Categoria == CategoriaDoPrisma.Laje).Concat(new[]
                {
                    Forro("Forro 1 (ARQ)", 0, 5000), Forro("Forro 2 (ARQ)", 5000, 6000), Forro("Forro 2, parte 2 (ARQ)", 6000, 7000),
                    Forro("Forro 3 (ARQ)", 7000, 10000), Forro("Forro 4 (ARQ)", 7000, 10000),
                }).ToList()).ForroSemLaje();
            Assert.Equal(16, areaM2, 6);
            Assert.Equal(new[] { "Forro 2 (ARQ)", "Forro 3 (ARQ)" }, forros);
        }

        [Fact]
        public void ForroSobAAberturaDaLajeTemLaje()
        {
            Assert.Equal(0, PredioFicticio.Com(PredioFicticio.LajeComFuro(1800)).ForroSemLaje().AreaM2);
        }

        [Fact]
        public void SemNenhumaLajeNaoHaForroAMais()
        {
            Assert.Equal(0, PredioFicticio.SemLajeDoTeto().ForroSemLaje().AreaM2);
        }

        private static PavimentoLido SemOMeioDoTeto(double vaoMm) => PredioFicticio.Com(
            PredioFicticio.Bloco("L1", CategoriaDoPrisma.Laje, 0, 0, 6500 - vaoMm / 2, 8000, 3000, 3150),
            PredioFicticio.Bloco("L2", CategoriaDoPrisma.Laje, 6500 + vaoMm / 2, 0, 10000, 8000, 3000, 3150));

        [Fact]
        public void SemLajeOPredioEhOPisoEOForro()
        {
            // O piso e o forro param em x = 4000.
            Ponto naParede = new Ponto(4300, 6000, 0), alem = new Ponto(4301, 6000, 0), noCantoVazio = new Ponto(8000, 6000, 0);
            PavimentoLido emL = PredioFicticio.EmLSemLaje();
            var soPiso = new PavimentoLido(0, 3150, emL.Da(CategoriaDoPrisma.Piso));
            var soForro = new PavimentoLido(0, 3150, emL.Da(CategoriaDoPrisma.Forro));
            foreach (PavimentoLido p in new[] { emL, soPiso, soForro })
            {
                Assert.True(p.SobOTeto(naParede));
                Assert.False(p.SobOTeto(alem));
                Assert.False(p.SobOTeto(noCantoVazio));
            }
            foreach (PavimentoLido p in new[] { emL, soPiso })
            {
                Assert.True(p.SobreOPiso(naParede));
                Assert.False(p.SobreOPiso(alem));
                Assert.False(p.SobreOPiso(noCantoVazio));
            }
            Assert.True(soForro.SobreOPiso(noCantoVazio)); // o forro não diz onde há piso
        }

        [Fact]
        public void SemLajePisoNemForroNenhumPontoFicaFora()
        {
            var longe = new Ponto(20000, 4000, 0);
            var p = new PavimentoLido(0, 3150, PredioFicticio.ComVigas((2800, 3150), (-500, 0)).Elementos
                .Where(e => e.Categoria == CategoriaDoPrisma.Viga).ToList());
            Assert.True(p.SobOTeto(longe));
            Assert.True(p.SobreOPiso(longe));
        }

        [Fact]
        public void OrdemDaEntradaNaoMudaAsListas()
        {
            Prisma Viga(double x, double y, double fundoMm, double topoMm) =>
                PredioFicticio.Bloco("B", CategoriaDoPrisma.Viga, x, y, x + 200, y + 1000, fundoMm, topoMm);
            Prisma[] emOrdem =
            {
                Viga(9000, 7000, 2700, 3150),
                Viga(8000, 6000, 2800, 3100),
                Viga(0, 5000, 2800, 3150),
                Viga(1000, 0, 2800, 3150),
                Viga(1000, 2000, 2800, 3150),
                PredioFicticio.Bloco("a", CategoriaDoPrisma.Pilar, 0, 0, 300, 300, 0, 3000), // ordinal: "B" antes de "a"
            };
            foreach (var entrada in new[] { emOrdem, emOrdem.Reverse().ToArray() })
            {
                var p = new PavimentoLido(0, 3150, entrada);
                Assert.Equal(emOrdem, p.Elementos);
                Assert.Equal(emOrdem.Take(5), p.VigasDoTeto);
                Assert.Equal(emOrdem, p.EstruturaNoTeto);
            }
        }

        [Fact]
        public void PrismaRecusadoDizQualElemento()
        {
            var regiao = new RegiaoEmPlanta(PredioFicticio.Retangulo(0, 0, 1000, 1000));
            Assert.Contains("F7", Assert.Throws<ArgumentException>(
                () => new Prisma("F7", CategoriaDoPrisma.Forro, regiao, 2500, 2500)).Message);
            Assert.Contains("F7", Assert.Throws<ArgumentNullException>(
                () => new Prisma("F7", CategoriaDoPrisma.Forro, null, 2500, 2550)).Message);
        }

        [Fact]
        public void RecusaEntradaInvalida()
        {
            Ponto[] quadrado = PredioFicticio.Retangulo(0, 0, 1000, 1000), segmento = quadrado.Take(2).ToArray();
            var regiao = new RegiaoEmPlanta(quadrado);
            Assert.Throws<ArgumentException>(() => new RegiaoEmPlanta(segmento));
            Assert.Throws<ArgumentException>(() => new RegiaoEmPlanta(quadrado, new[] { segmento }));
            Assert.Throws<ArgumentException>(() => new Prisma("P1", CategoriaDoPrisma.Pilar, regiao, 3000, 2999));
            Assert.Throws<ArgumentException>(() => new Prisma("P1", CategoriaDoPrisma.Pilar, regiao, 3000, 3000));
            Assert.Throws<ArgumentException>(() => new Prisma("P1", CategoriaDoPrisma.Pilar, regiao, double.NaN, 3000));
            Assert.Throws<ArgumentException>(() => new Prisma("P1", CategoriaDoPrisma.Pilar, regiao, 0, double.PositiveInfinity));
            Assert.Throws<ArgumentException>(() => new PavimentoLido(3150, 3150, new Prisma[0]));
            Assert.Throws<ArgumentException>(() => new PavimentoLido(double.NegativeInfinity, 3150, new Prisma[0]));
            Assert.Throws<ArgumentException>(() => new PavimentoLido(0, double.NaN, new Prisma[0]));
            Assert.Throws<ArgumentException>(() => PredioFicticio.Padrao().Da(CategoriaDoPrisma.Laje));
            Assert.Throws<ArgumentException>(() => PredioFicticio.Padrao().Da(CategoriaDoPrisma.LajeSuposta));
            Assert.Throws<ArgumentException>(() => PredioFicticio.Padrao().Da(CategoriaDoPrisma.Pilar, CategoriaDoPrisma.Viga));
        }
    }
}
