using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioFicticio;
using Pedaco = (TrichesMEP.Hidro.Core.Shafts.RegiaoEmPlanta Regiao, double FundoMm, double TopoMm);

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class CamadasDaParedeTests
    {
        private const double AlturaMm = 2850, RuidoMm = 1e-9;

        // Os três volumes de uma parede com porta, na ordem do leitor: de cada camada, os dois lados e a verga.
        private static readonly Pedaco[] ComPorta = new (double De, double Ate)[] { (0, 15), (15, 135), (135, 150) }
            .SelectMany(camada => new[]
            {
                Volume(0, camada.De, 900, camada.Ate), Volume(1700, camada.De, 2600, camada.Ate),
                Volume(900, camada.De, 1700, camada.Ate, 2100),
            }).ToArray();

        private static readonly Pedaco[] EmMeiaEsquadria =
            { Volume((0, 0), (1000, 0), (990, 10), (0, 10)), Volume((0, 10), (990, 10), (890, 110), (0, 110)) };

        private static readonly Pedaco[] PeitorilEVerga =
            { Volume(0, 0, 900, 150, 0, 1100), Volume(0, 0, 900, 150, 2100) };

        private static readonly Pedaco[] DuasVezesOMesmo = { Volume(0, 0, 900, 150), Volume(0, 0, 900, 150) };
        private static readonly Pedaco[] PeliculaNosLadosDaPorta = { Volume(0, 0, 900, 1), Volume(1700, 0, 2600, 1) };
        private static readonly Pedaco[] EmL = { Volume(0, 0, 900, 150), Volume(900, 0, 1050, 900) };

        private static readonly Pedaco[] ComFuro =
        {
            (new RegiaoEmPlanta(Retangulo(0, 0, 900, 120), new[] { Retangulo(300, 40, 600, 80) }), 0, AlturaMm),
            Volume(0, 120, 900, 135),
        };

        // O reboco e a pintura são cada vez mais curtos que o miolo. Juntos primeiro, deixariam o miolo de fora.
        private static readonly Pedaco[] MioloRebocoEPintura =
            { Volume(0, 0, 3800, 190), Volume(190, -15, 3610, 0), Volume(205, -30, 3595, -15) };

        [Theory]
        [InlineData(0)]
        [InlineData(30)]
        [InlineData(90)]
        public void TresCamadasSaoUmaParede(double graus) => AssertJunta(NoTerreno(TresCamadas(), graus),
            NoTerreno(Volume(0, 0, 900, 150), graus));

        [Fact]
        public void PortaContinuaAberta() => AssertJunta(ComPorta,
            Volume(0, 0, 900, 150), Volume(1700, 0, 2600, 150), Volume(900, 0, 1700, 150, 2100));

        /// <summary>Na parede com três vezes a altura da porta ou mais, a verga chega aos 2/3 da altura dos lados, mas encosta neles
        /// pela ponta: juntos, ela desceria até o piso. O mesmo com a abertura baixa e com o degrau da base.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(17)]
        [InlineData(90)]
        public void PortaEmParedeAltaContinuaAberta(double graus)
        {
            Pedaco umLado = Volume(0, 0, 900, 150), outroLado = Volume(1700, 0, 2600, 150);
            Assert.All(new double[] { 6300, 9000 }, topoMm =>
            {
                Pedaco[] numVolumeSo = NoTerreno(Ate(topoMm, umLado, outroLado, Volume(900, 0, 1700, 150, 2100)), graus);
                AssertComoVieram(numVolumeSo);
                AssertJunta(NoTerreno(Ate(topoMm, ComPorta), graus), numVolumeSo);
            });
            AssertComoVieram(NoTerreno(new[] { umLado, outroLado, Volume(900, 0, 1700, 150, 950) }, graus));
            AssertComoVieram(NoTerreno(new[] { umLado, Volume(900, 0, 2600, 150, 500) }, graus));
            // A boneca é mais curta que a espessura da parede, mas quem desceria é a verga.
            AssertComoVieram(NoTerreno(new[] { Volume(0, 0, 100, 150), Volume(100, 0, 900, 150, 950) }, graus));
        }

        /// <summary>O que começa mais alto e está deitado no outro é camada, como o revestimento acima do rodapé e o miolo ao lado do
        /// revestimento que cobre a laje. Em 18 destes 91 giros, o ruído da conta em área separaria os dois quadrados.</summary>
        [Fact]
        public void CamadaQueComecaMaisAltaSeJunta() => Assert.All(Enumerable.Range(0, 91), graus =>
        {
            Pedaco inteira = NoTerreno(Volume(0, 0, 900, 136), graus);
            AssertJunta(NoTerreno(new[] { Volume(0, 0, 900, 120), Volume(0, 121, 900, 136, 100) }, graus), inteira);
            AssertJunta(NoTerreno(new[] { Volume(0, 0, 900, 120, 100), Volume(0, 121, 900, 136) }, graus), inteira);
            // O lado encostado não pode ser menor que a profundidade: o quadrado se junta, e o de 119 × 120 não.
            AssertJunta(NoTerreno(new[] { Volume(0, 0, 120, 120), Volume(0, 120, 120, 240, 100) }, graus),
                NoTerreno(Volume(0, 0, 120, 240), graus));
            AssertComoVieram(NoTerreno(new[] { Volume(0, 0, 119, 120), Volume(0, 120, 119, 240, 100) }, graus));
            // O ruído no fundo não faz um começar mais alto: ponta com ponta, os dois se juntam.
            AssertJunta(NoTerreno(new[] { Volume(0, 0, 900, 150), Volume(900, 0, 1800, 150, RuidoMm) }, graus),
                NoTerreno(Volume(0, 0, 1800, 150), graus));
        });

        [Fact]
        public void PontaEmMeiaEsquadria() => AssertJunta(EmMeiaEsquadria, Volume((0, 0), (1000, 0), (890, 110), (0, 110)));

        /// <summary>A 17°, o ruído da conta passa a distância e a área do limite.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(17)]
        [InlineData(90)]
        public void FrestaEntreCamadas(double graus)
        {
            AssertJunta(NoTerreno(ComFresta(1), graus), NoTerreno(Volume(0, 0, 900, 136), graus));
            AssertComoVieram(NoTerreno(ComFresta(1.01), graus));
            AssertComoVieram(NoTerreno(ComFresta(2), graus));
            // Ponta com ponta, quase não sobra área: quem separa é só a distância.
            AssertComoVieram(NoTerreno(new[] { Volume(0, 0, 900, 150), Volume(901.01, 0, 1800, 150) }, graus));
            // O ruído também não recusa na caixa, que sem giro mede a fresta inteira.
            AssertJunta(ComFresta(1 + RuidoMm), Volume(0, 0, 900, 136));
        }

        /// <summary>A folga da área vai pelo maior lado, de 2000 mm: a cunha que falta entre os dois tem 1000 mm de lado e pode ter
        /// até 4 mm. A quina de 0,05 mm no meio, que o modelo às vezes traz, não divide esse lado.</summary>
        [Fact]
        public void CunhaEntreOsDois()
        {
            Pedaco[] ComCunha(double cunhaMm) => new[]
            {
                Volume((0, 0), (1000, -0.05), (1000, 100.05), (0, 100)),
                Volume((1000, -0.05), (2000, 0), (2000, 100), (1000, 100.05 - cunhaMm)),
            };
            AssertJunta(ComCunha(3.99), Volume(0, 0, 2000, 100));
            AssertComoVieram(ComCunha(4.01));
        }

        /// <summary>No segundo nível, o ruído da conta passa os 2/3 da altura do limite.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(5710.2)]
        public void RevestimentoQueParaNoForro(double nivelMm)
        {
            AssertJunta(ComRevestimentoAte(1900, nivelMm), Volume(0, 0, 900, 135, nivelMm, nivelMm + AlturaMm));
            AssertComoVieram(ComRevestimentoAte(1899, nivelMm));
        }

        [Fact]
        public void PeitorilEVergaContinuamSeparados() => AssertComoVieram(PeitorilEVerga);

        [Fact]
        public void MesmoContornoDuasVezesNaoSeJunta() => AssertComoVieram(DuasVezesOMesmo);

        [Fact]
        public void CamadaDeUmMilimetroNaoFechaAPorta() => AssertComoVieram(PeliculaNosLadosDaPorta);

        [Fact]
        public void ParedeEmLNaoViraRetangulo() => AssertComoVieram(EmL);

        [Fact]
        public void PedacoComFuroFicaComoVeio() => AssertComoVieram(ComFuro);

        [Fact]
        public void OParMaiorSeJuntaPrimeiro() => Assert.All(SeisOrdens(MioloRebocoEPintura), ordem => AssertJunta(ordem,
            Volume((0, 0), (0, 190), (3800, 190), (3800, 0), (3595, -30), (205, -30))));

        [Fact]
        public void OrdemNaoMuda()
        {
            Pedaco[][] situacoes =
            {
                TresCamadas(), ComPorta, EmMeiaEsquadria, ComFresta(1), ComFresta(2), ComRevestimentoAte(1900), ComRevestimentoAte(1899),
                PeitorilEVerga, DuasVezesOMesmo, PeliculaNosLadosDaPorta, EmL, ComFuro, MioloRebocoEPintura, Ate(6300, ComPorta),
            };
            Assert.All(situacoes, pedacos => Assert.All(Enumerable.Range(0, 100), semente =>
            {
                var sorteio = new Random(semente);
                AssertMesmasMedidas(CamadasDaParede.Juntar(pedacos),
                    CamadasDaParede.Juntar(pedacos.OrderBy(_ => sorteio.Next()).ToArray()));
            }));
        }

        /// <summary>Os dois revestimentos são iguais em planta, e o que se junta ao miolo primeiro decide se o outro ainda cabe. A
        /// 17°, o ruído da conta dá a maior envoltória ao par errado.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(17)]
        [InlineData(90)]
        public void ComAMesmaEnvoltoriaVemAntesOParMaisBaixo(double graus)
        {
            void Confere(Pedaco[] camadas, params Pedaco[] esperados) => Assert.All(SeisOrdens(NoTerreno(camadas, graus)),
                ordem => AssertMesmasMedidas(NoTerreno(esperados, graus), CamadasDaParede.Juntar(ordem)));

            // O de menor fundo: junto dele, a parede vai de 0 a 2850, e o de 1425 mm de altura já não chega aos 2/3.
            Pedaco curto = Volume(0, 0, 900, 15, 1425);
            Confere(new[] { Volume(0, 15, 900, 135, 950), Volume(0, 135, 900, 150), curto }, Volume(0, 15, 900, 150), curto);
            // Ao milímetro quadrado: o par que tem 0,5 mm² a mais ainda empata e perde pelo fundo; o que tem 1,5 mm² vem antes.
            Pedaco[] ComOCurtoMaisLargo(double aMaisMm2) =>
                new[] { Volume(0, 15, 900, 135, 950), Volume(0, 135, 900, 150), Volume(0, -aMaisMm2 / 900, 900, 15, 1425) };
            Confere(ComOCurtoMaisLargo(0.5), Volume(0, 15, 900, 150), ComOCurtoMaisLargo(0.5)[2]);
            Confere(ComOCurtoMaisLargo(1.5), Volume(0, -1.5 / 900, 900, 150));
            // Com o mesmo fundo, o de menor topo: os três se juntam. O ruído no fundo de dois deles não decide.
            Confere(new[] { Volume(0, 15, 900, 135, RuidoMm, 1900), Volume(0, 0, 900, 15), Volume(0, 135, 900, 150, RuidoMm, 1425) },
                Volume(0, 0, 900, 150));
        }

        /// <summary>Só dois dos três quadrados em L formam um retângulo, e são dois pares iguais em tudo, menos na posição. A 45°,
        /// só o Y os separa; a −45°, só o X.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(45)]
        [InlineData(-45)]
        public void EntreParesIguaisDecideAPosicao(double graus)
        {
            // O ruído no topo do primeiro não decide.
            Pedaco[] emL = { Volume(0, 0, 100, 100, 0, AlturaMm + RuidoMm), Volume(100, 0, 200, 100), Volume(100, 100, 200, 200) };
            Pedaco[] esperados = NoTerreno(new[] { Volume(0, 0, 200, 100), emL[2] }, graus);
            Assert.All(SeisOrdens(NoTerreno(emL, graus)),
                ordem => AssertMesmasMedidas(esperados, CamadasDaParede.Juntar(ordem)));
        }

        [Fact]
        public void SaemNaOrdemDoPrimeiroDeCadaUm()
        {
            Pedaco[] camadas = TresCamadas();
            Pedaco outroLado = Volume(1700, 0, 2600, 150), parede = Volume(0, 0, 900, 150);
            AssertJunta(new[] { camadas[0], outroLado, camadas[1], camadas[2] }, parede, outroLado);
            AssertJunta(new[] { outroLado, camadas[2], camadas[1], camadas[0] }, outroLado, parede);
        }

        /// <summary>O que conta é a distância entre os contornos, e não a até a região, que é zero para quem está dentro.</summary>
        [Fact]
        public void PeliculaDentroDoMioloFicaComoVeio()
        {
            Pedaco miolo = Volume(0, 0, 900, 150), pelicula = Volume(100, 70, 800, 71);
            AssertComoVieram(miolo, pelicula);
            AssertComoVieram(pelicula, miolo);
        }

        /// <summary>Juntas, elas são finas demais para um contorno, e a parede inteira ficaria sem leitura.</summary>
        [Fact]
        public void PeliculasFinasDemaisFicamComoVieram() =>
            AssertComoVieram(Volume(0, 0, 900, 0.04), Volume(0, 0.04, 900, 0.08));

        [Fact]
        public void UmPedacoSoNaoEhCopiado()
        {
            Pedaco[] pedacos = { Volume(0, 0, 900, 150) };
            Assert.Same(pedacos, CamadasDaParede.Juntar(pedacos));
        }

        private static Pedaco[] TresCamadas() => new[] { Volume(0, 0, 900, 15), Volume(0, 15, 900, 135), Volume(0, 135, 900, 150) };

        private static Pedaco[] ComFresta(double frestaMm) =>
            new[] { Volume(0, 0, 900, 15), Volume(0, 15 + frestaMm, 900, 135 + frestaMm) };

        private static Pedaco[] ComRevestimentoAte(double topoMm, double nivelMm = 0) => new[]
            { Volume(0, 0, 900, 120, nivelMm, nivelMm + AlturaMm), Volume(0, 120, 900, 135, nivelMm, nivelMm + topoMm) };

        private static Pedaco Volume(double x0, double y0, double x1, double y1, double fundoMm = 0, double topoMm = AlturaMm) =>
            (new RegiaoEmPlanta(Retangulo(x0, y0, x1, y1)), fundoMm, topoMm);

        private static Pedaco Volume(params (double X, double Y)[] vertices) =>
            (new RegiaoEmPlanta(vertices.Select(v => new Ponto(v.X, v.Y, 0)).ToArray()), 0, AlturaMm);

        private static Pedaco[] Ate(double topoMm, params Pedaco[] pedacos) =>
            pedacos.Select(pedaco => (pedaco.Regiao, pedaco.FundoMm, topoMm)).ToArray();

        /// <summary>A 100 km da origem do modelo, com o prédio girado.</summary>
        private static Pedaco NoTerreno(Pedaco pedaco, double graus)
        {
            var origem = new Ponto(8e7, 6e7, 0);
            Ponto[] contorno = pedaco.Regiao.Contorno
                .Select(p => PredioEmTorre.Girado(new Ponto(origem.X + p.X, origem.Y + p.Y, 0), graus, origem)).ToArray();
            return (new RegiaoEmPlanta(contorno), pedaco.FundoMm, pedaco.TopoMm);
        }

        private static Pedaco[] NoTerreno(IEnumerable<Pedaco> pedacos, double graus) =>
            pedacos.Select(pedaco => NoTerreno(pedaco, graus)).ToArray();

        private static IEnumerable<Pedaco[]> SeisOrdens(params Pedaco[] tres) =>
            new[] { (0, 1, 2), (0, 2, 1), (1, 0, 2), (1, 2, 0), (2, 0, 1), (2, 1, 0) }
                .Select(ordem => new[] { tres[ordem.Item1], tres[ordem.Item2], tres[ordem.Item3] });

        private static void AssertJunta(IReadOnlyList<Pedaco> pedacos, params Pedaco[] esperados)
        {
            IReadOnlyList<Pedaco> juntos = CamadasDaParede.Juntar(pedacos);
            Assert.Equal(esperados.Select(e => (e.FundoMm, e.TopoMm)), juntos.Select(j => (j.FundoMm, j.TopoMm)));
            for (int i = 0; i < esperados.Length; i++)
                ContornosEmPlantaTests.AssertContorno(esperados[i].Regiao.Contorno, juntos[i].Regiao);
        }

        /// <summary>As mesmas regiões, com os furos delas, e na mesma ordem.</summary>
        private static void AssertComoVieram(params Pedaco[] pedacos) => Assert.Equal(pedacos, CamadasDaParede.Juntar(pedacos));

        /// <summary>Os mesmos contornos e alturas, ao milésimo de milímetro, em qualquer ordem.</summary>
        private static void AssertMesmasMedidas(IEnumerable<Pedaco> esperados, IEnumerable<Pedaco> juntos)
        {
            string[] EmOrdem(IEnumerable<string> textos) => textos.OrderBy(texto => texto, StringComparer.Ordinal).ToArray();
            string Vertices(RegiaoEmPlanta regiao) => string.Join(" ",
                EmOrdem(regiao.Furos.Append(regiao.Contorno).SelectMany(borda => borda).Select(q => $"({q.X:F3}; {q.Y:F3})")));
            string[] Medidas(IEnumerable<Pedaco> pedacos) =>
                EmOrdem(pedacos.Select(p => $"{p.FundoMm:F3} a {p.TopoMm:F3}: {Vertices(p.Regiao)}"));
            Assert.Equal(Medidas(esperados), Medidas(juntos));
        }
    }
}
