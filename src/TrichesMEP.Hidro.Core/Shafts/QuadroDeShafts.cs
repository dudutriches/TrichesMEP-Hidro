using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que falta para cada shaft da seleção existir e, dito uma vez só, o que vale para o pavimento.</summary>
    public sealed class QuadroDeShafts
    {
        private readonly Dictionary<LugarNoTipo, ClassificacaoDeShaft> _doLugar = new Dictionary<LugarNoTipo, ClassificacaoDeShaft>();

        internal QuadroDeShafts(IEnumerable<(LugarNoTipo Lugar, ClassificacaoDeShaft Classe)> lugares)
        {
            var todos = lugares.ToList();
            var andares = todos.SelectMany(l => l.Classe.AndaresSemLeitura).ToList();
            // O andar que só um lugar atravessa sem leitura é problema dele, e não do pavimento.
            var deUmSo = new HashSet<string>(andares.GroupBy(a => a).Where(g => g.Count() == 1).Select(g => g.Key));
            foreach (var (lugar, classe) in todos) _doLugar[lugar] = classe.ComLeituraPropria(deUmSo);
            Classificacoes = todos.Select(l => _doLugar[l.Lugar]).ToList().AsReadOnly();
            SemLeitura = DaLeitura(andares.Distinct().ToList(), Quantos(MotivoDoFato.LeituraPendente) > 0);
            DeTodos = new[]
            {
                Contar(MotivoDoFato.LajeSemFuro, "1 lugar atravessa laje sem furo: peça a passagem à estrutura.",
                    "lugares atravessam laje sem furo: peça as passagens à estrutura numa lista só."),
                Contar(MotivoDoFato.ConfirmarVao, "1 lugar usa vão fechado ou bloco de parede: confirme na arquitetura se é shaft.",
                    "lugares usam vão fechado ou bloco de parede: confirme na arquitetura se são shafts.")
            }.Where(t => t != null).ToList().AsReadOnly();
        }

        /// <summary>Uma por posição principal, na ordem da seleção.</summary>
        public IReadOnlyList<ClassificacaoDeShaft> Classificacoes { get; }
        /// <summary>O que se repete em quase todos os lugares e por isso não entra na classe deles.</summary>
        public IReadOnlyList<string> DeTodos { get; }
        /// <summary>O que impede a conferência, para vir no alto e com destaque. Vazio com a leitura completa.</summary>
        public string SemLeitura { get; }

        /// <summary>Nula na alternativa e no ponto do usuário.</summary>
        internal ClassificacaoDeShaft De(LocalAnalisado local) =>
            local?.Lugar != null && _doLugar.TryGetValue(local.Lugar, out var classe) ? classe : null;

        private int Quantos(MotivoDoFato motivo) => Classificacoes.Count(c => c.Tem(motivo));

        private string Contar(MotivoDoFato motivo, string um, string varios)
        {
            int n = Quantos(motivo);
            return n == 0 ? null : n == 1 ? um : n + " " + varios;
        }

        private static string DaLeitura(IReadOnlyCollection<string> andares, bool pendente)
        {
            if (andares.Count == 0 && !pendente) return "";
            return (andares.Count == 0 ? "" : $"Leitura incompleta em {TextoDaDescida.Lista(andares)}. ") +
                (pendente ? "Há pendências de leitura, listadas em Resultado não conferido. " : "") +
                "Confira a laje, a estrutura e a arquitetura antes de liberar os shafts.";
        }
    }
}
