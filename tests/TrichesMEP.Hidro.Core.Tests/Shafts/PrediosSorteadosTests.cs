using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CicloDaInsercao;
using static TrichesMEP.Hidro.Core.Tests.Shafts.MedidasPorAmostra;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioAnalisado;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Prédios inteiros, sempre os mesmos, conferidos por quem não usa a conta do produto. Para repetir uma queda, use a
    /// semente que ela escreve: <c>PredioSorteado.Com(semente)</c> monta a mesma cena.</summary>
    public sealed class PrediosSorteadosTests
    {
        public static IEnumerable<object[]> Sementes => PredioSorteado.Sementes.Select(s => new object[] { s });
        /// <summary>Um prédio em cada quatro, para os testes que analisam o mesmo prédio muitas vezes. A suíte inteira precisa caber em
        /// um minuto nos dois núcleos do CI.</summary>
        public static IEnumerable<object[]> Algumas => Sementes.Where((_, i) => i % 4 == 0);

        [Theory]
        [MemberData(nameof(Sementes))]
        public void OPlanoORefinoEABuscaDizemAVerdade(int semente)
        {
            var r = PredioAnalisado.Com(semente);
            foreach (var (etapa, resultado, estudo) in new[] { ("plano", r.Plano, r.Estudo), ("refino", r.Refinado, r.Estudo),
                ("busca", r.ComBusca, r.Busca) })
            {
                if (resultado == null) continue;
                // No plano inicial as curvas ainda não foram montadas. A busca parte da montagem do refino.
                string semMontagem = etapa == "plano" ? null : r.Estudo?.SemMontagem;
                SemAchados(r.Predio, ConferenteDoTipo.Conferir(r.Predio, resultado)
                    .Concat(ConferenteDoDesvio.Conferir(r.Predio, resultado, semMontagem))
                    .Concat(ConferenteDaClasse.Conferir(resultado, estudo)).Select(a => $"{etapa}: {a}"));
            }
        }

        [Fact]
        public void OResultadoContinuaTaoBomQuantoOCombinado()
        {
            var antes = ReferenciaDosPredios.Combinado();
            var agora = PredioSorteado.Sementes.SelectMany(s => ReferenciaDosPredios.De(PredioAnalisado.Com(s))).ToList();
            if (agora.SequenceEqual(antes)) return;
            var era = antes.Except(agora).ToList();
            var ficou = agora.Except(antes).ToList();
            var cenas = PredioSorteado.Sementes.Where(s => era.Concat(ficou).Any(l => l.StartsWith(s + " |")))
                .Select(s => PredioSorteado.Com(s).Cena);
            Assert.Fail("O resultado mudou:\n" + string.Join("\n", cenas.Concat(era.Select(l => "era   " + l))
                .Concat(ficou.Select(l => "agora " + l))) +
                "\nLeia cada linha. Se for para melhor, troque o arquivo do projeto por " + ReferenciaDosPredios.Gravar(agora) +
                " e escreva no commit por que mudou.");
        }
    }

    /// <summary>O estudo do andar, aberto por Levar para a transição, só conhece uma proposta. Ela sai como o plano a mostrou.</summary>
    public sealed class PrediosSorteadosNaTransicaoTests
    {
        [Theory]
        [MemberData(nameof(PrediosSorteadosTests.Sementes), MemberType = typeof(PrediosSorteadosTests))]
        public void CadaPropostaSeRepeteNoEstudoDoAndar(int semente)
        {
            var r = PredioAnalisado.Com(semente);
            SemAchados(r.Predio, from tipo in new[] { r.Plano, r.Refinado }
                                 from opcao in tipo.Plano.Escolhidas
                                 let noAndar = r.Predio.Existentes.Where(e => e.Item1 == opcao.Indice).Select(e => e.Item2).ToArray()
                                 let aviso = OrigemParada.Levar(tipo, opcao, r.Predio.Torre.Caminho(), r.Predio.PeDireitoMm, noAndar)
                                     .Avisos.First()
                                 where !aviso.StartsWith("Posição planejada")
                                 select $"{opcao.Descricao} {aviso}");
        }
    }

    /// <summary>Prédios em que a bolsa de um desvio montado entrava no tubo do vizinho.</summary>
    public sealed class BolsaNoTuboDoVizinhoTests
    {
        [Theory]
        [InlineData(250, 0, true)]
        [InlineData(251, 37, false)]
        public void DepoisDeRefinarABolsaTambemFicaLivre(int semente, double graus, bool comOShaftDoTipo)
        {
            var predio = PredioSorteado.Com(semente).Girado(graus);
            var plano = Planejar(predio);
            if (comOShaftDoTipo) plano = Planejar(predio, Inserir(plano).NoTipo);
            var (refinado, estudo) = NaCena(predio, () => Refinar(plano));
            SemAchados(predio, ConferenteDoDesvio.Conferir(predio, refinado, estudo.SemMontagem));
        }
    }

    /// <summary>O mesmo prédio, lido de outro jeito.</summary>
    public sealed class PrediosSorteadosDeOutroJeitoTests
    {
        [Theory]
        [MemberData(nameof(PrediosSorteadosTests.Algumas), MemberType = typeof(PrediosSorteadosTests))]
        public void AnalisarDeNovoOuLerEmOutraOrdemDaOMesmoPlano(int semente)
        {
            var r = PredioAnalisado.Com(semente);
            var primeiro = new RetratoDoResultado(r.Predio, r.Plano);
            foreach (var outro in new[] { r.Predio, r.Predio.Embaralhado(semente + 1) })
                SemAchados(outro, new RetratoDoResultado(outro, Planejar(outro)).Diferencas(primeiro, p => p));
        }

        // Só os lugares do tipo e até onde cada um desce. O traçado do desvio segue uma malha alinhada ao modelo e muda com o giro.
        [Theory]
        [MemberData(nameof(PrediosSorteadosTests.Sementes), MemberType = typeof(PrediosSorteadosTests))]
        public void GirarOuEspelharNaoMudaOLugarNemADescida(int semente)
        {
            var predio = PredioSorteado.Com(semente);
            var primeiro = new RetratoDoResultado(predio, SoOTipo(predio));
            foreach (double graus in new[] { 37.0, 90, 180 })
            {
                var girado = predio.Girado(graus);
                SemAchados(girado, new RetratoDoResultado(girado, SoOTipo(girado))
                    .Diferencas(primeiro, p => PredioEmTorre.Girado(p, graus, default)));
            }
            var espelhado = predio.Espelhado();
            SemAchados(espelhado, new RetratoDoResultado(espelhado, SoOTipo(espelhado))
                .Diferencas(primeiro, p => new Ponto(-p.X, p.Y, 0), noEspelho: true));
        }
    }

    /// <summary>Depois de inserir tudo, ninguém ganha outro shaft, e os desvios até as reservas continuam certos.</summary>
    public sealed class PrediosSorteadosInseridosTests
    {
        [Theory]
        [MemberData(nameof(PrediosSorteadosTests.Algumas), MemberType = typeof(PrediosSorteadosTests))]
        [InlineData(109)] // dois esgotos se cruzavam sem aviso até as reservas inseridas
        public void ANovaAnaliseReconheceCadaShaft(int semente)
        {
            var r = PredioAnalisado.Com(semente);
            var (noTipo, reservas) = Inserir(r.Refinado);
            foreach (var agora in new[] { r.Predio, r.Predio.ComArquiteturaMovida(2), r.Predio.ComArquiteturaMovida(20),
                r.Predio.ComPecaAMais() })
            {
                var segunda = Planejar(agora, noTipo, reservas);
                var (refinada, estudo) = NaCena(agora, () => Refinar(segunda));
                foreach (var (resultado, semMontagem) in new[] { (segunda, null), (refinada, estudo?.SemMontagem) })
                    SemAchados(agora, Esquecidos(r.Predio, r.Refinado, agora, resultado, noTipo, reservas)
                        .Concat(ConferenteDoDesvio.Conferir(agora, resultado, semMontagem)));
            }
        }

        /// <summary>O refinamento montou curvas que quase não baixam o forro. Só a reserva entra no modelo, e a nova análise tem de achar outra
        /// vez uma rota tão boa até ela, antes mesmo de refinar.</summary>
        [Theory]
        [InlineData(111)]
        [InlineData(148)]
        [InlineData(176)]
        public void ARotaAteAReservaInseridaNaoBaixaMaisOForro(int semente)
        {
            var r = PredioAnalisado.Com(semente);
            var (noTipo, reservas) = Inserir(r.Refinado);
            var segunda = Planejar(r.Predio, noTipo, reservas);
            SemAchados(r.Predio, r.Refinado.Plano.Escolhidas.Zip(reservas, (antes, reserva) => (antes, depois: segunda.Plano.Escolhidas
                    .Single(o => o.Local.Verificacao.JaInserido == reserva.Shaft.Codigo)))
                .Where(p => p.depois.RebaixoMm > p.antes.RebaixoMm)
                .Select(p => $"{p.antes.Origens[0].Lugar.Nome} baixava {p.antes.RebaixoMm:0} mm e baixa {p.depois.RebaixoMm:0} mm"));
        }

        /// <summary>Quando a rota até a reserva baixa o forro, a nova análise já a devolve montada, igual à que foi inserida. Refinar de
        /// novo só a troca por uma que baixe menos: no empate fica a que o plano mostra.</summary>
        [Theory]
        [InlineData(55)]
        [InlineData(130)]
        public void RefinarDeNovoNaoTrocaARotaPorOutraQueBaixaOMesmo(int semente)
        {
            var r = PredioAnalisado.Com(semente);
            var (noTipo, reservas) = Inserir(r.Refinado);
            var segunda = Planejar(r.Predio, noTipo, reservas);
            var (refinada, _) = NaCena(r.Predio, () => Refinar(segunda));
            OpcaoDeTransicao Da(ResultadoDaAnalise analise, ShaftExistente reserva) =>
                analise.Plano.Escolhidas.Single(o => o.Local.Verificacao.JaInserido == reserva.Codigo);
            var trocadas = r.Refinado.Plano.Escolhidas.Zip(reservas, (inserida, reserva) =>
                    (inserida, relida: Da(segunda, reserva.Shaft), depois: Da(refinada, reserva.Shaft)))
                .Where(p => MesmaRota(p.inserida, p.relida)).ToList();
            Assert.Contains(trocadas, p => p.inserida.RebaixoMm > 0);
            SemAchados(r.Predio, trocadas.Where(p => p.depois.RebaixoMm >= p.inserida.RebaixoMm && !MesmaRota(p.inserida, p.depois))
                .Select(p => $"{p.inserida.Origens[0].Lugar.Nome} voltou com a rota inserida e o refino a trocou por outra que baixa " +
                    $"{p.depois.RebaixoMm:0} mm, contra {p.inserida.RebaixoMm:0} mm"));
        }

        private static bool MesmaRota(OpcaoDeTransicao a, OpcaoDeTransicao b) =>
            a.Simulacao.Eixos.Count == b.Simulacao.Eixos.Count && a.Simulacao.Eixos.Zip(b.Simulacao.Eixos, (x, y) =>
                x.Pontos.Count == y.Pontos.Count && x.Pontos.Zip(y.Pontos, (p, q) => Planta(p, q) + Math.Abs(p.Z - q.Z) < 0.05).All(perto => perto))
                .All(igual => igual);

        /// <summary>Prédios que já acusaram algum erro depois de inserir: rotas que se cruzavam até as reservas, tubos que se cruzavam numa
        /// delas, origem que perdia a proposta e classe que piorava. Nada mudou no projeto, e nada pode piorar, seja o que for que o projetista
        /// inseriu até ali.</summary>
        [Theory]
        [InlineData(24)]
        [InlineData(30)]
        [InlineData(58)]
        [InlineData(62)]
        [InlineData(91)]
        [InlineData(101)]
        [InlineData(152)]
        [InlineData(250)]
        [InlineData(255)]
        public void EmCadaEstadoDoModeloOPlanoContinuaTaoBomQuantoOInserido(int semente)
        {
            var r = PredioAnalisado.Com(semente);
            foreach (var (etapa, primeira) in new[] { ("plano", r.Plano), ("refinado", r.Refinado) })
            {
                var (todos, reservas) = Inserir(primeira);
                foreach (var (estado, noTipo, inseridas) in Estados(todos, reservas))
                {
                    // A reserva que não foi inserida volta a ser a do plano inicial até refinar outra vez.
                    var antes = inseridas.Length == reservas.Length ? primeira : r.Plano;
                    var segunda = Planejar(r.Predio, noTipo, inseridas);
                    var (refinada, estudo) = NaCena(r.Predio, () => Refinar(segunda));
                    var achados = new[] { (segunda, null), (refinada, estudo?.SemMontagem) }.SelectMany(x =>
                        Esquecidos(r.Predio, primeira, r.Predio, x.Item1, noTipo, inseridas)
                            .Concat(ConferenteDoDesvio.Conferir(r.Predio, x.Item1, x.Item2)))
                        .Concat(ConferenteDaClasse.Pioraram(antes, segunda)).Concat(ConferenteDaClasse.Pioraram(r.Refinado, refinada));
                    SemAchados(r.Predio, achados.Select(a => $"{etapa} {estado}: {a}"));
                }
            }
        }
    }
}
