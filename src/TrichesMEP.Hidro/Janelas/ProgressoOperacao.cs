using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Janelas
{
    /// <summary>
    /// A thread própria recebe somente contagens e texto; toda operação Revit permanece no chamador.
    /// Fechar ou Cancelar sinaliza o token. Dispose fecha programaticamente sem cancelar.
    /// </summary>
    public sealed class ProgressoOperacao : IDisposable
    {
        readonly EstadoProgresso _estado = new EstadoProgresso();
        readonly ManualResetEventSlim _pronta = new ManualResetEventSlim();
        readonly Thread _thread;
        Dispatcher _dispatcher;
        Window _janela;
        TextBlock _texto;
        ProgressBar _barra;
        Exception _falha;
        int _descartado;

        public ProgressoOperacao(string titulo)
        {
            _thread = new Thread(() => Abrir(titulo)) { IsBackground = true, Name = "TrichesMEP Hidro: progresso" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            _pronta.Wait();
            if (_falha != null)
            {
                _thread.Join();
                Dispose();
                throw new InvalidOperationException("Não foi possível abrir a janela de progresso.", _falha);
            }
        }

        public CancellationToken Token => _estado.Token;

        public void Informar(int completed, int total, string message)
        {
            if (Volatile.Read(ref _descartado) != 0) return;
            if (_falha != null) throw new InvalidOperationException("A janela de progresso foi interrompida.", _falha);
            int percentual = _estado.Informar(completed, total);
            if (_dispatcher.HasShutdownStarted || Token.IsCancellationRequested) return;
            try
            {
                _dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Volatile.Read(ref _descartado) != 0 || Token.IsCancellationRequested) return;
                    _barra.Value = percentual;
                    _texto.Text = message ?? "";
                }));
            }
            // A janela está fechando: não há mais onde mostrar este progresso.
            catch (InvalidOperationException) when (_dispatcher.HasShutdownStarted) { }
        }

        void Abrir(string titulo)
        {
            bool iniciou = false;
            try
            {
                _dispatcher = Dispatcher.CurrentDispatcher;
                _texto = new TextBlock { Text = "Preparando…", TextWrapping = TextWrapping.Wrap, MinHeight = 36 };
                _barra = new ProgressBar { Minimum = 0, Maximum = 100, Height = 18, Margin = new Thickness(0, 8, 0, 12) };
                var cancelar = new Button { Content = "Cancelar", Width = 100, Height = 28, HorizontalAlignment = HorizontalAlignment.Right };
                Action pedirCancelamento = () =>
                {
                    _estado.Cancelar();
                    cancelar.IsEnabled = false;
                    _texto.Text = "Cancelando…";
                };
                cancelar.Click += (s, e) => pedirCancelamento();
                var painel = new StackPanel { Margin = new Thickness(20) };
                painel.Children.Add(_texto);
                painel.Children.Add(_barra);
                painel.Children.Add(cancelar);
                _janela = new Window
                {
                    Title = titulo, Width = 440, SizeToContent = SizeToContent.Height,
                    ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    ShowInTaskbar = false, Topmost = true, Content = painel
                };
                _janela.Closing += (s, e) => { if (Volatile.Read(ref _descartado) == 0) _estado.Cancelar(); };
                _janela.Closed += (s, e) => _dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
                _janela.KeyDown += (s, e) => { if (e.Key == Key.Escape) { pedirCancelamento(); e.Handled = true; } };
                _janela.Show();
                iniciou = true;
                _pronta.Set();
                Dispatcher.Run();
            }
            catch (Exception ex)
            {
                _falha = ex;
                _estado.Cancelar();
                if (!iniciou) _pronta.Set();
            }
            finally
            {
                if (_dispatcher != null && !_dispatcher.HasShutdownStarted) _dispatcher.InvokeShutdown();
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _descartado, 1) != 0) return;
            if (_thread.IsAlive && !_dispatcher.HasShutdownStarted)
            {
                try
                {
                    _dispatcher.Invoke(new Action(() =>
                    {
                        _janela?.Close();
                        if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
                    }));
                }
                // O dispatcher da janela encerrou depois da checagem acima: não resta o que fechar.
                catch (TaskCanceledException) { }
                catch (InvalidOperationException) when (_dispatcher.HasShutdownStarted) { }
            }
            if (Thread.CurrentThread != _thread) _thread.Join();
            _estado.Dispose();
            _pronta.Dispose();
        }
    }
}
