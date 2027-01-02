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

        [DllImport("user32.dll")]
        private static extern bool EnableWindow(IntPtr janela, bool habilitar);

        private static Window Janela() => new Window
        {
            ShowInTaskbar = false, ShowActivated = false, Width = 60, Height = 60,
            WindowStyle = WindowStyle.None, Left = -32000, Top = -32000
        };

        [Fact]
        public void TutorialAbertoDuranteODialogoRecebeOCapituloSemHabilitarOFundo()
        {
            ThreadSta.EmSta(() =>
            {
                const string chave = "TrichesMEP.Hidro.Tutorial", ir = chave + ".Ir";
                var dominio = AppDomain.CurrentDomain;
                var janelaAnterior = dominio.GetData(chave);
                var navegarAnterior = dominio.GetData(ir);
                var comando = Repositorio.Produto("TrichesMEP.Hidro").GetType("TrichesMEP.Hidro.Comandos.Tutorial", true);
                var abrir = comando.GetMethod("AbrirParaConsulta", BindingFlags.NonPublic | BindingFlags.Static);
                var mostrar = comando.GetMethod("MostrarConsulta", BindingFlags.NonPublic | BindingFlags.Static);
                Window tutorial = Janela(), fundo = Janela(), dialogo = Janela();
                Exception falha = null;
                int recebido = 0;
                bool habilitadaAoAbrir = false, bloqueada = false, consultaAtiva = false, fundoAtivo = true;
                try
                {
                    fundo.Show();
                    dialogo.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            var controle = new WindowInteropHelper(tutorial);
                            tutorial.SourceInitialized += (s, e) => EnableWindow(controle.Handle, false);
                            mostrar.Invoke(null, new object[] { tutorial });
                            var handle = controle.Handle;
                            habilitadaAoAbrir = IsWindowEnabled(handle);
                            EnableWindow(handle, false);
                            bloqueada = !IsWindowEnabled(handle);
                            dominio.SetData(chave, tutorial);
                            dominio.SetData(ir, new Action<int>(n => recebido = n));
                            abrir.Invoke(null, new object[] { IntPtr.Zero, 3 });
                            consultaAtiva = IsWindowEnabled(handle);
                            fundoAtivo = IsWindowEnabled(new WindowInteropHelper(fundo).Handle);
                            abrir.Invoke(null, new object[] { IntPtr.Zero, 18 });
                        }
                        catch (Exception ex) { falha = ex; }
                        finally { dialogo.Close(); }
                    }));
                    dialogo.ShowDialog();
                    Assert.Null(falha);
                    Assert.True(habilitadaAoAbrir);
                    Assert.True(bloqueada);
                    Assert.True(consultaAtiva);
                    Assert.False(fundoAtivo);
                    Assert.Equal(3, recebido);
                }
                finally
                {
                    dominio.SetData(chave, janelaAnterior);
                    dominio.SetData(ir, navegarAnterior);
                    tutorial.Close();
                    fundo.Close();
                }
            });
        }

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
