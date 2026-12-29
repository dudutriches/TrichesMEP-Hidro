using System;
using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que falta para o shaft de uma posição existir. Não autoriza furação nem altera as regras de inserção.</summary>
    public sealed class ClassificacaoDeShaft
    {
        private readonly IReadOnlyList<FatoDoShaft> _fatos;
        // O que decidiu a classe. Nulo no pronto.
        private readonly FatoDoShaft _pior;
        private readonly string _nota;

        /// <param name="fatos">Todos os do lugar, em qualquer ordem.</param>
        /// <param name="nota">A conferência da montagem, que fecha os detalhes.</param>
        internal ClassificacaoDeShaft(string nome, IEnumerable<FatoDoShaft> fatos, string nota = "", string alternativa = "")
        {
            Nome = nome;
            _nota = nota;
            Alternativa = alternativa;
            var todos = fatos.Distinct().ToList();
            // A leitura incompleta não rebaixa o lugar que já tem o que fazer, mas nenhum sai pronto com ela.
            Classe = Maior(todos.Where(f => !f.DeTodos || f.Classe <= ClasseDeShaft.SoPedirOFuro));
            if (Classe == ClasseDeShaft.Pronto) Classe = Maior(todos);
            _pior = Classe == ClasseDeShaft.Pronto ? null : todos.Where(f => f.Classe == Classe).OrderBy(f => f.Motivo).First();
            _fatos = todos.OrderBy(Lembrete).ThenByDescending(f => f.Classe).ThenBy(f => f.Motivo).ToList();
            QuemResolve = string.Join(" e ", _fatos.Where(f => f.Classe == Classe && f.Quem != null).Select(f => f.Quem).Distinct());
        }

        public string Nome { get; }
        public ClasseDeShaft Classe { get; }
        /// <summary>"estrutura", "arquitetura" ou os dois. Vazio quando é do próprio projetista.</summary>
        public string QuemResolve { get; }
        public string Rotulo => RotuloDe(Classe);
        /// <summary>A classe e, quando o projeto que muda é de outro, de quem ele é.</summary>
        public string Titulo => TituloDe(Classe, QuemResolve);
        /// <summary>O pior fato, o que fazer e quantos outros há.</summary>
        public string Motivo => _pior == null ? SemFato : Frase(_pior) + EMais;
        /// <summary>O mesmo, sem o que fazer: cabe na lista.</summary>
        internal string Fato => _pior == null ? SemFato : Texto(_pior) + EMais;
        /// <summary>Os andares sem leitura que o pior fato não diz. Nulo sem nenhum.</summary>
        internal string Leitura
        {
            get
            {
                var andares = _fatos.Select(f => f.Andar).Where(a => a != null && a != _pior?.Andar).Distinct().ToList();
                return andares.Count == 0 ? null : $"leitura incompleta em {TextoDaDescida.Lista(andares)}.";
            }
        }
        /// <summary>Todos os fatos, do pior para o mais leve, um por linha.</summary>
        public string Detalhes => string.Join(Environment.NewLine, _fatos.Select(f =>
            (Lembrete(f) ? "Lembrete" : TituloDe(f.Classe, f.Quem)) + " · " + Frase(f) + (f.Detalhe == null ? "" : " " + f.Detalhe))
            .Append(_nota).Where(t => t.Length > 0));
        public string Alternativa { get; }

        public static string RotuloDe(ClasseDeShaft classe) => classe switch
        {
            ClasseDeShaft.Pronto => "Pronto",
            ClasseDeShaft.SoPedirOFuro => "Só pedir o furo",
            ClasseDeShaft.FaltaConferir => "Falta conferir",
            ClasseDeShaft.MudaProjetoDeOutro => "Muda projeto de outro",
            ClasseDeShaft.SemSaida => "Sem saída",
            _ => throw new ArgumentOutOfRangeException(nameof(classe))
        };

        /// <summary>"3 a conferir": quantos lugares estão nesta classe, para a conta do pavimento.</summary>
        internal static string Contar(ClasseDeShaft classe, int n) => n + " " + (classe switch
        {
            ClasseDeShaft.Pronto => n == 1 ? "pronto" : "prontos",
            ClasseDeShaft.SoPedirOFuro => n == 1 ? "só pede o furo" : "só pedem o furo",
            ClasseDeShaft.FaltaConferir => "a conferir",
            ClasseDeShaft.MudaProjetoDeOutro => n == 1 ? "muda projeto de outro" : "mudam projeto de outro",
            ClasseDeShaft.SemSaida => "sem saída",
            _ => throw new ArgumentOutOfRangeException(nameof(classe))
        });

        private const string SemFato = "Nenhuma interferência identificada nas verificações realizadas.";

        // Dois fatos do mesmo assunto contam uma vez.
        private string EMais => _fatos.Where(f => !Lembrete(f) && f.Motivo != _pior.Motivo).Select(f => f.Motivo).Distinct().Count() is int n and > 0
            ? $" E mais {n}." : "";

        // O que vale para todos fica só nos detalhes, menos quando foi ele que decidiu a classe.
        private bool Lembrete(FatoDoShaft fato) => _pior == null || fato.Classe == ClasseDeShaft.Pronto ||
            fato.DeTodos && fato.Motivo != _pior.Motivo;

        private static ClasseDeShaft Maior(IEnumerable<FatoDoShaft> fatos) => fatos.Select(f => f.Classe).DefaultIfEmpty().Max();

        private static string TituloDe(ClasseDeShaft classe, string quem) =>
            RotuloDe(classe) + (classe == ClasseDeShaft.MudaProjetoDeOutro ? " · " + quem : "");

        private static string Frase(FatoDoShaft fato) => fato.Acao == null ? Texto(fato) : Texto(fato) + " " + fato.Acao;

        // Parte dos avisos começa por minúscula e sem ponto, porque também entra no meio de uma frase.
        private static string Texto(FatoDoShaft fato) =>
            char.ToUpperInvariant(fato.Texto[0]) + fato.Texto.Substring(1) + (fato.Texto.EndsWith(".") ? "" : ".");

        internal ClassificacaoDeShaft ComAlternativa(string texto) => new ClassificacaoDeShaft(Nome, _fatos, _nota, texto);

        internal ClassificacaoDeShaft Com(IReadOnlyCollection<FatoDoShaft> outros) =>
            outros.Count == 0 ? this : new ClassificacaoDeShaft(Nome, _fatos.Concat(outros), _nota, Alternativa);

        internal bool Tem(MotivoDoFato motivo) => _fatos.Any(f => f.Motivo == motivo);

        internal IEnumerable<string> AndaresSemLeitura =>
            _fatos.Where(f => f.Motivo == MotivoDoFato.LeituraIncompleta).Select(f => f.Andar).Distinct();

        /// <summary>A leitura que falta só no caminho deste lugar passa a contar como fato dele.</summary>
        internal ClassificacaoDeShaft ComLeituraPropria(ISet<string> andares) => !AndaresSemLeitura.Any(andares.Contains) ? this
            : new ClassificacaoDeShaft(Nome, _fatos.Select(f => f.Motivo == MotivoDoFato.LeituraIncompleta && andares.Contains(f.Andar)
                ? new FatoDoShaft(MotivoDoFato.LeituraDoLugar, f.Texto, f.Acao, f.Detalhe, f.Andar) : f), _nota, Alternativa);

        internal static bool Principal(LocalAnalisado l) => l.Lugar != null && !l.Lugar.SegundaLinha && !l.Local.DoUsuario;
    }
}
