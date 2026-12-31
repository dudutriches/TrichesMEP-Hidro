using System;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class TravessiasDoDesvioTests
    {
        private static TravessiasDoDesvio Conferir(double sobra, params Prisma[] paredes) =>
            TravessiasDoDesvio.Conferir(Transicao(PredioEmTorre.Padrao().So(PredioEmTorre.Tipo2, paredes), sobra, 8690));

        /// <param name="descidasDoPredio">As duas descidas como o prédio as deixa. Sem isto, a origem para no Tipo 2 e a chegada desce
        /// sem aviso.</param>
        internal static OpcaoDeTransicao Transicao(PredioEmTorre predio, double sobra, double fim, Ponto? meio = null,
            bool descidasDoPredio = false)
        {
            var torre = predio.Caminho();
            var abaixo = new CaminhoDaDescida(torre.Pavimentos[0], torre.Pavimentos.Skip(1).ToArray(), torre.Saida, torre.AreasSemTubo);
            var pontos = new[] { new Ponto(0, 0, 8700), new Ponto(1000, 0, fim) };
            var rota = new Rota(meio == null ? pontos : new[] { pontos[0], meio.Value, pontos[1] }, 1000, sobra, Array.Empty<string>(), Array.Empty<string>());
            var entrada = new PrumadaDeEntrada("Esgoto", RedeDaPrumada.Esgoto, pontos[0], 100, 100, 1);
            var peca = new Aparelho(TipoDeAparelho.Pia, 1, new[] { pontos[0] }, 1, false);
            var lugar = new LugarNoTipo(peca.Nome, new[] { peca }, 0, false, false, null);
            var verificacao = new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, Array.Empty<string>());
            LocalDeShaft Shaft(int i) => new LocalDeShaft(pontos[i], new Ponto(0, 1, 0),
                new DimensoesDoShaft(450, 120), "Parede", 0, false);
            TuboDaDescida[] Fila(int i) => new[] { new TuboDaDescida(entrada.Rede, 100, 100, pontos[i]) };
            var parada = new DescidaReta(torre, SituacaoDaDescida.Para, 1, PredioEmTorre.Tipo2,
                new ObstaculoDaDescida(MotivoDaDescida.Estrutura, "Viga", null, PredioEmTorre.Tipo2),
                Array.Empty<ObstaculoDaDescida>(), Fila(0), -1, Array.Empty<TuboPedido>(), 450);
            var descida = new DescidaReta(abaixo, SituacaoDaDescida.ChegaAoFim, 2,
                null, null, Array.Empty<ObstaculoDaDescida>(), Fila(1), -1, Array.Empty<TuboPedido>(), 450);
            if (descidasDoPredio)
            {
                parada = DescidaReta.Conferir(Shaft(0), Fila(0), torre);
                descida = DescidaReta.Conferir(Shaft(1), Fila(1), abaixo);
            }
            var linha = new LocalAnalisado(Shaft(0), verificacao, Array.Empty<Rota>(), null, Array.Empty<string>(), 0, parada, lugar);
            var local = new LocalAnalisado(Shaft(1), verificacao, new[] { rota }, null, Array.Empty<string>(), 1, descida);
            return new OpcaoDeTransicao(new[] { linha }, 0, local, new[] { entrada }, 80);
        }

        private static readonly RegiaoEmPlanta Vazada = new RegiaoEmPlanta(PredioFicticio.Retangulo(-500, -500, 4000, 4000),
            new[] { PredioFicticio.Retangulo(-200, -200, 1200, 200) });

        // O Tipo 2 começa em 6000 mm. As lajes têm abertura para as duas verticais.
        internal static PredioEmTorre SemContato(params Prisma[] noTipo2)
        {
            var laje = new Prisma(PredioEmTorre.Laje().Referencia, CategoriaDoPrisma.Laje, Vazada, -150, 0);
            var viga = PredioEmTorre.Elemento(CategoriaDoPrisma.Viga, 80, 3000, 0, 3200, 2000, -500, 0);
            return PredioEmTorre.Padrao().Com(PredioEmTorre.Tipo3, laje, viga)
                .So(PredioEmTorre.Tipo2, new[] { laje, viga, Parede("distante", 3000) }.Concat(noTipo2).ToArray())
                .Com(PredioEmTorre.Primeiro, laje);
        }

        private const BindingFlags Internos = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static object Exame(OpcaoDeTransicao opcao) => Activator.CreateInstance(typeof(TravessiasDoDesvio).Assembly
            .GetType("TrichesMEP.Hidro.Core.Shafts.CompatibilidadeDaTransicao", true), Internos, null, new object[] { opcao }, null);

        private static T Chamar<T>(object exame, string metodo, params object[] args) =>
            (T)exame.GetType().GetMethod(metodo, Internos).Invoke(exame, args);

        internal static ClassificacaoDeShaft Classificar(OpcaoDeTransicao opcao, AlturasInformadas informadas = null)
        {
            var exame = Exame(opcao);
            var conferida = Enum.Parse(exame.GetType().GetMethod("Fatos", Internos).GetParameters()[2].ParameterType, "Conferida");
            var alturas = new AlturasDoPavimento(opcao.Local.Descida.Caminho.Analisado.Pavimento,
                informadas ?? AlturasInformadas.Nenhuma);
            var fatos = Chamar<object>(exame, "Fatos", opcao.Origens[0], true, conferida, alturas, null);
            return (ClassificacaoDeShaft)Activator.CreateInstance(typeof(ClassificacaoDeShaft), Internos, null,
                new[] { opcao.Origens[0].Lugar.Nome, fatos, Chamar<string>(exame, "Descrever", alturas), "" }, null);
        }

        internal static Prisma Parede(string nome, double x, double z0 = 0, double z1 = 3000, double y = -100) =>
            new Prisma(nome, CategoriaDoPrisma.ParedeLeve, PredioEmTorre.Regiao(x, y, x + 80, 100), z0, z1);

        [Theory]
        [InlineData(0)]
        [InlineData(12.5)]
        [InlineData(37)]
        public void TangenciaExataEmParedeGiradaNaoContaTravessiaPorRuido(double graus)
        {
            var atinge = typeof(TravessiasDoDesvio).GetMethod("Atinge", Internos);
            Ponto Girar(Ponto p) => PredioEmTorre.Girado(p, graus, default);
            var fim = Girar(new Ponto(1000, 0, 0));
            bool Toca(Prisma prisma) => (bool)atinge.Invoke(null, new object[] { prisma, default(Ponto), fim, 60d });
            RegiaoEmPlanta Faixa(double y) =>
                new RegiaoEmPlanta(PredioFicticio.Retangulo(400, y, 600, y + 80).Select(Girar).ToArray());
            Prisma ParedeA(double mm) => new Prisma("Parede", CategoriaDoPrisma.ParedeLeve, Faixa(mm), -1000, 1000);
            Prisma PisoA(double mm) => new Prisma("Piso", CategoriaDoPrisma.Piso, Faixa(-40), -200, -mm);

            Assert.False(Toca(ParedeA(60)));
            Assert.False(Toca(ParedeA(59.9995)));
            Assert.True(Toca(ParedeA(59.998)));
            Assert.False(Toca(PisoA(60)));
            Assert.False(Toca(PisoA(59.9995)));
            Assert.True(Toca(PisoA(59.998)));
        }

        [Fact]
        public void ContaCadaParedeUmaVezEDistingueABolsaQueEncostaSemOTubo()
        {
            var estudo = Conferir(20, Parede("A", 400), Parede("A", 480), Parede("B", 0, y: 55),
                Parede("B", 80, y: 55), Parede("C", 300, y: 55));
            Assert.Equal(2, estudo.Travessias);
            Assert.Equal(1, estudo.CurvasEmParede);
            Assert.Contains("bolsas em B", estudo.Resumo);
            Assert.Contains("tubo em A", estudo.Resumo);
        }

        [Fact]
        public void ContaAsDuasVerticaisMasNaoOAndarVizinho()
        {
            var estudo = Conferir(20, Parede("teto", -40, 2950), Parede("piso", 960, 0, 150),
                Parede("acima", 0, 2999.9999999, 5000), Parede("abaixo", 950, -3000, 0.0000001));
            Assert.Equal(2, estudo.Travessias);
            Assert.Equal(0, estudo.CurvasEmParede);
            Assert.Contains("teto", estudo.Resumo);
            Assert.Contains("piso", estudo.Resumo);
        }

        // As partes são lidas pela ordem do nome. A curva vale nas duas ordens, mesmo quando a outra parte só tem tubo reto.
        [Theory]
        [InlineData(300, 0)]
        [InlineData(0, 400)]
        public void ReuneAsPartesDaMesmaParedeSemMisturarVinculos(double parte2, double parte3)
        {
            var estudo = Conferir(20, Parede("Parede 7, parte 2 (A)", parte2),
                Parede("Parede 7, parte 3 (A)", parte3), Parede("Parede 7 (B)", 500));
            Assert.Equal(2, estudo.Travessias);
            Assert.Equal(1, estudo.CurvasEmParede);
            Assert.Contains("bolsas em Parede 7 (A)", estudo.Resumo);
            Assert.Contains("tubo em Parede 7 (B)", estudo.Resumo);
        }

        [Fact]
        public void AvaliaAAlturaOndeOTuboPassaEPreservaOsVazios()
        {
            var furo = new RegiaoEmPlanta(PredioFicticio.Retangulo(-200, -500, 1200, 500),
                new[] { PredioFicticio.Retangulo(-100, -150, 1100, 150) });
            var estudo = Conferir(20, Parede("antes", 200, 0, 2644), Parede("depois", 750, 0, 2644),
                new Prisma("vazio", CategoriaDoPrisma.ParedeLeve, furo, 0, 3000),
                new Prisma("estrutura", CategoriaDoPrisma.ParedeEstrutural, PredioEmTorre.Regiao(450, -50, 550, 50), 0, 3000));
            Assert.Equal(1, estudo.Travessias);
            Assert.Contains("depois", estudo.Resumo);
        }

        [Fact]
        public void PisoBaixoAntesDaQuedaNaoGeraAvisoDeTravessiaNemRebaixaClasse()
        {
            var pisoAntes = new Prisma("pisoAntes", CategoriaDoPrisma.Piso, PredioEmTorre.Regiao(200, -100, 280, 100), 0, 2590);
            var pisoDepois = new Prisma("pisoDepois", CategoriaDoPrisma.Piso, PredioEmTorre.Regiao(750, -100, 830, 100), 0, 2590);
            var predio = SemContato(pisoAntes);

            ClassificacaoDeShaft Classificar(PredioEmTorre torre)
            {
                var classe = TravessiasDoDesvioTests.Classificar(Transicao(torre, 50, 8500));
                Assert.DoesNotContain("pisoAntes", classe.Detalhes);
                return classe;
            }

            Assert.Equal(ClasseDeShaft.Pronto, Classificar(predio).Classe);
            var comPiso = Classificar(predio.Com(PredioEmTorre.Tipo2, pisoDepois));
            Assert.Contains("pisoDepois", comPiso.Detalhes);
            Assert.Equal(ClasseDeShaft.SoPedirOFuro, comPiso.Classe);

            // A 298 mm, a borda já fica a menos de 50 mm da reta inclinada no espaço.
            var borda = new Prisma("borda", CategoriaDoPrisma.Piso, PredioEmTorre.Regiao(200, -100, 298, 100), 0, 2590);
            Assert.Contains("borda", Classificar(predio.Com(PredioEmTorre.Tipo2, borda)).Detalhes);
            var comFuro = new Prisma("pisoVazado", CategoriaDoPrisma.Piso, Vazada, 0, 2590);
            Assert.Equal(ClasseDeShaft.Pronto, Classificar(predio.Com(PredioEmTorre.Tipo2, comFuro)).Classe);
        }

        [Theory]
        [InlineData(20, 0, 0)]
        [InlineData(15, 5, 0)]
        [InlineData(-47, 20, 47)]
        [InlineData(-10.5, 19.5, 11)]
        [InlineData(-300, 20, 300)]
        public void EstimaAFolgaSobOTuboComORebaixoDaProposta(double sobra, double falta, int rebaixo)
        {
            var estudo = Conferir(sobra);
            Assert.Equal(falta, estudo.DeficitMm);
            Assert.Equal(falta > 0 ? 1 : 0, estudo.SemFolga);
            if (falta == 0) Assert.Empty(estudo.Resumo);
            else if (rebaixo == 0) Assert.StartsWith($"Faltam até {falta} mm para a folga", estudo.Resumo);
            else Assert.Equal($"Baixa o forro {rebaixo} mm em {PredioEmTorre.Tipo2} e ainda pede 20 mm para abraçadeiras.", estudo.Resumo);
        }

        [Fact]
        public void ORebaixoDoForroApareceNaClasseNosDetalhesENoRefinamento()
        {
            var baixa = Transicao(SemContato(), -153.5, 8500);
            string esperado = $"Baixa o forro 154 mm em {PredioEmTorre.Tipo2} e ainda pede 20 mm para abraçadeiras.";
            var classe = Classificar(baixa);
            Assert.Equal(esperado + " Combine com a arquitetura.", classe.Motivo);
            Assert.Equal((ClasseDeShaft.MudaProjetoDeOutro, "arquitetura"), (classe.Classe, classe.QuemResolve));
            Assert.Contains(esperado, classe.Detalhes);
            string Descrever(OpcaoDeTransicao opcao) =>
                (string)typeof(AlteracaoDeShafts).GetMethod("Descrever", Internos).Invoke(null, new object[] { opcao });
            Assert.Contains(esperado, Descrever(baixa));

            // Sem baixar o forro, a folga curta continua sozinha.
            var justa = Transicao(SemContato(), 5, 8500);
            Assert.Equal("Faltam até 15 mm de folga estimada para montagem. Confira o espaço das abraçadeiras.", Classificar(justa).Motivo);
            Assert.Contains("Forro atual.", Descrever(justa));
            Assert.Contains("Rebaixo do forro de 154 para 0 mm.", Chamar<string>(Exame(justa), "CompararCom", Exame(baixa)));
        }
    }
}
