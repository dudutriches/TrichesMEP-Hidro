using System.Collections.Generic;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Cor do cartão junto do cursor.</summary>
    public enum TomTracadoRamal { RotaPronta, RotaComAviso, SemRota }

    /// <summary>Tudo o que a barra do traçado mostra num dado estado: textos, botões habilitados e a dica de cada um
    /// (nula quando o botão dispensa explicação).</summary>
    public sealed class PainelTracadoRamal
    {
        internal PainelTracadoRamal(string titulo, string dados, string rodape, bool podeAlternar, bool podeAjustar,
            bool podeConfirmar, string dicaAlternar, string dicaAjustar, string dicaConfirmar)
        {
            Titulo = titulo; Dados = dados; Rodape = rodape; PodeAlternar = podeAlternar; PodeAjustar = podeAjustar;
            PodeConfirmar = podeConfirmar; DicaAlternar = dicaAlternar; DicaAjustar = dicaAjustar; DicaConfirmar = dicaConfirmar;
        }

        public string Titulo { get; }
        public string Dados { get; }
        public string Rodape { get; }
        public bool PodeAlternar { get; }
        public bool PodeAjustar { get; }
        public bool PodeConfirmar { get; }
        public string DicaAlternar { get; }
        public string DicaAjustar { get; }
        public string DicaConfirmar { get; }
    }

    /// <summary>Textos do traçado: o cartão junto do cursor, a faixa de atalhos sobre a planta e a barra.</summary>
    public static class TextoTracadoRamal
    {
        private const string Montando = "Montando o ramal…";
        private const string Rodape = "Encerrar mantém os trechos já confirmados. Cada confirmação pode ser desfeita no Revit.";

        /// <summary>Com rota, a escolhida, suas medidas e, quando há, a ponta capturada; por último, a mensagem (aviso ou motivo).</summary>
        public static string Cartao(EstadoTracadoRamal estado, string mensagem, int? tuboCapturado)
        {
            var linhas = new List<string>();
            AlternativaRamal opcao = estado.Atual;
            if (opcao != null)
            {
                RotaRamal r = opcao.Rota;
                linhas.Add($"{estado.Indice + 1}/{estado.Quantidade} · {opcao.Nome}");
                linhas.Add($"{r.ComprimentoHorizontalMm / 1000:0.00} m · {r.DeclividadePercentual:0.##}% · desce {r.QuedaMm:0} mm · DN {r.DiametroMm:0.##}");
                if (tuboCapturado.HasValue) linhas.Add($"Prende na ponta livre do tubo {tuboCapturado}");
            }
            if (!string.IsNullOrEmpty(mensagem)) linhas.Add(mensagem);
            return string.Join("\n", linhas);
        }

        /// <summary>Com rota, a mensagem é um aviso; sem rota, é o motivo.</summary>
        public static TomTracadoRamal Tom(EstadoTracadoRamal estado, string mensagem) =>
            estado.Atual == null ? TomTracadoRamal.SemRota
            : string.IsNullOrEmpty(mensagem) ? TomTracadoRamal.RotaPronta : TomTracadoRamal.RotaComAviso;

        /// <summary>Por que a ponta de origem não aceita o ramal na declividade pedida (TracadoRamal.SaidaAlinhada falso),
        /// com o mesmo limite da luva que a conferência usa.</summary>
        public static string SaidaDesalinhada(double quedaDaOrigemPercentual, double declividadePercentual) =>
            (quedaDaOrigemPercentual < 0 ? $"A ponta escolhida sobe {-quedaDaOrigemPercentual:0.##}%"
                : $"A ponta escolhida desce {quedaDaOrigemPercentual:0.##}%")
            + $" no sentido do ramal e a declividade pedida é {declividadePercentual:0.##}%. A luva só une tubos quase alinhados "
            + $"(até {TracadoRamal.LimiteDeAlinhamentoGraus:0.##}°): escolha a outra ponta do tubo ou uma declividade mais próxima da dele.";

        /// <summary>Só anuncia o que a entrada faz em cada estado (ver EntradaTracadoRamal.Processar e
        /// EstadoTracadoRamal.Interpretar).</summary>
        /// <param name="liga">Há uma ponta livre capturada no destino atual, móvel ou fixado.
        /// Só muda a ação anunciada com o destino fixado; durante a montagem, prevalece o aviso de ocupação.</param>
        public static string Atalhos(EstadoTracadoRamal estado, bool ocupada, bool liga)
        {
            if (ocupada) return Montando;
            string troca = estado.PodeAlternar ? $"Espaço troca a rota ({estado.Indice + 1}/{estado.Quantidade})  ·  " : "";
            return estado.Fixado
                ? (liga ? "Clique ou Enter liga e encerra" : "Clique ou Enter cria e segue") + "  ·  " + troca + "Esc encerra"
                : "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  " + troca + "Esc encerra";
        }

        /// <param name="nivelMm">Cota do nível de referência do tubo de origem: a cota final é mostrada a partir dele.</param>
        /// <param name="tuboCapturado">Tubo cuja ponta livre vai receber o ramal, quando há captura válida.</param>
        /// <param name="resultado">O que a última confirmação criou; fica no rodapé enquanto a sessão continua.</param>
        public static PainelTracadoRamal Painel(EstadoTracadoRamal estado, double nivelMm, string mensagem, bool ocupada,
            int? tuboCapturado, string resultado)
        {
            AlternativaRamal opcao = estado.Atual;
            string dados = mensagem ?? "Indique um destino à frente da ponta selecionada.";
            if (opcao != null)
            {
                RotaRamal r = opcao.Rota;
                dados = $"{opcao.Nome} · opção {estado.Indice + 1}/{estado.Quantidade}\n" +
                    $"DN {r.DiametroMm:0.##} · {r.DeclividadePercentual:0.##}% · {r.ComprimentoHorizontalMm / 1000:0.###} m\n" +
                    $"Queda {r.QuedaMm:0.#} mm · cota final {r.PontosMm[r.PontosMm.Count - 1].Z - nivelMm:0.#} mm" +
                    (tuboCapturado.HasValue ? $"\nPresa à ponta livre do tubo {tuboCapturado}: confirmar liga os dois." : "") +
                    (string.IsNullOrEmpty(mensagem) ? "" : "\n" + mensagem);
            }
            // Botão cinza sem explicação parecia travado: cada dica diz o que falta para ele valer.
            string fixarPrimeiro = estado.Fixado ? null : "Clique na planta para fixar o destino primeiro.";
            return new PainelTracadoRamal(
                ocupada ? Montando : estado.Fixado ? "Destino fixado · clique de novo ou Enter para criar" : "Clique na planta para fixar o destino",
                dados, resultado == null ? Rodape : resultado + "\n" + Rodape,
                !ocupada && estado.PodeAlternar, !ocupada && estado.Fixado, !ocupada && estado.PodeConfirmar,
                !ocupada && estado.Quantidade == 1 ? "Só há uma rota para este destino." : null,
                fixarPrimeiro,
                estado.Fixado && tuboCapturado.HasValue ? "Liga os dois tubos e encerra: não sobra ponta livre para continuar." : fixarPrimeiro);
        }

        /// <param name="pecas">Família e tipo das conexões criadas.</param>
        /// <param name="tuboLigado">Tubo a cuja ponta livre o ramal foi ligado; nulo quando ele termina em ponta livre.</param>
        public static string Criado(RotaRamal rota, string pecas, int? tuboLigado) =>
            $"Criado: {rota.PontosMm.Count - 1} tubo(s), {rota.ComprimentoHorizontalMm / 1000:0.00} m; peças: " + pecas
            + (tuboLigado.HasValue ? $"; ligado à ponta do tubo {tuboLigado}." : ".");
    }
}
