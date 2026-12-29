using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.TravessiasDoDesvioTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O lugar é a prumada inteira: a parte reta acima do desvio, o desvio e a descida abaixo dele contam juntos.</summary>
    public sealed class LugarInteiroTests
    {
        internal static Prisma Viga(int id, double x) => Elemento(CategoriaDoPrisma.Viga, id, x, -400, x + 200, 400, -500, 0);

        // A origem desce em x = 0 e uma viga a para no Tipo 2. A chegada desce em x = 1000, com parede de apoio em todo andar.
        // As lajes têm abertura para as duas. Cada tubo tem 100 mm.
        internal static PredioEmTorre Torre()
        {
            var laje = new Prisma(Laje().Referencia, CategoriaDoPrisma.Laje, new RegiaoEmPlanta(
                PredioFicticio.Retangulo(-2000, -2000, 5000, 5000), new[] { PredioFicticio.Retangulo(-300, -300, 300, 300), PredioFicticio.Retangulo(700, -300, 1300, 300) }), -150, 0);
            Prisma[] doAndar = { laje, Elemento(CategoriaDoPrisma.Viga, 80, 4000, 0, 4200, 2000, -500, 0),
                Elemento(CategoriaDoPrisma.ParedeLeve, 70, 1080, -300, 1230, 300, 0, 2850) };
            return new[] { Tipo3, Tipo2, Primeiro, Terreo }.Aggregate(Padrao(), (t, andar) => t.So(andar, doAndar))
                .Com(Tipo2, Viga(81, -100));
        }

        internal static ClassificacaoDeShaft Classe(PredioEmTorre torre)
        {
            var opcao = Transicao(torre, 50, 8690, descidasDoPredio: true);
            Assert.Equal(SituacaoDaDescida.Para, opcao.Origens[0].Descida.Situacao);
            Assert.True(opcao.Local.Descida.ChegaAoFim);
            return Classificar(opcao);
        }

        private static ClassificacaoDeShaft Classe(params (string Andar, Prisma Peca)[] pecas) =>
            Classe(pecas.Aggregate(Torre(), (t, p) => t.Com(p.Andar, p.Peca)));

        [Fact]
        public void SemMaisNadaOLugarDoDesvioEstaPronto() => Assert.Equal(ClasseDeShaft.Pronto, Classe().Classe);

        // A 20 mm do tubo: na laje de onde a origem sai, acima do desvio, ou no piso do Térreo, dois andares abaixo dele.
        private static readonly (string, Prisma) Acima = (Tipo3, Viga(82, -270)), Abaixo = (Terreo, Viga(83, 730));

        [Fact]
        public void AVigaDeQualquerAndarContaNoLugarDoDesvio()
        {
            foreach (var (viga, onde) in new[] { (Acima, $"viga 82 ({Tipo3})"), (Abaixo, $"viga 83 ({Terreo})") })
            {
                var classe = Classe(viga);
                Assert.Equal((ClasseDeShaft.MudaProjetoDeOutro, "estrutura"), (classe.Classe, classe.QuemResolve));
                Assert.Contains("2 cm", classe.Motivo);
                Assert.Contains(onde, classe.Detalhes);
            }
        }

        [Fact]
        public void OMesmoFatoEmDoisAndaresEUmSoComOsDoisNomes()
        {
            var classe = Classe(Acima, Abaixo);
            string linha = Assert.Single(classe.Detalhes.Split(new[] { Environment.NewLine }, StringSplitOptions.None));
            Assert.Contains(Tipo3, linha);
            Assert.Contains(Terreo, linha);
            Assert.DoesNotContain("E mais", classe.Motivo);
        }

        [Fact]
        public void OPiorFatoDecideEmQualquerAndar()
        {
            // A parede do Primeiro pede só a passagem; a viga de cima, que a estrutura mude.
            var parede = (Primeiro, Elemento(CategoriaDoPrisma.ParedeLeve, 84, 800, -150, 1070, 150, 0, 2850));
            Assert.Equal((ClasseDeShaft.SoPedirOFuro, "arquitetura"), De(Classe(parede)));
            Assert.Equal((ClasseDeShaft.MudaProjetoDeOutro, "estrutura"), De(Classe(parede, Acima)));
            Assert.EndsWith("E mais 1.", Classe(parede, Abaixo).Motivo);
        }

        private static (ClasseDeShaft, string) De(ClassificacaoDeShaft classe) => (classe.Classe, classe.QuemResolve);

        [Fact]
        public void ALajeSemFuroContaOsAndaresDaPrumadaInteira()
        {
            var cheia = new Prisma(Laje().Referencia, CategoriaDoPrisma.Laje,
                new RegiaoEmPlanta(PredioFicticio.Retangulo(-2000, -2000, 5000, 5000)), -150, 0);
            Assert.Contains($"Atravessa laje sem furo em {Tipo3}.", Classe((Tipo3, cheia)).Detalhes);
            Assert.Contains($"Atravessa laje sem furo em {Terreo}.", Classe((Terreo, cheia)).Detalhes);
            Assert.Contains("Atravessa laje sem furo em 2 pavimentos.", Classe((Tipo3, cheia), (Terreo, cheia)).Detalhes);
        }
    }
}
