using System.Linq;
using System.Text.RegularExpressions;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.CenarioDoTipo;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A coluna Motivo da lista do tipo: o que decidiu a classe e o desvio, sem crescer sem limite.</summary>
    public sealed class MotivoNaListaTests
    {
        private const string SemForro = "Forro não lido no ponto crítico do desvio em Tipo 2. E mais 2.";

        private static string[] Linhas(ResultadoDaAnalise r, string aparelho = "Chuveiro 1") =>
            TextoDaDescida.MotivoNaLista(Origem(r, aparelho), r).Split('\n');

        private static ResultadoDaAnalise Refinado(ResultadoDaAnalise r)
        {
            var estudo = r.Refinar(null, default);
            return estudo.Aplicar(estudo.Alteracoes);
        }

        [Fact]
        public void AntesDeRefinarDizAClasseOPiorFatoEODesvio()
        {
            var r = Planejar(Pedido(Torre()));
            Assert.Equal(new[] { "Falta conferir", SemForro, "Desvio de 0,31 m em Tipo 2" }, Linhas(r));
            Assert.Contains("Percurso em planta de 0,31 m", r.Plano.Para(Origem(r, "Chuveiro 1")).Descricao);
            var semPlano = AnalisePorAparelho.Executar(Pedido(Torre()), null, default);
            Assert.Equal(new[] { "viga 89" }, Linhas(semPlano));
        }

        [Fact]
        public void DepoisDeRefinarOMotivoEODaClasse()
        {
            var r = Refinado(Planejar(Pedido(Torre())));
            foreach (var linha in r.Locais.Where(l => r.Classificacao(l) != null))
            {
                var classe = r.Classificacao(linha);
                string[] linhas = TextoDaDescida.MotivoNaLista(linha, r).Split('\n');
                Assert.Equal(classe.Titulo, linhas[0]);
                // O mesmo fato e a mesma conta dos outros, sem o que fazer.
                Assert.StartsWith(Regex.Replace(linhas[1], " E mais [0-9]+[.]$", ""), classe.Motivo);
                Assert.Equal(Regex.Match(linhas[1], " E mais [0-9]+[.]$").Value, Regex.Match(classe.Motivo, " E mais [0-9]+[.]$").Value);
                Assert.DoesNotContain("Confira", linhas[1]);
                Assert.StartsWith("Desvio de ", Assert.Single(linhas.Skip(2)));
            }
        }

        [Fact]
        public void OShaftEAReservaQueJaExistemAparecemComOCodigo()
        {
            var pedido = Pedido(Torre());
            var antes = Planejar(pedido);
            var depois = Planejar(pedido, NoModelo(antes.Plano.Para(Origem(antes, "Chuveiro 1")), "SH-10"));
            Assert.Equal(new[] { "Falta conferir", SemForro, "Desvio de 0,31 m em Tipo 2, reserva SH-10" }, Linhas(depois));
            var comOTipo = antes.ComInseridos(new[] { Origem(antes, "Chuveiro 1") }.ToDictionary(l => l, _ => "SH-01"));
            Assert.Equal(new[] { "Falta conferir", "já inserido: SH-01", SemForro }, Linhas(comOTipo).Take(3));
        }

        /// <summary>O nome do pavimento é do usuário, e pode ser longo. O pior fato fica inteiro, nunca há reticências, e do desvio sai só
        /// o pavimento: é pelo percurso que se vê o tubo comprido.</summary>
        [Fact]
        public void QuandoOTextoPassaDoLimiteOPercursoContinuaNaLista()
        {
            string longo = new string('x', 110);
            var pedido = Pedido(Torre());
            var c = pedido.Caminho;
            var caminho = new CaminhoDaDescida(c.Analisado, c.Pavimentos.Select(p => new PavimentoDaDescida(p.Nome + longo, p.Pavimento,
                p.AreasSemShaft, p.Vagas, p.Pecas)).ToArray(), c.Saida, c.AreasSemTubo);
            var r = Planejar(new PedidoPorAparelho(caminho, pedido.Clicados, 450, 120, 1, 1, pedido.Existentes, pedido.PontosDoUsuario,
                pedido.Alturas, pedido.PendenciasDaLeitura, pedido.AvisosDaLeitura));
            Assert.Equal(new[] { "Falta conferir", SemForro.Replace("Tipo 2", "Tipo 2" + longo), "Desvio de 0,31 m" }, Linhas(r));
            Assert.Contains(longo, r.Plano.Para(Origem(r, "Chuveiro 1")).Descricao);
            // Sem o código, o desvio que já entrou fica igual ao que falta.
            var opcao = r.Plano.Para(Origem(r, "Chuveiro 1"));
            var depois = r.ComReservas(new[] { TubosDaTransicao.DoPlano(opcao).Inserida(opcao.Local, "SH-10", opcao.Prumadas) });
            Assert.Equal("Desvio de 0,31 m, reserva SH-10", Linhas(depois).Last());
        }
    }
}
