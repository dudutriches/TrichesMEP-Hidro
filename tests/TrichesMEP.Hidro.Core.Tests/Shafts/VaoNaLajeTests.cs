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
        [InlineData("maciça", LajeNoShaft.Cheia)]
        [InlineData("furo na peça", LajeNoShaft.Abertura)]
        [InlineData("quatro painéis", LajeNoShaft.Abertura)]
        [InlineData("painéis e vigas", LajeNoShaft.Abertura)]
        [InlineData("painéis com emenda", LajeNoShaft.Abertura)]
        [InlineData("só vigas em volta", LajeNoShaft.Abertura)]
        [InlineData("shaft maior que a passagem", LajeNoShaft.Abertura)]
        [InlineData("passagem em L", LajeNoShaft.Abertura)]
        [InlineData("borda", LajeNoShaft.ForaDaLaje)]
        [InlineData("aberta de um lado", LajeNoShaft.ForaDaLaje)]
        [InlineData("aberta por um rasgo de 150 mm", LajeNoShaft.ForaDaLaje)]
        [InlineData("pátio", LajeNoShaft.ForaDaLaje)]
        [InlineData("elevador", LajeNoShaft.ForaDaLaje)]
        [InlineData("fresta comprida", LajeNoShaft.ForaDaLaje)]
        [InlineData("pátio na peça", LajeNoShaft.VazioGrande)]
        public void OVaoCercadoEAberturaEOLadoAbertoFicaForaDaLaje(string cena, LajeNoShaft esperada)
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
                Assert.Equal(esperada == LajeNoShaft.ForaDaLaje ? 3 : 0, descida.Avisos.Count(a => a.Motivo == MotivoDaDescida.ForaDaLaje));
                var local = new LocalAnalisado(shaft, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]), new Rota[0],
                    null, new string[0], 0, descida);
                Assert.Equal(new[] { (Tipo3, LajeNoShaft.Cheia), (Tipo2, esperada), (Primeiro, esperada), (Terreo, esperada) },
                    local.LajesDaDescida());
            }
        }

        [Fact]
        public void SemLajeLidaNaoHaBorda()
        {
            var shaft = new LocalDeShaft(new Ponto(1375, 2490, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(750, 120), null, -1, false);
            var tubo = new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6, new Ponto(1300, 2490, 0));
            var descida = DescidaReta.Conferir(shaft, new[] { tubo }, Padrao().So(Terreo, Banheiro()).Caminho());
            var local = new LocalAnalisado(shaft, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]), new Rota[0],
                null, new string[0], 0, descida);
            Assert.Equal((Terreo, LajeNoShaft.NaoLida), local.LajesDaDescida().Last());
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
