using System;
using System.Threading;
using System.Threading.Tasks;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // Só para operações independentes sobre os dados já lidos. A ordem da planta é a dos índices.
    internal static class CalculoEmParalelo
    {
        internal static void Para(int quantidade, CancellationToken cancelar, Action<int> calcular)
        {
            // Cada busca de rotas tem fila e mapa de chegadas próprios. Limita o pico de memória.
            int limite = Math.Min(6, Environment.ProcessorCount - 1);
            if (limite < 2 || quantidade < 2)
            {
                for (int i = 0; i < quantidade; i++)
                {
                    cancelar.ThrowIfCancellationRequested();
                    calcular(i);
                }
                return;
            }
            var opcoes = new ParallelOptions { CancellationToken = cancelar, MaxDegreeOfParallelism = limite };
            Parallel.For(0, quantidade, opcoes, calcular);
        }
    }
}
