using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.BanheiroDaTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class VaoFechadoTests
    {
        [Fact]
        public void VistasNulasSaoRecusadas()
        {
            LocalDeShaft lugar = new BanheiroDaTorre().Ambientes(Com(NoCanto(750, 120))).Vaos[0].Lugar;
            Assert.Throws<ArgumentNullException>("vistas", () => new VaoFechado(lugar, new int[0], null, cheio: false));
        }

        /// <summary>Uma fresta a 30° das paredes do banheiro, que a malha parte em várias regiões: duas paredes de 50 mm e, no fim, as
        /// duas que fecham as pontas.</summary>
        /// <param name="ondeMm">O meio dela, em x e em y.</param>
        /// <param name="cunhaGraus">Quanto uma das paredes gira em relação à outra. De cada região, o retângulo sai então com outra
        /// medida.</param>
        private static Prisma[] Fresta(double ondeMm, double comprimentoMm, double larguraMm, double cunhaGraus = 0)
        {
            double x = comprimentoMm / 2, y = larguraMm / 2;
            Prisma Torta(Prisma parede, double graus) => new BanheiroDaTorre(graus, ondeMm).Elemento(parede);
            return new[]
            {
                Torta(Parede(40, -x, -y - 50, x, -y), 30), Torta(Parede(41, -x, y, x, y + 50), 30 + cunhaGraus),
                Torta(Parede(42, -x - 50, -y - 50, -x, y + 50), 30), Torta(Parede(43, x, -y - 50, x + 50, y + 50), 30),
            };
        }

        /// <summary>Uma parede só, em volta de um furo com estas medidas.</summary>
        private static Prisma Moldura(int id, double x, double y, double furoXMm, double furoYMm, double espessuraMm)
        {
            Ponto[] Volta(double alemMm) => PredioFicticio.Retangulo(x - furoXMm / 2 - alemMm, y - furoYMm / 2 - alemMm,
                x + furoXMm / 2 + alemMm, y + furoYMm / 2 + alemMm);
            return new Prisma($"Parede {id} (ARQ)", CategoriaDoPrisma.ParedeLeve,
                new RegiaoEmPlanta(Volta(espessuraMm), new[] { Volta(0) }), NivelMm, NivelMm + 2850);
        }

        /// <summary>O vão do canto e uma fresta de 90 mm, ligados pela ponta. O meio das células dos dois cai na parede de 50 mm que
        /// os separa.</summary>
        private static Prisma[] EmL() => Com(Parede(20, 1050, 2380, 1750, 2430), Parede(21, 850, 2240, 900, 2550),
            Parede(22, 900, 2240, 1750, 2290));

        private static void AssertMedida(Prisma[] elementos, double larguraMm, double profundidadeMm) =>
            AssertVao(elementos, (planta, vao, donos) =>
            {
                Assert.Equal(larguraMm, vao.Lugar.Dimensoes.LarguraMm, 3);
                Assert.Equal(profundidadeMm, vao.Lugar.Dimensoes.ProfundidadeMm, 3);
                Assert.Equal(new[] { "banheiro" }, donos);
            });

        private static void AssertSemVao(Prisma[] elementos) =>
            Assert.All(Plantas, planta => Assert.Empty(planta.Ambientes(elementos).Vaos));

        [Fact]
        public void ParedeEmUComUmBracoLargoNaoTapaOProprioVao()
        {
            // A espessura no meio do lado de 2650 mm pega o braço direito inteiro.
            Ponto[] contorno =
            {
                new Ponto(200, 2310, 0), new Ponto(2850, 2310, 0), new Ponto(2850, 2550, 0), new Ponto(1360, 2550, 0),
                new Ponto(1360, 2360, 0), new Ponto(300, 2360, 0), new Ponto(300, 2550, 0), new Ponto(200, 2550, 0)
            };
            var parede = new Prisma("Parede 40 (ARQ)", CategoriaDoPrisma.ParedeLeve, new RegiaoEmPlanta(contorno), NivelMm, NivelMm + 2850);
            AssertMedida(Com(parede), 1060, 190);
        }

        [Fact]
        public void VaoFechadoTemAsMedidasDasFaces() => AssertVao(Com(NoCanto(750, 120)), (planta, vao, donos) =>
        {
            Assert.Equal(750, vao.Lugar.Dimensoes.LarguraMm, 3);
            Assert.Equal(120, vao.Lugar.Dimensoes.ProfundidadeMm, 3);
            Assert.Equal(1375, planta.DeVolta(vao.Lugar.Centro).X, 3);
            Assert.Equal(2490, planta.DeVolta(vao.Lugar.Centro).Y, 3);
            Assert.Equal(new[] { "banheiro" }, donos);
            Assert.Equal("Parede 12 (ARQ)", vao.Lugar.Apoio);
        });

        [Theory]
        [InlineData(160, 160, 16, 1, 0)] // a primeira referência é a da parede do norte
        [InlineData(160, 160, 11, 0, -1)] // e agora a da parede do leste
        [InlineData(160, 160.5, 16, 0, -1)] // o empate a 1 mm não põe o comprimento no lado menor
        [InlineData(750, 120, 11, 1, 0)]
        public void VaoQuadradoTemADirecaoDaPrimeiraReferencia(double xMm, double yMm, int doLeste, double direcaoX, double direcaoY) =>
            AssertVao(Com(NoCanto(xMm, yMm)).Where(e => e.Referencia != "Parede 15 (ARQ)")
                .Append(Parede(doLeste, 1750, 150, 1900, 2550)), (planta, vao, _) =>
            {
                AssertDirecao(direcaoX, direcaoY, planta, vao);
                Assert.Equal(Math.Max(xMm, yMm), vao.Lugar.Dimensoes.LarguraMm, 3);
            });

        [Theory]
        [InlineData(0)]
        [InlineData(1600)] // acima do plano de corte
        public void VaoComPortaNaoEVao(double fundoMm) =>
            AssertSemVao(Com(NoCanto(750, 120).Append(Porta(31, 1200, 2380, 1600, 2430, fundoMm)).ToArray()));

        [Theory]
        [InlineData(95, 120, 0)]
        [InlineData(100, 120, 1)]
        [InlineData(1000, 600, 1)]
        [InlineData(1000, 610, 0)]
        [InlineData(250, 1990, 1)]
        [InlineData(250, 2010, 0)]
        public void TamanhoForaDaFaixaNaoEVao(double xMm, double yMm, int vaos) =>
            Assert.All(Plantas, planta => Assert.Equal(vaos, planta.Ambientes(Com(NoCanto(xMm, yMm))).Vaos.Count));

        [Fact]
        public void PilarDentroDoVaoDeixaOEspacoAoLado()
        {
            // Encostado no meio da parede do norte e no canto. Neste, o meio das células cai dentro do pilar.
            AssertMedida(Com(NoCanto(700, 500).Append(Pilar(1, 1250, 2300, 1550, 2550)).ToArray()), 700, 250);
            AssertMedida(Com(NoCanto(950, 950).Append(Pilar(1, 1050, 1850, 1750, 2550)).ToArray()), 950, 250);
            // Em volta do pilar, as células somam 0,65 e 0,79 m²: a região de mais de 0,7 não é olhada.
            AssertMedida(Com(NoCanto(1400, 1400).Append(Pilar(1, 575, 1375, 1525, 2550)).ToArray()), 1400, 225);
            AssertSemVao(Com(NoCanto(1500, 1500).Append(Pilar(1, 500, 1300, 1500, 2550)).ToArray()));
        }

        [Fact]
        public void VaoEmLNaoMedeAParede()
        {
            AssertMedida(EmL(), 850, 120);
            AssertVao(EmL(), (planta, vao, _) =>
            {
                Assert.Equal(1325, planta.DeVolta(vao.Lugar.Centro).X, 3);
                Assert.Equal(2490, planta.DeVolta(vao.Lugar.Centro).Y, 3);
            });
        }

        [Fact]
        public void VaoNoFuroDeUmaParedeSo() => AssertMedida(Com(Moldura(40, 950, 1250, 500, 300, 100)), 500, 300);

        [Fact]
        public void CavidadeEmVoltaDeUmaSalaNaoEVao() => // o meio dela cai no meio da sala, longe de toda face
            AssertSemVao(Com(Moldura(40, 5000, 4000, 1200, 1200, 10), Moldura(41, 5000, 4000, 1440, 1440, 30)));

        [Theory]
        [InlineData(950, 1000, 55, 0)]
        [InlineData(950, 1000, 55, 1)]
        [InlineData(4000, 2000, 50, -1)] // fora do banheiro
        public void FrestaPartidaPelaMalhaEUmVaoSo(double ondeMm, double comprimentoMm, double larguraMm, double cunhaGraus)
        {
            Prisma[] elementos = Com(Fresta(ondeMm, comprimentoMm, larguraMm, cunhaGraus));
            if (cunhaGraus == 0) AssertMedida(elementos, comprimentoMm, larguraMm);
            var daFresta = new BanheiroDaTorre(30, ondeMm);
            foreach (BanheiroDaTorre planta in Plantas)
            {
                AmbientesDoPavimento ambientes = planta.Ambientes(elementos);
                Assert.Single(ambientes.Vaos);
                Assert.Single(Enumerable.Range(-45, 91).Select(i => daFresta.Em(10 * i, 0))
                    .Select(p => ambientes.De(planta.Em(p.X, p.Y))).Where(n => n != AmbientesDoPavimento.Nenhum).Distinct());
            }
        }

        [Fact]
        public void FrestaAbertaNaoEVao()
        {
            AssertSemVao(Com(Fresta(950, 1000, 55).Take(3).ToArray()));
            AssertSemVao(Com(Fresta(950, 1000, 55).Take(2).ToArray()));
            // Aberta no meio, junto da parede oeste: a ponta da 42 separa as células de baixo, e os raios vão até a 43.
            AssertSemVao(Com(Parede(40, 225, 600, 275, 900), Parede(41, 150, 550, 275, 600),
                Parede(42, 225, 900, 700, 950), Parede(43, 150, 1200, 275, 2550)));
        }

        [Fact]
        public void FrestaERessaltoNaParedeNaoMudamAMedida() => AssertMedida(Com(NoCanto(750, 120).Skip(1).Concat(new[]
        {
            // Pela fresta, o raio do meio vai até o outro lado do banheiro, entre dois pilares. O ressalto fica além dos três raios.
            Parede(20, 1000, 2380, 1350, 2430), Parede(26, 1400, 2380, 1750, 2430),
            Pilar(5, 1050, 500, 1250, 1000), Pilar(6, 1500, 500, 1700, 1000), Parede(27, 1700, 2540, 1750, 2550),
        }).ToArray()), 750, 120);

        [Fact]
        public void GiradoDaOMesmo()
        {
            var predios = new (string Nome, Prisma[] Elementos)[]
            {
                ("sem vão", Com()), ("vão no canto", Com(NoCanto(750, 120))), ("vão quadrado", Com(NoCanto(160, 160))),
                ("vão quase quadrado", Com(NoCanto(160, 160.5))), ("vão pequeno", Com(NoCanto(95, 120))),
                ("paredes de 70 e 100", EntreDoisAmbientes(70, 100)), ("empate com trecho escondido", EntreDoisAmbientes(100, 90, 450)),
                ("empate completo", EntreDoisAmbientes(90, 100)), ("fachada", EntreDois(100, 50)), ("sem dono", EntreDois(450, 450)),
                ("fresta torta", Com(Fresta(950, 1000, 55))), ("fresta em cunha", Com(Fresta(950, 1000, 55, 1))), ("vão em L", EmL()),
                // A quina do ressalto fica bem na linha de um raio.
                ("ressalto no raio", Com(NoCanto(750, 120).Append(Parede(26, 1675, 2540, 1750, 2550)).ToArray())),
            };
            foreach (var (nome, elementos) in predios)
                foreach (BanheiroDaTorre planta in Plantas.Append(new BanheiroDaTorre(61)))
                    Assert.Equal(Retrato(new BanheiroDaTorre(), elementos).Prepend(nome), Retrato(planta, elementos).Prepend(nome));
        }

        /// <summary>Os vãos com os donos e as vistas e o ambiente de um ponto a cada 97 mm, até meio metro em volta. Os ambientes vão na
        /// ordem em que aparecem, porque os números mudam com o giro. Rente às paredes, quem responde é a célula, e não se
        /// compara.</summary>
        private static List<string> Retrato(BanheiroDaTorre planta, Prisma[] elementos)
        {
            AmbientesDoPavimento ambientes = planta.Ambientes(elementos);
            List<RegiaoEmPlanta> barreiras = elementos.Where(e => e.Categoria != CategoriaDoPrisma.Laje).Select(e => e.Regiao).ToList();
            int linhas = (int)((barreiras.Max(r => r.Contorno.Max(p => p.Y)) + 1000) / 97);
            List<int> pontos = Enumerable.Range(0, 30 * linhas).Select(i => new Ponto(-520 + 97 * (i % 30), -520 + 97 * (i / 30), 0))
                .Where(p => barreiras.Any(r => r.Contem(p)) || !barreiras.Any(r => r.Cobre(p, 65)))
                .Select(p => ambientes.De(planta.Em(p.X, p.Y))).ToList();
            List<int> ordem = pontos.Distinct().ToList();
            string Medida(double mm) => (Math.Round(mm, 3) + 0.0).ToString("0.000");
            return ambientes.Vaos.Select(v => string.Join(" ", Medida(planta.DeVolta(v.Lugar.Centro).X),
                    Medida(planta.DeVolta(v.Lugar.Centro).Y), Medida(planta.DeVolta(v.Lugar.Direcao.X, v.Lugar.Direcao.Y).X),
                    Medida(v.Lugar.Dimensoes.LarguraMm), Medida(v.Lugar.Dimensoes.ProfundidadeMm), v.Lugar.Apoio,
                    string.Join("+", v.Donos.Select(d => ordem.IndexOf(d))),
                    string.Join("+", v.Vistas.Select(a => $"{ordem.IndexOf(a.Ambiente)}:{Medida(a.ParedeMm)}:{Medida(a.TrechoMm)}"))))
                .OrderBy(v => v, StringComparer.Ordinal).Append(string.Join("", pontos.Select(n => ordem.IndexOf(n)))).ToList();
        }

        [Fact]
        public void OrdemDaLeituraNaoMuda()
        {
            Prisma[] elementos = Com(NoCanto(160, 160));
            var planta = new BanheiroDaTorre();
            VaoFechado vao = Assert.Single(planta.Ambientes(elementos).Vaos);
            VaoFechado aoContrario = Assert.Single(planta.Ambientes(elementos.Reverse()).Vaos);
            Assert.Equal(vao.Lugar.Retangulo, aoContrario.Lugar.Retangulo);
            Assert.Equal((vao.Lugar.Apoio, vao.Donos.Single()), (aoContrario.Lugar.Apoio, aoContrario.Donos.Single()));
        }
    }
}
