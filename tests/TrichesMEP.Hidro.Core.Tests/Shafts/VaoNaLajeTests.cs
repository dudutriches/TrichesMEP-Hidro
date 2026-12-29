using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O shaft de 750 × 120 mm vai de X = 1000 a 1750 e de Y = 2430 a 2550. A passagem na laje, de 850 × 320 mm, vai de X = 950 a
    /// 1800 e de Y = 2380 a 2700.</summary>
    public sealed class VaoNaLajeTests
    {
        private const double Oeste = 950, Leste = 1800, Sul = 2380, Norte = 2700;

        private static Prisma Painel(int id, double x0, double y0, double x1, double y1) =>
            Elemento(CategoriaDoPrisma.Laje, id, x0, y0, x1, y1, -150, 0);

        private static Prisma Viga(int id, double x0, double y0, double x1, double y1) =>
            Elemento(CategoriaDoPrisma.Viga, id, x0, y0, x1, y1, -500, 0);

        private static Prisma[] EmQuatroPaineis(double x0 = Oeste, double y0 = Sul, double x1 = Leste, double y1 = Norte) => new[]
        {
            Painel(1, -3000, -3000, x0, 8000), Painel(2, x1, -3000, 10000, 8000), Painel(3, x0, -3000, x1, y0), Painel(4, x0, y1, x1, 8000),
        };

        private static Dictionary<string, Prisma[]> Cenas => new Dictionary<string, Prisma[]>
        {
            ["maciça"] = new[] { Laje() },
            ["furo na peça"] = new[] { Laje(PredioFicticio.Retangulo(Oeste, Sul, Leste, Norte)) },
            ["quatro painéis"] = EmQuatroPaineis(),
            ["painéis e vigas"] = new[]
            {
                Painel(1, 0, 0, Oeste, 8000), Painel(2, Leste, 0, 10000, 8000), Painel(3, Oeste, 0, Leste, 2230),
                Viga(71, Oeste, 2230, Leste, Sul), Viga(72, Oeste, Norte, Leste, 2850), Painel(4, Oeste, 2850, Leste, 8000),
            },
            // A emenda de até 50 mm entre dois painéis não abre a passagem.
            ["painéis com emenda"] = EmQuatroPaineis().Skip(1).Append(Painel(5, 0, 0, Oeste, 2500)).Append(Painel(6, 0, 2545, Oeste, 8000)).ToArray(),
            ["só vigas em volta"] = new[]
            {
                Painel(1, 0, 0, 10000, 1000), Viga(71, 800, 2230, 1950, Sul), Viga(72, 800, Norte, 1950, 2850), Viga(73, 800, Sul, Oeste, Norte),
                Viga(74, Leste, Sul, 1950, Norte),
            },
            ["shaft maior que a passagem"] = EmQuatroPaineis(x0: 1200),
            // O retângulo em volta do L tem 0,85 m². O vão tem 0,29 m².
            ["passagem em L"] = EmQuatroPaineis(Oeste, 1600, Leste, 2600).Append(Painel(5, Oeste, 1600, 1650, 2400)).ToArray(),
            ["borda"] = new[] { Painel(1, 0, 0, 10000, 2480) },
            ["aberta de um lado"] = EmQuatroPaineis().Take(3).ToArray(),
            ["aberta por um rasgo de 150 mm"] = EmQuatroPaineis().Skip(1).Append(Painel(5, 0, 0, Oeste, 2450))
                .Append(Painel(6, 0, 2600, Oeste, 8000)).ToArray(),
            ["pátio"] = EmQuatroPaineis(-1000, 1000, 1900, 4000),
            ["elevador"] = EmQuatroPaineis(900, 1000, 2500, 2700),
            ["fresta comprida"] = EmQuatroPaineis(-1000, 2420, 1900, 2560),
            ["pátio na peça"] = new[] { Laje(PredioFicticio.Retangulo(100, 1000, 1900, 4000)) },
        };

        [Theory]
        [InlineData("maciça", false, LajeNoShaft.Cheia)]
        [InlineData("furo na peça", false, LajeNoShaft.Abertura)]
        [InlineData("quatro painéis", false, LajeNoShaft.Abertura)]
        [InlineData("painéis e vigas", false, LajeNoShaft.Abertura)]
        [InlineData("painéis com emenda", false, LajeNoShaft.Abertura)]
        [InlineData("só vigas em volta", false, LajeNoShaft.Abertura)]
        [InlineData("shaft maior que a passagem", false, LajeNoShaft.Abertura)]
        [InlineData("passagem em L", false, LajeNoShaft.Abertura)]
        [InlineData("borda", true, LajeNoShaft.Cheia)] // metade do tubo ainda pega a laje
        [InlineData("aberta de um lado", true, LajeNoShaft.ForaDaLaje)]
        [InlineData("aberta por um rasgo de 150 mm", true, LajeNoShaft.ForaDaLaje)]
        [InlineData("pátio", true, LajeNoShaft.ForaDaLaje)]
        [InlineData("elevador", true, LajeNoShaft.ForaDaLaje)]
        [InlineData("fresta comprida", true, LajeNoShaft.ForaDaLaje)]
        [InlineData("pátio na peça", false, LajeNoShaft.VazioGrande)]
        public void OVaoCercadoEAberturaEOLadoAbertoFicaForaDaLaje(string cena, bool foraDaLaje, LajeNoShaft doTubo)
        {
            foreach (double graus in new[] { 0, 30, 90, -17.3 })
            {
                Ponto Mover(Ponto p) => Girado(p, graus, new Ponto(1375, 2490, 0));
                var predio = Padrao().So(Tipo3, Banheiro().Append(Laje()).ToArray());
                foreach (string pavimento in new[] { Tipo2, Primeiro, Terreo })
                    predio = predio.So(pavimento, Banheiro().Concat(Cenas[cena]).ToArray());
                var shaft = new LocalDeShaft(new Ponto(1375, 2490, 0), Girado(new Ponto(1, 0, 0), graus, default),
                    new DimensoesDoShaft(750, 120), null, -1, doUsuario: false);
                var tubo = new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, Mover(new Ponto(1300, 2490, 0)));
                var descida = DescidaReta.Conferir(shaft, new[] { tubo }, predio.Embaralhado((int)graus).Movido(Mover).Caminho());

                Assert.True(descida.ChegaAoFim);
                Assert.Equal(foraDaLaje ? 3 : 0, descida.Avisos.Count(a => a.Motivo == MotivoDaDescida.ForaDaLaje));
                Assert.Equal(new[] { (Tipo3, LajeNoShaft.Cheia), (Tipo2, doTubo), (Primeiro, doTubo), (Terreo, doTubo) }, Lajes(shaft, descida));
            }
        }

        private static IReadOnlyList<(string, LajeNoShaft)> Lajes(LocalDeShaft shaft, DescidaReta descida) => new LocalAnalisado(shaft,
            new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]), new Rota[0], null, new string[0], 0, descida)
            .LajesDaDescida();

        private static IReadOnlyList<(string, LajeNoShaft)> Lajes(PredioEmTorre predio, params (RedeDaPrumada Rede, double X)[] tubos) =>
            Lajes(predio, tubos.Select(t => new TuboDaDescida(t.Rede, 100, 101.6, new Ponto(t.X, 2490, 0))).ToArray());

        private static IReadOnlyList<(string, LajeNoShaft)> Lajes(PredioEmTorre predio, params TuboDaDescida[] tubos)
        {
            var shaft = new LocalDeShaft(new Ponto(1375, 2490, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(750, 120), null, -1, false);
            return Lajes(shaft, DescidaReta.Conferir(shaft, tubos, predio.Caminho()));
        }

        [Fact]
        public void SemLajeLidaNaoHaBorda() => Assert.Equal((Terreo, LajeNoShaft.NaoLida),
            Lajes(Padrao().So(Terreo, Banheiro()), (RedeDaPrumada.Esgoto, 1300)).Last());

        [Theory]
        [InlineData(1100, LajeNoShaft.Cheia)] // a bolsa toda na laje
        [InlineData(1259, LajeNoShaft.Cheia)] // a bolsa, de 60 mm de raio, ainda raspa na borda
        [InlineData(1261, LajeNoShaft.Abertura)]
        public void QuemDizSeAPassagemEstaProntaEOTubo(double x, LajeNoShaft esperada)
        {
            // O shaft começa em X = 1000 e a passagem em X = 1200: ele fica sobre as duas coisas em qualquer caso.
            foreach (var laje in new[] { new[] { Laje(PredioFicticio.Retangulo(1200, Sul, Leste, Norte)) }, EmQuatroPaineis(x0: 1200) })
            {
                var predio = Padrao().So(Terreo, Banheiro().Concat(laje).ToArray());
                Assert.Equal((Terreo, esperada), Lajes(predio, (RedeDaPrumada.Esgoto, x)).Last());
                // Com dois tubos, basta um pedir furo.
                Assert.Equal((Terreo, esperada), Lajes(predio, (RedeDaPrumada.Esgoto, 1500), (RedeDaPrumada.Pluvial, x)).Last());
                // Sem aparelho embaixo, a ventilação não chega ao Térreo.
                Assert.Equal((Terreo, LajeNoShaft.Abertura), Lajes(predio, (RedeDaPrumada.Esgoto, 1500), (RedeDaPrumada.Ventilacao, x)).Last());
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(45)]
        [InlineData(-17.3)]
        public void OLadoMaiorEMedidoNaDirecaoDoVao(double graus)
        {
            // O vão fica girado em relação ao resto da laje.
            LajeNoShaft Vao(double ladoMm, double outroMm, double dnMm = 100)
            {
                var centro = new Ponto(1375, 2490, 0);
                var furo = PredioFicticio.Retangulo(centro.X - ladoMm / 2, centro.Y - outroMm / 2, centro.X + ladoMm / 2, centro.Y + outroMm / 2);
                var laje = Laje(furo.Select(p => Girado(p, graus, centro)).ToArray());
                return Lajes(Padrao().So(Terreo, Banheiro().Append(laje).ToArray()),
                    new TuboDaDescida(RedeDaPrumada.Esgoto, dnMm, dnMm, centro)).Last().Item2;
            }
            Assert.Equal(LajeNoShaft.VazioGrande, Vao(2600, 200)); // tem a área de um shaft, e não o lado
            Assert.Equal(LajeNoShaft.VazioGrande, Vao(2600, 105, dnMm: 50)); // na malha, girado, só as diagonais o ligam
            Assert.Equal(LajeNoShaft.VazioGrande, Vao(1000, 650)); // por dentro da emenda, a malha vê menos de 0,60 m²
            Assert.Equal(LajeNoShaft.Abertura, Vao(1800, 300));
            Assert.Equal(LajeNoShaft.Abertura, Vao(140, 70, dnMm: 50)); // menor que um shaft, e cercado pela laje
        }

        [Theory]
        [InlineData("furo na peça", true)]
        [InlineData("quatro painéis", true)]
        [InlineData("painéis e vigas", true)]
        [InlineData("pátio", false)]
        [InlineData("aberta de um lado", false)]
        public void APassagemDoTetoFicaDentroDoEdificio(string cena, bool dentro)
        {
            var teto = Cenas[cena].Select(p => new Prisma(p.Referencia, p.Categoria, p.Regiao, p.FundoMm + 3000, p.TopoMm + 3000)).ToList();
            Assert.Equal(dentro, new PavimentoLido(0, 3000, teto).SobOTeto(new Ponto(1375, 2540, 0)));
        }

        [Theory]
        [InlineData(0, 300, 240)]
        [InlineData(30, 300, 240)]
        [InlineData(0, 600, 420)]
        [InlineData(30, 600, 420)]
        public void ODesvioSaiDaPassagemEntrePaineisComoSaiDoFuro(double graus, double metadeMm, double alturaMm)
        {
            const CategoriaDoPrisma parede = CategoriaDoPrisma.ParedeLeve;
            Ponto Girar(Ponto p) => Girado(p, graus, default);
            // O chuveiro do Tipo 3 desce até o teto do Tipo 2, onde uma viga pede o desvio para a parede 22.
            ResultadoDaAnalise Planejar(params Prisma[] laje)
            {
                var torre = Padrao().So(Tipo3, laje.Append(Elemento(parede, 11, 0, 0, 5100, 150, 0, 2850))
                        .Append(Elemento(parede, 14, 1650, 150, 1800, 2550, 0, 2850)).ToArray())
                    .So(Tipo2, Laje(), Viga(90, 1700, 0, 5500, 700), Elemento(parede, 21, 1000, 0, 1650, 150, 0, 2850),
                        Elemento(parede, 22, 3000, 1500, 3380, 1650, 0, 2850))
                    .ComAreaSemShaft(Tipo2, Regiao(2000, 1000, 10000, 1450));
                var pedido = new PedidoPorAparelho(torre.Movido(Girar).Caminho(Tipo2), new[] { (TipoDeAparelho.Chuveiro, Girar(new Ponto(2200, 520, 0))) },
                    450, 120, 1, 0, new ShaftExistente[0], new Ponto[0], new AlturasInformadas(2500, null, false, false), new string[0], new string[0]);
                return new SessaoDeTransicoes().Planejar(pedido, new[] { new ShaftExistente[0] }, null, 80, null, default);
            }
            Ponto shaft = Girado(Planejar(Laje()).Locais[0].Local.Centro, -graus, default);
            double x0 = shaft.X - metadeMm, y0 = shaft.Y - 60, x1 = shaft.X + metadeMm, y1 = shaft.Y + alturaMm;
            var resultados = new[] { new[] { Laje(PredioFicticio.Retangulo(x0, y0, x1, y1)) }, EmQuatroPaineis(x0, y0, x1, y1) }.Select(laje =>
            {
                var plano = Planejar(laje);
                var estudo = plano.Refinar(null, default);
                return (Antes: Assert.Single(plano.Plano.Escolhidas).Simulacao, Alteracoes: estudo.Alteracoes.Count,
                    Depois: Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas).Simulacao);
            }).ToList();
            Assert.All(resultados, r => Assert.False(r.Antes.ComConflito || r.Depois.ComConflito));
            Assert.Equal(resultados[0].Antes.Resumo, resultados[1].Antes.Resumo);
            Assert.Equal(1, resultados[0].Alteracoes);
            Assert.Equal(resultados[0].Alteracoes, resultados[1].Alteracoes);
            // No furo, a fila ainda se afasta das nervuras da peça: poucos centímetros.
            Assert.InRange(resultados[1].Depois.Eixos[0].PercursoMm - resultados[0].Depois.Eixos[0].PercursoMm, -30, 30);
        }

        [Fact]
        public void NoPavimentoAnalisadoAPassagemTambemServeDeLugar()
        {
            VerificacaoDoLocal Verificar(IEnumerable<Prisma> piso, IEnumerable<Prisma> teto)
            {
                Prisma NoTeto(Prisma p) => new Prisma(p.Referencia + " T", p.Categoria, p.Regiao, p.FundoMm + 3000, p.TopoMm + 3000);
                var pavimento = new PavimentoLido(0, 3000, piso.Concat(teto.Select(NoTeto)).ToList());
                var gerador = new GeradorDeCandidatos(pavimento, null, false, new RegiaoEmPlanta[0], new ShaftExistente[0],
                    new[] { new PrumadaDeEntrada("TQ-1", RedeDaPrumada.Esgoto, new Ponto(8000, 6000, 0), 100, 110, null) });
                return gerador.Verificar(new LocalDeShaft(new Ponto(1375, 2490, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(750, 120),
                    null, -1, doUsuario: true));
            }
            var aberta = Verificar(EmQuatroPaineis(), EmQuatroPaineis());
            Assert.Equal(MotivoDeDescarte.Nenhum, aberta.Motivo);
            Assert.Contains("Abertura existente na laje. Confira se ela está livre.", aberta.Avisos);
            Assert.Equal(MotivoDeDescarte.ForaDaLaje, Verificar(EmQuatroPaineis(-1000, 1000, 1900, 4000), new[] { Laje() }).Motivo);
            Assert.Equal(MotivoDeDescarte.ForaDaLaje, Verificar(new[] { Laje() }, EmQuatroPaineis(-1000, 1000, 1900, 4000)).Motivo);
        }
    }
}
