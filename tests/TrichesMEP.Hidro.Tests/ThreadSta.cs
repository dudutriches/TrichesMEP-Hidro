using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;

namespace TrichesMEP.Hidro.Tests
{
    /// <summary>As janelas do WPF só nascem numa thread STA, e o xUnit roda os testes em outra.</summary>
    internal static class ThreadSta
    {
        /// <summary>A coleção do xUnit de toda classe que usa <see cref="EmSta"/>. Fora dela, as classes rodam em paralelo, e o
        /// WPF trava o processo quando a thread de uma janela encerra enquanto a de outra desenha.</summary>
        internal const string UmaPorVez = "Janelas do WPF, uma por vez";

        internal static void EmSta(Action corpo)
        {
            Exception erro = null;
            var thread = new Thread(() =>
            {
                try { corpo(); }
                catch (Exception ex) { erro = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (erro != null) ExceptionDispatchInfo.Capture(erro is TargetInvocationException t && t.InnerException != null ? t.InnerException : erro).Throw();
        }
    }
}
