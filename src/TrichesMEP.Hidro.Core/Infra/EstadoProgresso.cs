using System;
using System.Threading;

namespace TrichesMEP.Hidro.Core.Infra
{
    /// <summary>Checkpoint monotônico e cancelamento compartilhados entre processamento e janela.</summary>
    public sealed class EstadoProgresso : IDisposable
    {
        readonly object _trava = new object();
        readonly CancellationTokenSource _cancelamento = new CancellationTokenSource();
        readonly CancellationToken _token;
        int _percentual;
        bool _descartado;

        public EstadoProgresso() { _token = _cancelamento.Token; }
        public CancellationToken Token => _token;

        public int Informar(int concluidos, int total)
        {
            if (total <= 0) throw new ArgumentOutOfRangeException(nameof(total));
            if (concluidos < 0 || concluidos > total) throw new ArgumentOutOfRangeException(nameof(concluidos));
            lock (_trava)
            {
                if (!_descartado && !_token.IsCancellationRequested)
                    _percentual = Math.Max(_percentual, (int)((long)concluidos * 100 / total));
                return _percentual;
            }
        }

        public void Cancelar()
        {
            lock (_trava)
                if (!_descartado) _cancelamento.Cancel();
        }

        public void Dispose()
        {
            lock (_trava)
            {
                if (_descartado) return;
                _descartado = true;
                _cancelamento.Dispose();
            }
        }
    }
}
