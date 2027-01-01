using System.IO;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>O One Click e o Traçar Ramal ficam abertos depois do comando, com um hook WH_GETMESSAGE na thread do Revit.
    /// Durante a seleção de outro comando, esse hook toma o Esc (inclusive o que o EnterNaSelecao faz do Enter) e a
    /// seleção não termina. Cada comando fecha as sessões abertas antes de pedir seleção; fora do One Click, sem devolver
    /// a seleção, senão as peças dele viram a pré-seleção do comando seguinte.
    /// O Analisar Shafts não tem hook, mas a janela e a prévia dele também ficam abertas, e saem do mesmo jeito.</summary>
    public sealed class IsolamentoDeSessoesTests
    {
        private const string Implantacao = "SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: false)";
        private const string Tracado = "SessaoTracadoRamal.EncerrarSeAtiva()";
        private const string Shafts = "SessaoShafts.EncerrarSeAtiva()";

        [Theory]
        [InlineData(@"Revit\ModelagemHidrossanitaria\SessaoImplantacao.cs",
            "EncerrarSeAtiva(devolverSelecao: true)", Tracado, Shafts, "new SessaoImplantacao(app, opcoes)")]
        [InlineData(@"Revit\ModelagemHidrossanitaria\SessaoTracadoRamal.cs", Implantacao, Shafts, "new SessaoTracadoRamal(app,")]
        [InlineData(@"Revit\Shafts\SessaoShafts.cs", "EncerrarSeAtiva();", Implantacao, Tracado, "new SessaoShafts(")]
        [InlineData(@"Comandos\OneClickModelling.cs",
            "SessaoImplantacao.EncerrarSeAtiva(devolverSelecao: true)", Tracado, Shafts,
            "Selection.GetElementIds()", "PickObjects(")]
        [InlineData(@"Comandos\TracarRamal.cs",
            "SessaoTracadoRamal.MostrarSeAtiva()", Implantacao, Shafts,
            "Selection.GetElementIds()", "MontadorRamal.PontaPreSelecionada(", "PickObject(")]
        [InlineData(@"Comandos\VentilarRamal.cs", Implantacao, Tracado, Shafts, "new EnterNaSelecao(", "PickObject(")]
        [InlineData(@"Comandos\ConectarPrumada.cs",
            Implantacao, Tracado, Shafts, "JanelaAlturaJuncao.Escolher(", "new EnterNaSelecao(", "PickObject(")]
        [InlineData(@"Comandos\DiagnosticoRede.cs", Implantacao, Tracado, Shafts, "Selection.GetReferences()", "PickObjects(")]
        [InlineData(@"Comandos\EstudosPreliminares.cs",
            "JanelaWeb.VerificarAmbiente()", Implantacao, Tracado, Shafts, "Mostrar(")]
        [InlineData(@"Comandos\AnalisarShafts.cs", "SessaoShafts.MostrarSeAtiva()", "ExecucaoDeFerramenta.Executar(")]
        [InlineData(@"Comandos\FerramentasMep\ExecucaoDeFerramenta.cs", Implantacao, Tracado, Shafts, "corpo(ui)")]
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
