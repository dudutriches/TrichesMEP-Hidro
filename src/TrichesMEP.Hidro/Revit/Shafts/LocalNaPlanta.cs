using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>O que a planta de um nível mostra de um local: o shaft, a rota, no analisado e no de baixo, e os tubos, em cada pavimento
    /// que a prumada atravessa. Só contas, sem perguntar nada ao Revit.</summary>
    internal sealed class LocalNaPlanta
    {
        private LocalNaPlanta(LocalAnalisado local, bool comRota, IReadOnlyList<TuboDaDescida> tubos,
            IReadOnlyList<TuboDaDescida> atingidos)
        {
            Local = local; ComRota = comRota; Tubos = tubos; Atingidos = atingidos;
        }

        internal LocalAnalisado Local { get; }
        internal bool ComRota { get; }
        /// <summary>Os que passam neste pavimento. Nenhum sem descida.</summary>
        internal IReadOnlyList<TuboDaDescida> Tubos { get; }
        /// <summary>A ventilação sai só no contorno.</summary>
        internal IEnumerable<TuboDaDescida> Preenchidos => Tubos.Where(tubo => tubo.Rede != RedeDaPrumada.Ventilacao &&
            !Atingidos.Contains(tubo));
        /// <summary>O pluvial e a ventilação por cujo lugar o desvio passa, na planta em que ele corre.</summary>
        internal IReadOnlyList<TuboDaDescida> Atingidos { get; }

        /// <summary>Nulo quando ela não mostra o local.</summary>
        /// <param name="nivel">O da planta. Nulo quando a vista não é planta de piso.</param>
        internal static LocalNaPlanta De(ElementId nivel, LocalAnalisado local, Analise analise)
        {
            if (nivel == null) return null;
            bool comRota = nivel.Equals(analise.Analisado) || nivel.Equals(analise.Abaixo);
            DescidaReta descida = local.Descida;
            int posicao = descida == null ? -1 : analise.Plantas.ToList().IndexOf(nivel);
            var nenhum = Array.Empty<TuboDaDescida>();
            if (posicao < 0) return comRota ? new LocalNaPlanta(local, comRota, nenhum, nenhum) : null;
            // Zero é o analisado, de onde a ventilação sempre parte.
            return new LocalNaPlanta(local, comRota, descida.Tubos
                .Where(tubo => tubo.Rede != RedeDaPrumada.Ventilacao || posicao <= descida.VentilacaoAte).ToList(),
                posicao == 0 && local.Simulacao != null ? local.Simulacao.NoCaminho.Select(t => t.Tubo).ToArray() : nenhum);
        }

        /// <summary>Que planta abrir para ver o local. Nulo quando os níveis foram apagados.</summary>
        /// <param name="nome">O do nível. Nulo quando ele foi apagado.</param>
        internal static string OndeVer(LocalAnalisado local, Analise analise, Func<ElementId, string> nome)
        {
            // Com a saída no teto do de baixo, ele fica fora do caminho, mas a planta dele também mostra o local.
            bool peloCaminho = local.Descida != null && analise.Plantas.Contains(analise.Abaixo);
            IEnumerable<ElementId> niveis = peloCaminho ? analise.Plantas
                : new[] { analise.Analisado, analise.Abaixo }.Where(nivel => nivel != null);
            List<string> nomes = niveis.Select(nome).Where(n => n != null).ToList();
            return !peloCaminho || nomes.Count == 0 ? TextoDeShafts.DasPlantas(nomes)
                : TextoDeShafts.DasPlantas(nomes[0], nomes.Skip(1).ToList());
        }
    }
}
