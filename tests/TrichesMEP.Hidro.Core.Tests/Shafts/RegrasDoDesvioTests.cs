using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Uma cena por regra: onde a reserva do desvio não pode cair e o que a classe tem de dizer. O tanque do Tipo 3 desce reto
    /// até a viga e desvia ali.</summary>
    public sealed class RegrasDoDesvioTests
    {
        private static readonly PredioEmTorre SemViga = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310));

        private static PredioEmTorre ComViga(string andar) =>
            SemViga.Com(andar, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0));

        internal static ResultadoDaAnalise Planejar(PredioEmTorre torre, params (int, ShaftExistente)[] reservas) =>
            ReservasProntasTests.Planejar(Pedido(torre.Caminho()), reservas);

        private static PedidoPorAparelho Pedido(CaminhoDaDescida caminho) => new PedidoPorAparelho(caminho,
            Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, 0, Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(),
            new AlturasInformadas(2500, null, false, false), Array.Empty<string>(), Array.Empty<string>());

        private static ClassificacaoDeShaft Classe(PredioEmTorre torre)
        {
            var (final, estudo) = PredioAnalisado.Refinar(Planejar(torre));
            return Assert.Single(estudo.Classificacoes(final));
        }

        private static bool SeSobrepoem(IReadOnlyList<Ponto> a, IReadOnlyList<Ponto> b) =>
            MedidasPorAmostra.Malha(a, 1).Any(p => MedidasPorAmostra.Dentro(p, b));

        [Fact]
        public void AReservaDoDesvioNaoCaiEmVaga()
        {
            var livre = Assert.Single(Planejar(ComViga(Tipo2)).Plano.Escolhidas);
            string andar = livre.Local.Descida.Caminho.Analisado.Nome;
            var reserva = livre.Local.Local.Retangulo;
            var depois = Planejar(ComViga(Tipo2).ComVaga(andar, new RegiaoEmPlanta(reserva))).Plano.Escolhidas;
            Assert.NotEmpty(depois);
            Assert.DoesNotContain(depois, o => o.Indice == livre.Indice && SeSobrepoem(o.Local.Local.Retangulo, reserva));
        }

        // A abertura da laje fica ao lado, do outro lado de uma divisória fina que vai até o teto.
        [Fact]
        public void AReservaDoTanqueNaoAtravessaADivisoriaParaUsarAAbertura()
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2210, 1500, 2410))
                .Com(Tipo3, Laje(PredioFicticio.Retangulo(1400, 1150, 1750, 2030)),
                    Elemento(CategoriaDoPrisma.ParedeLeve, 45, 150, 2050, 1750, 2100, 0, 2850))
                .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 800, 1900, 2700, -500, 0));
            var final = PredioAnalisado.Refinar(Planejar(torre)).Item1;
            Assert.Single(final.Plano.Escolhidas);
            Assert.All(final.Locais.First().Local.Retangulo, p => Assert.True(p.Y > 2100));
        }

        // Marcar uma vaga na janela não relê o modelo: o andar é o mesmo, e a sessão tem os desvios dele guardados.
        [Fact]
        public void AVagaMarcadaDepoisRefazODesvioGuardado()
        {
            var sessao = new SessaoDeTransicoes();
            var antes = ComViga(Tipo2).Caminho();
            ResultadoDaAnalise Analisar(CaminhoDaDescida c) => sessao.Planejar(Pedido(c),
                c.Pavimentos.Select(_ => (IReadOnlyList<ShaftExistente>)new ShaftExistente[0]).ToArray(), null, 80, null, default);
            var livre = Assert.Single(Analisar(antes).Plano.Escolhidas);
            var vaga = new RegiaoEmPlanta(livre.Local.Local.Retangulo);
            var depois = new CaminhoDaDescida(antes.Analisado, antes.Pavimentos.Select((p, i) => new PavimentoDaDescida(p.Nome, p.Pavimento,
                p.AreasSemShaft, i < livre.Indice ? p.Vagas : new[] { vaga }, p.Pecas)).ToList(), antes.Saida, antes.AreasSemTubo);
            var nova = Assert.Single(Analisar(depois).Plano.Escolhidas);
            Assert.False(SeSobrepoem(nova.Local.Local.Retangulo, livre.Local.Local.Retangulo));
        }

        [Fact]
        public void ADescidaDoDesvioNaoEntraEmShaftAprovadoDoAndarDeBaixo()
        {
            var livre = Assert.Single(Planejar(ComViga(Tipo2)).Plano.Escolhidas);
            var reserva = livre.Local.Local.Retangulo;
            var aprovado = new ShaftExistente("SH-09", SituacaoDoShaft.Aprovado, reserva);
            var depois = Planejar(ComViga(Tipo2), (livre.Indice + 1, aprovado)).Plano.Escolhidas;
            Assert.NotEmpty(depois);
            Assert.DoesNotContain(depois, o => o.Indice <= livre.Indice && SeSobrepoem(o.Local.Local.Retangulo, reserva));
        }

        [Fact]
        public void OTuboRetoAMenosDeTresCentimetrosDaVigaPedeConferenciaEmCorte()
        {
            Assert.Equal(ClasseDeShaft.SoPedirOFuro, Classe(SemViga).Classe);
            var linha = Planejar(SemViga).Locais.First();
            double y = linha.Descida.Tubos.Min(t => t.Centro.Y - t.ExternoMm / 2) - 20, x = linha.Local.Centro.X;
            var perto = Classe(SemViga.Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, x - 900, y - 200, x + 900, y, -500, 0)));
            Assert.Equal(ClasseDeShaft.MudaProjetoDeOutro, perto.Classe);
            Assert.Contains("Confira em corte", perto.Motivo);
        }

        // O desvio cruza o Primeiro sem parede no caminho e sobre um forro lido. A viga longe dali completa a leitura do teto: só as lajes
        // decidem a classe.
        private static PredioEmTorre ComDesvioLivre => SemViga.So(Primeiro, Laje(),
            Elemento(CategoriaDoPrisma.Viga, 89, 0, 1300, 2700, 2700, -500, 0),
            Elemento(CategoriaDoPrisma.ParedeLeve, 22, 3300, 1000, 4800, 1150, 0, 2850),
            Elemento(CategoriaDoPrisma.Forro, 40, 0, 0, 10000, 8000, 2500, 2550))
            .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 90, 9000, 0, 9200, 8000, -500, 0))
            .Com(Terreo, Elemento(CategoriaDoPrisma.ParedeLeve, 22, 3300, 1000, 4800, 1150, 0, 2850));

        [Theory]
        [InlineData(Tipo3)]
        [InlineData(Tipo2)]
        [InlineData(Primeiro)]
        [InlineData(Terreo)]
        public void OFuroSemEspacoParaABolsaEmQualquerAndarPedeConfirmacaoDaEstrutura(string apertada)
        {
            // Nos outros andares, a laje tem um furo largo em volta de cada tubo do desvio já refinado. Neste, o furo só deixa passar o
            // tubo, de 51 mm de raio. A bolsa tem 56 mm.
            var desvio = Assert.Single(PredioAnalisado.Refinar(Planejar(ComDesvioLivre)).Item1.Plano.Escolhidas);
            Ponto[][] Furos(double meio) => desvio.Simulacao.Eixos.SelectMany(e => new[] { e.Pontos[0], e.Pontos[e.Pontos.Count - 1] })
                .Select(p => PredioFicticio.Retangulo(p.X - meio, p.Y - meio, p.X + meio, p.Y + meio)).ToArray();
            var torre = ComDesvioLivre;
            foreach (string andar in new[] { Tipo3, Tipo2, Primeiro, Terreo })
                torre = torre.Com(andar, Laje(Furos(andar == apertada ? 53 : 500)));
            // Só nele. O furo largo dos outros é outro fato, o do vazio grande.
            Assert.Contains($"Atravessa laje sem furo em {apertada}. Peça a passagem à estrutura.", Classe(torre).Detalhes);
        }

        [Theory]
        [InlineData(Tipo3)]
        [InlineData(Tipo2)]
        [InlineData(Primeiro)]
        [InlineData(Terreo)]
        public void ALajeQueSoAArquiteturaMostraFicaPorConferir(string andar)
        {
            var suposta = new Prisma(Laje().Referencia, CategoriaDoPrisma.LajeSuposta, Laje().Regiao, -150, 0);
            var classe = Classe(ComDesvioLivre.Com(andar, suposta));
            Assert.Equal(ClasseDeShaft.FaltaConferir, classe.Classe);
            Assert.StartsWith($"{suposta.Referencia} pode não ser laje em {andar}. Confirme com a estrutura.", classe.Motivo);
        }
    }
}
