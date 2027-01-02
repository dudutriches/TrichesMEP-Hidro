using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Xunit;

namespace TrichesMEP.Hidro.Tests
{
    [Collection(ThreadSta.UmaPorVez)]
    public sealed class TutorialTests
    {
        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr janela);

        private static Window Janela() => new Window
        {
            ShowInTaskbar = false, ShowActivated = false, Width = 60, Height = 60,
            WindowStyle = WindowStyle.None, Left = -32000, Top = -32000
        };

        [Fact]
        public void AbrirDialogoPreservaSomenteAConsultaAoTutorial()
        {
            ThreadSta.EmSta(() =>
            {
                Window tutorial = Janela(), outra = Janela(), dialogo = Janela();
                var comando = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Comandos.Tutorial", true);
                var manter = comando.GetMethod("ManterConsultaDisponivel", BindingFlags.NonPublic | BindingFlags.Static);
                manter.Invoke(null, new object[] { tutorial });
                bool consultaAtiva = false, outraAtiva = true;
                try
                {
                    outra.Show();
                    tutorial.Show();
                    dialogo.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        consultaAtiva = IsWindowEnabled(new WindowInteropHelper(tutorial).Handle);
                        outraAtiva = IsWindowEnabled(new WindowInteropHelper(outra).Handle);
                        dialogo.Close();
                    }));
                    dialogo.ShowDialog();
                    Assert.True(consultaAtiva, "Tutorial bloqueado pelo diálogo.");
                    Assert.False(outraAtiva, "Outra janela reabilitada durante a consulta.");
                    Assert.True(IsWindowEnabled(new WindowInteropHelper(outra).Handle), "A janela original não voltou ao fechar.");
                }
                finally
                {
                    tutorial.Close();
                    outra.Close();
                }
            });
        }
    }
}
