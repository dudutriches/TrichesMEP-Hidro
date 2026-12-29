using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    public sealed class ReservaNaLajeTests
    {
        private static PredioEmTorre Torre(bool capa = true)
        {
            // A abertura no teto do Tipo 2 fica ao lado da reserva original.
            var nervuras = Laje(PredioFicticio.Retangulo(900, 2380, 1300, 2600));
            var torre = Padrao()
                .Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0));
            if (!capa) return torre.Com(Tipo3, nervuras);
            return torre.Com(Tipo3, new Prisma(nervuras.Referencia, CategoriaDoPrisma.Laje, nervuras.Regiao, -150, -50),
                Elemento(CategoriaDoPrisma.Laje, 2, 0, 0, 10000, 8000, -50, 0));
        }

        private static PedidoPorAparelho Pedido(PredioEmTorre torre, params ShaftExistente[] existentes) =>
            new PedidoPorAparelho(torre.Caminho(), Array.Empty<(TipoDeAparelho, Ponto)>(), 450, 120, 1, 1,
                existentes, Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());

        private static IReadOnlyList<ShaftExistente>[] SemReservas(PedidoPorAparelho pedido) =>
            pedido.Caminho.Pavimentos.Select(p => (IReadOnlyList<ShaftExistente>)Array.Empty<ShaftExistente>()).ToArray();

        private static ResultadoDaAnalise Analisar(PedidoPorAparelho pedido) =>
            AnaliseDasTransicoes.Executar(pedido, SemReservas(pedido), null, 80, null, default);

        private static ResultadoDaAnalise Planejar(PedidoPorAparelho pedido) =>
            new SessaoDeTransicoes().Planejar(pedido, SemReservas(pedido), null, 80, null, default);

        internal static PredioEmTorre CantosBloqueados() => Padrao()
            .Com(Tipo3, Peca(TipoDePeca.Tanque, 850, 1250, 1050, 1450))
            .Com(Tipo3, Elemento(CategoriaDoPrisma.Viga, 96, 0, 0, 1900, 850, -500, 0),
                Elemento(CategoriaDoPrisma.Viga, 97, 0, 1800, 1900, 2700, -500, 0));

        [Fact]
        public void RefinaTransicaoQueContornaParedeDeElevadorEPromoveClassificacao()
        {
            var pilar = Elemento(CategoriaDoPrisma.Pilar, 15, 5500, 2000, 6000, 2800, 0, 2850);
            var parede = Elemento(CategoriaDoPrisma.ParedeEstrutural, 14, 2850, 700, 3050, 3700, 0, 2850);
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .So(Tipo2, Laje(), parede, pilar, Elemento(CategoriaDoPrisma.Forro, 16, 0, 0, 10000, 8000, 2350, 2400))
                // Uma viga longe em cada laje: sem nenhuma, o andar do desvio conta como leitura incompleta.
                .Com(Tipo3, Elemento(CategoriaDoPrisma.Viga, 90, 9500, 7000, 9700, 7900, -500, 0))
                .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 90, 9500, 7000, 9700, 7900, -500, 0))
                .Com(Primeiro, pilar, Elemento(CategoriaDoPrisma.Viga, 89, 0, 0, 2200, 2900, 2500, 3000))
                .ComAreaSemShaft(Tipo2, Regiao(2300, 0, 3800, 8000));
            var pedido = new PedidoPorAparelho(torre.Caminho(Primeiro), Array.Empty<(TipoDeAparelho, Ponto)>(),
                450, 120, 1, 0, Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(),
                new AlturasInformadas(2500, null, false, false), Array.Empty<string>(), Array.Empty<string>());
            var plano = Planejar(pedido);
            var antes = Assert.Single(plano.Plano.Escolhidas);
            var estudo = plano.Refinar(null, default);
            var inicial = Assert.Single(estudo.Classificacoes(plano));
            Assert.Equal(ClasseDeShaft.FaltaConferir, inicial.Classe);
            Assert.Contains("As bolsas e os ângulos do traçado inicial ainda não foram conferidos.", inicial.Detalhes);

            Assert.Single(estudo.Alteracoes);
            var final = estudo.Aplicar(estudo.Alteracoes);
            var depois = Assert.Single(final.Plano.Escolhidas);
            Assert.Equal(ClasseDeShaft.SoPedirOFuro, Assert.Single(estudo.Classificacoes(final)).Classe);
            Assert.Equal(antes.Local.Local.Apoio, depois.Local.Local.Apoio);
            var eixo = Assert.Single(depois.Simulacao.Eixos);
            Assert.True(eixo.Pontos.Count >= 4);
            Assert.DoesNotContain(eixo.Pontos.Zip(eixo.Pontos.Skip(1), (a, b) => parede.Regiao.Cobre(a, b, 60)), bate => bate);
        }

        [Fact]
        public void BuscaForaDosCantosSemTrocarASelecaoAteOAplicar()
        {
            var plano = Planejar(Pedido(CantosBloqueados()));
            Assert.True(plano.PodeBuscarAlternativas);
            var anterior = plano.Refinar(null, default);
            var estudo = plano.BuscarAlternativas(null, default);
            var nova = Assert.Single(estudo.Alteracoes);
            Assert.True(nova.RecuperaDescida);
            Assert.Contains("Serviço 1", nova.Motivo);
            Assert.Empty(Assert.Single(anterior.Classificacoes(plano)).Alternativa);
            Assert.Equal(ClasseDeShaft.SemSaida, Assert.Single(estudo.Classificacoes(plano)).Classe);
            Assert.NotEmpty(Assert.Single(estudo.Classificacoes(plano)).Alternativa);
            Assert.Throws<ArgumentException>(() => anterior.Aplicar(estudo.Alteracoes));
            Assert.Throws<ArgumentException>(() => estudo.Classificacoes(Planejar(Pedido(CantosBloqueados()))));
            var aceito = estudo.Aplicar(estudo.Alteracoes);
            var reta = Assert.Single(aceito.Locais, l => !l.Lugar.SegundaLinha);
            Assert.True(reta.Descida.ChegaAoFim);
            Assert.Empty(reta.Descida.DeFora);
            Assert.InRange(reta.Local.Centro.Y, 850, 1800);
            Assert.NotEqual(ClasseDeShaft.SemSaida, aceito.Classificacao(reta).Classe);
            Assert.Contains("Sem lugar: 0.", aceito.Resumo);
            Assert.DoesNotContain(aceito.Avisos, a => a.StartsWith("Serviço 1:"));
            Assert.Same(estudo, aceito.BuscarAlternativas(null, default));
            Assert.Same(plano, aceito.Refinar(null, default).Aplicar(Array.Empty<AlteracaoDeShafts>()));
            Assert.Equal(SituacaoDaDescida.NaoDesce, plano.Locais[0].Descida.Situacao);
            var inserido = aceito.ComInseridos(new Dictionary<LocalAnalisado, string> { [reta] = "S01" });
            Assert.False(inserido.PodeBuscarAlternativas);
            Assert.Equal(aceito.AlteracoesAceitas, inserido.AlteracoesAceitas);
            Assert.Equal(estudo.Conferencia(aceito), estudo.Conferencia(inserido));
        }

        [Theory]
        [InlineData(145, true)]
        [InlineData(155, false)]
        public void RecusaVigaQueDeixaPassarOTuboMasAtingeABolsa(double limite, bool cabe)
        {
            // Os eixos das duas paredes laterais ficam a 210 mm da borda. O tubo tem raio de 50,8 mm e a bolsa pede 60 mm.
            var torre = CantosBloqueados().Com(Tipo3,
                Elemento(CategoriaDoPrisma.Viga, 98, 0, 850, limite, 1800, -500, 0),
                Elemento(CategoriaDoPrisma.Viga, 99, 1900 - limite, 850, 1900, 1800, -500, 0));
            var plano = Planejar(Pedido(torre));
            var estudo = plano.BuscarAlternativas(null, default);
            Assert.Equal(cabe, estudo.Alteracoes.Any(a => a.RecuperaDescida));
        }

        [Theory]
        [InlineData(90, 40, 0)]
        [InlineData(70, 0, 1)]
        public void AfastaAChegadaDaAlternativaSomenteSeLiberarACurva(int recuo, int ajuste, int curvas)
        {
            var torre = CantosBloqueados().Com(Tipo2,
                Elemento(CategoriaDoPrisma.Viga, 99, 0, 780, 1900, 1870, -500, 0),
                Elemento(CategoriaDoPrisma.ParedeLeve, 14, 1750 + recuo, 150, 1900 + recuo, 2550, 0, 2850));
            var busca = Planejar(Pedido(torre)).BuscarAlternativas(null, default);
            var opcao = Assert.Single(busca.Aplicar(busca.Alteracoes).Plano.Escolhidas);
            var parede = TravessiasDoDesvio.Conferir(opcao);
            Assert.Equal(1, parede.Travessias);
            Assert.Equal(curvas, parede.CurvasEmParede);
            Assert.Equal(ajuste, opcao.Local.Descida.Tubos.First().Centro.X - opcao.Local.Local.Centro.X, 5);
            Assert.Equal(0, opcao.RebaixoMm);
            Assert.False(opcao.Simulacao.ComConflito);
        }

        [Fact]
        public void RecuperaAPrimeiraLajeComDesvioNoAndarDeBaixo()
        {
            var torre = CantosBloqueados().Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 99, 0, 780, 1900, 1870, -500, 0),
                DesviosSemMontagemTests.Forro(61, 12000, 5000, 13000, 7500, 2840),
                Elemento(CategoriaDoPrisma.Laje, 62, 12000, 5000, 13000, 7500, 2850, 3000));
            var plano = Planejar(Pedido(torre));
            var estudo = plano.BuscarAlternativas(null, default);
            var final = estudo.Aplicar(estudo.Alteracoes);
            var opcao = Assert.Single(final.Plano.Escolhidas);
            var origem = Assert.Single(opcao.Origens);
            Assert.Same(opcao, final.Plano.Para(origem));
            Assert.Contains(origem, final.Locais);
            Assert.Equal(SituacaoDaDescida.Para, origem.Descida.Situacao);
            Assert.False(opcao.Simulacao.ComConflito);
            Assert.True(opcao.Local.Descida.ChegaAoFim);
            Assert.NotEqual(ClasseDeShaft.SemSaida, final.Classificacao(origem).Classe);
            Assert.Empty(plano.Plano.Escolhidas);
            Assert.Contains(final.Plano.Pendencias, p => p.Contains("pé-direito de 2,50 m"));
            // Só a alternativa passa pelo Tipo 2: o aviso dele vem com ela.
            const string doAndar = "Tipo 2 · Em parte do pavimento, o forro fica acima do fundo da laje: confira as alturas.";
            Assert.DoesNotContain(doAndar, plano.Plano.Pendencias);
            Assert.Contains(doAndar, final.Plano.Pendencias);
            Assert.DoesNotContain(final.Plano.Pendencias, p => p.Contains("Grupos bloqueados"));
        }

        [Fact]
        public void ODesvioDaAlternativaContornaOShaftAprovado()
        {
            var pedido = Pedido(CantosBloqueados().Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 99, 0, 780, 1900, 1870, -500, 0)));
            IReadOnlyList<Ponto> Tubo(params ShaftExistente[] aprovados)
            {
                var existentes = SemReservas(pedido);
                existentes[0] = aprovados;
                var estudo = new SessaoDeTransicoes().Planejar(pedido, existentes, null, 80, null, default).BuscarAlternativas(null, default);
                return Assert.Single(Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas).Simulacao.Eixos).Pontos;
            }
            var livre = Tubo();
            var noMeio = ShaftAprovadoNoCaminhoTests.NoMeio(livre);
            Assert.True(ShaftAprovadoNoCaminhoTests.Entra(livre, noMeio));
            Assert.False(ShaftAprovadoNoCaminhoTests.Entra(Tubo(new ShaftExistente("SH-01", SituacaoDoShaft.Aprovado, noMeio.Contorno)), noMeio));
        }

        /// <summary>O pilar do Primeiro alonga o desvio na parada, e mesmo assim a prumada nova não é desviada um andar antes.</summary>
        [Fact]
        public void AAlternativaSegueRetaAteAParadaMesmoComPercursoMaior()
        {
            var torre = CantosBloqueados().So(Primeiro, Laje(), Elemento(CategoriaDoPrisma.Viga, 99, 0, 780, 1900, 1870, -500, 0),
                Elemento(CategoriaDoPrisma.ParedeLeve, 11, 150, 0, 1750, 150, 0, 2850),
                Elemento(CategoriaDoPrisma.Pilar, 5, 1400, 450, 2000, 600, 0, 2850));
            var busca = Planejar(Pedido(torre)).BuscarAlternativas(null, default);
            var opcao = Assert.Single(busca.Aplicar(busca.Alteracoes).Plano.Escolhidas);
            Assert.Equal(2, opcao.Origens[0].Descida.Vencidos);
            Assert.False(opcao.Antecipada);
        }

        [Theory]
        [InlineData(2900, 100, 2200, true)]
        [InlineData(2900, 0, 2200, true)]
        [InlineData(4300, 100, 2200, false)]
        [InlineData(4300, 0, 2200, false)]
        [InlineData(2900, 0, 2500, false)] // até o fundo da viga do teto
        [InlineData(2900, 0, 2850, false)] // até o fundo da laje
        public void LimitaOAlcanceDoChuveiroMesmoAlemDoBox(double fimDaViga, double baseDoBox, double topoDoBox, bool alcanca)
        {
            var busca = Planejar(Pedido(ComBox(fimDaViga, baseDoBox, topoDoBox))).BuscarAlternativas(null, default);
            Assert.Equal(alcanca, busca.Alteracoes.Any(a => a.Nome.Contains("Chuveiro")));
        }

        // A viga ocupa o canto do chuveiro: a parede livre mais próxima fica além da divisória do box.
        internal static PredioEmTorre ComBox(double fimDaViga, double baseDoBox, double topoDoBox) => Padrao().Com(Tipo3,
                Elemento(CategoriaDoPrisma.ParedeLeve, 12, 0, 6550, 1900, 6700, 0, 2850),
                Elemento(CategoriaDoPrisma.ParedeLeve, 13, 0, 150, 150, 6550, 0, 2850),
                Elemento(CategoriaDoPrisma.ParedeLeve, 14, 1750, 150, 1900, 6550, 0, 2850),
                Elemento(CategoriaDoPrisma.ParedeLeve, 15, 150, 1200, 1750, 1220, baseDoBox, topoDoBox),
                Elemento(CategoriaDoPrisma.Viga, 97, 0, 1100, 1900, 1300, 2500, 3000),
                Elemento(CategoriaDoPrisma.Viga, 96, 0, 0, 1900, fimDaViga, -500, 0))
                .Com(Tipo3, Peca(TipoDePeca.Chuveiro, 850, 650, 1050, 850),
                    Peca(TipoDePeca.Bacia, 750, 1800, 1150, 2250, 89));

        [Theory]
        [InlineData(450, 1)]
        [InlineData(350, 2)]
        public void AceitaOGrupoInteiroMesmoQuandoAsBolsasExigemDuasReservas(double largura, int quantidade)
        {
            var torre = Padrao().Com(Tipo3, Elemento(CategoriaDoPrisma.Viga, 96, 0, 0, 1900, 850, -500, 0),
                Elemento(CategoriaDoPrisma.Viga, 97, 0, 1800, 1900, 2700, -500, 0));
            var cliques = new[] { (TipoDeAparelho.Pia, new Ponto(1300, 2400, 0)), (TipoDeAparelho.Servico, new Ponto(1600, 2400, 0)) };
            var pedido = new PedidoPorAparelho(torre.Caminho(), cliques, largura, 120, 1, 1,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            var plano = Planejar(pedido);
            var busca = plano.BuscarAlternativas(null, default);
            Assert.Equal("Pia 1 e Serviço 1", Assert.Single(busca.Alteracoes).Nome);
            var aceito = busca.Aplicar(busca.Alteracoes);
            var linhas = aceito.Locais.Where(l => !l.Lugar.SegundaLinha).ToArray();
            Assert.Equal(quantidade, linhas.Length);
            Assert.Equal(quantidade, busca.Classificacoes(aceito).Count);
            Assert.Equal(new[] { "Pia 1", "Serviço 1" }, linhas.SelectMany(l => l.Lugar.Aparelhos).Select(a => a.Nome));
            Assert.All(linhas, l =>
            {
                Assert.True(l.Descida.ChegaAoFim);
                Assert.Empty(l.Descida.DeFora);
                Assert.Equal(largura, l.Local.Dimensoes.LarguraMm);
                Assert.True(l.Descida.Tubos.Count * 130 - 10 <= largura);
            });
            Assert.Same(plano, busca.Aplicar(Array.Empty<AlteracaoDeShafts>()));
        }

        // Sala comprida com um vão no meio, sobre vigas. As descidas retas ficam nos cantos, longe do outro aparelho.
        private static Prisma[] Vestiario()
        {
            Prisma Parede(int id, double x0, double y0, double x1, double y1) =>
                Elemento(CategoriaDoPrisma.ParedeLeve, id, x0, y0, x1, y1, 0, 2700);
            return new[]
            {
                Laje(), Parede(41, 0, 0, 7700, 150), Parede(42, 0, 2150, 7700, 2300), Parede(43, 0, 150, 150, 2150),
                Parede(44, 7550, 150, 7700, 2150), Parede(45, 3450, 150, 3550, 550), Parede(46, 4150, 150, 4250, 550),
                Parede(47, 3550, 450, 4150, 550),
                Elemento(CategoriaDoPrisma.PortaOuJanela, 48, 1650, 2150, 2450, 2300, 0, 2100)
            };
        }

        [Theory]
        [InlineData(TipoDePeca.Chuveiro, TipoDePeca.Chuveiro, true)]
        [InlineData(TipoDePeca.Pia, TipoDePeca.Pia, true)]
        [InlineData(TipoDePeca.Pia, TipoDePeca.Pia, false)]
        [InlineData(TipoDePeca.Chuveiro, TipoDePeca.Pia, false)]
        public void OfereceUmaDescidaRetaParaCadaAparelhoDoGrupoOuNenhuma(TipoDePeca um, TipoDePeca outro, bool cantoLivre)
        {
            var sala = Vestiario();
            var vigas = new[]
            {
                Elemento(CategoriaDoPrisma.Viga, 96, 1050, 0, cantoLivre ? 6650 : 7700, 450, -500, 0),
                Elemento(CategoriaDoPrisma.Viga, 97, 1050, 1850, cantoLivre ? 6650 : 7700, 2300, -500, 0),
                Elemento(CategoriaDoPrisma.Viga, 98, cantoLivre ? 3150 : 6650, 0, cantoLivre ? 4550 : 7700, 2300, -500, 0)
            };
            var torre = Padrao().So(Tipo3, sala.Concat(vigas).ToArray()).So(Tipo2, sala).So(Primeiro, sala).So(Terreo, sala)
                .Com(Tipo3, Peca(um, 1850, 150, 2150, 450), Peca(outro, 5550, 150, 5850, 450, 89));
            var pedido = new PedidoPorAparelho(torre.Caminho(), Array.Empty<(TipoDeAparelho, Ponto)>(), null, null, 1, 0,
                Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), new AlturasInformadas(2500, null, false, false),
                Array.Empty<string>(), Array.Empty<string>());
            var plano = Planejar(pedido);
            var grupo = Assert.Single(plano.Locais, l => !l.Lugar.SegundaLinha);
            Assert.Equal(2, grupo.Lugar.Aparelhos.Count);
            Assert.Equal(SituacaoDaDescida.NaoDesce, grupo.Descida.Situacao);
            var busca = plano.BuscarAlternativas(null, default);
            if (!cantoLivre)
            {
                Assert.Empty(busca.Alteracoes);
                Assert.Contains(busca.AvisosDaBusca, a => a.Contains("não há uma descida reta separada para cada um"));
                return;
            }
            var proposta = Assert.Single(busca.Alteracoes);
            Assert.Equal(grupo.Lugar.Nome, proposta.Nome);
            Assert.StartsWith("Separar o grupo em 2 reservas, uma para cada aparelho.", proposta.Motivo);
            var linhas = busca.Aplicar(busca.Alteracoes).Locais.Where(l => !l.Lugar.SegundaLinha).ToArray();
            Assert.Equal(grupo.Lugar.Aparelhos.Select(a => a.Nome), linhas.Select(l => l.Lugar.Nome));
            Assert.All(linhas, l => Assert.True(l.Descida.ChegaAoFim));
            Assert.False(new RegiaoEmPlanta(linhas[0].Local.Retangulo).Sobrepoe(linhas[1].Local.Retangulo));
        }

        [Fact]
        public void NaoOfereceReservaNaAreaProibidaNemDescartaOBloqueio()
        {
            var pedido = Pedido(CantosBloqueados().ComAreaSemTubo(Regiao(0, 820, 1900, 1820)));
            var inicial = Planejar(pedido);
            var estudo = inicial.BuscarAlternativas(null, default);
            Assert.Empty(estudo.Alteracoes);
            Assert.Contains(estudo.AvisosDaBusca, texto => texto.Contains("Serviço 1"));
            Assert.Same(inicial, estudo.Aplicar(estudo.Alteracoes));
            Assert.Throws<OperationCanceledException>(() => inicial.BuscarAlternativas(null, new CancellationToken(true)));
            Assert.False(AnalisePorAparelho.Executar(pedido, null, default).PodeBuscarAlternativas);
            Assert.False(Planejar(Pedido(Torre())).PodeBuscarAlternativas);
        }

        [Theory]
        [InlineData(700, true, ClasseDeShaft.Pronto)]
        [InlineData(3000, true, ClasseDeShaft.FaltaConferir)] // o pátio não é a passagem de um shaft
        [InlineData(700, false, ClasseDeShaft.FaltaConferir)]
        [InlineData(0, true, ClasseDeShaft.SoPedirOFuro)]
        public void ClassificaARetaMesmoSemPropostaDeDesvio(double aberturaMm, bool comViga, ClasseDeShaft esperada)
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310));
            if (comViga) torre = torre.Com(Tipo3, Elemento(CategoriaDoPrisma.Viga, 98, 5100, 5000, 6000, 5200, -500, 0));
            if (aberturaMm > 0)
            {
                var centro = Planejar(Pedido(torre)).Locais[0].Local.Centro;
                var abertura = PredioFicticio.Retangulo(centro.X - aberturaMm / 2, centro.Y - aberturaMm / 2,
                    centro.X + aberturaMm / 2, centro.Y + aberturaMm / 2);
                foreach (string nivel in new[] { Tipo3, Tipo2, Primeiro, Terreo }) torre = torre.Com(nivel, Laje(abertura));
            }
            var plano = Planejar(Pedido(torre));
            Assert.Empty(plano.Plano.Escolhidas);
            var estudo = plano.Refinar(null, default);
            var reta = Assert.Single(estudo.Classificacoes(plano));
            Assert.True(reta.Classe == esperada, reta.Motivo + " " + reta.Detalhes + " " + string.Join(" ", plano.Pendencias));
            Assert.Equal(aberturaMm == 0, reta.Detalhes.Contains("Laje 1"));
            Assert.Empty(reta.Alternativa);
            Assert.Throws<ArgumentException>(() => estudo.Classificacoes(Planejar(Pedido(torre))));
            Assert.Throws<ArgumentException>(() => estudo.Classificacoes(null));
        }

        [Fact]
        public void AConferenciaDoDesvioIncluiOsPisosAbaixoDaChegada()
        {
            var torre = Torre().Com(Terreo, Elemento(CategoriaDoPrisma.Laje, 987, 0, 0, 10000, 8000, -150, 0));
            var plano = Planejar(Pedido(torre));
            var estudo = plano.Refinar(null, default);
            foreach (var previa in new[] { plano, estudo.Aplicar(estudo.Alteracoes) })
            {
                var diagnostico = Assert.Single(estudo.Classificacoes(previa));
                Assert.Contains("Laje 987", diagnostico.Detalhes);
                Assert.NotEqual(ClasseDeShaft.Pronto, diagnostico.Classe);
                Assert.DoesNotContain("Laje 987", Assert.Single(estudo.Conferencia(previa)));
            }
        }

        [Fact]
        public void UmaVigaNaPrimeiraLajeImpedeADescidaNestaPosicao()
        {
            var torre = Padrao().Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .Com(Tipo3, Elemento(CategoriaDoPrisma.Viga, 98, 0, 0, 3200, 3300, -500, 0));
            var plano = Planejar(Pedido(torre));
            var linha = Assert.Single(plano.Refinar(null, default).Classificacoes(plano));
            Assert.Equal(ClasseDeShaft.SemSaida, linha.Classe);
            Assert.Contains("98", linha.Motivo);
            Assert.Empty(linha.Alternativa);
        }

        [Fact]
        public void AClassificacaoDistingueOTracadoInicialSemDuplicarAPosicaoAnterior()
        {
            var plano = Planejar(Pedido(Torre()));
            var estudo = plano.Refinar(null, default);
            var inicial = Assert.Single(estudo.Classificacoes(plano));
            Assert.Equal(ClasseDeShaft.FaltaConferir, inicial.Classe);
            Assert.Contains(Assert.Single(estudo.Alteracoes).Nome, inicial.Alternativa);
            Assert.Contains("Projeções sobre material de laje", inicial.Alternativa);
            Assert.Contains("Laje 1", inicial.Detalhes);
            var aceito = estudo.Aplicar(estudo.Alteracoes);
            var atual = Assert.Single(estudo.Classificacoes(aceito));
            Assert.Empty(atual.Alternativa);
            Assert.Contains("possível capa", atual.Detalhes);
            Assert.DoesNotContain("Partida · confirmar furação com a estrutura em Laje 1", atual.Detalhes);
            Assert.Contains("traçado inicial", plano.Classificacao(plano.Locais.First()).Detalhes);
            Assert.Same(atual, aceito.Classificacao(aceito.Locais.First()));
            Assert.Null(aceito.Classificacao(aceito.Locais.First(l => l.Lugar.SegundaLinha)));
            Assert.Same(inicial, Assert.Single(estudo.Classificacoes(estudo.Aplicar(Array.Empty<AlteracaoDeShafts>()))));
        }

        [Fact]
        public void PlanejaSemDeslocarECancelarPermiteRetomarOMesmoPlano()
        {
            var pedido = Pedido(Torre());
            var antes = AnalisePorAparelho.Executar(pedido, null, default).Locais.First();
            var original = Planejar(pedido);
            var opcao = Assert.Single(original.Plano.Escolhidas);
            var origem = Assert.Single(opcao.Origens);
            Assert.Equal(antes.Local.Centro, origem.Local.Centro);
            Assert.True(original.PodeRefinar);

            Assert.Throws<OperationCanceledException>(() => original.Refinar(null, new CancellationToken(true)));
            Assert.Same(origem, original.Locais.First());
            Assert.Same(opcao, original.Plano.Para(origem));
            Assert.True(original.PodeRefinar);
            Assert.NotEmpty(original.Refinar(null, default).Alteracoes);
        }

        [Fact]
        public void SoACopiaComInseridosPerdeAOpcaoDeRefinar()
        {
            var original = Planejar(Pedido(Torre()));
            var origem = original.Locais.First();
            var copia = original.ComInseridos(new Dictionary<LocalAnalisado, string> { [origem] = "SH-01" });
            Assert.False(copia.PodeRefinar);
            Assert.Throws<InvalidOperationException>(() => copia.Refinar(null, default));
            Assert.Equal("SH-01", copia.Locais.First().Verificacao.JaInserido);
            Assert.Same(Assert.Single(original.Plano.Escolhidas), copia.Plano.Para(copia.Locais.First()));
            Assert.True(original.PodeRefinar);
            Assert.Null(origem.Verificacao.JaInserido);
        }

        [Fact]
        public void AprovarOuRecusarAtualizaAsPassagensEOsAvisosSemAlterarOOriginal()
        {
            var original = Planejar(Pedido(Torre()));
            var inicial = Assert.Single(original.Plano.Escolhidas);
            var origem = Assert.Single(inicial.Origens);
            var piso = inicial.Local.Descida.Caminho.Analisado.Pavimento;
            var pendencias = original.Plano.Pendencias.ToArray();
            Assert.Equal(2, PosicoesNaLaje.Interferencias(origem.Descida.Tubos, piso, true));

            var revisao = original.Refinar(null, default);
            Assert.Same(original, revisao.Original);
            Assert.NotEmpty(revisao.Alteracoes);
            Assert.All(revisao.Alteracoes, a =>
            {
                Assert.False(string.IsNullOrWhiteSpace(a.Nome));
                Assert.False(string.IsNullOrWhiteSpace(a.Antes));
                Assert.False(string.IsNullOrWhiteSpace(a.Depois));
                Assert.False(string.IsNullOrWhiteSpace(a.Motivo));
            });

            var aprovado = revisao.Aplicar(revisao.Alteracoes);
            Assert.Equal(revisao.Alteracoes, aprovado.AlteracoesAceitas);
            var nova = Assert.Single(aprovado.Plano.Escolhidas);
            var partida = Assert.Single(nova.Origens);
            Assert.Same(partida, aprovado.Locais.First());
            Assert.Same(nova, aprovado.Plano.Para(partida));
            Assert.Null(aprovado.Plano.Para(origem));
            Assert.Equal(0, PosicoesNaLaje.Interferencias(partida.Descida.Tubos, piso, true));
            Assert.Contains(aprovado.Plano.Pendencias, p => p.Contains("vazio da laje"));
            Assert.Contains(aprovado.Plano.Pendencias, p => p.Contains("Laje 2"));

            var recusado = revisao.Aplicar(Array.Empty<AlteracaoDeShafts>());
            Assert.Empty(recusado.AlteracoesAceitas);
            var mantida = recusado.Locais.First();
            Assert.Equal(origem.Local.Centro, mantida.Local.Centro);
            Assert.Equal(2, PosicoesNaLaje.Interferencias(mantida.Descida.Tubos, piso, true));
            Assert.Same(Assert.Single(recusado.Plano.Escolhidas), recusado.Plano.Para(mantida));
            Assert.DoesNotContain(recusado.Plano.Pendencias, p => p.Contains("vazio da laje"));
            Assert.Contains(recusado.Plano.Pendencias, p => p.Contains("Laje 2"));
            Assert.DoesNotContain(recusado.Locais, l => l.Lugar.Nome.Contains("posição anterior"));

            Assert.Same(origem, original.Locais.First());
            Assert.Same(inicial, original.Plano.Para(origem));
            Assert.Equal(pendencias, original.Plano.Pendencias);
            Assert.Empty(original.AlteracoesAceitas);
            Assert.Same(nova, aprovado.Plano.Para(partida));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AComparacaoMostraSoOQueMudouEEmMetrosQuantoAReservaAndou(bool podeAndar)
        {
            var torre = podeAndar ? Torre() : Torre().ComAreaSemShaft(Tipo3, Regiao(900, 2410, 1290, 2550));
            var original = Planejar(Pedido(torre));
            var estudo = original.Refinar(null, default);
            var proposta = Assert.Single(estudo.Alteracoes);
            var antes = proposta.Antes.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            var depois = proposta.Depois.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            Assert.Equal(antes.Length, depois.Length);
            Assert.All(antes.Zip(depois, (a, b) => (a, b)), linha => Assert.NotEqual(linha.a, linha.b));
            Assert.DoesNotContain("450 × 120 mm", proposta.Antes + proposta.Depois); // o tamanho não muda
            var (de, para) = (original.Locais[0].Local, Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas).Origens[0].Local);
            string metros = TextoTracadoRamal.Numero(PredioFicticio.DistanciaMm(de.Centro, para.Centro) / 1000, "0.00");
            if (podeAndar)
            {
                Assert.Equal(TextoDeShafts.DoLocal(de) + ".", antes[0]);
                Assert.Equal($"{TextoDeShafts.DoLocal(para)}, a {metros} m da reserva anterior.", depois[0]);
            }
            else Assert.DoesNotContain("Parede", proposta.Antes + proposta.Depois);

            // Com mais de um desvio na mesma proposta, o nome da origem abre as linhas de cada um.
            var (velho, novo) = (original.Plano.Escolhidas[0], estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas[0]);
            var conjunto = (AlteracaoDeShafts)Activator.CreateInstance(typeof(AlteracaoDeShafts),
                BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { new[] { 0, 1 }, new[] { velho, velho }, new[] { novo, novo } }, null);
            var bloco = new[] { proposta.Nome + ":" }.Concat(antes).ToList();
            Assert.Equal(string.Join(Environment.NewLine, bloco.Concat(bloco)), conjunto.Antes);
        }

        [Theory]
        [InlineData(90, 40, 0)]
        [InlineData(70, 0, 1)]
        public void AfastaAChegadaSeLiberarACurvaSemMudarAReserva(int recuo, int deslocamento, int curvasNaParede)
        {
            // Com 70 mm de recuo a parede ainda toca a curva da partida. Mover só a chegada não basta.
            var torre = Torre().Com(Tipo3, Laje()).Com(Tipo2,
                Elemento(CategoriaDoPrisma.ParedeLeve, 12, 0, 2550 + recuo, 1900, 2700 + recuo, 0, 2850));
            var inicial = Planejar(Pedido(torre));
            var estudo = inicial.Refinar(null, default);
            var antes = Assert.Single(inicial.Plano.Escolhidas);
            var depois = Assert.Single(estudo.Aplicar(estudo.Alteracoes).Plano.Escolhidas);
            Assert.Equal(1, TravessiasDoDesvio.Conferir(antes).CurvasEmParede);
            var conferido = TravessiasDoDesvio.Conferir(depois);
            Assert.Equal(1, conferido.Travessias);
            Assert.Equal(curvasNaParede, conferido.CurvasEmParede);
            var diagnostico = Assert.Single(estudo.Classificacoes(estudo.Aplicar(estudo.Alteracoes)));
            Assert.Equal(curvasNaParede > 0, diagnostico.Motivo.Contains("Curva ou bolsa"));
            if (curvasNaParede > 0) Assert.Equal(ClasseDeShaft.FaltaConferir, diagnostico.Classe);
            Assert.Equal(antes.Local.Local.Retangulo, depois.Local.Local.Retangulo);
            var chegada = depois.Local.Descida.Tubos.First().Centro;
            Assert.Equal(deslocamento, chegada.Y - antes.Local.Descida.Tubos.First().Centro.Y, 5);
            Assert.True(depois.RebaixoMm <= antes.RebaixoMm);
            Assert.False(depois.Simulacao.ComConflito);
            Assert.Same(inicial, estudo.Aplicar(Array.Empty<AlteracaoDeShafts>()));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DistingueACapaDoVazioEMostraSomenteAsPassagensDaSelecao(bool capa)
        {
            var plano = Planejar(Pedido(Torre(capa)));
            var estudo = plano.Refinar(null, default);
            var antes = estudo.Conferencia(plano);
            Assert.Contains(antes, a => a.Contains("Partida") && a.Contains("Laje 1"));
            Assert.Contains(antes, a => a.Contains("Serviço") && a.Contains("Pluvial em projeção"));
            var aplicado = estudo.Aplicar(estudo.Alteracoes);
            var depois = estudo.Conferencia(aplicado);
            Assert.Equal(capa, depois.Any(a => a.Contains("possível capa, 50 mm")));
            Assert.DoesNotContain(depois, a => a.Contains("Partida · confirmar furação com a estrutura em Laje 1"));
            Assert.Equal(antes, estudo.Conferencia(estudo.Aplicar(Array.Empty<AlteracaoDeShafts>())));
            Assert.Equal(depois, estudo.Conferencia(aplicado));
        }

        [Fact]
        public void RejeitaAlteracoesDeOutroCalculoMesmoComAMesmaGeometria()
        {
            var pedido = Pedido(Torre());
            var revisao = Planejar(pedido).Refinar(null, default);
            var outra = Planejar(pedido).Refinar(null, default);
            Assert.Throws<ArgumentException>(() => revisao.Conferencia(outra.Original));
            var mistura = revisao.Alteracoes.Append(outra.Alteracoes.First());
            Assert.Throws<ArgumentException>(() => revisao.Aplicar(mistura));
        }

        [Fact]
        public void RefinaAMontagemMesmoQuandoAAreaProibidaImpedeMoverAReserva()
        {
            var pedido = Pedido(Torre().ComAreaSemShaft(Tipo3, Regiao(900, 2410, 1290, 2550)));
            var original = Planejar(pedido);
            var revisao = original.Refinar(null, default);
            var aprovado = revisao.Aplicar(revisao.Alteracoes);
            var opcao = Assert.Single(aprovado.Plano.Escolhidas);
            var automatica = Assert.Single(Analisar(pedido).Plano.Escolhidas);
            Assert.Equal(original.Locais.First().Local.Centro, aprovado.Locais.First().Local.Centro);
            Assert.Same(opcao, aprovado.Plano.Para(aprovado.Locais.First()));
            var eixo = Assert.Single(opcao.Simulacao.Eixos);
            Assert.Equal(0, eixo.ComplementoMm, 6);
            Assert.Equal(Assert.Single(automatica.Simulacao.Eixos).Pontos, eixo.Pontos);
            Assert.False(opcao.Simulacao.ComConflito);
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(27, true)]
        [InlineData(0, false)]
        public void DeslizaNaMesmaParedeParaLiberarAsDuasBolsasSemPerderATransicao(double graus, bool capa)
        {
            var pedido = Pedido(Torre(capa).Movido(p => Girado(p, graus, default)));
            var tipo = AnalisePorAparelho.Executar(pedido, null, default);
            var fixo = AnaliseDasTransicoes.Planejar(tipo.Locais, SemReservas(pedido), 2500, null, 80, null, default);
            var anterior = Assert.Single(fixo.Escolhidas);
            var origem = Assert.Single(anterior.Origens);
            var piso = anterior.Local.Descida.Caminho.Analisado.Pavimento;
            Assert.Equal(2, PosicoesNaLaje.Interferencias(origem.Descida.Tubos, piso, true));

            var resultado = Analisar(pedido);
            var nova = Assert.Single(resultado.Plano.Escolhidas);
            var partida = Assert.Single(nova.Origens);
            Assert.Same(nova, resultado.Plano.Para(partida));
            Assert.Same(partida, resultado.Locais.First());
            Assert.Equal(origem.Local.Apoio, partida.Local.Apoio);
            Assert.Equal(origem.Local.Face, partida.Local.Face);
            Assert.Equal(450, partida.Local.Dimensoes.LarguraMm);
            Assert.Equal(120, partida.Local.Dimensoes.ProfundidadeMm);
            Assert.Equal(origem.Descida.Tubos.Select(t => t.Rede), partida.Descida.Tubos.Select(t => t.Rede));
            Assert.Equal(0, PosicoesNaLaje.Interferencias(partida.Descida.Tubos, piso, true));
            if (capa) Assert.Contains(resultado.Plano.Pendencias, p => p.Contains("Laje 2"));
            else Assert.Contains(partida.Avisos, aviso => aviso.Contains("Abertura existente"));
            Assert.True(nova.Local.Descida.ChegaAoFim);
            Assert.True(nova.RebaixoMm <= anterior.RebaixoMm);
            Assert.False(nova.Simulacao.ComConflito);
            var eixo = Assert.Single(nova.Simulacao.Eixos);
            Assert.Equal(0, PredioFicticio.DistanciaMm(eixo.Pontos.First(), partida.Descida.Tubos.First().Centro), 5);
            Assert.True(eixo.Pontos.First().Z - eixo.Pontos.Last().Z >= eixo.PercursoMm / 100 - 1e-6);

            var antiga = Assert.Single(resultado.Locais, l => l.Lugar.Nome.Contains("posição anterior"));
            Assert.True(antiga.Lugar.SegundaLinha);
            Assert.Equal(origem.Local.Centro, antiga.Local.Centro);
            Assert.Null(resultado.Plano.Para(antiga));
        }

        [Theory]
        [InlineData(1300, false)]
        [InlineData(900, true)]
        public void SoDeslizaNoPrimeiroSePreservarOVazioDoTetoDoTipo2(double inicioDoVazioSuperior, bool podeDeslizar)
        {
            // A viga obriga o desvio um andar abaixo. Só o vazio superior mais largo atende às duas posições.
            var torre = Padrao()
                .Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
                .Com(Tipo3, Laje(PredioFicticio.Retangulo(inicioDoVazioSuperior, 2380, 1800, 2600)))
                .Com(Tipo2, Laje(PredioFicticio.Retangulo(900, 2380, 1300, 2600)))
                .Com(Primeiro, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0));
            var pedido = Pedido(torre);
            var superior = pedido.Caminho.Pavimentos[0].Pavimento;
            var inferior = pedido.Caminho.Pavimentos[1].Pavimento;
            var antes = AnalisePorAparelho.Executar(pedido, null, default).Locais.First();
            Assert.Equal(0, PosicoesNaLaje.Interferencias(antes.Descida.Tubos, superior, true));
            Assert.Equal(2, PosicoesNaLaje.Interferencias(antes.Descida.Tubos, inferior, true));

            var opcao = Assert.Single(Analisar(pedido).Plano.Escolhidas);
            Assert.Equal(1, opcao.Indice);
            Assert.True(opcao.Local.Descida.ChegaAoFim);
            Assert.False(opcao.Simulacao.ComConflito);
            var depois = Assert.Single(opcao.Origens);
            Assert.Equal(0, PosicoesNaLaje.Interferencias(depois.Descida.Tubos, superior, true));
            Assert.Equal(podeDeslizar ? 0 : 2, PosicoesNaLaje.Interferencias(depois.Descida.Tubos, inferior, true));
            if (podeDeslizar) Assert.NotEqual(antes.Local.Centro, depois.Local.Centro);
            else Assert.Equal(antes.Local.Centro, depois.Local.Centro);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MantemAOrigemJaInseridaOuQuandoOVazioEstaEmAreaProibida(bool inserida)
        {
            var torre = Torre();
            if (!inserida) torre = torre.ComAreaSemShaft(Tipo3, Regiao(900, 2410, 1290, 2550));
            var pedido = Pedido(torre);
            var origem = AnalisePorAparelho.Executar(pedido, null, default).Locais.First();
            if (inserida) pedido = Pedido(torre, new ShaftExistente("SH-01", SituacaoDoShaft.Sugerido, origem.Local.Retangulo));
            var resultado = Analisar(pedido);
            var opcao = Assert.Single(resultado.Plano.Escolhidas);
            Assert.Equal(origem.Local.Centro, Assert.Single(opcao.Origens).Local.Centro);
            Assert.DoesNotContain(resultado.Locais, l => l.Lugar.Nome.Contains("posição anterior"));
        }
    }
}
