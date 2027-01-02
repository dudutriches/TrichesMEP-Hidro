using System.Collections.Generic;
using System.Globalization;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Cor do cartão junto do cursor.</summary>
    public enum TomTracadoRamal { RotaPronta, RotaComAviso, SemRota }

    /// <summary>Tudo o que a barra do traçado mostra num dado estado: textos, botões habilitados e a dica de cada um
    /// (nula quando o botão dispensa explicação).</summary>
    public sealed class PainelTracadoRamal
    {
        internal PainelTracadoRamal() { }

        public string EstadoCurto { get; internal set; }
        public string Instrucao { get; internal set; }
        public string NomeRota { get; internal set; }
        public string OpcaoRota { get; internal set; }
        public string Diametro { get; internal set; }
        public string Inclinacao { get; internal set; }
        public string Comprimento { get; internal set; }
        public string Queda { get; internal set; }
        public string Cota { get; internal set; }
        public string Detalhe { get; internal set; }
        public string UltimoResultado { get; internal set; }
        public bool TemImpedimento { get; internal set; }
        public bool Fixado { get; internal set; }
        public string Titulo { get; internal set; }
        public string Dados { get; internal set; }
        public string Rodape { get; internal set; }
        public bool PodeAlternar { get; internal set; }
        public bool PodeAjustar { get; internal set; }
        public bool PodeConfirmar { get; internal set; }
        public string DicaAlternar { get; internal set; }
        public string DicaAjustar { get; internal set; }
        public string DicaConfirmar { get; internal set; }
    }

    /// <summary>Textos do traçado: o cartão junto do cursor, a faixa de atalhos sobre a planta e a barra.</summary>
    public static class TextoTracadoRamal
    {
        private const string Montando = "Montando o ramal…";
        private const string Rodape = "Encerrar mantém os trechos já confirmados. Cada confirmação pode ser desfeita no Revit.";
        private static readonly CultureInfo Portugues = CultureInfo.GetCultureInfo("pt-BR");

        public static string Numero(double valor, string formato = "0.##") => valor.ToString(formato, Portugues);

        /// <summary>Comprimento para exibição. Os dados da rota continuam em milímetros.</summary>
        public static string Centimetros(double milimetros, string formato = "0.##") =>
            Numero(milimetros / 10, formato) + " cm";

        private static string DetalhePrumada(PlanoChegadaPrumadaRamal plano, double nivelMm, string aviso)
        {
            string peca = plano.AnguloNominalGraus == 45 ? "Junção de 45°" : "Tê de 90°";
            if (plano.UsaReducao) peca += " com redução";
            string detalhe = $"{peca} na prumada {plano.TuboId} · entrada a {Centimetros(plano.ZBocaMm - nivelMm)}";
            return string.IsNullOrEmpty(aviso) ? detalhe : detalhe + "\n" + aviso;
        }

        public static string CartaoNaPrumada(EstadoTracadoRamal estado, double nivelMm, string mensagem) =>
            CartaoParaDestino(estado, DetalhePrumada(estado.Atual.ChegadaPrumada, nivelMm, mensagem), null, false, false);

        /// <summary>Com rota, a escolhida, suas medidas e, quando há, a ponta capturada; por último, a mensagem (aviso ou motivo).</summary>
        public static string Cartao(EstadoTracadoRamal estado, string mensagem, int? tuboCapturado, bool naPrincipal = false) =>
            CartaoParaDestino(estado, mensagem, tuboCapturado, naPrincipal, false);

        private static string PontaLivre(bool bocaDePeca) => bocaDePeca ? "boca livre da peça" : "ponta livre do tubo";

        public static string CartaoParaDestino(EstadoTracadoRamal estado, string mensagem, int? tuboCapturado, bool naPrincipal, bool bocaDePeca)
        {
            var linhas = new List<string>();
            AlternativaRamal opcao = estado.Atual;
            if (opcao != null)
            {
                RotaRamal r = opcao.Rota;
                linhas.Add($"{estado.Indice + 1}/{estado.Quantidade} · {opcao.Nome}");
                double diagonal = opcao.ChegadaPrumada?.ProjecaoDiagonalMm ?? 0;
                linhas.Add($"{Centimetros(r.ComprimentoHorizontalMm + diagonal)} · {Numero(r.DeclividadePercentual)}% · desce {Centimetros(r.QuedaMm + diagonal)} · DN {Numero(r.DiametroMm)}");
                if (tuboCapturado.HasValue && !naPrincipal) linhas.Add($"Prende na {PontaLivre(bocaDePeca)} {tuboCapturado}");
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
            (quedaDaOrigemPercentual < 0 ? $"A ponta escolhida sobe {Numero(-quedaDaOrigemPercentual)}%"
                : $"A ponta escolhida desce {Numero(quedaDaOrigemPercentual)}%")
            + $" no sentido do ramal e a declividade pedida é {Numero(declividadePercentual)}%. A luva só une tubos quase alinhados "
            + $"(até {Numero(TracadoRamal.LimiteDeAlinhamentoGraus)}°): escolha a outra ponta do tubo ou uma declividade mais próxima da dele.";

        public static string SaidaDePecaDesalinhada(double quedaDaOrigemPercentual, double declividadePercentual) =>
            $"A boca da peça segue a {Numero(quedaDaOrigemPercentual)}% e o ramal sairia a {Numero(declividadePercentual)}%. " +
            $"Escolha uma inclinação mais próxima da boca para respeitar o limite de {Numero(TracadoRamal.LimiteDeAlinhamentoEmPecaGraus)}°.";

        /// <summary>Só anuncia o que a entrada faz em cada estado (ver EntradaTracadoRamal.Processar e
        /// EstadoTracadoRamal.Interpretar).</summary>
        /// <param name="liga">Há uma ponta livre capturada no destino atual, móvel ou fixado.
        /// Muda a ação anunciada para o clique; durante a montagem, prevalece o aviso de ocupação.</param>
        public static string Atalhos(EstadoTracadoRamal estado, bool ocupada, bool liga, bool haPrincipais = false)
        {
            if (ocupada) return Montando;
            if (estado.Atual == null)
                return estado.Destino.HasValue
                    ? "Mova o cursor para rever a rota  ·  Botão direito tenta um ponto livre  ·  Esc encerra"
                    : "Aponte um destino na planta  ·  Esc encerra";
            string troca = estado.PodeAlternar ? $"Espaço troca a rota ({estado.Indice + 1}/{estado.Quantidade})  ·  " : "";
            return estado.Fixado
                ? (liga ? "Clique ou Enter liga e encerra" : "Clique ou Enter cria e segue") + "  ·  " + troca + "Esc encerra"
                : (liga ? "Clique fixa a ligação  ·  " : "Clique cria e segue  ·  ") + (haPrincipais ? "Botão direito fixa um ponto livre" : "Botão direito fixa sem prender em ponta")
                  + "  ·  " + troca + "Esc encerra";
        }

        private static string ConviteAoClique(bool liga) =>
            liga ? "Clique na planta para fixar a ligação" : "Clique na planta para criar o trecho e seguir";

        /// <param name="nivelMm">Cota do nível de referência do tubo de origem: a cota final é mostrada a partir dele.</param>
        /// <param name="tuboCapturado">Tubo cuja ponta livre vai receber o ramal, quando há captura válida.</param>
        /// <param name="resultado">O que a última confirmação criou; fica no rodapé enquanto a sessão continua.</param>
        public static PainelTracadoRamal Painel(EstadoTracadoRamal estado, double nivelMm, string mensagem, bool ocupada,
            int? tuboCapturado, string resultado, bool naPrincipal = false, bool origemLateral = false, bool cursorNaMontante = false,
            double? dnPrincipalMm = null) =>
            PainelParaDestino(estado, nivelMm, mensagem, ocupada, tuboCapturado, resultado, naPrincipal, origemLateral, cursorNaMontante,
                dnPrincipalMm, false);

        private static string Instrucao(bool ocupada, bool impedimento, bool fixado, bool liga) =>
            ocupada ? null : impedimento ? (fixado ? "Clique em Ajustar destino para rever o encaixe." : "Mova o cursor para rever o encaixe.")
            : !fixado ? ConviteAoClique(liga) + "."
            : liga ? "Clique de novo ou pressione Enter para ligar." : "Clique de novo ou pressione Enter para criar o trecho.";

        private static string Titulo(bool ocupada, bool fixado, bool naPrincipal, bool bocaDePeca, string convite) =>
            ocupada ? Montando : !fixado ? convite
            : naPrincipal ? "Principal fixada · clique de novo ou Enter para ligar"
            : bocaDePeca ? "Destino fixado · clique de novo ou Enter para ligar" : "Destino fixado · clique de novo ou Enter para criar";

        public static PainelTracadoRamal PainelParaDestino(EstadoTracadoRamal estado, double nivelMm, string mensagem, bool ocupada,
            int? tuboCapturado, string resultado, bool naPrincipal, bool origemLateral, bool cursorNaMontante,
            double? dnPrincipalMm, bool bocaDePeca)
        {
            AlternativaRamal opcao = estado.Atual;
            // Botão cinza sem explicação parecia travado: cada dica diz o que falta para ele valer.
            string convite = ConviteAoClique(tuboCapturado.HasValue);
            string fixarPrimeiro = estado.Fixado ? null : "Fixe o destino primeiro: botão direito num ponto livre ou clique numa ligação.";
            bool impedimento = opcao == null && !string.IsNullOrWhiteSpace(mensagem);
            var painel = new PainelTracadoRamal
            {
                EstadoCurto = ocupada ? "Montando o ramal" : impedimento ? "Revise o destino"
                    : estado.Fixado ? (naPrincipal ? "Principal fixada" : "Destino fixado") : "Prévia livre",
                Instrucao = Instrucao(ocupada, impedimento, estado.Fixado, tuboCapturado.HasValue),
                Fixado = estado.Fixado,
                TemImpedimento = impedimento,
                Titulo = Titulo(ocupada, estado.Fixado, naPrincipal, bocaDePeca, convite),
                Detalhe = mensagem,
                UltimoResultado = resultado,
                Rodape = resultado == null ? Rodape : resultado + "\n" + Rodape,
                PodeAlternar = !ocupada && estado.PodeAlternar,
                PodeAjustar = !ocupada && estado.Fixado,
                PodeConfirmar = !ocupada && estado.PodeConfirmar,
                DicaAlternar = !ocupada && estado.Quantidade == 1 ? "Só há uma rota para este destino." : null,
                DicaAjustar = fixarPrimeiro,
                DicaConfirmar = estado.Fixado && tuboCapturado.HasValue
                    ? (bocaDePeca ? "Liga o ramal à peça e encerra o traçado." : "Liga os dois tubos e encerra: não sobra ponta livre para continuar.")
                    : fixarPrimeiro
            };
            if (opcao == null)
            {
                painel.Detalhe = mensagem ?? (origemLateral ? "Aponte o lado da saída e o destino do ramal na planta."
                    : "Indique um destino à frente da ponta selecionada.");
                painel.Dados = painel.Detalhe;
                return painel;
            }
            PreencherMedidas(painel, opcao, nivelMm, dnPrincipalMm, cursorNaMontante);
            if (opcao.ChegadaPrumada != null)
                IdentificarPrumada(painel, opcao, nivelMm, ocupada);
            else if (tuboCapturado.HasValue && !naPrincipal)
                painel.Detalhe = $"Presa à {PontaLivre(bocaDePeca)} {tuboCapturado}." + (string.IsNullOrEmpty(mensagem) ? "" : "\n" + mensagem);
            painel.OpcaoRota = estado.Quantidade > 1 ? $"{estado.Indice + 1} de {estado.Quantidade}" : null;
            painel.Dados = $"{painel.NomeRota} · opção {estado.Indice + 1}/{estado.Quantidade}\n" +
                $"{painel.Diametro} · {painel.Inclinacao} · {painel.Comprimento}\n" +
                $"Queda {painel.Queda} · cota final {painel.Cota}" +
                (string.IsNullOrEmpty(painel.Detalhe) ? "" : "\n" + painel.Detalhe);
            return painel;
        }

        private static void IdentificarPrumada(PainelTracadoRamal painel, AlternativaRamal opcao, double nivelMm, bool ocupada)
        {
            var plano = opcao.ChegadaPrumada;
            painel.Detalhe = DetalhePrumada(plano, nivelMm, painel.Detalhe);
            painel.Diametro = $"Ramal DN {Numero(opcao.Rota.DiametroMm)} · Prumada DN {Numero(plano.DiametroColunaMm)}";
            if (!painel.Fixado) return;
            painel.DicaConfirmar = "Liga o ramal à prumada e encerra o traçado.";
            if (ocupada) return;
            painel.EstadoCurto = "Prumada fixada";
            painel.Titulo = "Prumada fixada · clique de novo ou Enter para ligar";
        }

        private static void PreencherMedidas(PainelTracadoRamal painel, AlternativaRamal opcao,
            double nivelMm, double? dnPrincipalMm, bool cursorNaMontante)
        {
            RotaRamal r = opcao.Rota;
            double diagonal = opcao.ChegadaPrumada?.ProjecaoDiagonalMm ?? 0;
            painel.NomeRota = opcao.Nome;
            painel.Diametro = dnPrincipalMm.HasValue ? $"Ramal DN {Numero(r.DiametroMm)} · Principal DN {Numero(dnPrincipalMm.Value)}"
                : "DN " + Numero(r.DiametroMm);
            painel.Inclinacao = Numero(r.DeclividadePercentual) + "%";
            painel.Comprimento = Centimetros(r.ComprimentoHorizontalMm + diagonal);
            painel.Queda = Centimetros(r.QuedaMm + diagonal);
            double cota = opcao.ChegadaPrumada?.ZBocaMm ?? r.PontosMm[cursorNaMontante ? 0 : r.PontosMm.Count - 1].Z;
            painel.Cota = Centimetros(cota - nivelMm);
        }

        public static string CriadoNaPrumada(AlternativaRamal opcao, string pecas) =>
            ResumoDaMontagem(opcao.Rota, pecas, opcao.ChegadaPrumada.ProjecaoDiagonalMm)
            + $"; ligado à prumada {opcao.ChegadaPrumada.TuboId}.";

        private static string ResumoDaMontagem(RotaRamal rota, string pecas, double diagonal = 0) =>
            $"Criado: {rota.PontosMm.Count - 1 + (diagonal > 0 ? 1 : 0)} tubo(s), {Centimetros(rota.ComprimentoHorizontalMm + diagonal)}"
            + (string.IsNullOrEmpty(pecas) ? "" : "; peças: " + pecas);

        /// <param name="pecas">Família e tipo das conexões criadas.</param>
        /// <param name="tuboLigado">Tubo a cuja ponta livre o ramal foi ligado; nulo quando ele termina em ponta livre.</param>
        public static string Criado(RotaRamal rota, string pecas, int? tuboLigado, bool naPrincipal = false) =>
            CriadoParaDestino(rota, pecas, tuboLigado, naPrincipal, false);

        public static string CriadoParaDestino(RotaRamal rota, string pecas, int? tuboLigado, bool naPrincipal, bool bocaDePeca) =>
            ResumoDaMontagem(rota, pecas)
            + (naPrincipal && tuboLigado.HasValue ? $"; ligado ao corpo da principal {tuboLigado}."
                : bocaDePeca && tuboLigado.HasValue ? $". Ligado à boca da peça {tuboLigado}."
                : tuboLigado.HasValue ? $"; ligado à ponta do tubo {tuboLigado}." : ".");
    }
}
