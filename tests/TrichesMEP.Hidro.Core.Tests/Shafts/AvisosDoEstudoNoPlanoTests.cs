using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O que a análise do andar avisa não se perde quando o plano faz a mesma conta.</summary>
    public sealed class AvisosDoEstudoNoPlanoTests
    {
        private const string SemEspaco = "não tem espaço livre onde está";
        internal static readonly Ponto Partida = new Ponto(1375, 2490, 0);

        /// <summary>A prumada desce por cima deste pilar do Tipo 2 e sai de dentro dele.</summary>
        internal static readonly Prisma Pilar = Elemento(CategoriaDoPrisma.Pilar, 5, 1150, 2430, 1650, 2700, 0, 2850);

        private static Prisma Apoio(double x) => Elemento(CategoriaDoPrisma.ParedeLeve, 22, x, 1000, x + 1500, 1150, 0, 2850);

        internal static PredioEmTorre Torre(params Prisma[] noTipo2) =>
            Padrao().So(Tipo2, noTipo2.Append(Laje()).Append(Apoio(2600)).ToArray());

        [Fact]
        public void PrumadaQueNasceDentroDaPecaAvisaNoPlano()
        {
            var origem = OrigemParada.De(Torre(Pilar).Caminho(Tipo2), 1, Partida);
            var opcao = OrigemParada.Planejar(new[] { origem }).Para(origem);
            Assert.Contains("A prumada Esgoto, ponto 1 " + SemEspaco, Assert.Single(opcao.Local.Avisos, a => a.Contains(SemEspaco)));

            var livre = OrigemParada.De(Torre().Caminho(Tipo2), 1, Partida);
            Assert.DoesNotContain(OrigemParada.Planejar(new[] { livre }).Para(livre).Local.Avisos, a => a.Contains(SemEspaco));
        }

        /// <summary>O aviso conta na escolha: o andar de cima, com o tubo livre desde o começo, vence por um percurso pouco maior.</summary>
        [Fact]
        public void OAvisoDaPartidaContaNaOrdemDoPlano()
        {
            LocalAnalisado Origem(params Prisma[] noPrimeiro) => OrigemParada.De(Torre().So(Tipo2, Laje(), Apoio(3100))
                .So(Primeiro, noPrimeiro.Append(Laje()).Append(Apoio(2600)).ToArray()).Caminho(Primeiro), 1, Partida, pavimentosVencidos: 2);
            var livre = Origem();
            Assert.Equal(1, OrigemParada.Planejar(new[] { livre }).Para(livre).Indice);
            var presa = Origem(Pilar);
            Assert.Equal(0, OrigemParada.Planejar(new[] { presa }).Para(presa).Indice);
        }

        /// <summary>O que vale para o andar inteiro sai uma vez no plano, com o nome dos andares que têm desvio.</summary>
        [Fact]
        public void OAvisoDoAndarSaiUmaVezEComONomeDele()
        {
            // O forro que passa do fundo da laje deixa as alturas do andar em dúvida.
            var torre = Torre(Elemento(CategoriaDoPrisma.Forro, 60, 6000, 5000, 9000, 7500, 2840, 2900));
            var caminho = torre.Caminho(Tipo2);
            var origens = new[] { OrigemParada.De(caminho, 1, Partida), OrigemParada.De(caminho, 2, new Ponto(6000, 3000, 0)) };
            var plano = OrigemParada.Planejar(origens);
            Assert.Equal(2, plano.Escolhidas.Count);
            Assert.StartsWith(Tipo2 + " · ", Assert.Single(plano.Pendencias, p => p.Contains("o forro fica acima do fundo da laje")));
        }
    }
}
