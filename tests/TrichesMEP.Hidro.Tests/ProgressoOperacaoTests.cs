using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using TrichesMEP.Hidro.Janelas;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>A conta longa fora da thread do Revit, com a janela de verdade.</summary>
    [Collection(ThreadSta.UmaPorVez)]
    public sealed class ProgressoOperacaoTests
    {
        private const uint Fechar = 0x0010;
        private const string Titulo = "TrichesMEP Hidro — ensaio do progresso";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string classe, string titulo);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr janela, uint mensagem, IntPtr w, IntPtr l);

        private static bool Aberta() => FindWindow(null, Titulo) != IntPtr.Zero;
        private static T Calcular<T>(Func<T> conta) => ProgressoOperacao.Calcular(Titulo, "Calculando…", _ => conta());

        [Fact]
        public void AContaCurtaNaoAbreJanelaESaiDaThreadDeQuemChama()
        {
            int daTela = Thread.CurrentThread.ManagedThreadId;
            var (thread, abriu) = Calcular(() => (Thread.CurrentThread.ManagedThreadId, Aberta()));
            Assert.NotEqual(daTela, thread);
            Assert.False(abriu);
        }

        [Fact]
        public void AContaLongaAbreAJanelaEElaFechaNoFim()
        {
            Assert.True(Calcular(() => SpinWait.SpinUntil(Aberta, TimeSpan.FromSeconds(20))));
            Assert.False(Aberta());
        }

        [Fact]
        public void CancelarDevolveATelaSemEsperarAConta()
        {
            using (var solta = new ManualResetEventSlim())
            {
                Assert.Throws<OperationCanceledException>(() => Calcular(() =>
                {
                    SpinWait.SpinUntil(Aberta, TimeSpan.FromSeconds(20));
                    PostMessage(FindWindow(null, Titulo), Fechar, IntPtr.Zero, IntPtr.Zero);
                    return solta.Wait(TimeSpan.FromSeconds(20));
                }));
                Assert.False(solta.IsSet);
                Assert.False(Aberta());
                solta.Set();
            }
        }

        // A conta esquecida disputaria o processador com o clique seguinte.
        [Fact]
        public void CancelarTambemParaAConta()
        {
            using (var parou = new ManualResetEventSlim())
            {
                Assert.Throws<OperationCanceledException>(() => ProgressoOperacao.Calcular(Titulo, "Calculando…", cancelar =>
                {
                    SpinWait.SpinUntil(Aberta, TimeSpan.FromSeconds(20));
                    PostMessage(FindWindow(null, Titulo), Fechar, IntPtr.Zero, IntPtr.Zero);
                    if (SpinWait.SpinUntil(() => cancelar.IsCancellationRequested, TimeSpan.FromSeconds(20))) parou.Set();
                    return 0;
                }));
                Assert.True(parou.Wait(TimeSpan.FromSeconds(20)));
            }
        }

        [Fact]
        public void OOneClickMostraOAndamentoEParaAoCancelar()
        {
            string fonte = File.ReadAllText(Path.Combine(Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "ModelagemHidrossanitaria",
                "DestinosVentilacao.cs"));
            Assert.Contains("ProgressoOperacao.Calcular(", fonte);
            Assert.Contains("cancelar => GeradorImplantacoes.Gerar(pecas, contexto, cancelar)", fonte);
        }

        [Fact]
        public void ARecusaDaContaChegaComOProprioTipo() =>
            Assert.Equal("sem rota", Assert.Throws<ArgumentException>(() => Calcular<int>(() => throw new ArgumentException("sem rota"))).Message);
    }
}
