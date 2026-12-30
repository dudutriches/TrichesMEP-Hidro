using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A reserva do modelo que não tem rota livre diz de quem é o tubo no caminho, nas duas linhas e no alto da lista. Refinar não
    /// esconde nem inventa.</summary>
    public sealed class CruzamentoNoPlanoTests
    {
        internal static ResultadoDaAnalise Movendo(PredioEmTorre torre, string quem, double dx, double dy = 0)
        {
            var pedido = Pedido(torre);
            return Planejar(pedido, Planejar(pedido).Plano.Escolhidas.Select((o, i) => o.Origens[0].Lugar.Nome == quem
                ? NoModelo(o, $"SH-{i + 1:00}", dx: dx, dy: dy) : NoModelo(o, $"SH-{i + 1:00}")).ToArray());
        }

        // No plano e no refinado: a frase no alto da lista e o fato em cada linha, em Sem saída. As outras linhas não têm nada com isso.
        private static void Dizem(ResultadoDaAnalise plano, string noAlto, string acao, params (string Quem, string Texto)[] linhas)
        {
            foreach (var r in new[] { plano, PredioAnalisado.Refinar(plano).Item1 })
            {
                Assert.Equal(noAlto + " " + acao, Assert.Single(r.Plano.Impedimentos));
                foreach (var (quem, texto) in linhas)
                {
                    var classe = r.Classificacao(Origem(r, quem));
                    Assert.Equal(ClasseDeShaft.SemSaida, classe.Classe);
                    Assert.StartsWith(texto + " " + acao, classe.Motivo);
                }
                Assert.Equal(linhas.Length, r.Quadro.Classificacoes.Count(c => c.Classe == ClasseDeShaft.SemSaida));
            }
        }

        /// <summary>Uma reserva em cima da outra: não há volta que sirva às duas.</summary>
        [Theory]
        [InlineData("Chuveiro 1", "Chuveiro 1", "Chuveiro 2", "SH-01 ou SH-02")]
        [InlineData("Chuveiro 2", "Chuveiro 2", "Chuveiro 3", "SH-02 ou SH-03")]
        public void ODesvioQueCruzaODaOutraDizONomeDasDuas(string mudou, string um, string outro, string codigos) =>
            Dizem(Movendo(Torre(), mudou, 3300), $"O desvio de {um} cruza o de {outro} em Tipo 2.", $"Mova {codigos}.",
                (um, $"O desvio cruza o de {outro} em Tipo 2."), (outro, $"O desvio cruza o de {um} em Tipo 2."));

        /// <summary>Os tubos não se tocam, mas os dois furos na laje se sobrepõem.</summary>
        [Fact]
        public void AsReservasNoMesmoLugarDizemONomeDasDuas() =>
            Dizem(Movendo(Torre(), "Chuveiro 1", 2800), "As reservas de Chuveiro 1 e de Chuveiro 2 ocupam o mesmo lugar em Tipo 2.",
                "Mova SH-01 ou SH-02.", ("Chuveiro 1", "A reserva ocupa o lugar da de Chuveiro 2 em Tipo 2."),
                ("Chuveiro 2", "A reserva ocupa o lugar da de Chuveiro 1 em Tipo 2."));

        /// <summary>Só o Chuveiro 1 para na viga. O Chuveiro 2 desce reto e ainda não tem shaft no modelo.</summary>
        [Fact]
        public void AReservaEmCimaDaPrumadaDeOutroDizDeQuemEla() =>
            Dizem(Movendo(Torre(vigaAte: 3000), "Chuveiro 1", 3000, -300), "A reserva de Chuveiro 1 ocupa o lugar da prumada de Chuveiro 2 em Tipo 2.",
                "Mova SH-01.", ("Chuveiro 1", "A reserva ocupa o lugar da prumada de Chuveiro 2 em Tipo 2."),
                ("Chuveiro 2", "A reserva de Chuveiro 1 ocupa o lugar da prumada em Tipo 2."));

        /// <summary>A única passagem entre as vigas do teto é a da prumada do Chuveiro 2.</summary>
        [Fact]
        public void ODesvioPelaPrumadaDeOutroDizDeQuemEla() =>
            Dizem(Movendo(Torre(vigaAte: 3000).Com(Tipo2, NoTeto(90, 4300, -100, 2320), NoTeto(91, 4300, 2660, 8100)), "Chuveiro 1", 4500),
                "O desvio de Chuveiro 1 passa pela prumada de Chuveiro 2 em Tipo 2.",
                "Mova SH-01.", ("Chuveiro 1", "O desvio passa pela prumada de Chuveiro 2 em Tipo 2."),
                ("Chuveiro 2", "O desvio de Chuveiro 1 passa pela prumada em Tipo 2."));

        /// <summary>O Chuveiro 1 desvia em Tipo 2 e desce pela reserva. Um andar abaixo, a única passagem até a reserva do Chuveiro 2 é por
        /// essa descida.</summary>
        [Fact]
        public void ODesvioDeBaixoPelaDescidaDaReservaDeCimaDizDeQuemEla() =>
            Dizem(Movendo(Torre(vigaAte: 3000).Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 89, 3000, 1800, 6000, 2700, -500, 0),
                    NoTeto(90, 1300, -100, 2640), NoTeto(91, 1300, 2960, 8100)), "Chuveiro 2", -3900),
                "O desvio de Chuveiro 2 passa pela prumada de Chuveiro 1 em Primeiro.",
                "Mova SH-01 ou SH-02.", ("Chuveiro 1", "O desvio de Chuveiro 2 passa pela prumada em Primeiro."),
                ("Chuveiro 2", "O desvio passa pela prumada de Chuveiro 1 em Primeiro."));

        /// <summary>Os tubos do próprio desvio, um atrás do outro num corredor em que só cabe um.</summary>
        [Fact]
        public void OsTubosDoMesmoDesvioQueSeCruzamDizemEmQualReserva()
        {
            LocalAnalisado livre = CausaSemPropostaTests.ComServico(1100, 1000),
                origem = CausaSemPropostaTests.ComServico(1100, 1000, CausaSemPropostaTests.SemLugarParaAVolta);
            var (_, reserva) = NoModelo(CausaSemPropostaTests.Planejar(livre.Descida.Caminho, 2500, null, livre).Para(livre), "SH-07");
            var plano = CausaSemPropostaTests.Planejar(origem.Descida.Caminho, 2500, new[] { reserva }, origem);
            Assert.Equal("Os tubos de Chuveiro 1 se cruzam no desvio em Tipo 2. Mova SH-07.", Assert.Single(plano.Impedimentos));
            Assert.DoesNotContain(plano.Pendencias, p => p.StartsWith("Confira a montagem 3D"));
        }

        private static Prisma NoTeto(int id, double x, double y0, double y1) =>
            Elemento(CategoriaDoPrisma.Viga, id, x, y0, x + 200, y1, 1700, 2850);
    }
}
