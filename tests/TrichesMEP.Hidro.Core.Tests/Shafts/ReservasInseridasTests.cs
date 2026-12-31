using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ShaftsInseridosTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>O estudo do tipo depois que a reserva entrou pela transição, sem analisar de novo.</summary>
    public sealed class ReservasInseridasTests
    {
        // O que a janela faz depois de Levar para a transição com a sugestão do pavimento.
        private static OpcaoDeTransicao PelaTransicao(OpcaoDeTransicao opcao, string codigo)
        {
            var caminho = opcao.Local.Descida.Caminho;
            var pedido = new PedidoDeAnalise(caminho.Analisado.Pavimento, null, new AlturasInformadas(2500, null, false, false), null,
                opcao.Prumadas, DimensoesDoShaft.Sugerir(opcao.Prumadas), 80, caminho.Analisado.AreasSemShaft, caminho.AreasSemTubo,
                Array.Empty<RegiaoEmPlanta>(), Array.Empty<ShaftExistente>(), Array.Empty<Ponto>(), Array.Empty<string>(), descida: caminho);
            var tubos = TubosDaTransicao.DoPlano(opcao);
            return tubos.Inserida(tubos.Analisar(pedido, null, default).Locais[0], codigo, pedido.Prumadas);
        }

        private static OpcaoDeTransicao De(ResultadoDaAnalise r, string aparelho) => r.Plano.Para(Origem(r, aparelho));

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AOrigemVoltaProntaComoNaOutraAnaliseEAsVizinhasNaoSaoCalculadasDeNovo(bool refinar)
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            if (refinar)
            {
                var estudo = antes.Refinar(null, default);
                antes = estudo.Aplicar(estudo.Alteracoes);
            }
            var opcao = De(antes, "Chuveiro 2");
            var depois = antes.ComReservas(new[] { PelaTransicao(opcao, "SH-10") });
            Assert.Equal(Planejar(pedido, NoModelo(opcao, "SH-10")).Plano.Resumo.Split('.')[0], depois.Plano.Resumo.Split('.')[0]);
            Assert.StartsWith("Já inseridas: Chuveiro 2 em SH-10. 2 de 2 origens com proposta até a saída", depois.Plano.Resumo);
            Assert.Equal("SH-10", De(depois, "Chuveiro 2").Local.Verificacao.JaInserido);
            MesmoShaft(opcao.Local, De(depois, "Chuveiro 2").Local);
            foreach (string vizinha in new[] { "Chuveiro 1", "Chuveiro 3" }) Assert.Same(De(antes, vizinha), De(depois, vizinha));
            Assert.Equal(antes.Quadro.Resumo, depois.Quadro.Resumo);
            Assert.Equal(antes.Quadro.Classificacoes.Select(c => (c.Nome, c.Motivo)), depois.Quadro.Classificacoes.Select(c => (c.Nome, c.Motivo)));
            Assert.Equal(antes.AlteracoesAceitas, depois.AlteracoesAceitas);
            Assert.False(depois.PodeRefinar);
            Assert.DoesNotContain(depois.Plano.Pendencias, p => p.Contains("Refinar soluções"));
        }

        [Fact]
        public void ComTodasInseridasNaoFaltaTransicao()
        {
            var antes = Planejar(Pedido(Torre()));
            var depois = antes.ComReservas(antes.Plano.Escolhidas.Select((o, i) => PelaTransicao(o, $"SH-{i + 1:00}")).ToList());
            Assert.Contains("Nenhuma transição falta inserir.", depois.Plano.Resumo);
            Assert.All(depois.Plano.Escolhidas, o => Assert.StartsWith("SH-", o.Local.Verificacao.JaInserido));
        }

        [Fact]
        public void APropostaQuePerdeuOLugarSaiEPedeOutraAnalise()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            // A reserva do segundo entrou no lugar que o plano daria ao primeiro.
            var levada = De(Planejar(pedido, NoModelo(De(antes, "Chuveiro 2"), "SH-10", dx: -3000)), "Chuveiro 2");
            var nova = TubosDaTransicao.DoPlano(De(antes, "Chuveiro 2")).Inserida(levada.Local, "SH-10", levada.Prumadas);
            var depois = antes.ComReservas(new[] { nova });
            Assert.Same(nova, De(depois, "Chuveiro 2"));
            Assert.Null(De(depois, "Chuveiro 1"));
            Assert.Same(De(antes, "Chuveiro 3"), De(depois, "Chuveiro 3"));
            Assert.Contains("Sem combinação até a saída para Chuveiro 1. Tipo 2 · A reserva SH-10, de Chuveiro 2, entrou no lugar ou no " +
                "caminho desta. Analise de novo para procurar outra.", depois.Plano.Impedimentos);
            Assert.Equal(ClasseDeShaft.SemSaida, depois.Classificacao(Origem(depois, "Chuveiro 1")).Classe);
        }

        [Fact]
        public void AReservaDeUmaSoDesfazAComumEDizDeQuem()
        {
            var antes = Planejar(TransicaoCompartilhadaTests.PedidoDoPar(TipoDeAparelho.Chuveiro).Pedido);
            var comum = Assert.Single(antes.Plano.Escolhidas);
            var nova = TubosDaTransicao.De(Origem(antes, "Chuveiro 2")).Inserida(comum.Local, "SH-10", comum.Prumadas);
            var depois = antes.ComReservas(new[] { nova });
            Assert.Same(nova, Assert.Single(depois.Plano.Escolhidas));
            Assert.Contains(depois.Plano.Impedimentos, p => p.StartsWith("Sem combinação até a saída para Chuveiro 3. ") &&
                p.EndsWith("A reserva seria comum com Chuveiro 2, que ficou com SH-10. Analise de novo para procurar outra."));
        }

        /// <summary>As linhas da transição são alternativas dos mesmos tubos, e o usuário pode pôr duas no modelo para comparar.</summary>
        [Fact]
        public void ASegundaReservaDaMesmaDescidaSaiEmAviso()
        {
            var antes = Planejar(Pedido(Torre()));
            var opcao = De(antes, "Chuveiro 2");
            var depois = antes.ComReservas(new[] { PelaTransicao(opcao, "SH-10"), PelaTransicao(opcao, "SH-11") });
            Assert.Equal("SH-10", De(depois, "Chuveiro 2").Local.Verificacao.JaInserido);
            Assert.Contains("Chuveiro 2 tem mais de uma reserva de transição no modelo: SH-10 e SH-11. " +
                "Fique com um só e marque o que sobra como Descartado.", depois.Plano.Pendencias);
        }

        [Fact]
        public void AReservaQueParaDeNovoPedeAContinuacao()
        {
            var pedido = Pedido(Torre().Com(Terreo, Elemento(CategoriaDoPrisma.Viga, 95, 4600, 2700, 5800, 3000, -500, 0)));
            var antes = Planejar(pedido);
            var levada = De(Planejar(pedido, NoModelo(De(antes, "Chuveiro 2"), "SH-10", dx: 700)), "Chuveiro 2");
            var nova = TubosDaTransicao.DoPlano(De(antes, "Chuveiro 2")).Inserida(levada.Local, "SH-10", levada.Prumadas);
            var depois = antes.ComReservas(new[] { nova });
            Assert.Contains("SH-10: reto até o teto: Térreo (viga 95). Confira se a continuação já está no modelo.", depois.Plano.Pendencias);
            Assert.Equal(ClasseDeShaft.SemSaida, depois.Classificacao(Origem(depois, "Chuveiro 2")).Classe);
            // A continuação é outra transição, que o plano do tipo não mostra.
            Assert.Null(TubosDaTransicao.De(levada.Local).Inserida(levada.Local, "SH-11", levada.Prumadas));
        }

        /// <summary>O shaft do tipo pode entrar antes da reserva dele.</summary>
        [Fact]
        public void AReservaAchaAOrigemQueJaEstaNoModelo()
        {
            var antes = Planejar(Pedido(Torre()));
            var opcao = De(antes, "Chuveiro 2");
            var inserido = antes.ComInseridos(new Dictionary<LocalAnalisado, string> { [Origem(antes, "Chuveiro 2")] = "SH-01" });
            var nova = TubosDaTransicao.De(Origem(inserido, "Chuveiro 2")).Inserida(opcao.Local, "SH-10", opcao.Prumadas);
            var depois = inserido.ComReservas(new[] { nova });
            Assert.Equal(3, depois.Plano.Escolhidas.Count);
            Assert.Equal("SH-10", De(depois, "Chuveiro 2").Local.Verificacao.JaInserido);
            Assert.Equal("SH-01", Origem(depois, "Chuveiro 2").Verificacao.JaInserido);
        }

        [Fact]
        public void SemPlanoOuSemReservaOEstudoEOMesmo()
        {
            var pedido = Pedido(Torre());
            var comPlano = Planejar(pedido);
            Assert.Same(comPlano, comPlano.ComReservas(Array.Empty<OpcaoDeTransicao>()));
            var semPlano = AnalisePorAparelho.Executar(pedido, null, default);
            Assert.Same(semPlano, semPlano.ComReservas(new[] { PelaTransicao(De(comPlano, "Chuveiro 2"), "SH-10") }));
        }
    }
}
