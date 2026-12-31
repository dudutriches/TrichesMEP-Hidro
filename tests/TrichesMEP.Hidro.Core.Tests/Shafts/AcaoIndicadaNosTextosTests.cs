using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O que o texto manda fazer tem de resolver. Cada teste faz o que ele manda e confere se o problema acabou. As
    /// prumadas são de DN 100, com 110 mm por fora.</summary>
    [Collection(EstudoDeReferenciaTests.ForaDoTesteDeDesempenho)]
    public sealed class AcaoIndicadaNosTextosTests
    {
        private const double TuboMm = 110, FolgaMm = 30;
        private const string NaLaje = "na laje do pavimento", NoMeio = "no meio do pavimento", NoDeBaixo = "no pavimento de baixo";
        private static readonly double[] Giros = { 0, 30 };
        private static readonly Rota[] SemRotas = new Rota[0];

        private static Ponto Girado(Ponto ponto, double graus)
        {
            double angulo = graus * Math.PI / 180;
            return new Ponto(ponto.X * Math.Cos(angulo) - ponto.Y * Math.Sin(angulo),
                ponto.X * Math.Sin(angulo) + ponto.Y * Math.Cos(angulo), 0);
        }

        private static PavimentoLido Girado(PavimentoLido predio, double graus) => new PavimentoLido(predio.NivelMm, predio.NivelAcimaMm,
            predio.Elementos.Select(e => new Prisma(e.Referencia, e.Categoria,
                new RegiaoEmPlanta(e.Regiao.Contorno.Select(p => Girado(p, graus)).ToArray()), e.FundoMm, e.TopoMm)).ToList());

        private static PrumadaDeEntrada[] Prumadas(int quantas, double graus = 0, double? declividadePercentual = null) =>
            PrumadasDe(Enumerable.Repeat(TuboMm, quantas), graus, declividadePercentual);

        /// <summary>Uma para cada diâmetro externo.</summary>
        private static PrumadaDeEntrada[] PrumadasDe(IEnumerable<double> externosMm, double graus = 0, double? declividadePercentual = null) =>
            externosMm.Select((externoMm, i) => new PrumadaDeEntrada("TQ-" + (i + 1), RedeDaPrumada.Esgoto,
                Girado(new Ponto(1000, 1000 + 200 * i, 0), graus), 100, externoMm, declividadePercentual)).ToArray();

        private static ResultadoDaAnalise Analisar(PavimentoLido predio, PrumadaDeEntrada[] prumadas, DimensoesDoShaft dimensoes,
            Ponto? meuPonto = null, PavimentoLido abaixo = null, RegiaoEmPlanta destino = null, RegiaoEmPlanta semTubo = null)
        {
            RegiaoEmPlanta[] Areas(RegiaoEmPlanta area) => area == null ? new RegiaoEmPlanta[0] : new[] { area };
            return AnaliseDeShafts.Executar(new PedidoDeAnalise(predio, abaixo, AlturasInformadas.Nenhuma, AlturasInformadas.Nenhuma,
                prumadas, dimensoes, AnaliseDeShafts.DescidaPadraoMm, new RegiaoEmPlanta[0], Areas(semTubo), Areas(destino),
                new ShaftExistente[0], meuPonto.HasValue ? new[] { meuPonto.Value } : new Ponto[0], new string[0]), null,
                CancellationToken.None);
        }

        private static LocalAnalisado MeuPonto(ResultadoDaAnalise resultado) => resultado.Locais.Single(l => l.Local.DoUsuario);

        /// <summary>O prédio, um pavimento abaixo.</summary>
        private static PavimentoLido Embaixo(PavimentoLido predio) => new PavimentoLido(-3150, 0, predio.Elementos
            .Select(e => new Prisma(e.Referencia, e.Categoria, e.Regiao, e.FundoMm - 3150, e.TopoMm - 3150)).ToList());

        private static bool AchouLocal(ResultadoDaAnalise resultado) => resultado.Locais.Any(l => l.Viavel);

        private static GeradorDeCandidatos Gerador(PavimentoLido predio, PavimentoLido abaixo, PrumadaDeEntrada[] prumadas) =>
            new GeradorDeCandidatos(predio, abaixo, comDestino: false, new RegiaoEmPlanta[0], new ShaftExistente[0], prumadas);

        /// <summary>O texto do local, antes das rotas.</summary>
        private static string Texto(GeradorDeCandidatos gerador, LocalDeShaft local) =>
            TextoDeShafts.DoMotivo(new LocalAnalisado(local, gerador.Verificar(local), SemRotas, null, new string[0], redes: 1));

        /// <summary>A profundidade que o texto manda usar, digitada como está escrita. Nula quando ele não manda.</summary>
        private static double? ProfundidadeDoTextoMm(string texto)
        {
            Match escrita = Regex.Match(texto, @"umente a profundidade d\w+ (?:shaft )?para (\d+,\d+) m\.$");
            return escrita.Success ? double.Parse(escrita.Groups[1].Value, CultureInfo.GetCultureInfo("pt-BR")) * 1000 : (double?)null;
        }

        /// <summary>O prédio sem o pilar dele e com estes elementos.</summary>
        private static PavimentoLido SoCom(params Prisma[] apoios) =>
            new PavimentoLido(0, 3150, PredioFicticio.Sem("P1").Elementos.Concat(apoios).ToList());

        private static PavimentoLido ComPilar(double ladoXMm, double ladoYMm) =>
            SoCom(PredioFicticio.Bloco("P9", CategoriaDoPrisma.Pilar, 5000, 4000, 5000 + ladoXMm, 4000 + ladoYMm, 0, 3000));

        /// <summary>O mínimo é a soma dos diâmetros pelo maior deles. Escrito para baixo, ele seria recusado de novo.</summary>
        [Theory]
        [InlineData(110, 2, "220 × 110")]
        [InlineData(101.6, 3, "304,8 × 101,6")]
        [InlineData(110.004, 1, "110,01 × 110,01")]
        [InlineData(110.004, 6, "660,03 × 110,01")] // 660,024
        public void TubosQueNaoCabemMandamUmTamanhoEmQueElesCabem(double externoMm, int quantas, string minimo)
        {
            PrumadaDeEntrada[] prumadas = PrumadasDe(Enumerable.Repeat(externoMm, quantas));
            string Recusa(double larguraMm, double profundidadeMm)
            {
                try { Analisar(PredioFicticio.Padrao(), prumadas, new DimensoesDoShaft(larguraMm, profundidadeMm)); return null; }
                catch (InvalidOperationException recusado) { return recusado.Message; }
            }

            Assert.Equal($"Os tubos não cabem no shaft de 100 × 100 mm. O mínimo, com eles encostados, é {minimo} mm.", Recusa(100, 100));
            double[] escritoMm = minimo.Split('×').Select(mm => double.Parse(mm, CultureInfo.GetCultureInfo("pt-BR"))).ToArray();
            Assert.Null(Recusa(escritoMm[0], escritoMm[1]));
        }

        /// <summary>O tamanho sugerido para n tubos tem 110n + 50(n + 1) de largura; os tubos encostados, 110n.</summary>
        [Theory]
        [InlineData(300, 300, 1, null)] // pede 210
        [InlineData(300, 300, 2, "A maior face de pilar ou parede tem 300 mm, e o shaft pede 370 mm: diminua a largura do shaft ou use Meu ponto.")]
        [InlineData(300, 300, 3, "A maior face de pilar ou parede tem 300 mm, e o shaft pede 530 mm: só os tubos encostados já pedem 330 mm. " +
            "Use Meu ponto ou analise menos prumadas por shaft.")]
        [InlineData(200, 600, 3, null)] // pede 530
        [InlineData(200, 600, 4, "A maior face de pilar ou parede tem 600 mm, e o shaft pede 690 mm: diminua a largura do shaft ou use Meu ponto.")]
        [InlineData(200, 600, 5, "A maior face de pilar ou parede tem 600 mm, e o shaft pede 850 mm: diminua a largura do shaft ou use Meu ponto.")]
        [InlineData(200, 600, 6, "A maior face de pilar ou parede tem 600 mm, e o shaft pede 1010 mm: só os tubos encostados já pedem 660 mm. " +
            "Use Meu ponto ou analise menos prumadas por shaft.")]
        [InlineData(200, 219.6, 2, "A maior face de pilar ou parede tem 219 mm, e o shaft pede 370 mm: só os tubos encostados já pedem 220 mm. " +
            "Use Meu ponto ou analise menos prumadas por shaft.")]
        [InlineData(200, 299.6, 2, "A maior face de pilar ou parede tem 299 mm, e o shaft pede 370 mm: diminua a largura do shaft ou use Meu ponto.")]
        [InlineData(100, 100, 1, "A maior face de pilar ou parede tem 100 mm, e o shaft pede 210 mm: só os tubos encostados já pedem 110 mm. " +
            "Use Meu ponto.")]
        [InlineData(100, 100, 2, "A maior face de pilar ou parede tem 100 mm, e o shaft pede 370 mm: só os tubos encostados já pedem 220 mm. " +
            "Use Meu ponto.")]
        public void SemFaceParaOShaftMandaOQueResolve(double ladoXMm, double ladoYMm, int quantas, string esperado)
        {
            foreach (double graus in Giros)
            {
                PavimentoLido predio = Girado(ComPilar(ladoXMm, ladoYMm), graus);
                PrumadaDeEntrada[] prumadas = Prumadas(quantas, graus);
                DimensoesDoShaft sugerido = DimensoesDoShaft.Sugerir(prumadas);
                ResultadoDaAnalise resultado = Analisar(predio, prumadas, sugerido);
                Assert.Equal(esperado, resultado.Avisos.SingleOrDefault(a => a.Contains("face de pilar")));
                Assert.Equal(esperado == null, AchouLocal(resultado));
                if (esperado == null) continue;

                // A menor largura que a análise aceita e a da face escrita no aviso.
                double noMinimoMm = quantas * TuboMm, naFaceMm = Math.Floor(Math.Max(ladoXMm, ladoYMm));
                bool diminuirResolve = noMinimoMm <= naFaceMm;
                Assert.Equal(diminuirResolve, esperado.Contains("diminua a largura"));
                foreach (double larguraMm in diminuirResolve ? new[] { noMinimoMm, naFaceMm } : new[] { noMinimoMm })
                    Assert.Equal(diminuirResolve,
                        AchouLocal(Analisar(predio, prumadas, new DimensoesDoShaft(larguraMm, sugerido.ProfundidadeMm))));
                if (!diminuirResolve)
                    Assert.Equal(quantas > 1 && AchouLocal(Analisar(predio, Prumadas(1, graus), new DimensoesDoShaft(TuboMm, sugerido.ProfundidadeMm))),
                        esperado.Contains("menos prumadas"));
                AssertMeuPontoResolve(predio, prumadas, graus);
            }
        }

        /// <summary>Na face de 120, o tubo de 160 não cabe nem sozinho, e o de 110, sim. A ventilação não se analisa sem outra: tirar a
        /// de 75 deixa o de 160 no mesmo lugar.</summary>
        [Fact]
        public void TubosDiferentesMandamDividirQuandoUmDelesCabeNaFace()
        {
            foreach (double graus in Giros)
            {
                PavimentoLido predio = Girado(ComPilar(120, 120), graus);
                PrumadaDeEntrada[] tubos = PrumadasDe(new[] { 160.0, 110 }, graus);
                var ventilacao = new PrumadaDeEntrada("CV-1", RedeDaPrumada.Ventilacao, Girado(new Ponto(1000, 1400, 0), graus), 75, 75, null);
                string Aviso(params PrumadaDeEntrada[] prumadas) => Analisar(predio, prumadas, DimensoesDoShaft.Sugerir(prumadas)).Avisos
                    .Single(a => a.Contains("face de pilar"));
                string PedeMais(double sugeridoMm, double encostadosMm) => "A maior face de pilar ou parede tem 120 mm, e o shaft pede " +
                    $"{sugeridoMm} mm: só os tubos encostados já pedem {encostadosMm} mm. Use Meu ponto";

                Assert.Equal(PedeMais(420, 270) + " ou analise menos prumadas por shaft.", Aviso(tubos));
                Assert.True(AchouLocal(Analisar(predio, new[] { tubos[1] }, new DimensoesDoShaft(120, 210))));
                Assert.Equal(PedeMais(260, 160) + ".", Aviso(tubos[0]));
                Assert.Equal(PedeMais(385, 235) + ".", Aviso(tubos[0], ventilacao));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)] // de 50 mm, a parede costuma ser o fechamento de um shaft
        public void SemApoioLidoMandaConferirAFonteOuUsarMeuPonto(bool comParedeFina)
        {
            foreach (double graus in Giros)
            {
                PavimentoLido predio = Girado(comParedeFina
                    ? SoCom(PredioFicticio.Bloco("W8", CategoriaDoPrisma.ParedeLeve, 2000, 6000, 8000, 6050, 0, 3000)) : SoCom(), graus);
                PrumadaDeEntrada[] prumadas = Prumadas(1, graus);
                ResultadoDaAnalise resultado = Analisar(predio, prumadas, DimensoesDoShaft.Sugerir(prumadas));

                Assert.False(AchouLocal(resultado));
                Assert.Contains("Nenhum pilar nem parede de mais de 60 mm foi lido no pavimento analisado: sem apoio, nenhum lugar foi " +
                    "sugerido. Confira os vínculos e o papel de cada um ou use Meu ponto.", resultado.Avisos);
                AssertMeuPontoResolve(predio, prumadas, graus);
                // Com a parede que faltava, os lugares aparecem.
                Assert.True(AchouLocal(Analisar(Girado(SoCom(PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 2000, 6000, 8000, 6061,
                    0, 3000)), graus), prumadas, DimensoesDoShaft.Sugerir(prumadas))));
            }
        }

        /// <summary>A parede em que o shaft encosta, ao longo de X: a face sul dela fica em y = 6000.</summary>
        private static Prisma W1() => PredioFicticio.Bloco("W1", CategoriaDoPrisma.ParedeLeve, 500, 6000, 9500, 6150, 0, 3000);

        /// <summary>O gerador do prédio com a W1 e com a peça X9, que impede a descida ali.</summary>
        private static GeradorDeCandidatos ComPeca(string onde, RegiaoEmPlanta regiao, PrumadaDeEntrada[] prumadas, double graus)
        {
            Prisma Peca(CategoriaDoPrisma categoria, double fundoMm, double topoMm) => new Prisma("X9", categoria, regiao, fundoMm, topoMm);
            PavimentoLido abaixo = onde != NoDeBaixo ? null
                : new PavimentoLido(-3150, 0, new[] { Peca(CategoriaDoPrisma.ParedeEstrutural, -3150, -150) });
            PavimentoLido predio = onde == NaLaje ? PredioFicticio.Com(W1(), Peca(CategoriaDoPrisma.Viga, -600, 0))
                : onde == NoMeio ? PredioFicticio.Com(W1(), Peca(CategoriaDoPrisma.Viga, 1200, 1600)) : PredioFicticio.Com(W1());
            return Gerador(Girado(predio, graus), abaixo == null ? null : Girado(abaixo, graus), prumadas);
        }

        public static IEnumerable<object[]> PecasNaDescida() =>
            from onde in new[] { NaLaje, NoMeio, NoDeBaixo } from quantas in Enumerable.Range(1, 6) select new object[] { onde, quantas };

        /// <summary>A peça atrás do shaft, junto à face do apoio, sai do caminho com mais profundidade: a fila dos tubos vai para a
        /// frente, e a que passa a mm da face pede 2 × (a + 30) + 110. O texto diz o primeiro passo de 50 mm, a partir dos 210 do
        /// sugerido, que chega a isso. A que cruza o shaft ou entra por um lado dele, até a frente, não sai com nenhum tamanho.
        /// Alargar nunca resolve.</summary>
        [Theory]
        [MemberData(nameof(PecasNaDescida))]
        public void PecaQueImpedeADescidaMandaOQueResolve(string onde, int quantas)
        {
            DimensoesDoShaft sugerido = DimensoesDoShaft.Sugerir(Prumadas(quantas));
            double ladoLesteMm = 4000 + sugerido.LarguraMm / 2;
            Ponto[] Atras(double daFaceMm) => PredioFicticio.Retangulo(500, 6000 - daFaceMm, 9500, 6150);
            foreach (double graus in Giros)
                foreach (var (peca, daFaceMm, noTextoM) in new (Ponto[] Peca, double? DaFaceMm, string NoTextoM)[]
                {
                    (Atras(70), 70, "0,31"), (Atras(125), 125, "0,46"), (Atras(300), 300, "0,81"), // pedem 310, 420 e 770
                    (PredioFicticio.Retangulo(3900, 5800, 4100, 6000), 200, "0,61"), // um pilar pequeno, junto à face: pede 570
                    (PredioFicticio.Retangulo(3925, 0, 4075, 8000), null, null), // atravessada
                    (PredioFicticio.Retangulo(ladoLesteMm - 60, 0, ladoLesteMm + 200, 8000), null, null), // ao lado
                })
                {
                    GeradorDeCandidatos gerador = ComPeca(onde, new RegiaoEmPlanta(peca), Prumadas(quantas, graus), graus);
                    string TextoCom(double larguraMm, double profundidadeMm)
                    {
                        LocalDeShaft local = gerador.DoUsuario(Girado(new Ponto(4000, 5895, 0), graus),
                            new DimensoesDoShaft(larguraMm, profundidadeMm));
                        Assert.Equal("W1", local.Apoio);
                        return Texto(gerador, local);
                    }
                    string recusa = $"X9, {onde}, impede a descida. Mude o shaft de lugar";
                    string texto = TextoCom(sugerido.LarguraMm, sugerido.ProfundidadeMm);
                    Assert.Equal(recusa + (daFaceMm.HasValue ? $" ou aumente a profundidade dele para {noTextoM} m." : "."), texto);

                    foreach (double vezes in new[] { 1.5, 2, 3 })
                        Assert.StartsWith(recusa, TextoCom(sugerido.LarguraMm * vezes, sugerido.ProfundidadeMm));
                    if (daFaceMm.HasValue)
                    {
                        double precisaMm = 2 * (daFaceMm.Value + FolgaMm) + TuboMm;
                        Assert.Null(TextoCom(sugerido.LarguraMm, ProfundidadeDoTextoMm(texto).Value));
                        Assert.Null(TextoCom(sugerido.LarguraMm, precisaMm));
                        Assert.StartsWith(recusa, TextoCom(sugerido.LarguraMm, precisaMm - 10));
                    }
                    else
                        for (double maisMm = 50; maisMm <= 800; maisMm += 50)
                            Assert.Equal(recusa + ".", TextoCom(sugerido.LarguraMm, sugerido.ProfundidadeMm + maisMm));
                }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        public void ShaftSoltoSobreAVigaSoSaiDoLugar(int quantas)
        {
            // Sem face em que encostar, o shaft cresce para os dois lados, e a fila dos tubos fica onde está.
            GeradorDeCandidatos gerador = ComPeca(NaLaje, new RegiaoEmPlanta(PredioFicticio.Retangulo(500, 1950, 9500, 2100)),
                Prumadas(quantas), 0);
            DimensoesDoShaft sugerido = DimensoesDoShaft.Sugerir(Prumadas(quantas));
            foreach (double vezes in new[] { 1, 1.5, 2, 4 })
            {
                LocalDeShaft local = gerador.DoUsuario(new Ponto(4000, 2000, 0),
                    new DimensoesDoShaft(sugerido.LarguraMm * vezes, sugerido.ProfundidadeMm * vezes));
                Assert.Null(local.Apoio);
                Assert.Equal("X9, na laje do pavimento, impede a descida. Mude o shaft de lugar.", Texto(gerador, local));
            }
        }

        /// <summary>Vigas em qualquer lugar e direção, contra a varredura das profundidades feita aqui, até 800 mm a mais. Com a
        /// profundidade do texto, o mesmo ponto passa.</summary>
        [Fact]
        public void SoMandaAumentarAProfundidadeQuandoAlgumaResolve()
        {
            var sorteio = new Random(20261225);
            double Entre(double de, double ate) => de + (ate - de) * sorteio.NextDouble();
            var casos = new Dictionary<bool, int> { [true] = 0, [false] = 0 };
            for (int caso = 0; caso < 600; caso++)
            {
                PrumadaDeEntrada[] prumadas = Prumadas(sorteio.Next(1, 7));
                double larguraMm = Entre(120, 400), angulo = caso % 3 == 0 ? 0 : Entre(0, Math.PI); // um terço ao longo da face
                var viga = new LocalDeShaft(new Ponto(4000 + Entre(-600, 600), 6000 - Entre(-200, 500), 0),
                    new Ponto(Math.Cos(angulo), Math.Sin(angulo), 0), new DimensoesDoShaft(4000, larguraMm), null, -1, doUsuario: true);
                GeradorDeCandidatos gerador = ComPeca(NaLaje, new RegiaoEmPlanta(viga.Retangulo), prumadas, 0);
                DimensoesDoShaft sugerido = DimensoesDoShaft.Sugerir(prumadas);
                string TextoCom(double maisMm) => Texto(gerador, gerador.DoUsuario(new Ponto(4000, 5895, 0),
                    new DimensoesDoShaft(sugerido.LarguraMm, sugerido.ProfundidadeMm + maisMm)));

                string texto = TextoCom(0);
                if (texto == null) continue;
                double? noTextoMm = ProfundidadeDoTextoMm(texto);
                bool resolve = Enumerable.Range(1, 80).Any(i => TextoCom(10 * i) == null);
                Assert.True(resolve == noTextoMm.HasValue, $"Caso {caso}: {texto}");
                if (resolve) Assert.Null(TextoCom(noTextoMm.Value - sugerido.ProfundidadeMm));
                casos[resolve]++;
            }
            Assert.True(casos.Values.All(n => n > 50), $"{casos[true]} com saída e {casos[false]} sem");
        }

        /// <summary>Com tubo de 101,6, o shaft sugerido tem 201,6 mm de profundidade. A viga a 125 mm da face pede 2 × 155 + 101,6 =
        /// 411,6, e o primeiro passo que chega lá é 451,6: o texto diz 0,452. Com a parede em frente a 451 mm, os 451,6 ainda caberiam
        /// no 1 mm de contato, e os 452 que o usuário digita, não.</summary>
        [Theory]
        [InlineData(1000, true)]
        [InlineData(451, false)]
        public void AProfundidadeDoTextoEAQueAContaConferiu(double ateAParedeEmFrenteMm, bool cabe)
        {
            PrumadaDeEntrada[] prumadas = PrumadasDe(new[] { 101.6 });
            DimensoesDoShaft sugerido = DimensoesDoShaft.Sugerir(prumadas);
            double emFrenteMm = 6000 - ateAParedeEmFrenteMm;
            GeradorDeCandidatos gerador = Gerador(SoCom(W1(),
                PredioFicticio.Bloco("V9", CategoriaDoPrisma.Viga, 500, 5875, 9500, 6275, -600, 0),
                PredioFicticio.Bloco("W2", CategoriaDoPrisma.ParedeLeve, 500, emFrenteMm - 150, 9500, emFrenteMm, 0, 3000)), null, prumadas);
            string TextoCom(double profundidadeMm)
            {
                LocalDeShaft local = gerador.DoUsuario(new Ponto(4000, 5895, 0), new DimensoesDoShaft(sugerido.LarguraMm, profundidadeMm));
                Assert.Equal("W1", local.Apoio);
                return Texto(gerador, local);
            }

            Assert.Equal("V9, na laje do pavimento, impede a descida. Mude o shaft de lugar" +
                (cabe ? " ou aumente a profundidade dele para 0,452 m." : "."), TextoCom(sugerido.ProfundidadeMm));
            Assert.Equal(cabe ? null : "Ocupado por W2.", TextoCom(452));
        }

        /// <summary>O shaft mais fundo também precisa ficar sob o teto. A passagem entre painéis conta como teto, e a borda da laje,
        /// não. A 5600, o shaft de 201,6 mm ainda fica sob a laje, e o de 452 mm passa dela.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AProfundidadeDoTextoFicaSobOTeto(bool comPassagem)
        {
            Prisma Teto(string referencia, double x0, double y0, double x1, double y1) =>
                PredioFicticio.Bloco(referencia, CategoriaDoPrisma.Laje, x0, y0, x1, y1, 3000, 3150);
            Prisma[] teto = comPassagem
                ? new[]
                {
                    Teto("L1", 0, 0, 10000, 5500), Teto("L2", 0, 6000, 10000, 8000), Teto("L3", 0, 5500, 3700, 6000),
                    Teto("L4", 4300, 5500, 10000, 6000),
                }
                : new[] { Teto("L1", 0, 5600, 10000, 8000) };
            PrumadaDeEntrada[] prumadas = PrumadasDe(new[] { 101.6 });
            GeradorDeCandidatos gerador = Gerador(new PavimentoLido(0, 3150, PredioFicticio.SemLajeDoTeto().Elementos
                .Where(e => e.Referencia != "P1").Concat(teto).Append(W1())
                .Append(PredioFicticio.Bloco("V9", CategoriaDoPrisma.Viga, 500, 5875, 9500, 6275, -600, 0)).ToList()), null, prumadas);
            LocalDeShaft local = gerador.DoUsuario(new Ponto(4000, 5895, 0), DimensoesDoShaft.Sugerir(prumadas));
            Assert.Equal("V9, na laje do pavimento, impede a descida. Mude o shaft de lugar" +
                (comPassagem ? " ou aumente a profundidade dele para 0,452 m." : "."), Texto(gerador, local));
        }

        /// <summary>A mesma ação, na análise inteira: com a profundidade do texto, a face que só tinha recusas recebe um local.</summary>
        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        public void MaisProfundidadeTiraAVigaDoCaminhoNaAnalise(int quantas)
        {
            // Viga sob a parede, 125 mm para dentro do ambiente: pede 2 × (125 + 30) + 110 = 420 mm. De 50 em 50, dos 210 do sugerido,
            // o primeiro que passa disso é 460.
            PavimentoLido predio = SoCom(W1(), PredioFicticio.Bloco("V9", CategoriaDoPrisma.Viga, 500, 5875, 9500, 6275, -600, 0));
            PrumadaDeEntrada[] prumadas = Prumadas(quantas);
            DimensoesDoShaft sugerido = DimensoesDoShaft.Sugerir(prumadas);

            ResultadoDaAnalise antes = Analisar(predio, prumadas, sugerido);
            Assert.DoesNotContain(antes.Locais, l => l.Local.Centro.Y < 6000);
            string texto = Assert.Single(antes.Descartados.Where(l => l.Local.Centro.Y < 6000).Select(TextoDeShafts.DoMotivo).Distinct());
            Assert.Equal("V9, na laje do pavimento, impede a descida. Mude o shaft de lugar ou aumente a profundidade dele para 0,46 m.",
                texto);

            ResultadoDaAnalise depois =
                Analisar(predio, prumadas, new DimensoesDoShaft(sugerido.LarguraMm, ProfundidadeDoTextoMm(texto).Value));
            Assert.Contains(depois.Locais, l => l.Viavel && l.Local.Centro.Y < 6000);
            Assert.DoesNotContain(depois.Descartados, l => l.Local.Centro.Y < 6000 && l.Verificacao.Motivo == MotivoDeDescarte.VigaDoPiso);
        }

        /// <summary>Do pilar em que o shaft encosta, basta a folga da profundidade: o maior diâmetro e 60 mm, para cima ao milímetro.
        /// Com a folga também na largura, o shaft não cabe na face: de 200 mm, para 160 + 2 × 30 = 220; de 250, para 2 × 110 + 3 × 30 =
        /// 310; de 150, para 101,6 + 60 = 161,6.</summary>
        [Theory]
        [InlineData(200, 182, 164, "0,22", 160.0)]
        [InlineData(250, 240, 130, "0,17", 110.0, 110.0)]
        [InlineData(150, 120, 110, "0,162", 101.6)]
        public void PilarAtrasDoTuboMandaSoAProfundidade(double ladoMm, double larguraMm, double profundidadeMm, string noTextoM,
            params double[] externosMm)
        {
            foreach (double graus in Giros)
            {
                PavimentoLido predio = Girado(ComPilar(ladoMm, ladoMm), graus);
                ResultadoDaAnalise Com(double daLarguraMm, double daProfundidadeMm) =>
                    Analisar(predio, PrumadasDe(externosMm, graus), new DimensoesDoShaft(daLarguraMm, daProfundidadeMm));

                ResultadoDaAnalise justo = Com(larguraMm, profundidadeMm);
                Assert.False(AchouLocal(justo));
                string texto = Assert.Single(justo.Descartados.Select(TextoDeShafts.DoMotivo).Distinct());
                Assert.Equal($"P9 fica a menos de 3 cm do tubo. Aumente a profundidade do shaft para {noTextoM} m.", texto);

                ResultadoDaAnalise maisFundo = Com(larguraMm, ProfundidadeDoTextoMm(texto).Value);
                Assert.True(AchouLocal(maisFundo));
                Assert.Empty(maisFundo.Descartados);
                Assert.DoesNotContain(maisFundo.Avisos, a => a.Contains("face de pilar"));

                ResultadoDaAnalise maisLargo = Com(externosMm.Sum() + FolgaMm * (externosMm.Length + 1), externosMm.Max() + 2 * FolgaMm);
                Assert.False(AchouLocal(maisLargo));
                Assert.Contains(maisLargo.Avisos, a => a.Contains("face de pilar"));
            }
        }

        /// <summary>Com 30 mm nas pontas e entre os tubos, na largura e na profundidade, o tubo guarda a folga em qualquer lugar em
        /// que o shaft cabe: são 110n + 30(n + 1) por 170 mm. Com ela numa direção só, a peça da outra continua perto demais. Atrás do
        /// shaft, o pilar só pede a profundidade.</summary>
        [Theory]
        [InlineData(1, "0,17")]
        [InlineData(2, "0,31")]
        [InlineData(3, "0,45")]
        [InlineData(4, "0,59")]
        [InlineData(5, "0,73")]
        [InlineData(6, "0,87")]
        public void TuboPertoDaEstruturaMandaOTamanhoQueGuardaAFolga(int quantas, string larguraM)
        {
            double justaMm = TuboMm * quantas + 10 * (quantas + 1), precisaMm = TuboMm * quantas + FolgaMm * (quantas + 1);
            foreach (double graus in Giros)
            {
                // Os pilares junto à parede ficam atrás do shaft que encosta neles e ao lado do que encosta nela. O P8 avança só 100 mm:
                // mais fundo, o shaft de um tubo o deixaria para trás, mas com 200 mm a mais, no lugar de 40 de largura.
                GeradorDeCandidatos gerador = Gerador(Girado(PredioFicticio.Com(W1(),
                    PredioFicticio.Bloco("P8", CategoriaDoPrisma.Pilar, 2000, 5900, 3200, 6000, 0, 3000),
                    PredioFicticio.Bloco("P9", CategoriaDoPrisma.Pilar, 6000, 4800, 7200, 6000, 0, 3000)), graus), null, Prumadas(quantas, graus));
                IEnumerable<LocalDeShaft> SemFolga(double larguraMm, double profundidadeMm) =>
                    gerador.Gerar(new DimensoesDoShaft(larguraMm, profundidadeMm))
                        .Where(l => gerador.Verificar(l).Motivo == MotivoDeDescarte.SemFolga);

                foreach (var (larguraMm, profundidadeMm) in new[] { (justaMm, 300), (precisaMm + 100, 130), (justaMm, 130) })
                {
                    LocalDeShaft[] perto = SemFolga(larguraMm, profundidadeMm).ToArray();
                    Assert.Equal(larguraMm < precisaMm ? new[] { "P8", "P9" } : new string[0],
                        perto.Where(l => l.Apoio == "W1").Select(l => Texto(gerador, l).Substring(0, 2)).Distinct().OrderBy(p => p));
                    Assert.Equal(profundidadeMm < 170, perto.Any(l => l.Apoio != "W1"));
                    Assert.All(perto, l =>
                    {
                        bool atras = l.Apoio != "W1";
                        Assert.EndsWith(" fica a menos de 3 cm do tubo. " + (atras ? "Aumente a profundidade do shaft para 0,17 m."
                            : $"Um shaft de {larguraM} × 0,17 m ou mais guarda essa folga."), Texto(gerador, l));
                        if (atras) Assert.Null(Texto(gerador, gerador.DoUsuario(l.Centro, new DimensoesDoShaft(larguraMm, 170))));
                        foreach (double vezes in new[] { 1, 1.3 })
                            Assert.Null(Texto(gerador, gerador.DoUsuario(l.Centro, new DimensoesDoShaft(precisaMm * vezes, 170 * vezes))));
                    });
                }
                Assert.Empty(SemFolga(precisaMm, 170));
                Assert.NotEmpty(SemFolga(precisaMm, 130)); // só mais largo
                Assert.NotEmpty(SemFolga(justaMm, 170)); // só mais fundo
            }
        }

        /// <summary>O pilar solto, a 200 mm da parede, fica ao lado do shaft de 300 de profundidade. Com os 170 da folga, o shaft nem
        /// chegaria a ele, mas isso é menos do que há hoje: não se escreve "aumente".</summary>
        [Fact]
        public void ShaftJaFundoNaoMandaAumentarParaMenos()
        {
            GeradorDeCandidatos gerador = Gerador(SoCom(W1(),
                PredioFicticio.Bloco("P7", CategoriaDoPrisma.Pilar, 5000, 5400, 5300, 5800, 0, 3000)), null, Prumadas(1));

            Assert.Equal("P7 fica a menos de 3 cm do tubo. Um shaft de 0,17 × 0,17 m ou mais guarda essa folga.",
                Assert.Single(gerador.Gerar(new DimensoesDoShaft(130, 300)).Where(l => l.Apoio == "W1").Select(l => Texto(gerador, l))
                    .Where(t => t != null).Distinct()));
        }

        /// <summary>A largura digitada já é a da folga, e a parede em frente, a 150 mm do pilar, não deixa o shaft chegar aos 170 de
        /// profundidade: não se escreve "aumente a profundidade".</summary>
        [Fact]
        public void ParedeEmFrenteNaoDeixaMandarSoAProfundidade()
        {
            PavimentoLido predio = SoCom(PredioFicticio.Bloco("P9", CategoriaDoPrisma.Pilar, 5000, 4000, 5300, 4300, 0, 3000),
                PredioFicticio.Bloco("W2", CategoriaDoPrisma.ParedeLeve, 3000, 3700, 7000, 3850, 0, 3000));
            foreach (double graus in Giros)
            {
                GeradorDeCandidatos gerador = Gerador(Girado(predio, graus), null, Prumadas(1, graus));
                LocalDeShaft local = gerador.DoUsuario(Girado(new Ponto(5150, 3935, 0), graus), new DimensoesDoShaft(170, 130));

                Assert.Equal("P9", local.Apoio);
                Assert.Equal("P9 fica a menos de 3 cm do tubo. Um shaft de 0,17 × 0,17 m ou mais guarda essa folga.",
                    Texto(gerador, local));
            }
        }

        private static void AssertMeuPontoResolve(PavimentoLido predio, PrumadaDeEntrada[] prumadas, double graus) => Assert.True(MeuPonto(
            Analisar(predio, prumadas, DimensoesDoShaft.Sugerir(prumadas), Girado(new Ponto(3000, 2000, 0), graus))).Viavel);

        private const string SemTubo = "área sem tubo", NaGrade = "a laje, o forro, viga, pilar, parede estrutural, modelo genérico, " +
            "escada, área sem tubo e shaft aprovado.";

        public static IEnumerable<object[]> OQueAGradeBloqueia() =>
            new[] { "laje", "forro", "viga", "pilar", "parede estrutural", "modelo genérico", "escada", SemTubo }.Select(o => new object[] { o });

        /// <summary>O prédio com uma faixa de 1 m, de fachada a fachada, em que só isto muda.</summary>
        private static PavimentoLido ComFaixa(string oQue)
        {
            Prisma Trecho(string referencia, CategoriaDoPrisma categoria, double x0, double x1, double fundoMm, double topoMm) =>
                PredioFicticio.Bloco(referencia, categoria, x0, 0, x1, 8000, fundoMm, topoMm);
            Prisma NaFaixa(CategoriaDoPrisma categoria, double fundoMm, double topoMm) => Trecho("X9", categoria, 3000, 4000, fundoMm, topoMm);
            return oQue switch
            {
                "laje" => PredioFicticio.Com(Trecho("L1", CategoriaDoPrisma.Laje, 0, 3000, 3000, 3150),
                    Trecho("L2", CategoriaDoPrisma.Laje, 4000, 10000, 3000, 3150)),
                // Colado na laje: 30 cm mais baixo, ainda deixa 160 mm, e o tubo de 110 com as folgas pede 170.
                "forro" => PredioFicticio.Com(Trecho("F1", CategoriaDoPrisma.Forro, 0, 3000, 2500, 2550),
                    NaFaixa(CategoriaDoPrisma.Forro, 3090, 3140), Trecho("F2", CategoriaDoPrisma.Forro, 4000, 10000, 2500, 2550)),
                "viga" => PredioFicticio.Com(NaFaixa(CategoriaDoPrisma.Viga, 2400, 3150)), // 15 cm abaixo do forro
                "pilar" => PredioFicticio.Com(NaFaixa(CategoriaDoPrisma.Pilar, 0, 3000)),
                "parede estrutural" => PredioFicticio.Com(NaFaixa(CategoriaDoPrisma.ParedeEstrutural, 0, 3000)),
                "modelo genérico" => PredioFicticio.Com(NaFaixa(CategoriaDoPrisma.NaoClassificado, 0, 3000)),
                "escada" => PredioFicticio.Com(NaFaixa(CategoriaDoPrisma.Escada, 0, 3000)),
                _ => PredioFicticio.Padrao(), // a área sem tubo vem do pedido
            };
        }

        private static RegiaoEmPlanta SemTuboNaFaixa(string oQue) =>
            oQue == SemTubo ? new RegiaoEmPlanta(PredioFicticio.Retangulo(3000, 0, 4000, 8000)) : null;

        /// <summary>Cada coisa que o texto manda conferir tira a rota sozinha. Sem ela, no mesmo prédio, a rota volta.</summary>
        [Theory]
        [MemberData(nameof(OQueAGradeBloqueia))]
        public void SemRotaMandaConferirOQueFechaOCaminho(string oQue)
        {
            Assert.Contains(oQue, NaGrade);
            const string aConferir = NaGrade + " A busca pode não ver passagem de menos de 27 cm.";
            RegiaoEmPlanta semTubo = SemTuboNaFaixa(oQue), destino = new RegiaoEmPlanta(PredioFicticio.Retangulo(8000, 1000, 9000, 2000));
            PrumadaDeEntrada[] prumadas = Prumadas(1);
            LocalAnalisado AteOShaft(PavimentoLido predio, RegiaoEmPlanta area) =>
                MeuPonto(Analisar(predio, prumadas, DimensoesDoShaft.Sugerir(prumadas), new Ponto(6000, 2000, 0), semTubo: area));
            LocalAnalisado AteODestino(PavimentoLido predio, RegiaoEmPlanta area) =>
                MeuPonto(Analisar(PredioFicticio.Padrao(), prumadas, DimensoesDoShaft.Sugerir(prumadas), new Ponto(1600, 2000, 0),
                    Embaixo(predio), destino, area));

            Assert.Equal("Nenhuma rota de TQ-1 até o shaft. Confira no caminho " + aConferir,
                TextoDeShafts.DoMotivo(AteOShaft(ComFaixa(oQue), semTubo)));
            Assert.Equal("Nenhuma rota do shaft até o destino. Confira no caminho, no pavimento de baixo, " + aConferir,
                TextoDeShafts.DoMotivo(AteODestino(ComFaixa(oQue), semTubo)));
            Assert.True(AteOShaft(PredioFicticio.Padrao(), null).Viavel);
            Assert.True(AteODestino(PredioFicticio.Padrao(), null).Viavel);
        }

        /// <summary>No meio da mesma faixa, a prumada não tem para onde sair: a borda fica a 500 mm, e a folga do tubo pede mais 85.
        /// </summary>
        [Theory]
        [MemberData(nameof(OQueAGradeBloqueia))]
        public void PrumadaPresaMandaConferirOQueAPrende(string oQue)
        {
            var prumadas = new[] { new PrumadaDeEntrada("TQ-1", RedeDaPrumada.Esgoto, new Ponto(3500, 1000, 0), 100, TuboMm, null) };
            ResultadoDaAnalise Com(PavimentoLido predio, RegiaoEmPlanta semTubo) =>
                Analisar(predio, prumadas, DimensoesDoShaft.Sugerir(prumadas), semTubo: semTubo);

            Assert.Equal("Prumada presa, sem espaço livre para o tubo por perto: TQ-1. Confira ali " + NaGrade,
                Assert.Throws<InvalidOperationException>(() => Com(ComFaixa(oQue), SemTuboNaFaixa(oQue))).Message);
            Assert.NotEmpty(Com(PredioFicticio.Padrao(), null).Locais);
        }

        /// <summary>O aviso da prumada que está neste ponto.</summary>
        private static string AvisoDaPartida(PavimentoLido predio, Ponto ponto)
        {
            var prumadas = new[] { new PrumadaDeEntrada("TQ-1", RedeDaPrumada.Esgoto, ponto, 100, TuboMm, null) };
            return Analisar(predio, prumadas, DimensoesDoShaft.Sugerir(prumadas)).Avisos.SingleOrDefault(a => a.Contains("TQ-1"));
        }

        private static string ForaDoLugar(double afastarMm) => "A prumada TQ-1 não tem espaço livre onde está: a folga de 30 mm só " +
            $"fica garantida depois de {afastarMm} mm de rota. Afaste a prumada do obstáculo ou confira o começo da rota no lançamento.";

        /// <summary>O tubo de 110 guarda a folga com o eixo a 55 + 30 = 85 mm da face. A rota parte da célula em frente à prumada, com
        /// o centro a 85,1 mm da face do pilar: de uma prumada a d mm da face, são 85,1 − d.</summary>
        [Theory]
        [InlineData(0, 86)]
        [InlineData(20, 66)]
        [InlineData(19.7, 66)] // 65,4: afastada só 65, ela ficaria a 84,7 da face, e o aviso continuaria
        [InlineData(80, 6)]
        public void PrumadaAfastadaOQueOAvisoDizTiraOAviso(double daFaceMm, double afastarMm)
        {
            PavimentoLido predio = SoCom(PredioFicticio.Bloco("P9", CategoriaDoPrisma.Pilar, 4935.1, 3900, 5235.1, 4200, 0, 3000));
            Ponto A(double mm) => new Ponto(4935.1 - mm, 4050, 0);

            Assert.Equal(ForaDoLugar(afastarMm), AvisoDaPartida(predio, A(daFaceMm)));
            Assert.Null(AvisoDaPartida(predio, A(daFaceMm + afastarMm)));
        }

        /// <summary>Em qualquer lugar da face e em qualquer giro: o centro da célula de partida está a 85 mm ou mais da face, e andar
        /// até ele não afasta mais que andar o mesmo tanto para longe dela.</summary>
        [Fact]
        public void PrumadaAfastadaDaFaceNuncaContinuaComOAviso()
        {
            var sorteio = new Random(20261225);
            foreach (double graus in new[] { 0, 30, 45 })
            {
                PavimentoLido predio = Girado(PredioFicticio.Padrao(), graus);
                for (int caso = 0; caso < 12; caso++)
                {
                    // A face oeste do pilar fica em x = 4850, de y = 3850 a 4150.
                    double daFaceMm = 85 * sorteio.NextDouble(), aoLongoMm = 3850 + 300 * sorteio.NextDouble();
                    string Aviso(double mm) => AvisoDaPartida(predio, Girado(new Ponto(4850 - mm, aoLongoMm, 0), graus));

                    string aviso = Aviso(daFaceMm);
                    double afastarMm = double.Parse(Regex.Match(aviso, @"depois de (\d+) mm").Groups[1].Value);
                    Assert.Equal(ForaDoLugar(afastarMm), aviso);
                    Assert.Null(Aviso(daFaceMm + afastarMm));
                }
            }
        }

        /// <summary>O tubo de 110 pede 220 mm na saída: 80 da descida da curva e a folga do forro. Com menos de 170, as duas folgas,
        /// ele nem entra. Do shaft ao destino são 2,7 m: mais 27 mm.</summary>
        [Theory]
        [InlineData(160, "O tubo não cabe em nenhum destino. ")]
        [InlineData(200, "")]
        public void EntreforroDeBaixoMandaBaixarOForroOuTirarODestino(double entreforroMm, string recusa)
        {
            var destino = new RegiaoEmPlanta(PredioFicticio.Retangulo(8000, 3000, 9000, 4000));
            PrumadaDeEntrada[] prumadas = Prumadas(1);
            ResultadoDaAnalise Com(double lidoMm, RegiaoEmPlanta para) => Analisar(PredioFicticio.Padrao(), prumadas,
                DimensoesDoShaft.Sugerir(prumadas), abaixo: Embaixo(PredioFicticio.Com(Forro(3000 - lidoMm))), destino: para);
            string Texto(double lidoMm, RegiaoEmPlanta para)
            {
                try { return Com(lidoMm, para).Avisos.SingleOrDefault(a => a.Contains("entreforro")); }
                catch (InvalidOperationException recusado) { return recusado.Message; }
            }

            Assert.Equal($"{recusa}O maior entreforro do pavimento de baixo tem {entreforroMm} mm. O tubo de 110 mm precisa de 220 mm na " +
                "saída e de mais 10 mm por metro de rota. Baixe o forro de lá ou tire o destino.", Texto(entreforroMm, destino));
            Assert.Null(Texto(220, destino));
            Assert.Contains(Com(250, destino).Locais, l => l.Viavel);
            Assert.Null(Texto(entreforroMm, null));
            Assert.Contains(Com(entreforroMm, null).Locais, l => l.Viavel);
        }

        /// <summary>O tubo pede na saída o diâmetro e mais 110 mm. O que há vai para baixo e o que ele precisa, para cima: com o
        /// entreforro que o texto escreve, o aviso some. Nos 211,6 do tubo de 101,6, a conta das cotas dá 211,5999…, e só o ruído
        /// falta.</summary>
        [Theory]
        [InlineData(110.004, 220, "220", "220,01")]
        [InlineData(110, 219.996, "219,99", "220")]
        [InlineData(160, 260.03, "260,03", "270")] // 260,03 × 100 dá 26002,999…
        [InlineData(101.6, 211, "211", "211,6")]
        public void EntreforroNaMedidaDoTextoTiraOAviso(double externoMm, double entreforroMm, string tem, string precisa)
        {
            PrumadaDeEntrada[] prumadas = PrumadasDe(new[] { externoMm });
            string Aviso(double lidoMm) => Analisar(PredioFicticio.Padrao(), prumadas, DimensoesDoShaft.Sugerir(prumadas),
                abaixo: Embaixo(PredioFicticio.Com(Forro(3000 - lidoMm))), destino: new RegiaoEmPlanta(
                    PredioFicticio.Retangulo(8000, 3000, 9000, 4000))).Avisos.SingleOrDefault(a => a.Contains("maior entreforro"));

            string aviso = Aviso(entreforroMm);
            Assert.StartsWith($"O maior entreforro do pavimento de baixo tem {tem} mm. O tubo de ", aviso);
            Assert.Contains($" mm precisa de {precisa} mm na saída", aviso);
            Assert.Null(Aviso(double.Parse(precisa, CultureInfo.GetCultureInfo("pt-BR"))));
        }

        /// <summary>O entreforro tem 150 mm, e o tubo de 110 pede 220 na saída: faltam 70, mais a queda dos 4 m de rota. No shaft do
        /// tamanho do tubo, só uma célula serve de chegada.</summary>
        [Theory]
        [InlineData(1, 110)]
        [InlineData(1.01, 111)] // 110,4
        public void ForroNaMedidaDoAvisoTiraOAviso(double declividadePercentual, double rebaixoMm)
        {
            var prumadas = new[] { new PrumadaDeEntrada("TQ-1", RedeDaPrumada.Esgoto, new Ponto(1050, 1050, 0), 100, TuboMm, declividadePercentual) };
            string Aviso(double topoDoForroMm) => MeuPonto(Analisar(PredioFicticio.Com(Forro(topoDoForroMm)), prumadas,
                new DimensoesDoShaft(TuboMm, TuboMm), new Ponto(5050, 1050, 0))).Avisos.SingleOrDefault(a => a.StartsWith("O forro"));

            Assert.Equal($"O forro teria de baixar {rebaixoMm} mm.", Aviso(2850));
            Assert.Null(Aviso(2850 - rebaixoMm));
        }

        /// <summary>O eixo do tubo de 110 parte de 2865 e fica no mínimo 85 mm acima do forro. Com ele em 2800, 30 cm mais baixo, há
        /// 280 mm de queda: a 5%, 5,6 m de rota; a 4%, 7.</summary>
        [Theory]
        [InlineData(5, 5600)]
        [InlineData(4, 7000)]
        public void SemQuedaAteOShaftMandaChegarMaisPerto(double declividadePercentual, double maximoMm)
        {
            foreach (double graus in Giros)
            {
                PrumadaDeEntrada[] prumadas = Prumadas(1, graus, declividadePercentual);
                LocalAnalisado A(double daPrumadaMm, double topoDoForroMm) => MeuPonto(Analisar(
                    Girado(PredioFicticio.Com(Forro(topoDoForroMm)), graus), prumadas, DimensoesDoShaft.Sugerir(prumadas),
                    Girado(new Ponto(1000 + daPrumadaMm, 1000, 0), graus)));

                Assert.Equal("Nenhuma rota com queda encontrada para TQ-1, nem com o forro 30 cm mais baixo. Escolha um lugar mais perto " +
                    "da prumada.", TextoDeShafts.DoMotivo(A(maximoMm + 600, 2800)));
                Assert.True(A(maximoMm - 600, 2800).Viavel);
                Assert.False(A(maximoMm + 600, 2850).Viavel); // com o forro mais alto, falta ainda mais queda
            }
        }

        /// <summary>De cada ponto, uma prumada fica a 4,5 m de rota, e a outra, a 7,4: mais perto de uma é mais longe da outra. No
        /// mesmo shaft nenhum lugar serve; cada uma no seu, os dois servem.</summary>
        [Fact]
        public void SemQuedaComPrumadasDistantesMandaTambemOutroShaft()
        {
            PrumadaDeEntrada Prumada(string nome, double xMm, double yMm, RedeDaPrumada rede = RedeDaPrumada.Esgoto) =>
                new PrumadaDeEntrada(nome, rede, new Ponto(xMm, yMm, 0), 100, TuboMm, 5);
            PrumadaDeEntrada tq1 = Prumada("TQ-1", 500, 500), tq2 = Prumada("TQ-2", 9500, 7500);
            Ponto pertoDaTq1 = new Ponto(4000, 3000, 0), pertoDaTq2 = new Ponto(6000, 5000, 0);
            LocalAnalisado Em(Ponto ponto, params PrumadaDeEntrada[] prumadas) => MeuPonto(
                Analisar(PredioFicticio.Com(Forro(2800)), prumadas, DimensoesDoShaft.Sugerir(prumadas), ponto));
            string SemQueda(string prumada, string acao) =>
                $"Nenhuma rota com queda encontrada para {prumada}, nem com o forro 30 cm mais baixo. {acao}";
            const string outroShaft = "Escolha um lugar mais perto da prumada ou analise-a em outro shaft.";

            Assert.Equal(SemQueda("TQ-2", outroShaft), TextoDeShafts.DoMotivo(Em(pertoDaTq1, tq1, tq2)));
            Assert.Equal(SemQueda("TQ-1", outroShaft), TextoDeShafts.DoMotivo(Em(pertoDaTq2, tq1, tq2)));
            Assert.True(Em(pertoDaTq1, tq1).Viavel);
            Assert.True(Em(pertoDaTq2, tq2).Viavel);
            // A ventilação não tem rota: sem outra prumada para separar, basta chegar mais perto.
            Assert.Equal(SemQueda("TQ-1", "Escolha um lugar mais perto da prumada."),
                TextoDeShafts.DoMotivo(Em(pertoDaTq2, tq1, Prumada("CV-1", 9500, 7500, RedeDaPrumada.Ventilacao))));
        }

        /// <summary>No pavimento de baixo, o forro é o de hoje: em 2550, há 230 mm de queda até o destino, ou 4,6 m de rota a 5%.</summary>
        [Fact]
        public void SemQuedaAteODestinoMandaBaixarOForroOuChegarMaisPerto()
        {
            var destino = new RegiaoEmPlanta(PredioFicticio.Retangulo(9000, 500, 9900, 1500));
            LocalAnalisado A(double doDestinoMm, double topoDoForroMm)
            {
                double xMm = 9000 - doDestinoMm;
                var prumada = new PrumadaDeEntrada("TQ-1", RedeDaPrumada.Esgoto, new Ponto(xMm - 600, 1000, 0), 100, TuboMm, 5);
                return MeuPonto(Analisar(PredioFicticio.Padrao(), new[] { prumada }, DimensoesDoShaft.Sugerir(new[] { prumada }),
                    new Ponto(xMm, 1000, 0), Embaixo(PredioFicticio.Com(Forro(topoDoForroMm))), destino));
            }

            Assert.Equal("Nenhuma rota com queda encontrada até o destino. Baixe o forro do pavimento de baixo ou tente um lugar mais " +
                "perto do destino.", TextoDeShafts.DoMotivo(A(6000, 2550)));
            Assert.True(A(6000, 2550 - 120).Viavel); // 6 m pedem 300 mm: faltavam 70
            Assert.True(A(4000, 2550).Viavel);
            Assert.False(A(6000, 2600).Viavel);
        }

        private static Prisma Forro(double topoMm) =>
            PredioFicticio.Bloco("F1", CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, topoMm - 50, topoMm);
    }
}
