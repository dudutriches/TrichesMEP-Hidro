using System.Linq;
using TrichesMEP.Hidro.Core.FerramentasMep;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.FerramentasMep
{
    public sealed class AcompanhantesDoMovelTests
    {
        private const int Fixo = 10, Movel = 20, Mangueira = 30;

        [Theory]
        [InlineData(new int[0], new int[0])]
        [InlineData(new[] { Fixo }, new int[0])]
        [InlineData(new[] { Movel, Fixo }, new int[0])]
        [InlineData(new[] { Fixo, 41, Movel, 42 }, new[] { 41, 42 })]
        // O corpo e os dois terminais da mangueira chegam com o id do corpo: selecionados juntos, contam como uma peça.
        [InlineData(new[] { Mangueira, Mangueira, Mangueira }, new[] { Mangueira })]
        [InlineData(new[] { Mangueira, 41, Mangueira, Fixo }, new[] { Mangueira, 41 })]
        public void OutrasSaoAsSelecionadasQueNaoSaoOFixoNemOMovel(int[] selecionadas, int[] outras) =>
            Assert.Equal(outras, AcompanhantesDoMovel.Outras(selecionadas, Fixo, Movel));

        [Theory]
        [InlineData(Mangueira, Movel)]
        [InlineData(Fixo, Mangueira)]
        public void CorpoETerminaisDaMangueiraDoComandoNaoSaoOutrasPecas(int fixo, int movel) =>
            Assert.Empty(AcompanhantesDoMovel.Outras(new[] { Mangueira, Mangueira, Mangueira }, fixo, movel));

        [Theory]
        [InlineData(1, 0, 0, "1 tubo")]
        [InlineData(0, 1, 0, "1 conexão")]
        [InlineData(0, 0, 1, "1 outra peça")]
        [InlineData(2, 1, 0, "2 tubos e 1 conexão")]
        [InlineData(0, 3, 2, "3 conexões e 2 outras peças")]
        [InlineData(4, 2, 1, "4 tubos, 2 conexões e 1 outra peça")]
        public void AlcanceContaPorTipoAsOutrasPecas(int tubos, int conexoes, int demais, string lista) =>
            Assert.Equal("Além do elemento fixo e do móvel, a seleção tem " + lista + ".",
                AcompanhantesDoMovel.Alcance(tubos, conexoes, demais));

        [Fact]
        public void NenhumaPecaFicaForaDaConta()
        {
            foreach (int tubos in Enumerable.Range(0, 6))
            foreach (int conexoes in Enumerable.Range(0, 6))
            foreach (int demais in Enumerable.Range(tubos + conexoes == 0 ? 1 : 0, 6))
            {
                string alcance = AcompanhantesDoMovel.Alcance(tubos, conexoes, demais);
                Assert.Equal(tubos + conexoes + demais, alcance.Split(' ').Sum(p => int.TryParse(p, out int n) ? n : 0));
            }
        }

        [Theory]
        [InlineData(1, false, "Há outra peça selecionada. Mover também essa peça?")]
        [InlineData(1, true, "Há outra peça selecionada. Girar e mover também essa peça?")]
        [InlineData(2, false, "Há outras peças selecionadas. Mover também essas peças?")]
        [InlineData(5, true, "Há outras peças selecionadas. Girar e mover também essas peças?")]
        public void PerguntaDizSeAsOutrasTambemGiram(int outras, bool alinhar, string pergunta) =>
            Assert.Equal(pergunta, AcompanhantesDoMovel.Pergunta(null, alinhar, outras));

        [Fact]
        public void GiroOferecidoEOutrasPecasCabemNumaPerguntaSo() =>
            Assert.Equal("Girar 90°?", AcompanhantesDoMovel.Pergunta("Girar 90°?", alinhar: true, outras: 2));

        [Theory]
        [InlineData(1, false, "Mover só o elemento escolhido", "Mover também a outra peça")]
        [InlineData(1, true, "Girar e mover só o elemento escolhido", "Girar e mover também a outra peça")]
        [InlineData(3, false, "Mover só o elemento escolhido", "Mover também as outras peças")]
        [InlineData(3, true, "Girar e mover só o elemento escolhido", "Girar e mover também as outras peças")]
        public void CadaRespostaDizOQueSeMove(int outras, bool alinhar, string soOEscolhido, string tambemAsOutras)
        {
            Assert.Equal(soOEscolhido, AcompanhantesDoMovel.SoOEscolhido(alinhar));
            Assert.Equal(tambemAsOutras, AcompanhantesDoMovel.TambemAsOutras(alinhar, outras));
        }
    }
}
