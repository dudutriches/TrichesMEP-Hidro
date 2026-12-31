using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class DesviosSemMontagemTests
    {
        // Do centro à face da bolsa dos joelhos DN 100 que a conferência considera.
        private const double Joelho45Mm = 82.7, Joelho90Mm = 109.8;

        // O tanque do Tipo 3 para numa viga e desvia no Tipo 2, que só tem forro e a estrutura dada.
        private static ResultadoDaAnalise Planejar(int esgoto, int pluvial, params Prisma[] estrutura) =>
            Planejar(DoTanque(estrutura), esgoto, pluvial);

        private static CaminhoDaDescida DoTanque(params Prisma[] estrutura) =>
            Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .So(Tipo2, estrutura.Append(Laje()).Append(Forro(16, 0, 0, 10000, 8000, 2350)).ToArray())
                .Com(Primeiro, estrutura.Where(e => e.Categoria == CategoriaDoPrisma.Pilar)
                    .Append(Elemento(CategoriaDoPrisma.Viga, 89, 0, 0, 2200, 2900, 2500, 3000)).ToArray()).Caminho(Primeiro);

        private static ResultadoDaAnalise Planejar(CaminhoDaDescida caminho, int esgoto, int pluvial, params ShaftExistente[] noPrimeiroAbaixo) =>
            Planejar(caminho, esgoto, pluvial, Array.Empty<ShaftExistente>(), noPrimeiroAbaixo);

        private static ResultadoDaAnalise Planejar(CaminhoDaDescida caminho, int esgoto, int pluvial, IReadOnlyList<ShaftExistente> doTipo,
            IReadOnlyList<ShaftExistente> noPrimeiroAbaixo)
        {
            var pedido = new PedidoPorAparelho(caminho, Array.Empty<(TipoDeAparelho, Ponto)>(),
                450, 120, esgoto, pluvial, doTipo, Array.Empty<Ponto>(),
                new AlturasInformadas(2500, null, false, false), Array.Empty<string>(), Array.Empty<string>());
            var existentes = pedido.Caminho.Pavimentos.Select(p => p == pedido.Caminho.Pavimentos[0]
                ? noPrimeiroAbaixo : Array.Empty<ShaftExistente>()).ToArray();
            return new SessaoDeTransicoes().Planejar(pedido, existentes, null, 80, null, default);
        }

        private static Prisma Pilar(double x0, double y0, double x1, double y1) =>
            Elemento(CategoriaDoPrisma.Pilar, 30, x0, y0, x1, y1, 0, 2850);

        internal static Prisma Forro(int id, double x0, double y0, double x1, double y1, double fundo) =>
            Elemento(CategoriaDoPrisma.Forro, id, x0, y0, x1, y1, fundo, fundo + 50);

        // O plano prefere a face do pilar encostada numa parede estrutural, onde as curvas não cabem.
        private static readonly Prisma[] PilarEntreParedes =
        {
            Pilar(3320, 900, 3880, 1250),
            Elemento(CategoriaDoPrisma.ParedeEstrutural, 31, 3170, 870, 3370, 2800, 0, 2850),
            Elemento(CategoriaDoPrisma.ParedeEstrutural, 32, 4430, 2290, 6310, 2490, 0, 2850)
        };

        private static readonly Prisma ParedeLeveNaCurva =
            Elemento(CategoriaDoPrisma.ParedeLeve, 33, 3050, 650, 3250, 760, 0, 2850);

        private static double Percurso(OpcaoDeTransicao o) => o.Simulacao.Eixos.Sum(e => e.PercursoMm);

        // Curvas de 45° dentro do traçado, joelhos de 90° nas pontas e espaço para as duas peças em cada perna.
        private static void ConferirPecas(EixoDoDesvio eixo)
        {
            var p = eixo.Pontos;
            for (int i = 1; i < p.Count; i++)
            {
                double dx = p[i].X - p[i - 1].X, dy = p[i].Y - p[i - 1].Y, perna = Math.Sqrt(dx * dx + dy * dy);
                double pecas = (i == 1 ? Joelho90Mm : Joelho45Mm) + (i == p.Count - 1 ? Joelho90Mm : Joelho45Mm);
                Assert.True(perna >= pecas - 1e-6, $"A perna {i} tem {perna:0.0} mm e as peças pedem {pecas:0.0} mm.");
                if (i == p.Count - 1) continue;
                double giro = Math.Atan2(p[i + 1].Y - p[i].Y, p[i + 1].X - p[i].X) - Math.Atan2(dy, dx);
                Assert.Equal(45, Math.Abs(Math.IEEERemainder(giro, 2 * Math.PI)) * 180 / Math.PI, 0);
            }
        }

        // A laje mais baixa fica a 8 m, longe do desvio. A outra deixa um degrau entre o tanque e o pilar.
        [Theory]
        [InlineData(2600)]
        [InlineData(2700)]
        public void APartidaTambemPodeUsarACotaSobODegrauLocal(double fundo)
        {
            var plano = Planejar(1, 0, Pilar(4360, 3400, 4860, 3710),
                Elemento(CategoriaDoPrisma.Laje, 62, 1970, 0, 6500, 8000, fundo, 3000),
                Elemento(CategoriaDoPrisma.Laje, 63, 8000, 0, 9800, 8000, 2420, 3000));
            var grade = Assert.Single(Assert.Single(plano.Plano.Escolhidas).Simulacao.Eixos).Pontos;
            var depoisDoDegrau = grade.First(p => p.Z < grade[0].Z - 50);
            var estudo = plano.Refinar(null, default);
            Assert.Empty(estudo.SemMontagem);
            var aplicada = Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas);
            Assert.Equal(0, aplicada.RebaixoMm);
            var eixo = Assert.Single(aplicada.Simulacao.Eixos);
            Assert.Equal(depoisDoDegrau.Z, eixo.Pontos[0].Z, 6);
            Assert.False(aplicada.Simulacao.ComConflito);
            ConferirPecas(eixo);
        }

        [Fact]
        public void OContornoMontaMesmoQuandoAsTentativasSimplesAcabam()
        {
            var plano = Planejar(2, 0, Pilar(4360, 3400, 4860, 3710));
            var estudo = plano.Refinar(null, default);
            Assert.Empty(estudo.SemMontagem);
            var depois = Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas);
            Assert.Equal(2, depois.Simulacao.Eixos.Count);
            Assert.All(depois.Simulacao.Eixos, ConferirPecas);
        }

        [Fact]
        public void SemMontagemNaEscolhidaLevaODesvioParaOutraOpcaoSemBaixarMaisOForro()
        {
            var plano = Planejar(1, 1, PilarEntreParedes);
            var antes = Assert.Single(plano.Plano.Escolhidas);
            var estudo = plano.Refinar(null, default);
            Assert.Empty(estudo.SemMontagem);
            var proposta = Assert.Single(estudo.Alteracoes);
            Assert.Contains("Levar o desvio de Serviço 1 para ", proposta.Motivo);
            Assert.Contains("em Tipo 2, onde cabem as curvas de 45° e 90°.", proposta.Motivo);
            Assert.DoesNotContain("Reposicionar os tubos", proposta.Motivo);
            Assert.DoesNotContain("O desvio sai de", proposta.Motivo);
            Assert.DoesNotContain("Aviso", proposta.Motivo);

            var depois = Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas);
            Assert.NotEqual(antes.Local.Local.Centro, depois.Local.Local.Centro);
            Assert.True(depois.Local.Descida.ChegaAoFim);
            Assert.True(depois.RebaixoMm <= antes.RebaixoMm);
            Assert.InRange(Percurso(depois), 0, Percurso(antes) + 1000);
            Assert.All(depois.Simulacao.Eixos, ConferirPecas);
            // Recusar a proposta devolve o plano inicial.
            Assert.Same(plano, estudo.Aplicar(Array.Empty<AlteracaoDeShafts>()));
        }

        // Sem o pluvial, a chegada do plano fica mais perto e a única que monta passa do limite.
        internal static ResultadoDaAnalise SemMontagem() => Planejar(1, 0, PilarEntreParedes);

        [Fact]
        public void NaoTrocaODesvioPorOutroMaisDeUmMetroMaiorEDizQualFicouSemMontagem()
        {
            var plano = SemMontagem();
            var estudo = plano.Refinar(null, default);
            Assert.Empty(estudo.Alteracoes);
            Assert.Equal("1 desvio sem montagem com curvas de 45° e 90° · Serviço 1. Refaça o traçado deste desvio.", estudo.SemMontagem);
            Assert.Same(plano, estudo.Aplicar(estudo.Alteracoes));
        }

        [Fact]
        public void FicaSemMontagemQuandoAUnicaOpcaoQueMontaBaixariaMaisOForro()
        {
            // As duas faces em que as curvas cabem ficam sob um forro mais alto, e os tubos passariam por baixo dele.
            var plano = Planejar(1, 1, PilarEntreParedes.Append(Forro(17, 3900, 0, 10000, 8000, 2600))
                .Append(Forro(18, 3380, 1250, 3900, 8000, 2600)).ToArray());
            Assert.Equal(0, Assert.Single(plano.Plano.Escolhidas).RebaixoMm);
            var estudo = plano.Refinar(null, default);
            Assert.Empty(estudo.Alteracoes);
            Assert.Equal("1 desvio sem montagem com curvas de 45° e 90° · Serviço 1. Refaça o traçado deste desvio.", estudo.SemMontagem);
        }

        /// <summary>O tanque para no Primeiro, onde as curvas não cabem. No Tipo 2 cabem, mas a descida passa pela bancada do Primeiro.</summary>
        private static PredioEmTorre TorreEmQueATrocaMudaDeAndar(string daBancada = Primeiro) => Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .Com(Tipo2, PilarEntreParedes[0], Forro(16, 0, 0, 10000, 8000, 2350))
                .Com(Primeiro, PilarEntreParedes.Append(Forro(16, 0, 0, 10000, 8000, 2350)).ToArray())
                .Com(daBancada, Peca(TipoDePeca.Bancada, 3100, 700, 4300, 1600, 77))
                .Com(Terreo, PilarEntreParedes[0], Elemento(CategoriaDoPrisma.Viga, 89, 0, 0, 2200, 2900, 2500, 3000));

        /// <summary>A outra opção do refinamento foi calculada com o shaft aprovado no lugar: nenhum traçado entra nele.</summary>
        [Fact]
        public void AOutraOpcaoDoRefinamentoContornaOShaftAprovado()
        {
            var livre = Planejar(TorreEmQueATrocaMudaDeAndar().Caminho(), 1, 0);
            var estudo = livre.Refinar(null, default);
            var tubo = Assert.Single(Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas).Simulacao.Eixos).Pontos;
            var noMeio = ShaftAprovadoNoCaminhoTests.NoMeio(tubo);
            Assert.True(ShaftAprovadoNoCaminhoTests.Entra(tubo, noMeio));

            var plano = Planejar(TorreEmQueATrocaMudaDeAndar().Caminho(), 1, 0,
                new ShaftExistente("SH-01", SituacaoDoShaft.Aprovado, noMeio.Contorno));
            estudo = plano.Refinar(null, default);
            foreach (var resultado in new[] { plano, estudo.Aplicar(estudo.Alteracoes) })
            {
                var opcao = Assert.Single(resultado.Plano.Escolhidas);
                if (opcao.Indice == 0) Assert.False(ShaftAprovadoNoCaminhoTests.Entra(opcao.Simulacao.Eixos[0].Pontos, noMeio));
            }
            Assert.Equal(0, Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas).Indice);
        }

        /// <summary>O aviso é do andar em que o desvio está em cada resultado, e não do andar de onde ele saiu.</summary>
        [Theory]
        [InlineData(Primeiro)]
        [InlineData(Tipo2)]
        public void OAvisoDoAndarAcompanhaODesvioQueMudaDeAndar(string comForroAlto)
        {
            const string aviso = "Em parte do pavimento, o forro fica acima do fundo da laje: confira as alturas.";
            var plano = Planejar(TorreEmQueATrocaMudaDeAndar().Com(comForroAlto, Forro(61, 12000, 5000, 13000, 7500, 2840),
                Elemento(CategoriaDoPrisma.Laje, 62, 12000, 5000, 13000, 7500, 2850, 3000)).Caminho(), 1, 0);
            var estudo = plano.Refinar(null, default);
            foreach (var (resultado, andar) in new[] { (plano, Primeiro), (estudo.Aplicar(estudo.Alteracoes), Tipo2) })
            {
                Assert.Equal(andar, Assert.Single(resultado.Plano.Escolhidas).Local.Descida.Caminho.Analisado.Nome);
                Assert.Equal(andar == comForroAlto ? new[] { $"{andar} · {aviso}" } : Array.Empty<string>(),
                    resultado.Plano.Pendencias.Where(p => p.Contains(aviso)));
            }
        }

        [Fact]
        public void QuandoATrocaMudaDeAndarOMotivoDizOsDoisAndaresAParadaEOsAvisosNovos()
        {
            var plano = Planejar(TorreEmQueATrocaMudaDeAndar().Caminho(), 1, 0);
            Assert.False(Assert.Single(plano.Plano.Escolhidas).Antecipada);
            var estudo = plano.Refinar(null, default);
            string motivo = Assert.Single(estudo.Alteracoes).Motivo;
            Assert.Contains("em Tipo 2, onde cabem as curvas de 45° e 90°.", motivo);
            Assert.Contains("O desvio sai de Primeiro e vai para Tipo 2, antes da parada em Primeiro.", motivo);
            Assert.EndsWith("Aviso novo · bancada 77 (ARQ) (Primeiro).", motivo);
            Assert.True(Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas).Antecipada);
        }

        [Fact]
        public void APropostaMostraAClasseAntesEDepoisESoERecomendadaQuandoNaoPiora()
        {
            // No Tipo 2 as curvas cabem, mas a reserva passa a descer pela bancada dele. Antes, ela só começava no Primeiro.
            var pior = Planejar(TorreEmQueATrocaMudaDeAndar(daBancada: Tipo2).Caminho(), 1, 0);
            var estudo = pior.Refinar(null, default);
            var proposta = Assert.Single(estudo.Alteracoes);
            Assert.Equal(ClasseDeShaft.FaltaConferir, Assert.Single(proposta.ClassesAntes).Classe);
            var depois = Assert.Single(proposta.ClassesDepois);
            Assert.Equal((ClasseDeShaft.MudaProjetoDeOutro, "arquitetura"), (depois.Classe, depois.QuemResolve));
            Assert.Equal("Não recomendada: Serviço 1 passa de Falta conferir para Muda projeto de outro.", proposta.Piora);
            Assert.Empty(Assert.Single(estudo.Classificacoes(pior)).Alternativa);
            // A mesma classe, com os mesmos fatos, que a seleção mostra ao marcar a proposta.
            Assert.Equal(Assert.Single(estudo.Classificacoes(estudo.Aplicar(estudo.Alteracoes))).Detalhes, depois.Detalhes);

            var igual = Planejar(1, 1, PilarEntreParedes);
            estudo = igual.Refinar(null, default);
            proposta = Assert.Single(estudo.Alteracoes);
            Assert.True(Assert.Single(proposta.ClassesDepois).Classe <= Assert.Single(proposta.ClassesAntes).Classe);
            Assert.Empty(proposta.Piora);
            Assert.Contains(proposta.Nome, Assert.Single(estudo.Classificacoes(igual)).Alternativa);
        }

        [Fact]
        public void VoltarAUmAndarNaoRefazAsAlturasDele()
        {
            // O refinamento alterna de andar entre as opções de uma mesma origem.
            const BindingFlags internos = BindingFlags.Instance | BindingFlags.NonPublic;
            var tipo = typeof(SessaoDeTransicoes).Assembly.GetType("TrichesMEP.Hidro.Core.Shafts.RodadaDeTransicoes", true);
            var rodada = tipo.GetConstructors(internos).Single().Invoke(new object[] { null });
            var noNivel = tipo.GetMethod("NoNivel", internos);
            var informadas = new AlturasInformadas(2500, null, false, false);
            object Alturas(int indice, CaminhoDaDescida caminho)
            {
                var grades = noNivel.Invoke(rodada, new object[] { indice, caminho, informadas, 80.0 });
                return grades.GetType().GetProperty("Alturas", internos).GetValue(grades);
            }
            var inteiro = Padrao().Caminho();
            var restante = new CaminhoDaDescida(inteiro.Pavimentos[0], inteiro.Pavimentos.Skip(1).ToList(), inteiro.Saida, inteiro.AreasSemTubo);
            var antes = Alturas(0, inteiro);
            Assert.NotSame(antes, Alturas(1, restante));
            Assert.Same(antes, Alturas(0, inteiro));
        }

        [Fact]
        public void DepoisDeTentarEFalharOMotivoPedeOutroTracadoEAParedeFicaNosDetalhes()
        {
            var plano = Planejar(1, 0, PilarEntreParedes.Append(ParedeLeveNaCurva).ToArray());
            var estudo = plano.Refinar(null, default);
            Assert.Empty(estudo.Alteracoes);
            var classe = Assert.Single(estudo.Classificacoes(plano));
            Assert.Equal(ClasseDeShaft.FaltaConferir, classe.Classe);
            Assert.StartsWith("Sem montagem com curvas de 45° e 90°. Refaça o traçado deste desvio.", classe.Motivo);
            Assert.Contains("Confira curvas e bolsas em Parede 33", classe.Detalhes);
            Assert.DoesNotContain("traçado inicial", classe.Detalhes);
        }

        [Fact]
        public void ComPropostaDeMontagemOMotivoDoPlanoInicialContinuaSendoAParede()
        {
            var plano = Planejar(1, 1, PilarEntreParedes.Append(ParedeLeveNaCurva).ToArray());
            var estudo = plano.Refinar(null, default);
            Assert.Single(estudo.Alteracoes);
            var classe = Assert.Single(estudo.Classificacoes(plano));
            Assert.Contains("passa pelo lugar", classe.Detalhes);
            Assert.StartsWith("Curva ou bolsa em parede leve no meio do caminho.", classe.Motivo);
        }

        // Os shafts do plano no modelo, como a 1.0.5 os inseria, afastados para o lado da fila de tubos, que continua dentro deles.
        private static ResultadoDaAnalise ComShaftsAfastados(CaminhoDaDescida caminho, int esgoto, int pluvial, double afastadoMm)
        {
            var doTipo = Planejar(caminho, esgoto, pluvial).Locais.Where(l => !l.Lugar.SegundaLinha).Select((l, i) =>
            {
                Ponto u = l.Local.Direcao, centro = l.Local.Centro;
                var tubos = l.Descida.Tubos;
                double passo = afastadoMm * Math.Sign(tubos.Sum(t => (t.Centro.X - centro.X) * u.X + (t.Centro.Y - centro.Y) * u.Y));
                return new ShaftExistente($"SH-{i + 1:00}", SituacaoDoShaft.Sugerido,
                    l.Local.Retangulo.Select(p => new Ponto(p.X + passo * u.X, p.Y + passo * u.Y, 0)).ToList());
            }).ToList();
            return Planejar(caminho, esgoto, pluvial, doTipo, Array.Empty<ShaftExistente>());
        }

        /// <summary>Três tubos quase enchem o shaft. No do modelo, fora do lugar, ainda cabe a fila do plano, mas não as bolsas.</summary>
        [Theory]
        [InlineData(0, false)]
        [InlineData(60, false)]
        [InlineData(100, true)]
        public void QuandoSoOShaftForaDoLugarImpedeAMontagemALinhaDizQualEOQueFazer(double afastadoMm, bool impede)
        {
            foreach (double graus in new[] { 0, 90, 37 })
                foreach (int lado in new[] { 1, -1 })
                {
                    var caminho = ReservasProntasTests.Torre().Movido(p => Girado(new Ponto(lado * p.X, p.Y, 0), graus, default)).Caminho();
                    // Sem nenhum shaft no modelo. No prédio espelhado a 37°, as curvas não cabem nem assim.
                    bool montaLivre = Planejar(caminho, 1, 2).Refinar(null, default).SemMontagem.Length == 0;
                    Assert.True(montaLivre || graus == 37);
                    var plano = ComShaftsAfastados(caminho, 1, 2, afastadoMm);
                    var classes = plano.Refinar(null, default).Classificacoes(plano);
                    Assert.Equal(3, classes.Count);
                    Assert.All(classes, c =>
                    {
                        string codigo = plano.Locais.Single(l => !l.Lugar.SegundaLinha && l.Lugar.Nome == c.Nome).Verificacao.JaInserido;
                        string linha = !montaLivre ? "Sem montagem com curvas de 45° e 90°. Refaça o traçado deste desvio." : !impede ? null :
                            $"Sem montagem com curvas de 45° e 90° dentro de {codigo}, que ocupa só parte do lugar proposto. " +
                            $"Ajuste {codigo} ao lugar proposto e analise de novo, ou refaça o traçado deste desvio. " +
                            $"O centro dele está a {afastadoMm} mm do centro do lugar proposto.";
                        Assert.Equal(linha == null ? Array.Empty<string>() : new[] { "Falta conferir · " + linha },
                            c.Detalhes.Split(new[] { Environment.NewLine }, StringSplitOptions.None).Where(d => d.Contains("Sem montagem")));
                    });
                }
        }

        /// <summary>Com o shaft no lugar, as curvas também não cabem: mandar movê-lo não resolveria.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(60)]
        [InlineData(100)]
        [InlineData(150)]
        public void OShaftForaDoLugarNaoLevaACulpaQuandoAsCurvasNaoCabemDeQualquerJeito(double afastadoMm)
        {
            var plano = ComShaftsAfastados(DoTanque(PilarEntreParedes), 1, 0, afastadoMm);
            var classe = Assert.Single(plano.Refinar(null, default).Classificacoes(plano));
            Assert.StartsWith("Sem montagem com curvas de 45° e 90°. Refaça o traçado deste desvio.", classe.Motivo);
            Assert.DoesNotContain("SH-01", classe.Detalhes);
        }
    }
}
