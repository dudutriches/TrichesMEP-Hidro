using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Põe no plano do tipo as reservas que entraram no modelo depois dele. Nada é calculado de novo: só mudam a origem que
    /// ganhou a reserva e as propostas que perderam o lugar para ela.</summary>
    internal static class ReservasInseridas
    {
        internal static ResultadoDaAnalise No(ResultadoDaAnalise estudo, IReadOnlyList<OpcaoDeTransicao> inseridas)
        {
            var plano = estudo.Plano;
            if (plano == null || inseridas.Count == 0) return estudo;
            var escolhidas = plano.Escolhidas.ToList();
            var classes = estudo.Classes == null ? null : new ClassesConferidas(estudo.Classes);
            var perdidas = new List<(LocalAnalisado Origem, int Indice, string Causa)>();
            var avisos = new List<string>();
            foreach (var nova in inseridas)
            {
                bool Dela(OpcaoDeTransicao o) => o.Origens.Any(a => nova.Origens.Any(b => a.Lugar == b.Lugar));
                string codigo = TextoDosInseridos.Codigo(nova);
                if (escolhidas.FirstOrDefault(o => o.NoModelo && Dela(o)) is OpcaoDeTransicao primeira)
                {
                    avisos.Add(TextoDosInseridos.Repetidas(AlteracaoDeShafts.Nomes(nova), new[] { TextoDosInseridos.Codigo(primeira), codigo }));
                    continue;
                }
                var saem = escolhidas.Where(o => !o.NoModelo && (Dela(o) || o.IncompativelCom(nova))).ToList();
                foreach (var antiga in saem)
                {
                    escolhidas.Remove(antiga);
                    string causa = TextoDosInseridos.TirouAProposta(codigo, AlteracaoDeShafts.Nomes(nova), Dela(antiga));
                    perdidas.AddRange(antiga.Origens.Where(o => nova.Origens.All(n => n.Lugar != o.Lugar)).Select(o => (o, antiga.Indice, causa)));
                }
                escolhidas.Add(nova);
                if (!nova.Local.Descida.ChegaAoFim || nova.Local.Descida.DeFora.Count > 0)
                    avisos.Add(TextoDosInseridos.ParaAntes(codigo, nova.Local.Descida));
                classes?.Passar(saem.FirstOrDefault(o => o.Origens.Count == nova.Origens.Count && Dela(o) &&
                    MontagemDasTransicoes.MesmoTracado(o.Local, nova.Local)), nova);
            }
            var novo = plano.Com(estudo.Locais, escolhidas, perdidas, avisos);
            if (classes == null) return estudo.Com(estudo.Locais, novo, estudo.Quadro, null);
            foreach (var linha in estudo.Locais.Where(l => perdidas.Any(p => p.Origem.Lugar == l.Lugar) && novo.Para(l) == null))
                classes.Conferir(linha, novo.CausaDe(linha));
            return estudo.Com(estudo.Locais, novo, classes.Quadro(estudo.Locais, novo), classes);
        }
    }
}
