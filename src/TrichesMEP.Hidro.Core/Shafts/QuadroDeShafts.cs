using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que falta para cada shaft da seleção existir e, dito uma vez só, o que vale para o pavimento.</summary>
    public sealed class QuadroDeShafts
    {
        private readonly Dictionary<LugarNoTipo, ClassificacaoDeShaft> _doLugar = new Dictionary<LugarNoTipo, ClassificacaoDeShaft>();
        // Antes de separar a leitura que falta a um lugar só, que depende de quem mais passa pelo andar.
        private readonly IReadOnlyList<(LugarNoTipo Lugar, ClassificacaoDeShaft Classe)> _emSi;

        internal QuadroDeShafts(IEnumerable<(LugarNoTipo Lugar, ClassificacaoDeShaft Classe)> lugares)
        {
            var todos = lugares.ToList();
            _emSi = todos;
            var andares = todos.SelectMany(l => l.Classe.AndaresSemLeitura).ToList();
            // O andar que só um lugar atravessa sem leitura é problema dele, e não do pavimento.
            var deUmSo = new HashSet<string>(andares.GroupBy(a => a).Where(g => g.Count() == 1).Select(g => g.Key));
            foreach (var (lugar, classe) in todos) _doLugar[lugar] = classe.ComLeituraPropria(deUmSo);
            Classificacoes = todos.Select(l => _doLugar[l.Lugar]).ToList().AsReadOnly();
            Contagem = Classificacoes.GroupBy(c => c.Classe).OrderByDescending(g => g.Key).Select(g =>
                new KeyValuePair<ClasseDeShaft, string>(g.Key, ClassificacaoDeShaft.Contar(g.Key, g.Count()))).ToList().AsReadOnly();
            AndaresSemLeitura = andares.Distinct().ToList();
            SemLeitura = DaLeitura(TextoDaDescida.Lista, ", listadas em Resultado não conferido");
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
        /// <summary>Quantos lugares há em cada classe, da pior para a mais leve. A classe sem nenhum não aparece.</summary>
        public IReadOnlyList<KeyValuePair<ClasseDeShaft, string>> Contagem { get; }
        /// <summary>A conta inteira: "3 sem saída · 8 mudam projeto de outro · 3 a conferir · 8 só pedem o furo".</summary>
        public string Resumo => string.Join(" · ", Contagem.Select(c => c.Value));
        /// <summary>O que se repete em quase todos os lugares e por isso não entra na classe deles.</summary>
        public IReadOnlyList<string> DeTodos { get; }
        /// <summary>O que impede a conferência, para vir no alto e com destaque. Vazio com a leitura completa.</summary>
        public string SemLeitura { get; }
        private IReadOnlyList<string> AndaresSemLeitura { get; }

        /// <summary>Nula na alternativa e no ponto do usuário.</summary>
        internal ClassificacaoDeShaft De(LocalAnalisado local) =>
            local?.Lugar != null && _doLugar.TryGetValue(local.Lugar, out var classe) ? classe : null;

        /// <summary>Os lugares que continuam na seleção e ficam numa classe pior no outro quadro.</summary>
        internal IEnumerable<(ClassificacaoDeShaft Antes, ClassificacaoDeShaft Depois)> Piores(QuadroDeShafts outro) =>
            _emSi.Join(outro._emSi, a => a.Lugar, d => d.Lugar, (a, d) => (a.Classe, d.Classe)).Where(p => p.Item2.Classe > p.Item1.Classe);

        private int Quantos(MotivoDoFato motivo) => Classificacoes.Count(c => c.Tem(motivo));

        private string Contar(MotivoDoFato motivo, string um, string varios)
        {
            int n = Quantos(motivo);
            return n == 0 ? null : n == 1 ? um : n + " " + varios;
        }

        /// <param name="lista">Como juntar os nomes dos andares.</param>
        /// <param name="onde">Onde a janela lista as pendências.</param>
        internal string DaLeitura(Func<IEnumerable<string>, string> lista, string onde)
        {
            bool pendente = Quantos(MotivoDoFato.LeituraPendente) > 0;
            if (AndaresSemLeitura.Count == 0 && !pendente) return "";
            return (AndaresSemLeitura.Count == 0 ? "" : $"Leitura incompleta em {lista(AndaresSemLeitura)}. ") +
                (pendente ? $"Há pendências de leitura{onde}. " : "") +
                "Confira a laje, a estrutura e a arquitetura antes de liberar os shafts.";
        }
    }
}
