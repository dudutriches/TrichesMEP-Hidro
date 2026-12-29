using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;
using static TrichesMEP.Hidro.Core.Tests.Shafts.ReservasProntasTests;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>A lista guarda a marca de inserir enquanto a linha é a mesma: o lugar e o papel dela.</summary>
    public sealed class MesmaLinhaTests
    {
        [Fact]
        public void ORefinamentoMudaOsTubosEALinhaContinuaAMesma()
        {
            var antes = Planejar(Pedido(Torre()));
            var estudo = antes.Refinar(null, default);
            var depois = estudo.Aplicar(estudo.Alteracoes);
            Assert.NotEqual(antes.Locais, depois.Locais);
            Assert.All(antes.Locais.Zip(depois.Locais, (a, d) => a.MesmaLinha(d)), Assert.True);
            var inserido = depois.ComInseridos(depois.Locais.Take(1).ToDictionary(l => l, _ => "SH-01"));
            Assert.All(depois.Locais.Zip(inserido.Locais, (a, d) => a.MesmaLinha(d)), Assert.True);
            Assert.False(antes.Locais[0].MesmaLinha(antes.Locais[1]));
        }

        /// <summary>O lugar de antes continua na lista, como posição anterior. Não é mais o que se recomenda inserir.</summary>
        [Fact]
        public void AAlternativaAceitaTrocaALinha()
        {
            var antes = Planejar(Pedido(ComTudoInseridoTests.SoPorAlternativa()));
            var estudo = antes.BuscarAlternativas(null, default);
            var proposta = estudo.Alteracoes.First(a => a.RecuperaDescida);
            var depois = estudo.Aplicar(new[] { proposta });
            var mudou = antes.Locais.Where(l => !depois.Locais.Any(l.MesmaLinha)).ToList();
            Assert.False(Assert.Single(mudou).Lugar.SegundaLinha);
            Assert.Contains(depois.Locais, l => l.Lugar.SegundaLinha && l.Local == mudou[0].Local);
        }

        [Theory]
        [InlineData(0, "Plano atualizado. Confira a lista antes de inserir.")]
        [InlineData(1, "Plano atualizado. 1 lugar marcado mudou de posição e perdeu a marca. Confira a lista antes de inserir.")]
        [InlineData(3, "Plano atualizado. 3 lugares marcados mudaram de posição e perderam a marca. Confira a lista antes de inserir.")]
        public void AJanelaDizQuantasMarcasSairam(int semMarca, string esperado) =>
            Assert.Equal(esperado, TextoDeShafts.DoPlanoAtualizado(semMarca));
    }
}
