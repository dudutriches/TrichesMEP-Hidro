using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Janelas;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>A análise fora da thread do Revit, uma por vez, e a volta dela à janela. Não chama o Revit. A sessão usa tudo
    /// daqui na thread da janela.</summary>
    internal sealed class CalculoDeShafts : IProgress<double>
    {
        private readonly JanelaShafts _janela;
        private readonly EstadoDeShafts _estado;
        private CancellationTokenSource _corte; // nulo sem cálculo em curso
        private bool _encerrado;

        internal CalculoDeShafts(JanelaShafts janela, EstadoDeShafts estado) { _janela = janela; _estado = estado; }

        /// <summary>Falso, sem começar, com outro cálculo em curso.</summary>
        /// <param name="guardar">Recebe o resultado que vale, antes de a janela mostrá-lo.</param>
        internal bool Iniciar(Func<IProgress<double>, CancellationToken, ResultadoDaAnalise> conta, Action<ResultadoDaAnalise> guardar)
        {
            if (!_estado.Iniciar()) return false;
            _corte = new CancellationTokenSource();
            CancellationToken cancelar = _corte.Token;
            Task.Run(() =>
            {
                var (resultado, recusa) = Executar(conta, cancelar);
                NaJanela(() => Voltar(resultado, recusa, guardar));
            });
            _janela.MostrarEstado();
            return true;
        }

        /// <summary>Só pede: quem libera a janela é a volta. O pedido repetido não faz nada.</summary>
        internal void Cancelar()
        {
            if (!_estado.Cancelar()) return;
            _corte.Cancel();
            _janela.MostrarEstado();
        }

        /// <summary>O cálculo em curso é cortado, e a volta dele não toca mais em nada.</summary>
        internal void Encerrar()
        {
            _encerrado = true;
            _corte?.Cancel();
        }

        void IProgress<double>.Report(double fracao) => NaJanela(() => { if (!_encerrado) _janela.MostrarProgresso(fracao); });

        private (ResultadoDaAnalise Resultado, string Recusa) Executar(Func<IProgress<double>, CancellationToken, ResultadoDaAnalise> conta,
            CancellationToken cancelar)
        {
            var relogio = Stopwatch.StartNew();
            try
            {
                ResultadoDaAnalise resultado = conta(this, cancelar);
                Log.Info($"Analisar Shafts: análise em {relogio.ElapsedMilliseconds} ms; " +
                    $"locais={resultado.Locais.Count}, descartados={resultado.Descartados.Count}, " +
                    $"pendências={resultado.Pendencias.Count}.");
                return (resultado, null);
            }
            catch (OperationCanceledException)
            {
                Log.Info($"Analisar Shafts: análise cancelada em {relogio.ElapsedMilliseconds} ms.");
                return (null, null);
            }
            catch (InvalidOperationException recusa)
            {
                Log.Info($"Analisar Shafts: análise recusada em {relogio.ElapsedMilliseconds} ms: {recusa.Message}");
                return (null, recusa.Message);
            }
            catch (Exception ex)
            {
                Log.Erro("Analisar Shafts: o cálculo falhou.", ex);
                return (null, "O cálculo falhou. Os detalhes estão no log.");
            }
        }

        // O estado muda primeiro: fora de um resultado, a janela esvazia a lista a cada vez que o mostra.
        private void Voltar(ResultadoDaAnalise resultado, string recusa, Action<ResultadoDaAnalise> guardar)
        {
            _corte.Dispose();
            _corte = null;
            if (_encerrado) return;
            bool cancelado = _estado.Fase == FaseDaAnalise.Cancelando;
            _estado.Terminar(resultado != null);
            if (cancelado || resultado == null) _janela.MostrarEstado();
            else
            {
                guardar(resultado);
                _janela.MostrarResultado(resultado);
                _janela.MostrarAlturas(resultado.AlturasDoAnalisado, resultado.AlturasDoAbaixo);
            }
            _janela.MostrarMensagem(cancelado ? null : recusa);
        }

        // Uma exceção daqui subiria pelo laço de mensagens do Revit.
        private void NaJanela(Action acao) => _janela.Dispatcher.BeginInvoke(new Action(() =>
        {
            try { acao(); }
            catch (Exception ex) { Log.Erro("Analisar Shafts: falha ao mostrar a volta do cálculo.", ex); }
        }));
    }
}
