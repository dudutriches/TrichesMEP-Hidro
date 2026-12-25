using System;
using System.Collections.Generic;
using System.Linq;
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
        private const double TuboMm = 110;
        private static readonly double[] Giros = { 0, 30 };

        private static Ponto Girado(Ponto ponto, double graus)
        {
            double angulo = graus * Math.PI / 180;
            return new Ponto(ponto.X * Math.Cos(angulo) - ponto.Y * Math.Sin(angulo),
                ponto.X * Math.Sin(angulo) + ponto.Y * Math.Cos(angulo), 0);
        }

        private static PavimentoLido Girado(PavimentoLido predio, double graus) => new PavimentoLido(predio.NivelMm, predio.NivelAcimaMm,
            predio.Elementos.Select(e => new Prisma(e.Referencia, e.Categoria,
                new RegiaoEmPlanta(e.Regiao.Contorno.Select(p => Girado(p, graus)).ToArray()), e.FundoMm, e.TopoMm)).ToList());

        private static PrumadaDeEntrada[] Prumadas(int quantas, double graus = 0) => Enumerable.Range(1, quantas)
            .Select(i => new PrumadaDeEntrada("TQ-" + i, RedeDaPrumada.Esgoto, Girado(new Ponto(1000, 800 + 200 * i, 0), graus), 100, TuboMm, null))
            .ToArray();

        private static ResultadoDaAnalise Analisar(PavimentoLido predio, PrumadaDeEntrada[] prumadas, DimensoesDoShaft dimensoes,
            params Ponto[] meusPontos) => AnaliseDeShafts.Executar(new PedidoDeAnalise(predio, null, AlturasInformadas.Nenhuma,
                AlturasInformadas.Nenhuma, prumadas, dimensoes, AnaliseDeShafts.DescidaPadraoMm, new RegiaoEmPlanta[0],
                new RegiaoEmPlanta[0], new RegiaoEmPlanta[0], new ShaftExistente[0], meusPontos, new string[0]), null, CancellationToken.None);

        private static bool AchouLocal(ResultadoDaAnalise resultado) => resultado.Locais.Count + resultado.Descartados.Count > 0;

        /// <summary>O prédio sem o pilar dele e com estes elementos.</summary>
        private static PavimentoLido SoCom(params Prisma[] apoios) =>
            new PavimentoLido(0, 3150, PredioFicticio.Sem("P1").Elementos.Concat(apoios).ToList());

        private static PavimentoLido ComPilar(double ladoXMm, double ladoYMm) =>
            SoCom(PredioFicticio.Bloco("P9", CategoriaDoPrisma.Pilar, 5000, 4000, 5000 + ladoXMm, 4000 + ladoYMm, 0, 3000));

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

        private static void AssertMeuPontoResolve(PavimentoLido predio, PrumadaDeEntrada[] prumadas, double graus) =>
            Assert.True(Assert.Single(Analisar(predio, prumadas, DimensoesDoShaft.Sugerir(prumadas), Girado(new Ponto(3000, 2000, 0), graus))
                .Locais, l => l.Local.DoUsuario).Viavel);
    }
}
