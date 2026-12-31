using System;
using System.IO;
using System.Linq;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>Que peças andam e o que fica selecionado quem decide é a camada Revit, que só a bancada exercita. Aqui ficam presas no
    /// código a ordem e as condições dessas decisões; o que é conta ou texto está no Core.</summary>
    public sealed class SelecaoDasFerramentasMepTests
    {
        [Fact]
        public void ConectarSoPerguntaDepoisDasRecusasConhecidasEAntesDeMover()
        {
            // As outras peças selecionadas giravam e andavam com o móvel sem ser citadas.
            string conectar = Metodo("FluxoConectar.cs", "ExecutarPar(Document d, ");
            EmOrdem(conectar, "ValidacaoDeEscolha.DoisElementos(", "ConectoresRevit.EscolherPar(", "OperacoesMep.RecusarFixados(d, new[] { movel.Id });",
                "HashSet<ElementId>(Acompanhantes(", "OperacoesMep.RecusarFixados(d, grupo);", "fixoAntes.RecusarAcompanhantes(", "new TransactionGroup(");
            string mangueira = Metodo("MangueiraAdaptativa.cs", "void Conectar(Document d, ");
            EmOrdem(mangueira, "ConectoresRevit.EscolherPar(", "OperacoesMep.RecusarFixados(d, new[] { movel.Id });", "movida.RecusarPresa();",
                "FluxoConectar.Acompanhantes(", "estado.RecusarAcompanhantes(grupo);", "new TransactionGroup(");
        }

        [Fact]
        public void ConectarNaoPerguntaDasOutrasQuandoNadaSeMove()
        {
            // A mangueira que muda de plano é recolocada mesmo com os conectores encostados.
            Assert.Contains("Acompanhantes(mudarPlano || MovimentoMep.SaiDoLugar(par, alinhar), quemAcompanha)",
                Metodo("FluxoConectar.cs", "ExecutarPar(Document d, "));
            Assert.Contains("FluxoConectar.Acompanhantes(MovimentoMep.SaiDoLugar(par, alinhar: true), quemAcompanha)",
                Metodo("MangueiraAdaptativa.cs", "void Conectar(Document d, "));
        }

        [Fact]
        public void SoOElementoEscolhidoTiraAsOutrasDaSelecao()
        {
            // Com elas ainda selecionadas, o Conectar seguinte repetiria a pergunta. Nas outras respostas a seleção volta como estava.
            string pergunta = Metodo("FluxoConectar.cs", "ICollection<ElementId> PerguntarDasOutras(");
            EmOrdem(pergunta, "ui.Selection.SetElementIds(outras);", "dialogo.Show()", "finally",
                "ui.Selection.SetElementIds(escolha == TaskDialogResult.CommandLink1 ? semTubulacao : selecao);");
        }

        private static string Metodo(string arquivo, string assinatura)
        {
            string fonte = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "FerramentasMep", arquivo))
                .Replace("\r\n", "\n");
            int inicio = fonte.IndexOf(assinatura, StringComparison.Ordinal);
            Assert.True(inicio >= 0, arquivo + " não tem " + assinatura);
            return fonte.Substring(inicio, fonte.IndexOf("\n        }\n", inicio, StringComparison.Ordinal) - inicio);
        }

        private static void EmOrdem(string codigo, params string[] trechos)
        {
            int[] posicoes = trechos.Select(t => codigo.IndexOf(t, StringComparison.Ordinal)).ToArray();
            for (int i = 0; i < trechos.Length; i++)
                Assert.True(posicoes[i] > (i == 0 ? -1 : posicoes[i - 1]), "Fora do código ou da ordem: " + trechos[i]);
        }
    }
}
