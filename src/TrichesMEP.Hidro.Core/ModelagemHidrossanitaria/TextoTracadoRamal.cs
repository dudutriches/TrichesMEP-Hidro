using System.Collections.Generic;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Textos mostrados sobre a planta durante o traçado: o cartão junto do cursor e a faixa de atalhos.</summary>
    public static class TextoTracadoRamal
    {
        /// <summary>Rota escolhida e suas medidas; na última linha, a ponta capturada ou a mensagem (aviso ou motivo).</summary>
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
            if (ocupada) return "Montando o ramal…";
            string troca = estado.Quantidade > 1 ? $"Espaço troca a rota ({estado.Indice + 1}/{estado.Quantidade})  ·  " : "";
            return estado.Fixado
                ? (liga ? "Clique ou Enter liga e encerra" : "Clique ou Enter cria e segue") + "  ·  " + troca + "Esc encerra"
                : "Clique fixa o destino  ·  Botão direito fixa sem prender em ponta  ·  " + troca + "Esc encerra";
        }
    }
}
