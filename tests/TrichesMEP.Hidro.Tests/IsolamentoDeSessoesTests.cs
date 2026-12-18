using System.IO;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O One Click e o Traçar Ramal ficam abertos depois do comando, com um hook WH_GETMESSAGE na thread do Revit.
    /// Durante a seleção de outro comando, esse hook toma o Esc (inclusive o que o EnterNaSelecao faz do Enter) e a
    /// seleção não termina. Cada comando fecha as sessões abertas antes de pedir seleção; fora do One Click, sem devolver
    /// a seleção, senão as peças dele viram a pré-seleção do comando seguinte.</summary>
    public sealed class IsolamentoDeSessoesTests
    {
        private const string Implantacao = "SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false)";
        private const string Tracado = "SessaoTracadoRamal.EncerrarSeAtiva()";

        [Theory]
        [InlineData(@"Revit\ModelagemHidrossanitaria\SessaoImplantacao.cs",
            "EncerrarSeAtiva(devolverSelecao: true)", Tracado, "new SessaoImplantacao(app, opcoes)")]
        [InlineData(@"Revit\ModelagemHidrossanitaria\SessaoTracadoRamal.cs", Implantacao, "new SessaoTracadoRamal(app,")]
        [InlineData(@"Comandos\OneClickModelling.cs",
            "SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: true)", Tracado, "Selection.GetElementIds()", "PickObjects(")]
        [InlineData(@"Comandos\TracarRamal.cs",
            "SessaoTracadoRamal.MostrarSeAtiva()", Implantacao, "JanelaDeclividadeRamal.Escolher(", "PickObject(")]
        [InlineData(@"Comandos\VentilarRamal.cs", Implantacao, Tracado, "new EnterNaSelecao(", "PickObject(")]
        [InlineData(@"Comandos\ConectarPrumada.cs", Implantacao, Tracado, "JanelaAlturaJuncao.Escolher(", "new EnterNaSelecao(", "PickObject(")]
        [InlineData(@"Comandos\DiagnosticoRede.cs", Implantacao, Tracado, "Selection.GetReferences()", "PickObjects(")]
        [InlineData(@"Comandos\FerramentasMep\ExecucaoDeFerramenta.cs", Implantacao, Tracado, "corpo(ui)")]
        public void FechaAsSessoesAbertasAntesDaSelecao(string arquivo, params string[] emOrdem)
        {
            string fonte = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", arquivo));
            int anterior = -1;
            foreach (string trecho in emOrdem)
            {
                int posicao = fonte.IndexOf(trecho, System.StringComparison.Ordinal);
                Assert.True(posicao > anterior, $"{arquivo}: \"{trecho}\" falta ou vem antes do trecho anterior.");
                anterior = posicao;
            }
        }
    }
}
