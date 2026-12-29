using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Em ordem de atenção crescente. Uma pendência de leitura nunca libera a solução.</summary>
    public enum ClasseDeShaft { Compativel, Compatibilizar, Revisar, Inviavel }

    /// <summary>Diagnóstico da posição selecionada. Não autoriza furação nem altera as regras de inserção.</summary>
    public sealed class ClassificacaoDeShaft
    {
        /// <param name="acao">O que fazer, quando há. A lista mostra só o fato, e o detalhe, os dois.</param>
        internal ClassificacaoDeShaft(string nome, ClasseDeShaft classe, string fato, string detalhes = "", string alternativa = "",
            string acao = null)
        {
            Nome = nome;
            Classe = classe;
            Fato = fato;
            _acao = acao;
            Detalhes = detalhes;
            Alternativa = alternativa;
        }

        private readonly string _acao;

        public string Nome { get; }
        public ClasseDeShaft Classe { get; }
        public string Rotulo => RotuloDe(Classe);
        public string Motivo => _acao == null ? Fato : Fato + " " + _acao;
        internal string Fato { get; }
        public string Detalhes { get; }
        public string Alternativa { get; }

        public static string RotuloDe(ClasseDeShaft classe) => classe switch
        {
            ClasseDeShaft.Compativel => "Compatível",
            ClasseDeShaft.Compatibilizar => "Compatibilizar",
            ClasseDeShaft.Revisar => "Revisar",
            ClasseDeShaft.Inviavel => "Inviável",
            _ => throw new ArgumentOutOfRangeException(nameof(classe))
        };

        internal ClassificacaoDeShaft ComAlternativa(string texto) =>
            new ClassificacaoDeShaft(Nome, Classe, Fato, Detalhes, texto, _acao);

        internal ClassificacaoDeShaft ComDetalhe(string texto) => texto == null ? this : new ClassificacaoDeShaft(Nome, Classe, Fato,
            Detalhes.Length == 0 ? texto : Detalhes + Environment.NewLine + texto, Alternativa, _acao);

        internal static bool Principal(LocalAnalisado l) => l.Lugar != null && !l.Lugar.SegundaLinha && !l.Local.DoUsuario;

        internal static ClassificacaoDeShaft SemTransicao(LocalAnalisado linha, bool conferido, string[] contatos,
            string causa = "")
        {
            string nome = linha.Lugar.Nome;
            var d = linha.Descida;
            if (!linha.Viavel)
                return new ClassificacaoDeShaft(nome, ClasseDeShaft.Inviavel, TextoDeShafts.DoMotivo(linha));
            if (d == null || d.Situacao == SituacaoDaDescida.NaoConferida)
                return new ClassificacaoDeShaft(nome, ClasseDeShaft.Revisar,
                    d == null ? "Falta conferir a descida até a saída." : TextoDaDescida.Observacao(d));
            if (d.Situacao == SituacaoDaDescida.NaoDesce)
                return new ClassificacaoDeShaft(nome, ClasseDeShaft.Inviavel, TextoDaDescida.Observacao(d),
                    "A prumada não passa da primeira laje nesta posição. Procure outro apoio no pavimento de origem.");
            if (!d.ChegaAoFim)
                return new ClassificacaoDeShaft(nome, ClasseDeShaft.Revisar, "Sem proposta de transição até a saída.",
                    TextoDaDescida.Observacao(d) + " " + (causa.Length > 0 ? causa : "Confira outro nível ou uma posição alternativa."));

            var notas = contatos.Concat(linha.Avisos).ToList();
            var pisos = ConferirPisos(d, -1, d.Vencidos - 1, notas);
            notas.AddRange(TextoDaDescida.Avisos(d.Avisos, true));
            if (d.DeFora.Count > 0) notas.Add(TextoDaDescida.Observacao(d));
            ClassificacaoDeShaft Resultado(ClasseDeShaft classe, string fato, string acao = null) =>
                new ClassificacaoDeShaft(nome, classe, fato, string.Join(Environment.NewLine, notas.Distinct()), acao: acao);
            if (d.DeFora.Count > 0) return Resultado(ClasseDeShaft.Revisar, "Há tubos fora da reserva.", "Confira as dimensões.");
            if (contatos.Length > 0 && ContatosDaArquitetura.Contar(linha).Tubos > 0)
                return Resultado(ClasseDeShaft.Revisar, "Possível contato de tubo com bancada ou box.", "Confira em corte.");
            if (pisos.Incompleta) return Resultado(ClasseDeShaft.Revisar, "A leitura não cobre toda a descida.");
            if (Revisao(d.Avisos) is string motivo) return Resultado(ClasseDeShaft.Revisar, motivo);
            if (contatos.Length > 0) return Resultado(ClasseDeShaft.Compatibilizar, "Confira a reserva com a bancada ou o box.");
            if (pisos.ComMaterial)
                return Resultado(ClasseDeShaft.Compatibilizar, "A descida reta exige confirmação de passagem na laje.");
            if (d.Avisos.Count > 0 || linha.Avisos.Any(a => a != GeradorDeCandidatos.AvisoDeAbertura))
                return Resultado(ClasseDeShaft.Compatibilizar, "Confira a posição com a arquitetura.");
            return SemContato(nome, conferido, string.Join(Environment.NewLine, notas));
        }

        // Intervalo de pisos da parte vertical, sem repetir o teto e o piso já medidos no desvio.
        internal static (bool Incompleta, bool ComMaterial) ConferirPisos(DescidaReta d, int inicio, int fim, List<string> notas)
        {
            var lajes = new HashSet<string>();
            bool incompleta = false;
            // Uma barreira por piso vencido. A ventilação termina no andar do último aparelho.
            for (int i = inicio; i < fim; i++)
            {
                var nivel = i < 0 ? d.Caminho.Analisado : d.Caminho.Pavimentos[i];
                var piso = nivel.Pavimento;
                bool lida = false;
                var tubos = TubosDaTransicao.NoAndar(d, i).ToList();
                foreach (var laje in piso.LajesDoPiso.Where(p => p.Categoria == CategoriaDoPrisma.Laje))
                {
                    lida = true;
                    if (tubos.Any(t => laje.Regiao.Cobre(t.Centro, PosicoesNaLaje.RaioDaBolsaMm(t))))
                        lajes.Add(laje.Referencia);
                }
                if (!lida || !piso.EstruturaLida || !piso.ArquiteturaLida || piso.LajesDoPiso.Any(l => l.Categoria == CategoriaDoPrisma.LajeSuposta))
                {
                    incompleta = true;
                    notas.Add($"Confira a leitura da laje, da estrutura e da arquitetura em {nivel.Nome}.");
                }
            }
            if (lajes.Count > 0) notas.Add("Confirme a passagem com a estrutura em " + TextoDaDescida.Lista(lajes) + ".");
            return (incompleta, lajes.Count > 0);
        }

        internal static string Revisao(IEnumerable<ObstaculoDaDescida> avisos) =>
            TextoDaDescida.Avisos(avisos.Where(ExigeRevisao), false).Select(t => "Confira em corte · " + t + ".").FirstOrDefault();

        private static bool ExigeRevisao(ObstaculoDaDescida a) =>
            a.Motivo is MotivoDaDescida.PoucaFolga or MotivoDaDescida.ForaDaLaje or MotivoDaDescida.VigaNoSolo or
                MotivoDaDescida.EstruturaNaoLida;

        internal static ClassificacaoDeShaft SemContato(string nome, bool conferido, string detalhes) => conferido
            ? new ClassificacaoDeShaft(nome, ClasseDeShaft.Compativel, "Nenhuma interferência identificada nas verificações realizadas.", detalhes)
            : new ClassificacaoDeShaft(nome, ClasseDeShaft.Revisar, "Há pendências de leitura.", detalhes, acao: "Confira os vínculos antes de liberar.");
    }
}
