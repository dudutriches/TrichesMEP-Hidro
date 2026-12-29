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
        private static T Calcular<T>(Func<T> conta) => ProgressoOperacao.Calcular(Titulo, "Calculando…", conta);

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

        [Fact]
        public void OOneClickMostraOAndamentoDoCalculo() => Assert.Contains("ProgressoOperacao.Calcular(", File.ReadAllText(Path.Combine(
            Repositorio.Raiz, "src", "TrichesMEP.Hidro", "Revit", "ModelagemHidrossanitaria", "DestinosVentilacao.cs")));

        [Fact]
        public void ARecusaDaContaChegaComOProprioTipo() =>
            Assert.Equal("sem rota", Assert.Throws<ArgumentException>(() => Calcular<int>(() => throw new ArgumentException("sem rota"))).Message);
    }
}
