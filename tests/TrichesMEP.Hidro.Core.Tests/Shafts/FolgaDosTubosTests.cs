using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Os tubos do shaft, em fila e centrados, contra a estrutura na descida: a viga do piso, a do próprio pavimento e a do
    /// de baixo. Os 30 mm de folga valem em todo tamanho, também no digitado menor que o sugerido.</summary>
    public sealed class FolgaDosTubosTests
    {
        private const double FolgaMm = 30, TuboMm = 110;
        private const double ToleranciaDeContatoMm = 1;
        private const string ParedeEmbaixo = "Parede no pavimento de baixo: W1. Combine com a arquitetura.";
        private static readonly Ponto Centro = new Ponto(2000, 2000, 0), AoLongoDeX = new Ponto(1, 0, 0);
        /// <summary>O tubo de 110 mm fica a 10 mm da borda na largura e a 50 mm na profundidade.</summary>
        private static readonly DimensoesDoShaft JustoNaLargura = new DimensoesDoShaft(130, 210);
        /// <summary>O contrário: a 10 mm da borda na profundidade.</summary>
        private static readonly DimensoesDoShaft JustoNaProfundidade = new DimensoesDoShaft(210, 130);

        /// <summary>O que impede a descida, cada um no pavimento e na altura em que ele aparece.</summary>
        private static readonly (CategoriaDoPrisma Categoria, bool Abaixo, MotivoDeDescarte Motivo)[] Obstaculos =
        {
            (CategoriaDoPrisma.Viga, false, MotivoDeDescarte.VigaDoPiso),
            (CategoriaDoPrisma.Pilar, true, MotivoDeDescarte.EstruturaAbaixo),
            (CategoriaDoPrisma.ParedeEstrutural, true, MotivoDeDescarte.EstruturaAbaixo),
            (CategoriaDoPrisma.NaoClassificado, true, MotivoDeDescarte.EstruturaAbaixo),
        };

        private static PrumadaDeEntrada[] Prumadas(params double[] externosMm) => externosMm.Select((externoMm, i) =>
            new PrumadaDeEntrada("TQ-" + (i + 1), RedeDaPrumada.Esgoto, new Ponto(8000, 6000 - 500 * i, 0), 100, externoMm, null)).ToArray();

        private static GeradorDeCandidatos Gerador(PrumadaDeEntrada[] prumadas, PavimentoLido analisado, params Prisma[] abaixo) =>
            new GeradorDeCandidatos(analisado, abaixo.Length == 0 ? null : new PavimentoLido(-3150, 0, abaixo), comDestino: false,
                new RegiaoEmPlanta[0], new ShaftExistente[0], prumadas);

        /// <summary>O prédio padrão com um obstáculo só, no lugar dele.</summary>
        private static GeradorDeCandidatos ComObstaculo(PrumadaDeEntrada[] prumadas, CategoriaDoPrisma categoria, bool abaixo,
            RegiaoEmPlanta regiao)
        {
            bool viga = categoria == CategoriaDoPrisma.Viga;
            var obstaculo = new Prisma("X9", categoria, regiao, abaixo ? -3150 : viga ? -600 : 0, abaixo ? -150 : viga ? 0 : 3000);
            return abaixo ? Gerador(prumadas, PredioFicticio.Padrao(), obstaculo) : Gerador(prumadas, PredioFicticio.Com(obstaculo));
        }

        private static LocalDeShaft Local(double larguraMm, double profundidadeMm, Ponto? direcao = null) => new LocalDeShaft(Centro,
            direcao ?? AoLongoDeX, new DimensoesDoShaft(larguraMm, profundidadeMm), null, -1, doUsuario: true);

        private static Prisma Parede() => PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 500, 2000, 4500, 2150, 0, 3000);

        [Theory]
        // medida do shaft na direção do obstáculo e distância da borda a ele; negativa, ele avança sob o shaft
        [InlineData(130, 0, false)] // tubo a 10 mm da borda: encostado, o obstáculo fica a 10 mm do tubo
        [InlineData(130, 18, false)]
        [InlineData(130, 20, true)]
        [InlineData(150, 8, false)] // tubo a 20 mm
        [InlineData(150, 10, true)]
        [InlineData(170, 0, true)] // tubo a 30 mm: o obstáculo encosta
        [InlineData(170, -2, false)]
        [InlineData(210, -20, true)] // tubo a 50 mm, o tamanho sugerido
        [InlineData(210, -22, false)]
        [InlineData(300, -65, true)]
        [InlineData(300, -67, false)]
        public void ObstaculoFicaA30mmDoTuboEmTodoTamanho(double medidaMm, double daBordaMm, bool aprova)
        {
            double inicioMm = Centro.X + medidaMm / 2 + daBordaMm;
            foreach (var (categoria, abaixo, motivo) in Obstaculos)
                foreach (bool naLargura in new[] { true, false })
                {
                    var regiao = new RegiaoEmPlanta(naLargura ? PredioFicticio.Retangulo(inicioMm, 0, inicioMm + 300, 8000)
                        : PredioFicticio.Retangulo(0, inicioMm, 10000, inicioMm + 300));
                    LocalDeShaft local = naLargura ? Local(medidaMm, 400) : Local(400, medidaMm);
                    Assert.Equal(aprova ? MotivoDeDescarte.Nenhum : motivo,
                        ComObstaculo(Prumadas(TuboMm), categoria, abaixo, regiao).Verificar(local).Motivo);
                }
        }

        [Theory]
        // o próprio pavimento: a estrutura fica fora do shaft e a 30 mm do tubo; a parede leve só fica fora do shaft
        [InlineData(130, 0, MotivoDeDescarte.SemFolga, MotivoDeDescarte.Nenhum)] // encostada, com o tubo a 10 mm
        [InlineData(130, 18, MotivoDeDescarte.SemFolga, MotivoDeDescarte.Nenhum)]
        [InlineData(130, 20, MotivoDeDescarte.Nenhum, MotivoDeDescarte.Nenhum)]
        [InlineData(130, -2, MotivoDeDescarte.Obstruido, MotivoDeDescarte.Obstruido)] // dentro do shaft, é outro motivo
        [InlineData(170, 0, MotivoDeDescarte.Nenhum, MotivoDeDescarte.Nenhum)]
        [InlineData(170, -2, MotivoDeDescarte.Obstruido, MotivoDeDescarte.Obstruido)]
        [InlineData(210, 0, MotivoDeDescarte.Nenhum, MotivoDeDescarte.Nenhum)]
        [InlineData(210, -2, MotivoDeDescarte.Obstruido, MotivoDeDescarte.Obstruido)]
        public void EstruturaDoPavimentoGuardaAFolgaDoTubo(double medidaMm, double daBordaMm, MotivoDeDescarte daEstrutura,
            MotivoDeDescarte daParedeLeve)
        {
            double inicioMm = Centro.Y + medidaMm / 2 + daBordaMm;
            foreach (CategoriaDoPrisma categoria in new[] { CategoriaDoPrisma.Pilar, CategoriaDoPrisma.ParedeEstrutural,
                CategoriaDoPrisma.NaoClassificado, CategoriaDoPrisma.ParedeLeve })
            {
                VerificacaoDoLocal verificacao = Gerador(Prumadas(TuboMm), PredioFicticio.Com(
                    PredioFicticio.Bloco("X9", categoria, 0, inicioMm, 10000, inicioMm + 300, 0, 3000))).Verificar(Local(400, medidaMm));
                MotivoDeDescarte esperado = categoria == CategoriaDoPrisma.ParedeLeve ? daParedeLeve : daEstrutura;
                Assert.Equal((categoria, esperado), (categoria, verificacao.Motivo));
                Assert.Equal(esperado == MotivoDeDescarte.Nenhum ? null : "X9", verificacao.Referencia);
            }
        }

        /// <summary>De uma a cinco prumadas, tamanhos do justo ao folgado, shaft e obstáculo em qualquer giro. A distância é medida
        /// aqui, de cada tubo ao obstáculo, e não pela conta do gerador.</summary>
        [Fact]
        public void NenhumLocalAprovadoDeixaTuboAMenosDe30mm()
        {
            var sorteio = new Random(20261224);
            double Entre(double de, double ate) => de + (ate - de) * sorteio.NextDouble();
            Ponto Direcao() { double angulo = Entre(0, Math.PI); return new Ponto(Math.Cos(angulo), Math.Sin(angulo), 0); }
            int aprovados = 0;
            for (int caso = 0; caso < 1500; caso++)
            {
                PrumadaDeEntrada[] prumadas =
                    Prumadas(Enumerable.Range(0, sorteio.Next(1, 6)).Select(_ => (double)sorteio.Next(75, 201)).ToArray());
                double somaMm = prumadas.Sum(p => p.DiametroExternoDoDesvioMm), maiorMm = prumadas.Max(p => p.DiametroExternoDoDesvioMm);
                LocalDeShaft local = Local(somaMm + Entre(0, 60) * (prumadas.Length + 1), maiorMm + Entre(0, 120), Direcao());
                var obstaculo = new LocalDeShaft(new Ponto(Centro.X + Entre(-700, 700), Centro.Y + Entre(-700, 700), 0), Direcao(),
                    new DimensoesDoShaft(Entre(100, 600), Entre(100, 600)), null, -1, doUsuario: true);
                var regiao = new RegiaoEmPlanta(obstaculo.Retangulo);
                var (categoria, abaixo, _) = Obstaculos[caso % Obstaculos.Length];
                // o pilar, a parede estrutural e o não classificado entram também no próprio pavimento
                abaixo = abaixo && caso % 8 < 4;
                if (ComObstaculo(prumadas, categoria, abaixo, regiao).Verificar(local).Motivo != MotivoDeDescarte.Nenhum) continue;
                aprovados++;
                double folgaMm = Tubos(local, prumadas).Min(t => regiao.DistanciaMm(t.Centro) - t.RaioMm);
                // Além do recuo de contato, duas bordas a até 0,1 mm contam como encostadas.
                Assert.True(folgaMm > FolgaMm - ToleranciaDeContatoMm - 0.2, $"Caso {caso}: tubo a {folgaMm:0.0} mm de {categoria}, " +
                    $"no shaft de {local.Dimensoes.LarguraMm:0} × {local.Dimensoes.ProfundidadeMm:0} mm");
            }
            Assert.True(aprovados > 500, $"{aprovados} aprovados");
        }

        /// <summary>Os tubos em fila ao longo da largura, com a mesma sobra entre eles e nas pontas, centrados na profundidade.</summary>
        private static IEnumerable<(Ponto Centro, double RaioMm)> Tubos(LocalDeShaft local, PrumadaDeEntrada[] prumadas)
        {
            double sobraMm = (local.Dimensoes.LarguraMm - prumadas.Sum(p => p.DiametroExternoDoDesvioMm)) / (prumadas.Length + 1);
            double aoLongoMm = -local.Dimensoes.LarguraMm / 2;
            foreach (PrumadaDeEntrada prumada in prumadas)
            {
                double raioMm = prumada.DiametroExternoDoDesvioMm / 2;
                aoLongoMm += sobraMm + raioMm;
                yield return (new Ponto(local.Centro.X + local.Direcao.X * aoLongoMm, local.Centro.Y + local.Direcao.Y * aoLongoMm, 0),
                    raioMm);
                aoLongoMm += raioMm;
            }
        }

        [Fact]
        public void SoOTamanhoComFolgaEncostaNoPilar()
        {
            GeradorDeCandidatos gerador = Gerador(Prumadas(TuboMm), PredioFicticio.Padrao());
            MotivoDeDescarte[] Motivos(DimensoesDoShaft dimensoes) => gerador.Gerar(dimensoes).Where(l => l.Apoio == "P1")
                .Select(l => gerador.Verificar(l).Motivo).Distinct().ToArray();

            Assert.Equal(new[] { MotivoDeDescarte.SemFolga }, Motivos(JustoNaProfundidade));
            Assert.Equal(new[] { MotivoDeDescarte.Nenhum }, Motivos(new DimensoesDoShaft(170, 170)));
            // na largura, a borda perto do tubo é a das pontas, e não a que encosta
            Assert.Equal(new[] { MotivoDeDescarte.Nenhum }, Motivos(JustoNaLargura));
        }

        [Fact]
        public void PilarQueContinuaEmbaixoReprovaPeloDeBaixo()
        {
            Prisma embaixo = PredioFicticio.Bloco("P1 de baixo", CategoriaDoPrisma.Pilar, 4850, 3850, 5150, 4150, -3150, -150);
            GeradorDeCandidatos gerador = Gerador(Prumadas(TuboMm), PredioFicticio.Padrao(), embaixo);
            VerificacaoDoLocal verificacao = gerador.Verificar(gerador.DoUsuario(new Ponto(5000, 3780, 0), JustoNaProfundidade));
            Assert.Equal((MotivoDeDescarte.EstruturaAbaixo, "P1 de baixo"), (verificacao.Motivo, verificacao.Referencia));
        }

        /// <summary>De onde até onde ficam os locais aprovados na face norte da parede leve, ao longo dela.</summary>
        private static double[][] Aprovados(DimensoesDoShaft dimensoes, Prisma obstaculo)
        {
            GeradorDeCandidatos gerador = Gerador(Prumadas(TuboMm), PredioFicticio.Com(Parede(), obstaculo));
            return gerador.Gerar(dimensoes).Where(l => l.Apoio == "W1" && l.Centro.Y > 2150 &&
                gerador.Verificar(l).Motivo == MotivoDeDescarte.Nenhum).OrderBy(l => l.Centro.X)
                .Select(l => new[] { Math.Round(l.Retangulo.Min(p => p.X), 3), Math.Round(l.Retangulo.Max(p => p.X), 3) }).ToArray();
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Viga)]
        [InlineData(CategoriaDoPrisma.Pilar)]
        public void ShaftJustoFicaRenteAFolga(CategoriaDoPrisma categoria)
        {
            // com o tubo a 10 mm da borda, o lugar mais perto do obstáculo é a 20 mm dele, dos dois lados
            bool viga = categoria == CategoriaDoPrisma.Viga;
            double[][] aprovados = Aprovados(JustoNaLargura,
                PredioFicticio.Bloco("X9", categoria, 2000, 2150, 2200, 5000, viga ? -600 : 0, viga ? 0 : 3000));
            Assert.Contains(new double[] { 1850, 1980 }, aprovados);
            Assert.Contains(new double[] { 2220, 2350 }, aprovados);
            Assert.DoesNotContain(aprovados, a => a[1] > 1980.5 && a[0] < 2219.5);
        }

        [Theory]
        [InlineData(CategoriaDoPrisma.Viga)]
        [InlineData(CategoriaDoPrisma.Pilar)]
        public void ShaftJustoNaProfundidadeFicaRenteAoQueEstaNaFrente(CategoriaDoPrisma categoria)
        {
            // 370 × 130: o tubo fica a 10 mm da frente e a 130 das pontas. O obstáculo, a 10 mm da frente, pode avançar 100 mm na
            // largura
            bool viga = categoria == CategoriaDoPrisma.Viga;
            double[][] aprovados = Aprovados(new DimensoesDoShaft(370, 130),
                PredioFicticio.Bloco("X9", categoria, 2000, 2290, 3000, 2600, viga ? -600 : 0, viga ? 0 : 3000));
            Assert.Contains(new double[] { 1730, 2100 }, aprovados);
            Assert.Contains(new double[] { 2900, 3270 }, aprovados);
        }

        [Theory]
        [InlineData(210, new double[] { 500, 540, 790, 1040, 1290, 1540, 1790, 2200, 2540, 2790, 3040, 3290, 3540, 3790, 4040, 4290 })]
        [InlineData(300, new double[] { 500, 700, 950, 1200, 1450, 1700, 1950, 2200, 2450, 2700, 2950, 3200, 3450, 3700, 3950, 4200 })]
        public void ComFolgaOPilarNaFaceNaoGeraLugarAMais(double ladoMm, double[] bordasOeste)
        {
            // pilar de 2000 a 2200 na face: fora do shaft justo, nenhum lugar a 20 mm para dentro dele
            GeradorDeCandidatos gerador = Gerador(Prumadas(TuboMm), PredioFicticio.Com(Parede(),
                PredioFicticio.Bloco("X9", CategoriaDoPrisma.Pilar, 2000, 2150, 2200, 2450, 0, 3000)));
            Assert.Equal(bordasOeste, gerador.Gerar(new DimensoesDoShaft(ladoMm, ladoMm))
                .Where(l => l.Apoio == "W1" && l.Centro.Y > 2150).Select(l => Math.Round(l.Retangulo.Min(p => p.X), 3))
                .OrderBy(x => x).ToArray());
        }

        [Fact]
        public void VigaLogoDepoisDaPontaDaFaceAfastaOShaftJusto()
        {
            // a viga começa 5 mm depois da ponta da parede, em 4500: o último lugar termina a 20 mm dela
            double[][] aprovados = Aprovados(JustoNaLargura,
                PredioFicticio.Bloco("V9", CategoriaDoPrisma.Viga, 4505, 0, 4700, 8000, -600, 0));
            Assert.Equal(new double[] { 4355, 4485 }, aprovados.Last());
        }

        [Theory]
        [InlineData(0, false)] // a mesma parede em que o shaft encosta
        [InlineData(5, true)] // 5 mm mais grossa: entra no shaft
        public void ParedeLeveDeBaixoSoAvisaQuandoEntraNoShaftJusto(double passaDaFaceMm, bool avisa)
        {
            Prisma embaixo = PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 500, 2000, 4500, 2150 + passaDaFaceMm, -3150, -150);
            GeradorDeCandidatos gerador = Gerador(Prumadas(TuboMm), PredioFicticio.Com(Parede()), embaixo);
            LocalDeShaft local = gerador.DoUsuario(new Ponto(2000, 2200, 0), JustoNaProfundidade);
            Assert.Equal("W1", local.Apoio);
            VerificacaoDoLocal verificacao = gerador.Verificar(local);
            Assert.Equal(MotivoDeDescarte.Nenhum, verificacao.Motivo);
            Assert.Equal(avisa ? new[] { ParedeEmbaixo } : new string[0], verificacao.Avisos);
        }

        [Theory]
        [InlineData(115, false)]
        [InlineData(117, true)]
        public void ParedeLeveDeBaixoEmLSoAvisaNoCaminhoDoTubo(double avancoMm, bool avisa)
        {
            // shaft de 400 × 130, de 1800 a 2200: o tubo fica a 145 mm da borda na largura, e o braço do L avança até 115 sob o
            // shaft. O resto da parede fica a menos de 30 mm do tubo, mas só encosta no shaft.
            var emL = new RegiaoEmPlanta(new[] { new Ponto(500, 2000, 0), new Ponto(4500, 2000, 0), new Ponto(4500, 4000, 0),
                new Ponto(2200 - avancoMm, 4000, 0), new Ponto(2200 - avancoMm, 2150, 0), new Ponto(500, 2150, 0) });
            GeradorDeCandidatos gerador = Gerador(Prumadas(TuboMm), PredioFicticio.Com(Parede()),
                new Prisma("W1", CategoriaDoPrisma.ParedeLeve, emL, -3150, -150));
            LocalDeShaft local = gerador.DoUsuario(new Ponto(2000, 2200, 0), new DimensoesDoShaft(400, 130));
            Assert.Equal((2000.0, 2215.0), (local.Centro.X, local.Centro.Y));
            Assert.Equal(avisa ? new[] { ParedeEmbaixo } : new string[0], gerador.Verificar(local).Avisos);
        }
    }
}
