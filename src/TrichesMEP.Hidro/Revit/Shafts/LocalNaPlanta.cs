using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>Que pavimento do caminho cada nível do modelo é. O que a planta dele mostra está em <see cref="PrumadaNaPlanta"/>. Só
    /// contas, sem perguntar nada ao Revit.</summary>
    internal static class LocalNaPlanta
    {
        /// <summary>Nulo quando ela não mostra o local.</summary>
        /// <param name="nivel">O da planta. Nulo quando a vista não é planta de piso.</param>
        internal static PrumadaNaPlanta De(ElementId nivel, LocalAnalisado local, Analise analise) => nivel == null ? null :
            PrumadaNaPlanta.De(local, analise.Resultado.Plano, analise.Plantas.ToList().IndexOf(nivel),
                comRota: nivel.Equals(analise.Analisado) || nivel.Equals(analise.Abaixo));

        /// <summary>Que planta abrir para ver o local e, com o plano, em qual está o desvio. Nulo quando os níveis foram apagados.</summary>
        /// <param name="nome">O do nível. Nulo quando ele foi apagado.</param>
        internal static string OndeVer(LocalAnalisado local, Analise analise, Func<ElementId, string> nome)
        {
            // Com a saída no teto do de baixo, ele fica fora do caminho, mas a planta dele também mostra o local.
            bool peloCaminho = local.Descida != null && analise.Plantas.Contains(analise.Abaixo);
            IEnumerable<ElementId> niveis = peloCaminho ? analise.Plantas
                : new[] { analise.Analisado, analise.Abaixo }.Where(nivel => nivel != null);
            List<string> nomes = niveis.Select(nome).Where(n => n != null).ToList();
            if (!peloCaminho || nomes.Count == 0) return TextoDeShafts.DasPlantas(nomes);
            var desvio = analise.Resultado.Plano?.Para(local);
            return TextoDeShafts.DasPlantas(nomes[0], nomes.Skip(1).ToList()) +
                TextoDeShafts.DoDesvioNaPlanta(desvio == null ? null : nome(analise.Plantas[desvio.Indice + 1]));
        }
    }
}
