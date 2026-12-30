using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Os tubos de um shaft podem encontrar coisas diferentes na mesma laje. O que um encontra não esconde o do outro.</summary>
    public sealed class LajeMistaTests
    {
        private const string Vazio = "Desce por um vazio grande da laje em ", SemFuro = "Atravessa laje sem furo em ";

        // De 4,5 m², com a borda leste neste X.
        private static Ponto[] PatioAte(double x) => PredioFicticio.Retangulo(x - 1500, 1000, x, 4000);

        private static double XDoEsgoto(DescidaReta descida) => descida.Tubos.Single(t => t.Rede == RedeDaPrumada.Esgoto).Centro.X;

        private static ResultadoDaAnalise Refinado(ResultadoDaAnalise r)
        {
            var estudo = r.Refinar(null, default);
            return estudo.Aplicar(estudo.Alteracoes);
        }

        private static string[] Linhas(ClassificacaoDeShaft classe) =>
            classe.Detalhes.Split(new[] { Environment.NewLine }, StringSplitOptions.None);

        // Onde acontece o fato que começa assim. Nulo sem ele.
        private static string Onde(ClassificacaoDeShaft classe, string fato) => Linhas(classe)
            .Select(l => l.Substring(l.IndexOf(" · ", StringComparison.Ordinal) + 3))
            .SingleOrDefault(l => l.StartsWith(fato, StringComparison.Ordinal))?.Substring(fato.Length).Split('.')[0];

        // O pluvial desce de 11 a 13 cm a leste do esgoto, e cada bolsa tem 60 mm de raio. As outras três lajes do caminho são cheias.
        [Theory]
        [InlineData(-100, "4 pavimentos", null, ClasseDeShaft.SoPedirOFuro)]
        [InlineData(65, "4 pavimentos", Terreo, ClasseDeShaft.FaltaConferir)] // só o esgoto desce pelo pátio
        [InlineData(200, "3 pavimentos", Terreo, ClasseDeShaft.FaltaConferir)]
        public void NaDescidaRetaCadaTuboConta(double doEsgotoABorda, string semFuro, string noVazio, ClasseDeShaft esperada)
        {
            double x = XDoEsgoto(Origem(Planejar(Pedido(QuadroDeShaftsTests.Retas())), "Chuveiro 2").Descida) + doEsgotoABorda;
            var torre = QuadroDeShaftsTests.Retas().Com(Terreo, Laje(PatioAte(x)));
            foreach (double graus in new[] { 0, 90, 37 })
                foreach (int lado in new[] { 1, -1 })
                {
                    var plano = Planejar(Pedido(torre.Movido(p => Girado(new Ponto(lado * p.X, p.Y, 0), graus, default)).Embaralhado(lado)));
                    foreach (var r in new[] { plano, Refinado(plano) })
                    {
                        var linha = Origem(r, "Chuveiro 2");
                        Assert.True(linha.Descida.ChegaAoFim);
                        var classe = r.Classificacao(linha);
                        Assert.Equal((esperada, semFuro, noVazio), (classe.Classe, Onde(classe, SemFuro), Onde(classe, Vazio)));
                    }
                }
        }

        [Theory]
        [InlineData(-100, "4 pavimentos", null, ClasseDeShaft.SoPedirOFuro)]
        [InlineData(65, "4 pavimentos", Terreo, ClasseDeShaft.FaltaConferir)]
        [InlineData(200, "3 pavimentos", Terreo, ClasseDeShaft.FaltaConferir)]
        public void AbaixoDoDesvioCadaTuboContaAntesEDepoisDeRefinar(double doEsgotoABorda, string semFuro, string noVazio,
            ClasseDeShaft refinada)
        {
            // Uma viga no Tipo 2 para o Chuveiro 1. O pátio fica no Térreo, sob a reserva do desvio.
            DescidaReta Reserva(ResultadoDaAnalise r) => r.Plano.Para(Origem(r, "Chuveiro 1")).Local.Descida;
            double x = XDoEsgoto(Reserva(Planejar(Pedido(LugarInteiroTests.TresBanheiros())))) + doEsgotoABorda;
            var plano = Planejar(Pedido(LugarInteiroTests.TresBanheiros().Com(Terreo, Laje(PatioAte(x)))));
            var fim = Refinado(plano);
            Assert.NotEqual(Reserva(plano).Tubos.Select(t => t.Centro), Reserva(fim).Tubos.Select(t => t.Centro));
            // Antes de refinar, todo desvio já falta conferir.
            foreach (var (r, esperada) in new[] { (plano, ClasseDeShaft.FaltaConferir), (fim, refinada) })
            {
                Assert.Equal(x - doEsgotoABorda, XDoEsgoto(Reserva(r)), 3);
                var classe = r.Classificacao(Origem(r, "Chuveiro 1"));
                Assert.Equal((esperada, semFuro, noVazio), (classe.Classe, Onde(classe, SemFuro), Onde(classe, Vazio)));
            }
        }

        private static readonly Dictionary<string, Prisma[]> Lajes = new Dictionary<string, Prisma[]>
        {
            ["inteira"] = new[] { Laje() },
            ["sem laje"] = new Prisma[0],
            // Um tubo no pátio, o do meio na laje e o outro na passagem do shaft.
            ["pátio e passagem"] = new[] { Laje(PatioAte(1180), PredioFicticio.Retangulo(1480, 2300, 1800, 2700)) },
            // Um tubo antes da borda, o do meio na laje e o outro no pátio.
            ["borda e pátio"] = new[] { new Prisma(Laje().Referencia, CategoriaDoPrisma.Laje, new RegiaoEmPlanta(
                PredioFicticio.Retangulo(1180, 0, 10000, 8000), new[] { PredioFicticio.Retangulo(1480, 1000, 3000, 4000) }), -150, 0) },
            // O primeiro tubo sobre um piso que pode ser laje, e os outros no pátio.
            ["pátio e suposta"] = new[] { Laje(PatioAte(1900)),
                Elemento(CategoriaDoPrisma.LajeSuposta, 85, 1000, 2300, 1180, 2700, -150, 0) },
        };

        [Theory]
        [InlineData("inteira", ClasseDeShaft.SoPedirOFuro, new[] { LajeNoShaft.Cheia }, "Atravessa laje sem furo em 4 pavimentos")]
        [InlineData("sem laje", ClasseDeShaft.SoPedirOFuro, new[] { LajeNoShaft.NaoLida },
            "Atravessa laje sem furo em 3 pavimentos|Leitura incompleta em Térreo")]
        [InlineData("pátio e passagem", ClasseDeShaft.FaltaConferir, new[] { LajeNoShaft.Cheia, LajeNoShaft.VazioGrande },
            "Desce por um vazio grande da laje em Térreo|Atravessa laje sem furo em 4 pavimentos")]
        [InlineData("borda e pátio", ClasseDeShaft.MudaProjetoDeOutro,
            new[] { LajeNoShaft.Cheia, LajeNoShaft.ForaDaLaje, LajeNoShaft.VazioGrande }, "Fora da laje (Térreo)|Tubo fora da laje em Térreo|" +
            "Desce por um vazio grande da laje em Térreo|Atravessa laje sem furo em 4 pavimentos")]
        [InlineData("pátio e suposta", ClasseDeShaft.FaltaConferir, new[] { LajeNoShaft.Cheia, LajeNoShaft.VazioGrande },
            "Laje 85 (EST) pode não ser laje em Térreo|Desce por um vazio grande da laje em Térreo|Leitura incompleta em Térreo|" +
            "Atravessa laje sem furo em 4 pavimentos")]
        public void ComTresTubosCadaCoisaApareceUmaVez(string cena, ClasseDeShaft esperada, LajeNoShaft[] lajes, string fatos)
        {
            // O shaft vai de X = 1000 a X = 1750.
            var shaft = new LocalDeShaft(new Ponto(1375, 2490, 0), new Ponto(1, 0, 0), new DimensoesDoShaft(750, 120), null, -1, false);
            var caminho = Padrao().So(Terreo, Banheiro().Concat(Lajes[cena]).ToArray()).Caminho();
            foreach (var eixos in new[] { new[] { 1100.0, 1330, 1640 }, new[] { 1640.0, 1100, 1330 } })
            {
                var linha = new LocalAnalisado(shaft, new VerificacaoDoLocal(MotivoDeDescarte.Nenhum, null, null, new string[0]), new Rota[0],
                    null, new string[0], 0, DescidaReta.Conferir(shaft, eixos.Select(x => new TuboDaDescida(RedeDaPrumada.Esgoto, 100, 101.6,
                        new Ponto(x, 2490, 0))).ToList(), caminho));
                Assert.True(linha.Descida.ChegaAoFim);
                Assert.Equal(lajes, linha.LajesDaDescida().Where(l => l.Pavimento == Terreo).Select(l => l.Laje));
                var classe = CenaDeCadaFatoTests.Reta(linha);
                Assert.Equal(esperada, classe.Classe);
                Assert.Equal(fatos.Split('|'), Linhas(classe).Select(l => l.Split(new[] { " · " }, StringSplitOptions.None).Last().Split('.')[0]));
            }
        }
    }
}
