using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.TravessiasDoDesvioTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O que falta para o shaft existir: a classe é a do pior fato do lugar, e nenhum dos outros some.</summary>
    public sealed class FatosDoShaftTests
    {
        private static string[] Linhas(ClassificacaoDeShaft classe) =>
            classe.Detalhes.Split(new[] { Environment.NewLine }, StringSplitOptions.None);

        [Fact]
        public void OLugarMostraOPiorFatoEDizQuantosOutrosHa()
        {
            // A parede do meio só é atravessada pelo tubo reto. A laje do teto continua com a abertura.
            var classe = Classificar(Transicao(SemContato(Parede("Parede 7", 450)), -153.5, 8500));
            Assert.Equal(ClasseDeShaft.MudaProjetoDeOutro, classe.Classe);
            Assert.Equal("Muda projeto de outro · arquitetura", classe.Titulo);
            Assert.Equal($"Baixa o forro 154 mm em {Tipo2} e ainda pede 20 mm para abraçadeiras. Combine com a arquitetura. E mais 1.", classe.Motivo);
            var linhas = Linhas(classe);
            Assert.StartsWith("Muda projeto de outro · arquitetura · Baixa o forro 154 mm", linhas[0]);
            Assert.Equal("Só pedir o furo · O desvio atravessa parede leve. Combine a passagem com a arquitetura.", linhas[1]);
        }

        [Fact]
        public void OQueValeParaTodosNaoContaEntreOsFatosDoLugar()
        {
            // Sem as aberturas, as duas lajes pedem o furo. O forro continua sendo o único fato só do lugar.
            var classe = Classificar(Transicao(SemContato().Com(Tipo3, Laje()).Com(Tipo2, Laje()), -153.5, 8500));
            Assert.Equal(ClasseDeShaft.MudaProjetoDeOutro, classe.Classe);
            Assert.DoesNotContain("E mais", classe.Motivo);
            Assert.Contains(Linhas(classe), l => l.StartsWith("Lembrete · Atravessa laje sem furo em 2 pavimentos. Peça a passagem à estrutura."));
        }

        /// <summary>O piso da arquitetura vale para todos. O furo na laje também, mas foi ele que decidiu a classe.</summary>
        [Fact]
        public void EMaisContaAsLinhasQueNaoSaoLembrete()
        {
            var classe = RegraDosFatosTests.Com("Chuveiro 1", "SobreParedeFina", "PisoDaArquitetura", "LajeSemFuro");
            Assert.EndsWith("E mais 1.", classe.Motivo);
            Assert.Equal(new[] { "Só pedir o furo", "Só pedir o furo", "Lembrete" },
                Linhas(classe).Select(l => l.Split(new[] { " · " }, StringSplitOptions.None)[0]));
        }

        [Fact]
        public void SoOForroLidoMudaAArquitetura()
        {
            var peDireito = new AlturasInformadas(2600, null, false, false);
            Prisma Forro(double x0, double x1, double topo) =>
                Elemento(CategoriaDoPrisma.Forro, 16, x0, -500, x1, 500, topo - 50, topo);

            var suposto = Classificar(Transicao(SemContato(), -153.5, 8500), peDireito);
            Assert.Equal(ClasseDeShaft.FaltaConferir, suposto.Classe);
            Assert.StartsWith($"Forro não lido no ponto crítico do desvio em {Tipo2}. Meça o forro nesse trecho.", suposto.Motivo);
            Assert.Contains("Pelo pé-direito informado, o tubo passaria ", suposto.Detalhes);
            // Nem a nota do traçado, que fecha os detalhes, manda baixar o forro que ninguém leu.
            Assert.DoesNotContain("Baixa o forro", suposto.Detalhes);
            Assert.StartsWith($"{Tipo2} · ", Linhas(suposto).Last());
            Assert.Contains($"Forro não lido no ponto crítico do desvio em {Tipo2}. Pelo pé-direito informado", Linhas(suposto).Last());

            var lido = Classificar(Transicao(SemContato(Forro(-500, 2000, 2600)), -153.5, 8500), peDireito);
            Assert.Equal((ClasseDeShaft.MudaProjetoDeOutro, "arquitetura"), (lido.Classe, lido.QuemResolve));
            Assert.DoesNotContain("não lido", lido.Detalhes);

            // O pior ponto é suposto, mas o trecho lido também baixa: 8700 - 8650 - 80 na prumada, mais a queda até x = 300.
            var osDois = Classificar(Transicao(SemContato(Forro(-500, 300, 2650)), -153.5, 8500), peDireito);
            Assert.Equal(ClasseDeShaft.MudaProjetoDeOutro, osDois.Classe);
            Assert.StartsWith("Baixa o forro ", osDois.Motivo);
            Assert.EndsWith("E mais 1.", osDois.Motivo);
            Assert.Contains("Forro não lido no ponto crítico", osDois.Detalhes);
        }

        [Fact]
        public void SoACurvaNoMeioDoCaminhoPedeConferencia()
        {
            // O shaft se apoia na parede da partida: a curva que sai dele passa por ela como o tubo reto.
            var apoio = Parede("Parede do shaft", 0, y: 55);
            var naPartida = Transicao(SemContato(apoio), 50, 8500);
            Assert.Equal(1, TravessiasDoDesvio.Conferir(naPartida).CurvasEmParede);
            Assert.Equal(ClasseDeShaft.SoPedirOFuro, Classificar(naPartida).Classe);
            Assert.DoesNotContain("no meio do caminho", Classificar(naPartida).Detalhes);

            var virada = new Ponto(1000, 900, 8600);
            var noMeio = Transicao(SemContato(Parede("Parede do quarto", 960, y: 950)), 50, 8500, virada);
            var classe = Classificar(noMeio);
            Assert.Equal(ClasseDeShaft.FaltaConferir, classe.Classe);
            Assert.StartsWith("Curva ou bolsa em parede leve no meio do caminho. Confira o espaço", classe.Motivo);
            Assert.Contains("Parede do quarto", classe.Detalhes);
        }
    }
}
