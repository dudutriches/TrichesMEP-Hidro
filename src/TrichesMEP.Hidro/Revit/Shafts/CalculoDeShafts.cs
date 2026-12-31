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
            Rodar("análise", conta, resultado =>
            {
                guardar(resultado);
                _janela.MostrarResultado(resultado);
                _janela.MostrarAlturas(resultado.AlturasDoAnalisado, resultado.AlturasDoAbaixo);
            });
            return true;
        }

        internal void Refinar(ResultadoDaAnalise plano, bool buscar, Action<RefinamentoDeShafts> comparar)
        {
            if (!(buscar ? plano.PodeBuscarAlternativas : plano.PodeRefinar) || !_estado.IniciarRefinamento()) return;
            _janela.BuscandoAlternativas = buscar;
            _janela.MostrarMensagem(null); // a do cancelamento de antes
            if (buscar) Rodar("busca de alternativas", plano.BuscarAlternativas, comparar);
            else Rodar("refinamento", plano.Refinar, comparar);
        }

        private void Rodar<T>(string operacao, Func<IProgress<double>, CancellationToken, T> conta, Action<T> mostrar) where T : class
        {
            _corte = new CancellationTokenSource();
            CancellationToken cancelar = _corte.Token;
            Task.Run(() =>
            {
                var (resultado, recusa) = Executar(operacao, conta, cancelar);
                NaJanela(() => Voltar(resultado, recusa, mostrar));
            });
            _janela.MostrarEstado();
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

        private (T Resultado, string Recusa) Executar<T>(string operacao, Func<IProgress<double>, CancellationToken, T> conta,
            CancellationToken cancelar) where T : class
        {
            var relogio = Stopwatch.StartNew();
            try
            {
                T resultado = conta(this, cancelar);
                if (resultado is ResultadoDaAnalise analise)
                    Log.Info($"Analisar Shafts: análise em {relogio.ElapsedMilliseconds} ms; " +
                        $"locais={analise.Locais.Count}, descartados={analise.Descartados.Count}, " +
                        $"transições={analise.Plano?.Escolhidas.Count ?? 0}, pendências={analise.Pendencias.Count}.");
                else Log.Info($"Analisar Shafts: {operacao} em {relogio.ElapsedMilliseconds} ms.");
                return (resultado, null);
            }
            catch (OperationCanceledException)
            {
                Log.Info($"Analisar Shafts: {operacao}, cancelamento em {relogio.ElapsedMilliseconds} ms.");
                return (null, null);
            }
            catch (InvalidOperationException recusa)
            {
                Log.Info($"Analisar Shafts: {operacao}, recusa em {relogio.ElapsedMilliseconds} ms: {recusa.Message}");
                return (null, recusa.Message);
            }
            catch (Exception ex)
            {
                Log.Erro("Analisar Shafts: o cálculo falhou.", ex);
                return (null, "O cálculo falhou. Os detalhes estão no log.");
            }
        }

        // O estado muda primeiro: fora de um resultado, a janela esvazia a lista a cada vez que o mostra.
        private void Voltar<T>(T resultado, string recusa, Action<T> mostrar) where T : class
        {
            _corte.Dispose();
            _corte = null;
            if (_encerrado) return;
            bool cancelado = _estado.Fase == FaseDaAnalise.Cancelando;
            bool refinando = _estado.Refinando;
            _estado.Terminar(resultado != null);
            if (cancelado || resultado == null || refinando) _janela.MostrarEstado();
            _janela.MostrarMensagem(!cancelado ? recusa : refinando ? "Comparação cancelada." : "Análise cancelada.");
            if (!cancelado && resultado != null && (!refinando || _estado.PodeInserir)) mostrar(resultado);
        }

        // Uma exceção daqui subiria pelo laço de mensagens do Revit.
        private void NaJanela(Action acao) => _janela.Dispatcher.BeginInvoke(new Action(() =>
        {
            try { acao(); }
            catch (Exception ex) { Log.Erro("Analisar Shafts: falha ao mostrar a volta do cálculo.", ex); }
        }));
    }
}
