using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;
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

        // Leitura completa e forro lido. A viga do Tipo 2 para só o Chuveiro 1.
        internal static PredioEmTorre TresBanheiros()
        {
            var longe = Elemento(CategoriaDoPrisma.Viga, 90, 9500, 7000, 9700, 7900, -500, 0);
            return ReservasProntasTests.Torre(vigaAte: 1900).Com(Tipo2, Elemento(CategoriaDoPrisma.Forro, 16, 0, 0, 10000, 8000, 2350, 2400))
                .Com(Tipo3, longe).Com(Primeiro, longe).Com(Terreo, longe);
        }

        /// <summary>A reserva do Chuveiro 1 entrou no Tipo 2, e depois apareceu uma viga embaixo dela, no Primeiro.</summary>
        internal static ResultadoDaAnalise ReservaQuePara(params (int Nivel, ShaftExistente Shaft)[] outras)
        {
            var antes = Planejar(Pedido(TresBanheiros()));
            var opcao = antes.Plano.Para(Origem(antes, "Chuveiro 1"));
            Ponto c = opcao.Local.Local.Centro;
            var torre = TresBanheiros().Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 97, c.X - 300, c.Y - 300, c.X + 300, c.Y + 300, -500, 0));
            var r = Planejar(Pedido(torre), outras.Prepend(NoModelo(opcao, "SH-10")).ToArray());
            Assert.Equal(SituacaoDaDescida.Para, r.Plano.Para(Origem(r, "Chuveiro 1")).Local.Descida.Situacao);
            return r;
        }

        /// <summary>A segunda reserva da mesma descida, como a transição que parte da primeira a grava.</summary>
        internal static (int Nivel, ShaftExistente Shaft) Continuacao(string andar, string de = "Chuveiro 1",
            SituacaoDoShaft situacao = SituacaoDoShaft.Sugerido)
        {
            var r = Planejar(Pedido(ReservasProntasTests.Torre()));
            var opcao = r.Plano.Para(Origem(r, de));
            var primeira = TubosDaTransicao.DoPlano(opcao).Identidade(null);
            var pavimentos = opcao.Origens[0].Descida.Caminho.Pavimentos.ToList();
            int nivel = pavimentos.FindIndex(p => p.Nome == andar);
            double nivelMm = pavimentos[nivel].Pavimento.NivelMm;
            return (nivel, new ShaftExistente("SH-11", situacao, PredioFicticio.Retangulo(8500, 7000, 8950, 7200),
                new IdentidadeDoShaft(2, primeira.TipoMm, nivelMm, primeira.Atende), nivelMm));
        }

        private static ResultadoDaAnalise Refinado(ResultadoDaAnalise r)
        {
            var estudo = r.Refinar(null, default);
            return estudo.Aplicar(estudo.Alteracoes);
        }

        [Fact]
        public void ODesvioQueNaoChegaASaidaDeixaOLugarSemSaida()
        {
            var plano = ReservaQuePara();
            foreach (var r in new[] { plano, Refinado(plano) })
            {
                var linha = Origem(r, "Chuveiro 1");
                var classe = r.Classificacao(linha);
                Assert.Equal(ClasseDeShaft.SemSaida, classe.Classe);
                Assert.StartsWith("O desvio não chega à saída. ", classe.Motivo);
                Assert.Contains("Reto até o teto: Primeiro (viga 97).", classe.Detalhes);
                Assert.StartsWith("Sem saída\nO desvio não chega à saída.", TextoDaDescida.MotivoNaLista(linha, r));
                Assert.Contains("Sem saída: O desvio não chega à saída.", TextoDeShafts.DasObservacoes(linha, r));
                Assert.StartsWith("1 sem saída · ", r.Quadro.Resumo);
            }
        }

        [Fact]
        public void AReservaQueContinuaADescidaPedeConferenciaDela()
        {
            var r = Refinado(ReservaQuePara(Continuacao(Primeiro)));
            var classe = r.Classificacao(Origem(r, "Chuveiro 1"));
            Assert.Equal(ClasseDeShaft.FaltaConferir, classe.Classe);
            Assert.StartsWith("A descida continua na reserva SH-11. Confira nela o caminho até a saída.", classe.Motivo);
            Assert.Contains("Reto até o teto: Primeiro (viga 97).", classe.Detalhes);

            // Abaixo da parada, de outro aparelho ou descartada, ela não continua esta descida.
            foreach (var outra in new[] { Continuacao(Terreo), Continuacao(Primeiro, "Chuveiro 2"),
                Continuacao(Primeiro, situacao: SituacaoDoShaft.Descartado) })
            {
                var sem = ReservaQuePara(outra);
                Assert.Equal(ClasseDeShaft.SemSaida, sem.Classificacao(Origem(sem, "Chuveiro 1")).Classe);
            }
        }
    }
}
