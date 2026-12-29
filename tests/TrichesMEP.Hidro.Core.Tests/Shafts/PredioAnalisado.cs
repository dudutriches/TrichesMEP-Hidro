using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Shafts;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Um prédio sorteado e o que as três etapas da janela dão nele, com tudo aceito: o plano, o refino e a busca. Cada prédio
    /// é calculado uma vez, e os testes só leem.</summary>
    internal sealed class PredioAnalisado
    {
        private static readonly ConcurrentDictionary<int, Lazy<PredioAnalisado>> Prontos =
            new ConcurrentDictionary<int, Lazy<PredioAnalisado>>();

        private PredioAnalisado(int semente)
        {
            Predio = PredioSorteado.Com(semente);
            Plano = CicloDaInsercao.Planejar(Predio);
            (Refinado, Estudo) = NaCena(Predio, () => Refinar(Plano));
            if (!Refinado.PodeBuscarAlternativas) return;
            Busca = NaCena(Predio, () => Refinado.BuscarAlternativas(null, default));
            ComBusca = NaCena(Predio, () => Busca.Aplicar(Busca.Alteracoes));
        }

        internal static PredioAnalisado Com(int semente) =>
            Prontos.GetOrAdd(semente, s => new Lazy<PredioAnalisado>(() => new PredioAnalisado(s))).Value;

        internal PredioSorteado Predio { get; }
        internal ResultadoDaAnalise Plano { get; }
        /// <summary>O próprio plano quando não há o que refinar.</summary>
        internal ResultadoDaAnalise Refinado { get; }
        internal RefinamentoDeShafts Estudo { get; }
        /// <summary>Nula quando nenhuma descida está presa.</summary>
        internal ResultadoDaAnalise ComBusca { get; }
        internal RefinamentoDeShafts Busca { get; }

        internal static (ResultadoDaAnalise, RefinamentoDeShafts) Refinar(ResultadoDaAnalise plano)
        {
            if (!plano.PodeRefinar) return (plano, null);
            var estudo = plano.Refinar(null, default);
            return (estudo.Aplicar(estudo.Alteracoes), estudo);
        }

        /// <summary>Quando o cálculo lança uma exceção, a queda também diz a semente e a cena.</summary>
        internal static T NaCena<T>(PredioSorteado predio, Func<T> calcular)
        {
            try { return calcular(); }
            catch (Exception e) { throw new InvalidOperationException($"{predio.Cena}\n{e.Message}", e); }
        }

        /// <summary>Falha com a semente, a cena e cada achado, para repetir o caso.</summary>
        internal static void SemAchados(PredioSorteado predio, IEnumerable<string> achados)
        {
            var lista = achados.ToList();
            Assert.True(lista.Count == 0, $"{predio.Cena}\n{string.Join("\n", lista)}");
        }
    }
}
