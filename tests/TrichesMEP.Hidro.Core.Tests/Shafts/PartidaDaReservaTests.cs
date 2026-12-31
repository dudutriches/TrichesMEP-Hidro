using System;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ShaftsInseridosTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A reserva de transição entra antes do shaft do tipo, como manda o guia: a nova análise parte do lugar que o plano usou.</summary>
    public sealed class PartidaDaReservaTests
    {
        private static PredioEmTorre TorreLivre() => Padrao()
            .Com(Tipo3, Peca(TipoDePeca.Tanque, 1300, 2110, 1500, 2310))
            .Com(Tipo2, Elemento(CategoriaDoPrisma.Viga, 89, 0, 1800, 1900, 2700, -500, 0));

        // A viga para a prumada, e no canto preferido o tubo não tem por onde sair: o plano muda o shaft de canto no tipo.
        private static PredioEmTorre Torre() => TorreLivre().ComAreaSemTubo(Regiao(950, 0, 2800, 3000));

        [Theory]
        [InlineData(0)]
        [InlineData(29)]
        public void ALinhaVoltaAoCantoDeOndeAReservaSai(double graus)
        {
            var pedido = Pedido(Torre().Movido(p => Girado(p, graus, default)));
            var antes = Planejar(pedido);
            var opcao = Assert.Single(antes.Plano.Escolhidas);
            Assert.Contains(antes.Plano.Pendencias, p => p.Contains("para viabilizar a transição"));

            var depois = Planejar(pedido, NoModelo(opcao, "SH-05"));
            var linha = depois.Locais[0];
            MesmoRetangulo(antes.Locais[0].Local.Retangulo, linha.Local.Retangulo);
            Assert.Equal(antes.Locais.Select(l => l.Lugar.Nome), depois.Locais.Select(l => l.Lugar.Nome));
            var pronta = depois.Plano.Para(linha);
            Assert.Equal("SH-05", pronta.Local.Verificacao.JaInserido);
            Assert.Equal(opcao.Simulacao.Eixos.Sum(e => e.PercursoMm), pronta.Simulacao.Eixos.Sum(e => e.PercursoMm), 3);
            Assert.Contains(depois.Plano.Pendencias, p => p.StartsWith("A posição sugerida para ") &&
                p.Contains(" no tipo para chegar à reserva SH-05. "));

            // O shaft do tipo entra depois, no mesmo lugar, e a linha não muda mais.
            var shaft = ShaftAInserir.Preparar(new[] { linha }, new[] { "SH-05" }, pedido.Existentes, depois.AlturasDoAnalisado).Single();
            Assert.Equal(antes.Locais[0].Local.Centro.X, shaft.Base.X, 3);
        }

        /// <summary>O lugar guardado ficou com um pilar, com outro shaft ou numa área sem shaft: a linha fica no canto de hoje.</summary>
        [Theory]
        [InlineData("pilar")]
        [InlineData("área")]
        [InlineData("shaft")]
        public void OLugarGuardadoQueFoiTomadoNaoVolta(string tomadoPor)
        {
            var opcao = Assert.Single(Planejar(Pedido(Torre())).Plano.Escolhidas);
            var canto = opcao.Origens[0].Local.Retangulo;
            double x0 = canto.Min(p => p.X), y0 = canto.Min(p => p.Y), x1 = canto.Max(p => p.X), y1 = canto.Max(p => p.Y);
            var torre = tomadoPor == "pilar" ? Torre().Com(Tipo3, Elemento(CategoriaDoPrisma.Pilar, 70, x0, y0, x1, y1, 0, 2850))
                : tomadoPor == "área" ? Torre().ComAreaSemShaft(Tipo3, Regiao(x0, y0, x1, y1)) : Torre();
            var p = Pedido(torre);
            var pedido = tomadoPor != "shaft" ? p : new PedidoPorAparelho(p.Caminho, p.Clicados, p.LarguraMm, p.ProfundidadeMm, p.TubosDeEsgoto,
                p.TubosDePluvial, new[] { new ShaftExistente("SH-09", SituacaoDoShaft.Aprovado, canto) }, p.PontosDoUsuario, p.Alturas,
                p.PendenciasDaLeitura, p.AvisosDaLeitura);
            var depois = Planejar(pedido, NoModelo(opcao, "SH-05"));
            Assert.False(new RegiaoEmPlanta(depois.Locais[0].Local.Retangulo).Sobrepoe(canto));
            Assert.DoesNotContain(depois.Plano.Pendencias, a => a.Contains("para chegar à reserva"));
        }

        /// <summary>Descartar a reserva devolve a linha à busca.</summary>
        [Fact]
        public void ADescartadaNaoSeguraALinha()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            var depois = Planejar(pedido, NoModelo(Assert.Single(antes.Plano.Escolhidas), "SH-05", SituacaoDoShaft.Descartado));
            Assert.Equal(antes.Plano.Resumo, depois.Plano.Resumo);
            Assert.Contains(depois.Plano.Pendencias, p => p.Contains("para viabilizar a transição"));
        }

        /// <summary>O projetista levou outro canto da lista para a transição: é dele que os tubos saem.</summary>
        [Fact]
        public void OOutroCantoLevadoParaATransicaoPassaALinhaPrincipal()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            var opcao = Assert.Single(antes.Plano.Escolhidas);
            var livre = Planejar(Pedido(TorreLivre()));
            var outro = livre.Locais.First(l => l.Lugar.SegundaLinha && l.Descida.Situacao == SituacaoDaDescida.Para);
            var identidade = TubosDaTransicao.De(outro).Identidade(null);
            var depois = Planejar(Pedido(TorreLivre()), (0, new ShaftExistente("SH-05", SituacaoDoShaft.Sugerido,
                opcao.Local.Local.Retangulo, identidade, identidade.NivelMm)));
            MesmoRetangulo(outro.Local.Retangulo, depois.Locais[0].Local.Retangulo);
        }

        /// <summary>O lugar que o refinamento achou fora dos cantos também volta.</summary>
        [Fact]
        public void OLugarRefinadoForaDosCantosVolta()
        {
            var pedido = Pedido(ReservasProntasTests.Torre());
            var antes = Planejar(pedido);
            var origem = Origem(antes, "Chuveiro 2");
            var andada = origem.Local.Retangulo.Select(p => new Ponto(p.X - 130, p.Y, 0)).ToList();
            var (nivel, reserva) = NoModelo(antes.Plano.Para(origem), "SH-05");
            string contorno = string.Join(";", andada.Select(p => FormattableString.Invariant($"{p.X:0.###};{p.Y:0.###}")));
            string texto = reserva.Identidade.ToString();
            var identidade = IdentidadeDoShaft.Ler(texto.Substring(0, texto.IndexOf('@') + 1) + contorno);
            var depois = Planejar(pedido, (nivel, new ShaftExistente("SH-05", SituacaoDoShaft.Sugerido, reserva.Retangulo, identidade,
                identidade.NivelMm)));
            MesmoRetangulo(andada, Origem(depois, "Chuveiro 2").Local.Retangulo);
            Assert.Equal("SH-05", depois.Plano.Para(Origem(depois, "Chuveiro 2")).Local.Verificacao.JaInserido);
        }
    }
}
