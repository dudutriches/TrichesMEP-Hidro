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
    /// A thread própria recebe somente texto; toda operação Revit permanece no chamador. A barra corre sem medida:
    /// quem lê uma rede só conhece o total no fim. Fechar ou Cancelar sinaliza o token. Dispose fecha
    /// programaticamente sem cancelar.
    /// </summary>
    public sealed class ProgressoOperacao : IDisposable
    {
        readonly EstadoProgresso _estado = new EstadoProgresso();
        readonly ManualResetEventSlim _pronta = new ManualResetEventSlim();
        readonly Thread _thread;
        Dispatcher _dispatcher;
        Window _janela;
        TextBlock _texto;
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

        public void Informar(string mensagem)
        {
            if (Volatile.Read(ref _descartado) != 0) return;
            if (_falha != null) throw new InvalidOperationException("A janela de progresso foi interrompida.", _falha);
            if (_dispatcher.HasShutdownStarted || Token.IsCancellationRequested) return;
            try
            {
                _dispatcher.BeginInvoke(new Action(() =>
                {
                    if (Volatile.Read(ref _descartado) != 0 || Token.IsCancellationRequested) return;
                    _texto.Text = mensagem ?? "";
                }));
            }
            // A janela está fechando: não há mais onde mostrar este progresso.
            catch (InvalidOperationException) when (_dispatcher.HasShutdownStarted) { }
        }

        /// <summary>
        /// Faz fora da thread do Revit uma conta que não usa a API dele. A janela só abre se a conta passar de meio segundo. Cancelar lança
        /// <see cref="OperationCanceledException"/> sem esperar a conta, que recebe o token para também parar.
        /// </summary>
        public static T Calcular<T>(string titulo, string mensagem, Func<CancellationToken, T> conta)
        {
            // Sem Dispose: depois de Cancelar, a conta ainda lê o token até parar.
            var corte = new CancellationTokenSource();
            var calculo = Task.Run(() => conta(corte.Token), corte.Token);
            if (Task.WaitAny(new Task[] { calculo }, 500) < 0)
                try
                {
                    using (var progresso = new ProgressoOperacao(titulo))
                    {
                        progresso.Informar(mensagem);
                        Task.WaitAny(new Task[] { calculo }, progresso.Token);
                    }
                }
                catch { corte.Cancel(); throw; }
            return calculo.GetAwaiter().GetResult();
        }

        void Abrir(string titulo)
        {
            bool iniciou = false;
            try
            {
                _dispatcher = Dispatcher.CurrentDispatcher;
                _texto = new TextBlock { Text = "Preparando…", TextWrapping = TextWrapping.Wrap, MinHeight = 36 };
                var barra = new ProgressBar { IsIndeterminate = true, Height = 18, Margin = new Thickness(0, 8, 0, 12) };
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
                painel.Children.Add(barra);
                painel.Children.Add(cancelar);
                _janela = new Window
                {
                    Title = titulo, Width = 440, SizeToContent = SizeToContent.Height,
                    FontFamily = FonteDasJanelas.Familia,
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
