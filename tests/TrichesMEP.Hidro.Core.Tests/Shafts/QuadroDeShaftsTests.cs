using System;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O alto da lista: o que vale para todos os lugares sai da classe deles e é dito uma vez só.</summary>
    public sealed class QuadroDeShaftsTests
    {
        private static readonly string[] Niveis = { Tipo3, Tipo2, Primeiro, Terreo };

        private static string[] Linhas(ClassificacaoDeShaft classe) =>
            classe.Detalhes.Split(new[] { Environment.NewLine }, StringSplitOptions.None);

        // Três banheiros. Uma viga longe dos shafts em cada laje: a leitura é completa e as três prumadas descem retas.
        internal static PredioEmTorre Retas()
        {
            Prisma longe = Elemento(CategoriaDoPrisma.Viga, 89, 9500, 7000, 9700, 7900, -500, 0);
            return Niveis.Aggregate(Torre(), (t, nivel) => t.Com(nivel, longe));
        }

        // A leitura do Primeiro só trouxe as paredes dos três banheiros: a laje e as vigas faltaram.
        internal static PredioEmTorre SemEstruturaNoPrimeiro(PredioEmTorre torre) => torre.So(Primeiro, new[] { 0.0, 3000, 6000 }.SelectMany(x => new[]
        {
            CenarioDoTipo.Parede((int)x + 11, x, 0, x + 1900, 150), CenarioDoTipo.Parede((int)x + 12, x, 2550, x + 1900, 2700),
            CenarioDoTipo.Parede((int)x + 13, x, 150, x + 150, 2550), CenarioDoTipo.Parede((int)x + 14, x + 1750, 150, x + 1900, 2550)
        }).ToArray());

        // Em cada laje, uma abertura de shaft sob cada um dos lugares que a mesma torre escolheria.
        internal static PredioEmTorre ComAberturas(PredioEmTorre torre)
        {
            var aberturas = Planejar(Pedido(torre)).Locais.Where(l => !l.Lugar.SegundaLinha).Select(l => PredioFicticio.Retangulo(
                l.Local.Centro.X - 350, l.Local.Centro.Y - 350, l.Local.Centro.X + 350, l.Local.Centro.Y + 350)).ToArray();
            return Niveis.Aggregate(torre, (t, nivel) => t.Com(nivel, Laje(aberturas)));
        }

        [Fact]
        public void OPlanoJaDizOQueFaltaAntesDeRefinar()
        {
            var r = Planejar(Pedido(Torre()));
            Assert.Equal(3, r.Quadro.Classificacoes.Count);
            Assert.All(r.Locais.Where(l => !l.Lugar.SegundaLinha), l => Assert.Contains(r.Classificacao(l), r.Quadro.Classificacoes));
            Assert.All(r.Locais.Where(l => l.Lugar.SegundaLinha), l => Assert.Null(r.Classificacao(l)));
            Assert.All(r.Quadro.Classificacoes, c => Assert.Contains("traçado inicial", c.Detalhes));
            Assert.Null(AnalisePorAparelho.Executar(Pedido(Torre()), null, default).Quadro);
        }

        [Fact]
        public void AContaVaiDaPiorClasseParaAMaisLeveSemAsVazias()
        {
            var quadro = Planejar(Pedido(Torre(vigaAte: 1900).Com(Tipo2, Elemento(CategoriaDoPrisma.Forro, 16, 0, 0, 10000, 8000, 2350, 2400))
                .Com(Tipo3, Elemento(CategoriaDoPrisma.Viga, 90, 9500, 7000, 9700, 7900, -500, 0))
                .Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 90, 9500, 7000, 9700, 7900, -500, 0))
                .Com(Terreo, Elemento(CategoriaDoPrisma.Viga, 90, 9500, 7000, 9700, 7900, -500, 0)))).Quadro;
            Assert.Equal(quadro.Classificacoes.Select(c => c.Classe).Distinct().OrderByDescending(c => c), quadro.Contagem.Select(c => c.Key));
            Assert.Equal("1 a conferir · 2 só pedem o furo", quadro.Resumo);
            Assert.Equal("3 prontos", Planejar(Pedido(ComAberturas(Retas()))).Quadro.Resumo);
        }

        [Theory]
        [InlineData(ClasseDeShaft.SemSaida, "1 sem saída", "3 sem saída")]
        [InlineData(ClasseDeShaft.MudaProjetoDeOutro, "1 muda projeto de outro", "8 mudam projeto de outro")]
        [InlineData(ClasseDeShaft.FaltaConferir, "1 a conferir", "3 a conferir")]
        [InlineData(ClasseDeShaft.SoPedirOFuro, "1 só pede o furo", "8 só pedem o furo")]
        [InlineData(ClasseDeShaft.Pronto, "1 pronto", "2 prontos")]
        public void CadaClasseTemOSingularEOPlural(ClasseDeShaft classe, string um, string varios)
        {
            string Contar(int n) => (string)typeof(ClassificacaoDeShaft).GetMethod("Contar", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { classe, n });
            Assert.Equal(um, Contar(1));
            Assert.Equal(varios, Contar(int.Parse(varios.Split(' ')[0])));
        }

        [Fact]
        public void OFuroDeTodosViraUmaLinhaNoAltoENaoContaEmCadaLugar()
        {
            var quadro = Planejar(Pedido(Retas())).Quadro;
            Assert.Equal(new[] { "3 lugares atravessam laje sem furo: peça as passagens à estrutura numa lista só." }, quadro.DeTodos);
            Assert.Empty(quadro.SemLeitura);
            Assert.All(quadro.Classificacoes, c =>
            {
                Assert.Equal(ClasseDeShaft.SoPedirOFuro, c.Classe);
                Assert.Equal("Atravessa laje sem furo em 4 pavimentos. Peça a passagem à estrutura.", c.Motivo);
            });
        }

        [Fact]
        public void APropostaQuePioraOVizinhoNaoERecomendada()
        {
            const BindingFlags internos = BindingFlags.NonPublic | BindingFlags.Instance;
            var plano = Planejar(Pedido(Torre()));
            var estudo = plano.Refinar(null, default);
            var proposta = estudo.Alteracoes.First(a => a.ClassesDepois.All(c => c.Nome != "Chuveiro 3"));
            var aceita = estudo.Aplicar(new[] { proposta });

            // O Chuveiro 3 não muda de lugar. O que os outros desvios fazem em volta é que pode pôr um fato nele.
            QuadroDeShafts Quadro(ResultadoDaAnalise r, string daProposta, string doVizinho) =>
                (QuadroDeShafts)Activator.CreateInstance(typeof(QuadroDeShafts), internos, null, new object[]
                {
                    r.Locais.Where(l => r.Classificacao(l) != null).Select(l => (l.Lugar, RegraDosFatosTests.Com(l.Lugar.Nome,
                        (l.Lugar.Nome == "Chuveiro 3" ? doVizinho : daProposta).Split(' ')))).ToArray()
                }, null);
            string Piora(QuadroDeShafts sem, QuadroDeShafts com)
            {
                typeof(AlteracaoDeShafts).GetMethod("Classificar", internos).Invoke(proposta,
                    new object[] { sem, com, plano.Plano.Escolhidas, aceita.Plano.Escolhidas });
                return proposta.Piora;
            }

            Assert.Equal("Não recomendada: Chuveiro 3 passa de Só pedir o furo para Falta conferir.",
                Piora(Quadro(plano, "LajeSemFuro", "LajeSemFuro"), Quadro(aceita, "LajeSemFuro", "LajeSemFuro TuboNoCaminho")));
            // Os outros saem do andar sem leitura, e a falta passa a ser só dele: nada mudou no caminho dele.
            Assert.Empty(Piora(Quadro(plano, "LajeSemFuro LeituraIncompleta", "LajeSemFuro LeituraIncompleta"),
                Quadro(aceita, "LajeSemFuro", "LajeSemFuro LeituraIncompleta")));
        }

        [Fact]
        public void ALeituraQueFaltaAoPavimentoVaiParaOAltoSemRebaixarNinguem()
        {
            var quadro = Planejar(Pedido(SemEstruturaNoPrimeiro(Retas()))).Quadro;
            Assert.StartsWith("Leitura incompleta em Primeiro. Confira a laje", quadro.SemLeitura);
            Assert.All(quadro.Classificacoes, c =>
            {
                Assert.Equal(ClasseDeShaft.SoPedirOFuro, c.Classe);
                Assert.DoesNotContain("E mais", c.Motivo);
                Assert.Contains(Linhas(c), l => l.StartsWith("Lembrete · Leitura incompleta em Primeiro."));
            });
        }

        [Fact]
        public void NenhumLugarSaiProntoComAlgoSemLeitura()
        {
            var aberto = ComAberturas(Retas());
            var pronto = Planejar(Pedido(aberto)).Quadro;
            Assert.All(pronto.Classificacoes, c => Assert.Equal(ClasseDeShaft.Pronto, c.Classe));
            Assert.Empty(pronto.DeTodos);

            var semLeitura = Planejar(Pedido(SemEstruturaNoPrimeiro(aberto))).Quadro;
            Assert.All(semLeitura.Classificacoes, c =>
            {
                Assert.Equal(ClasseDeShaft.FaltaConferir, c.Classe);
                Assert.StartsWith("Leitura incompleta em Primeiro.", c.Motivo);
            });
            Assert.Contains("Primeiro", semLeitura.SemLeitura);
        }

        /// <summary>Com alguma viga lida a descida não avisa nada, e a laje que faltou não tem como pedir o furo.</summary>
        [Fact]
        public void OPavimentoComVigaESemLajeLidaNaoSaiPronto()
        {
            var torre = SemEstruturaNoPrimeiro(ComAberturas(Retas()))
                .Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 89, 9500, 7000, 9700, 7900, -500, 0));
            Assert.All(Planejar(Pedido(torre)).Quadro.Classificacoes, c =>
            {
                Assert.Equal(ClasseDeShaft.FaltaConferir, c.Classe);
                Assert.StartsWith("Leitura incompleta em Primeiro.", c.Motivo);
            });
        }

        // Só o primeiro banheiro desvia no Tipo 2, e as vigas do teto dele não vieram.
        internal static ResultadoDaAnalise SemVigasSoNoDesvio()
        {
            var torre = Torre(vigaAte: 1900).So(Tipo3, Banheiro().Append(Laje()).ToArray());
            var longe = Elemento(CategoriaDoPrisma.Viga, 90, 9500, 7000, 9700, 7900, -500, 0);
            return Planejar(Pedido(torre.Com(Tipo2, longe).Com(Primeiro, longe).Com(Terreo, longe)));
        }

        [Fact]
        public void ALeituraQueFaltaSoNoCaminhoDeUmLugarContaComoFatoDele()
        {
            var r = SemVigasSoNoDesvio();
            var desvia = r.Classificacao(Origem(r, "Chuveiro 1"));
            Assert.Contains(Linhas(desvia), l => l.StartsWith("Falta conferir · Leitura incompleta em Tipo 2."));
            Assert.All(r.Quadro.Classificacoes.Where(c => c != desvia), c => Assert.DoesNotContain("Leitura incompleta", c.Detalhes));
            Assert.Contains("Leitura incompleta em Tipo 2.", r.Quadro.SemLeitura);
        }
    }
}
