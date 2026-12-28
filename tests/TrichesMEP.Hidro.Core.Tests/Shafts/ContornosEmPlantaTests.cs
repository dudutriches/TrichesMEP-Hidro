using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioFicticio;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class ContornosEmPlantaTests
    {
        /// <summary>Menos do que qualquer medida: só o ruído da conta.</summary>
        private const double Ruido = 1e-7;

        private static readonly IReadOnlyList<double> Giros = Enumerable.Range(0, 72).Select(i => 5.0 * i).ToList();

        private static Ponto[] Contorno(params (double X, double Y)[] vertices) =>
            vertices.Select(v => new Ponto(v.X, v.Y, 0)).ToArray();

        [Fact]
        public void EnvoltoriaNaoDuplicaVerticesExtremosNemPontosRepetidos()
        {
            var metodo = typeof(ContornosEmPlanta).GetMethod("Envoltoria", BindingFlags.Static | BindingFlags.NonPublic);
            List<Ponto> Envoltoria(params Ponto[] pontos) => (List<Ponto>)metodo.Invoke(null, new object[] { pontos });
            var quadrado = Contorno((0, 0), (10, 0), (10, 10), (0, 10));
            var casco = Envoltoria(quadrado.Concat(Contorno((0, 0), (10, 10), (5, 5), (10, 0))).ToArray());
            Assert.Equal(quadrado, casco);
            var lados = typeof(RegiaoEmPlanta).GetProperty("Lados", BindingFlags.Instance | BindingFlags.NonPublic);
            var arestas = (IEnumerable<(Ponto De, Ponto Ate)>)lados.GetValue(new RegiaoEmPlanta(casco));
            Assert.All(arestas, l => Assert.NotEqual(l.De, l.Ate));
            Assert.Equal(Contorno((0, 0), (10, 10)), Envoltoria(Contorno((10, 10), (0, 0), (5, 5))));
            Assert.Single(Envoltoria(Contorno((1, 1), (1, 1), (1, 1))));
            Assert.Single(Envoltoria(new Ponto(1, 1, 0), new Ponto(1, 1, 10)));
            Assert.Empty(Envoltoria());
        }

        private static Ponto[] Circulo(double raioMm, int lados, double centroMm = 0) => Enumerable.Range(0, lados)
            .Select(i => 2 * Math.PI * i / lados)
            .Select(a => new Ponto(centroMm + raioMm * Math.Cos(a), centroMm + raioMm * Math.Sin(a), 0)).ToArray();

        private static Ponto[] Girado(IEnumerable<Ponto> contorno, double graus)
        {
            double cosseno = Math.Cos(graus * Math.PI / 180), seno = Math.Sin(graus * Math.PI / 180);
            return contorno.Select(p => new Ponto(p.X * cosseno - p.Y * seno, p.X * seno + p.Y * cosseno, 0)).ToArray();
        }

        /// <summary>Os mesmos vértices, ao milésimo de milímetro. Por qual deles o contorno começa não é promessa.</summary>
        internal static void AssertContorno(IEnumerable<Ponto> esperado, RegiaoEmPlanta lida)
        {
            (double X, double Y)[] Vertices(IEnumerable<Ponto> contorno) =>
                contorno.Select(p => (Math.Round(p.X, 3), Math.Round(p.Y, 3))).OrderBy(v => v).ToArray();
            Assert.Equal(Vertices(esperado), Vertices(lida.Contorno));
        }

        // Separar

        private static RegiaoEmPlanta Unica(params Ponto[][] lacos) => Assert.Single(ContornosEmPlanta.Separar(lacos));

        [Fact]
        public void FuroIlhaEDoisExternosSeSeparamEmQualquerOrdem()
        {
            // o Revit também não garante o sentido: aqui, o externo e o furo vêm num, e a ilha e o outro externo, no contrário
            Ponto[] externo = Retangulo(0, 0, 1000, 1000).Reverse().ToArray(), outroExterno = Retangulo(5000, 0, 6000, 1000);
            Ponto[] furo = Retangulo(100, 100, 400, 400).Reverse().ToArray(), ilha = Retangulo(200, 200, 300, 300);
            Ponto[][] lacos = { externo, furo, ilha, outroExterno };
            var ordens = from a in lacos from b in lacos from c in lacos from d in lacos
                where new[] { a, b, c, d }.Distinct().Count() == lacos.Length select new[] { a, b, c, d };
            Assert.Equal(24, ordens.Count());
            Assert.All(ordens, ordem =>
            {
                IReadOnlyList<RegiaoEmPlanta> regioes = ContornosEmPlanta.Separar(ordem);
                Assert.Equal(3, regioes.Count);
                RegiaoEmPlanta Da(Ponto[] contorno) => Assert.Single(regioes, r => r.Contorno.Contains(contorno[0]));
                AssertContorno(externo, Da(externo));
                AssertContorno(furo, new RegiaoEmPlanta(Assert.Single(Da(externo).Furos)));
                AssertContorno(ilha, Da(ilha));
                Assert.Empty(Da(ilha).Furos);
                AssertContorno(outroExterno, Da(outroExterno));
                Assert.Empty(Da(outroExterno).Furos);
            });
        }

        [Fact]
        public void FuroDaIlhaEDaIlha()
        {
            Ponto[] externo = Retangulo(0, 0, 1000, 1000), furo = Retangulo(100, 100, 400, 400);
            Ponto[] ilha = Retangulo(200, 200, 300, 300), furoDaIlha = Retangulo(240, 240, 260, 260);
            var regioes = ContornosEmPlanta.Separar(new[] { furoDaIlha, ilha, furo, externo });
            Assert.Equal(new[] { 1, 1 }, regioes.Select(r => r.Furos.Count));
            Assert.DoesNotContain(regioes, r => r.Contem(new Ponto(250, 250, 0)));
        }

        [Fact]
        public void EncostarNaBordaNaoMudaDeLado()
        {
            Ponto[] laje = Retangulo(0, 0, 1000, 1000), furo = Retangulo(700, 100, 1000, 300);
            Assert.Single(Unica(laje, furo).Furos);
            Ponto[] outroPainel = Retangulo(1000, 0, 1500, 1000);
            Assert.All(ContornosEmPlanta.Separar(new[] { laje, outroPainel }), painel => Assert.Empty(painel.Furos));
        }

        [Fact]
        public void LacoSemAreaSaiSemDerrubarALaje()
        {
            Ponto[] laje = Retangulo(0, 0, 1000, 1000);
            Ponto[] risco = Contorno((100, 100), (200, 100), (300, 100)), doisPontos = Contorno((100, 100), (200, 200));
            Ponto[] cabeNaFlecha = Circulo(3, 60, centroMm: 500); // só perde a área ao virar cordas
            RegiaoEmPlanta lida = Unica(risco, laje, doisPontos, cabeNaFlecha, new Ponto[0]);
            AssertContorno(laje, lida);
            Assert.Empty(lida.Furos);
            Assert.Empty(ContornosEmPlanta.Separar(new[] { risco, doisPontos, cabeNaFlecha }));
        }

        [Theory]
        [InlineData(150, 16)]
        [InlineData(20000, 256)]
        public void CurvaSaiEmPoucasCordasComFlechaDeAte5Mm(double raioMm, int maximoDeCordas)
        {
            Ponto[] arco = Circulo(raioMm, 3600);
            RegiaoEmPlanta lida = Unica(arco);
            Assert.InRange(lida.Contorno.Count, 3, maximoDeCordas);
            // as cordas passam por dentro do arco: a distância de cada ponto dele à região é o afastamento da corda
            Assert.All(arco, ponto => Assert.InRange(lida.DistanciaMm(ponto), 0, 5));
        }

        [Fact]
        public void LacoPodeComecarNoMeioDaCurva()
        {
            Ponto[] meioCirculo = Circulo(150, 3600).Take(1801).ToArray();
            RegiaoEmPlanta lida = Unica(meioCirculo.Skip(900).Concat(meioCirculo.Take(900)).ToArray());
            Assert.All(meioCirculo, ponto => Assert.InRange(lida.DistanciaMm(ponto), 0, 5));
        }

        [Theory]
        [InlineData(5, 4)]
        [InlineData(5.1, 5)]
        public void VerticeSemCantoSaiAte5MmDaCorda(double afastamentoMm, int vertices)
        {
            Assert.Equal(vertices,
                Unica(Contorno((0, 0), (1000, -afastamentoMm), (2000, 0), (2000, 1000), (0, 1000))).Contorno.Count);
        }

        [Theory]
        [InlineData(8)]
        [InlineData(4)]
        public void DegrauFica(double degrauMm)
        {
            // cada canto do degrau está a meia altura dele da corda que o cortaria
            Ponto[] parede = Contorno((1500, 150), (1500, 150 + degrauMm), (0, 150 + degrauMm), (0, 0), (3000, 0), (3000, 150));
            AssertContorno(parede, Unica(parede));
            // o vértice repetido tem outro giro e não pode esconder o canto; nem o último, que fecha o laço no primeiro
            var repetidos = parede.SelectMany(p => new[] { p, new Ponto(p.X + Ruido, p.Y, 0) }).Append(parede[0]);
            AssertContorno(parede, Unica(repetidos.ToArray()));
        }

        [Fact]
        public void GiroDe30GrausJaEhCanto()
        {
            // num raio de 30 mm, a corda de 60° já cabe na flecha: só o canto segura o vértice do meio dela
            Assert.Equal(12, Unica(Circulo(30, 12)).Contorno.Count);
        }

        [Fact]
        public void GiroMenorQue30GrausNaoEhCanto()
        {
            // um bico de menos de 3 mm na borda, com giro de 29,9° na ponta
            double bicoMm = 10 * Math.Tan(29.9 / 2 * Math.PI / 180);
            AssertContorno(Retangulo(0, 0, 1000, 1000),
                Unica(Contorno((0, 0), (490, 0), (500, -bicoMm), (510, 0), (1000, 0), (1000, 1000), (0, 1000))));
        }

        [Fact]
        public void FuroRenteACurvaContinuaFuro()
        {
            // tubo com parede de 2 mm: a corda de fora, com quase 3 mm de flecha, passa por dentro do furo
            Assert.Single(Unica(Girado(Circulo(148, 3600), 11.25), Circulo(150, 3600)).Furos);
        }

        [Fact]
        public void RegioesSaemNaCotaZero()
        {
            Ponto[] NaCota(Ponto[] laco) => laco.Select(p => new Ponto(p.X, p.Y, 2800)).ToArray();
            RegiaoEmPlanta laje = Unica(NaCota(Retangulo(0, 0, 1000, 1000)), NaCota(Retangulo(100, 100, 400, 400)));
            Assert.All(laje.Contorno.Concat(Assert.Single(laje.Furos)), p => Assert.Equal(0, p.Z));
        }

        // MenorRetangulo

        /// <summary>A pintura de uma vaga de 2500 × 5000: as duas laterais e o fundo.</summary>
        private static readonly IReadOnlyList<Ponto[]> FaixasDaVaga =
            new[] { Retangulo(0, 0, 100, 5000), Retangulo(2400, 0, 2500, 5000), Retangulo(100, 4900, 2400, 5000) };

        [Theory]
        [InlineData(0)]
        [InlineData(0.09)]
        public void FaixasDaVagaDaoUmRetanguloRecuado(double graus)
        {
            AssertContorno(Girado(Retangulo(20, 20, 2480, 4980), graus),
                ContornosEmPlanta.MenorRetangulo(FaixasDaVaga.Select(faixa => Girado(faixa, graus)), 20));
        }

        [Fact]
        public void FaixaZebradaNaoGiraORetangulo()
        {
            var zebrado = Enumerable.Range(0, 6).Select(i => 600.0 * i)
                .Select(y => Contorno((2500, y), (3700, y + 1200), (3700, y + 1300), (2500, y + 100)));
            AssertContorno(Retangulo(0, 0, 3700, 5000), ContornosEmPlanta.MenorRetangulo(zebrado.Concat(FaixasDaVaga)));
        }

        [Fact]
        public void ArestaDeMenosDe50MmNaoDaDirecao()
        {
            // dois quadrados na diagonal e, entre eles, um losango a 45°: na direção dele, o retângulo é bem menor
            RegiaoEmPlanta ComLosango(double ladoMm) => ContornosEmPlanta.MenorRetangulo(new[]
            {
                Retangulo(-530, -530, -470, -470), Retangulo(470, 470, 530, 530),
                Girado(Retangulo(-ladoMm / 2, -ladoMm / 2, ladoMm / 2, ladoMm / 2), 45),
            });
            double meioComprimentoMm = 530 * Math.Sqrt(2), meiaLarguraMm = 30 * Math.Sqrt(2);
            AssertContorno(Retangulo(-530, -530, 530, 530), ComLosango(49));
            AssertContorno(Girado(Retangulo(-meioComprimentoMm, -meiaLarguraMm, meioComprimentoMm, meiaLarguraMm), 45),
                ComLosango(50 - Ruido));
        }

        [Fact]
        public void ValeAMenorAreaENaoOMenorPerimetro()
        {
            // pela aresta que fecha o contorno, 1000 × 480; pelas outras duas, 721 × 693
            Ponto[] triangulo = Contorno((1000, 0), (500, 480), (0, 0));
            AssertContorno(Retangulo(0, 0, 1000, 480), ContornosEmPlanta.MenorRetangulo(new[] { triangulo }));
        }

        [Fact]
        public void EntreRetangulosIguaisOGiroDoPredioNaoEscolhe()
        {
            // no octógono, as oito arestas dão a mesma área em duas posições diferentes
            RegiaoEmPlanta DoOctogono(double graus) => ContornosEmPlanta.MenorRetangulo(new[] { Girado(Circulo(500, 8), graus) });
            RegiaoEmPlanta semGiro = DoOctogono(0);
            Assert.All(Giros, graus => AssertContorno(Girado(semGiro.Contorno, graus), DoOctogono(graus)));
        }

        [Theory]
        [InlineData(2000, 30, false)]
        [InlineData(30, 45, false)]
        [InlineData(30, 30, false)] // cada borda passa da oposta, e as quatro ainda formam um quadrado
        [InlineData(2000, 40, false)]
        [InlineData(2000, 40 + Ruido, false)]
        [InlineData(2000, 41, true)]
        public void MenorQueORecuoNaoTemRetangulo(double larguraMm, double alturaMm, bool sobra)
        {
            Assert.Equal(sobra, ContornosEmPlanta.MenorRetangulo(new[] { Retangulo(0, 0, larguraMm, alturaMm) }, 20) != null);
        }

        [Fact]
        public void PecaRedondaPequenaTambemTemRetangulo()
        {
            // nenhuma aresta chega a 50 mm
            AssertContorno(Retangulo(-40, -40, 40, 40), ContornosEmPlanta.MenorRetangulo(new[] { Circulo(40, 24) }));
        }

        // Vao: porta de 800 mm entre dois pedaços da mesma parede, de 150 mm

        private static readonly Ponto[] Batente = Retangulo(1000, 0, 1800, 150), BatenteFino = Retangulo(1000, 40, 1800, 110);
        private static readonly Ponto[] ParedeAEsquerda = Retangulo(0, 0, 1000, 150);
        private static readonly Ponto[] ParedeADireita = Retangulo(1800, 0, 5000, 150);
        private static readonly Ponto[] Folha = Retangulo(1000, 150, 1040, 950);
        private static readonly Ponto[][] ComGuarnicao =
            { Folha, Batente, Retangulo(940, -15, 1860, 0), Retangulo(940, 150, 1860, 165) };

        private static void AssertVao(Ponto[] esperado, Ponto[][] partes, params Ponto[][] paredes)
        {
            AssertContorno(esperado, ContornosEmPlanta.Vao(partes, paredes.Select(parede => new RegiaoEmPlanta(parede))));
        }

        private static void AssertVaoEmQualquerGiro(Ponto[] esperado, Ponto[][] partes, params Ponto[][] paredes)
        {
            Assert.All(Giros, graus => AssertVao(Girado(esperado, graus), partes.Select(parte => Girado(parte, graus)).ToArray(),
                paredes.Select(parede => Girado(parede, graus)).ToArray()));
        }

        [Fact]
        public void FolhaAbertaEGuarnicaoFicamForaDoVao()
        {
            AssertVaoEmQualquerGiro(Batente, ComGuarnicao, ParedeAEsquerda, ParedeADireita);
        }

        [Theory]
        [InlineData(100)] // o maior lado do pedaço é a espessura da parede
        [InlineData(150)] // quadrado: o giro do prédio escolheria o lado
        public void PedacoDeParedeMaisCurtoQueAEspessuraTambemLevaOVao(double pedacoMm)
        {
            Ponto[] aEsquerda = Retangulo(1000 - pedacoMm, 0, 1000, 150), aDireita = Retangulo(1800, 0, 1800 + pedacoMm, 150);
            // em peças, a guarnição do canto cai no pedaço lido pelo outro lado
            Ponto[][] comGuarnicaoEmPecas =
            {
                Folha, Batente, Retangulo(940, -15, 1000, 0), Retangulo(1800, -15, 1860, 0), Retangulo(940, 150, 1000, 165),
                Retangulo(1800, 150, 1860, 165),
            };
            AssertVaoEmQualquerGiro(Batente, ComGuarnicao, aEsquerda, aDireita);
            AssertVaoEmQualquerGiro(Batente, comGuarnicaoEmPecas, aEsquerda, aDireita);
        }

        [Theory]
        [InlineData(250)]
        [InlineData(200)] // quadrado, como acima
        public void PedacoDaParedeDoCantoNaoLevaAPortaDaOutra(double ateAPortaVizinhaMm)
        {
            // as paredes do corredor, de 200, acabam na porta vizinha: lidas de lado, pegam o batente e a guarnição desta
            AssertVaoEmQualquerGiro(Batente, ComGuarnicao, Retangulo(700, 0, 900, ateAPortaVizinhaMm),
                Retangulo(900, 0, 1000, 150), Retangulo(1800, 0, 1900, 150), Retangulo(1900, 0, 2100, ateAPortaVizinhaMm));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AcabamentoComAGuarnicaoInteiraNaoLevaOVao(bool folhaAberta)
        {
            // a guarnição tem 920; na parede, o batente soma 800, e os dois montantes com a folha fechada, também
            Ponto[][] fechadaSemTravessa =
            {
                Retangulo(1000, 0, 1040, 150), Retangulo(1760, 0, 1800, 150), Retangulo(1040, 110, 1760, 145),
                Retangulo(940, -15, 1860, 0), Retangulo(940, 150, 1860, 165),
            };
            AssertVaoEmQualquerGiro(Batente, folhaAberta ? ComGuarnicao : fechadaSemTravessa,
                Retangulo(0, 150, 1000, 170), Retangulo(1800, 150, 5000, 170), ParedeAEsquerda, ParedeADireita);
        }

        [Fact]
        public void PedacoDaVizinhaQueComecaNaFaceNaoLevaOVao()
        {
            // as bonecas, de 140 e 100, são mais curtas que a espessura; a vizinha, de 90, acaba na porta dela, 60 adiante, e
            // lida ao longo da porta pega a guarnição inteira
            AssertVaoEmQualquerGiro(Batente, ComGuarnicao, Retangulo(860, 150, 950, 210), Retangulo(860, 0, 1000, 150),
                Retangulo(1800, 0, 1900, 150));
        }

        [Fact]
        public void FolhaMaisCompridaQueOPedacoDoCantoNaoContaMaisQueInteira()
        {
            // lido de lado, o pedaço do canto, de 500, pega a folha aberta, de 800, e a guarnição: 40 + 920 × 15/500 = 67,6,
            // contra os 80 dos montantes na parede da porta; sem o teto, a folha contaria 40 × 800/500 = 64, e o canto, 91,6
            Ponto[][] soMontantesEFolhaAbertaParaBaixo =
            {
                Retangulo(1000, 0, 1040, 150), Retangulo(1760, 0, 1800, 150), Retangulo(1000, -800, 1040, 0),
                Retangulo(940, -15, 1860, 0), Retangulo(940, 150, 1860, 165),
            };
            AssertVaoEmQualquerGiro(Batente, soMontantesEFolhaAbertaParaBaixo, Retangulo(700, -500, 900, 0),
                Retangulo(700, 0, 1000, 150), ParedeADireita);
        }

        [Fact]
        public void VaoVaiDeUmaPontaAOutraDasPartesNaEspessuraDaParede()
        {
            // só os dois montantes, mais finos do que a parede
            Ponto[][] montantes = { Retangulo(1760, 40, 1800, 110), Retangulo(1000, 40, 1040, 110) };
            AssertVao(Batente, montantes, ParedeAEsquerda, ParedeADireita);
            AssertVao(Batente, montantes, ParedeADireita, ParedeAEsquerda);
        }

        [Theory]
        [InlineData(-Ruido, 940, 1860)] // o meio na face ainda é da parede
        [InlineData(150 + Ruido, 940, 1860)]
        [InlineData(-1, 1000, 1800)]
        [InlineData(151, 1000, 1800)]
        public void ParteContaPeloMeioNaEspessura(double meioMm, double inicioDoVaoMm, double fimDoVaoMm)
        {
            AssertVao(Retangulo(inicioDoVaoMm, 0, fimDoVaoMm, 150),
                new[] { Batente, Retangulo(940, meioMm - 10, 1860, meioMm + 10) }, ParedeAEsquerda);
        }

        [Fact]
        public void ParedePerpendicularQueEncostaNaoLevaOVao()
        {
            // a guarnição do canto, uma peça de cada lado, cai na espessura da perpendicular; o batente é da outra
            Ponto[][] partes = { Retangulo(1800, -15, 1860, 0), Retangulo(1800, 150, 1860, 165), Batente };
            Ponto[] perpendicular = Retangulo(1750, 150, 1900, 4000);
            AssertVao(Batente, partes, perpendicular, ParedeAEsquerda);
            AssertVao(Batente, partes, ParedeAEsquerda, perpendicular);
        }

        [Fact]
        public void GanhaAParedeComAMaiorSomaDasPartes()
        {
            // três partes de 400, uma atrás da outra, somam mais do que a de 700 na outra parede
            Ponto[] parteDe700 = Retangulo(1000, 200, 1700, 300), paredeDela = Retangulo(0, 200, 1000, 300);
            AssertVao(Retangulo(1000, 0, 1400, 100), new[]
            {
                parteDe700, Retangulo(1000, 0, 1400, 30), Retangulo(1000, 35, 1400, 65), Retangulo(1000, 70, 1400, 100),
            }, paredeDela, Retangulo(0, 0, 1000, 100));
        }

        [Theory]
        [InlineData(40, true)]
        [InlineData(39, false)] // conta 780
        public void ParteComMenosDe40MmContaNaProporcao(double naEspessuraMm, bool contaInteira)
        {
            Ponto[] parteDe790 = Retangulo(1000, 200, 1790, 300), paredeDela = Retangulo(0, 200, 1000, 300);
            AssertVao(contaInteira ? Batente : parteDe790, new[] { parteDe790, Retangulo(1000, 0, 1800, naEspessuraMm) },
                paredeDela, ParedeAEsquerda);
        }

        [Fact]
        public void JanelaSoDePartesFinasContinuaNaParedeDela()
        {
            // o quadro, em peças, e o vidro somam pouco, mas somam: a perpendicular, primeira da lista, só pega a peça do canto
            Ponto[] vidro = Retangulo(1030, 122, 1770, 128), perpendicular = Retangulo(1750, 150, 1900, 4000);
            Ponto[][] partes = { Retangulo(1000, 110, 1800, 140), Retangulo(1770, 110, 1800, 140), vidro };
            AssertVaoEmQualquerGiro(Batente, partes, perpendicular, ParedeAEsquerda);
        }

        [Fact]
        public void NoEmpateValeAPrimeiraParedeEmQualquerGiro()
        {
            // a parede da estrutura e a da arquitetura no mesmo lugar, com espessuras diferentes
            Ponto[] daEstrutura = Retangulo(0, 5, 1000, 145);
            Assert.All(Giros, graus => AssertVao(Girado(Retangulo(1000, 5, 1800, 145), graus),
                new[] { Girado(Batente, graus) }, Girado(daEstrutura, graus), Girado(ParedeAEsquerda, graus)));
        }

        [Fact]
        public void PortaSemParedeUsaOProprioRetangulo()
        {
            Ponto[] naParedeCortina = Retangulo(0, 9000, 900, 9050);
            AssertVao(naParedeCortina, new[] { naParedeCortina });
            AssertVao(naParedeCortina, new[] { naParedeCortina }, ParedeAEsquerda, ParedeADireita);
        }

        [Theory]
        [InlineData(50, true)]
        [InlineData(50 + Ruido, true)]
        [InlineData(51, false)]
        public void ParedeContaAte50MmDoVao(double folgaMm, bool conta)
        {
            Ponto[] esperado = conta ? Batente : BatenteFino;
            AssertVao(esperado, new[] { BatenteFino }, Retangulo(0, 0, 1000 - folgaMm, 150));
            AssertVao(esperado, new[] { BatenteFino }, Retangulo(1800 + folgaMm, 0, 5000, 150));
        }

        [Theory]
        [InlineData(600, true)]
        [InlineData(600 + Ruido, true)]
        [InlineData(601, false)]
        [InlineData(700, false)]
        public void ParedeContaAte600MmDeEspessura(double espessuraMm, bool conta)
        {
            AssertVao(conta ? Retangulo(1000, 0, 1800, espessuraMm) : BatenteFino, new[] { BatenteFino },
                Retangulo(0, 0, 1000, espessuraMm));
        }

        [Fact]
        public void VerticeNoMeioDoLadoNaoViraAParede()
        {
            // com os lados compridos partidos ao meio, o maior trecho reto passa a ser a ponta da parede
            AssertVao(Batente, new[] { BatenteFino },
                Contorno((760, 0), (880, 0), (1000, 0), (1000, 150), (880, 150), (760, 150)));
        }

        [Fact]
        public void SemPontosNaoHaRetanguloNemVao()
        {
            RegiaoEmPlanta[] paredes = { new RegiaoEmPlanta(ParedeAEsquerda) };
            foreach (var semPontos in new[] { new Ponto[0][], new[] { new Ponto[0] } })
            {
                Assert.Null(ContornosEmPlanta.MenorRetangulo(semPontos));
                Assert.Null(ContornosEmPlanta.Vao(semPontos, paredes));
            }
        }
    }
}
