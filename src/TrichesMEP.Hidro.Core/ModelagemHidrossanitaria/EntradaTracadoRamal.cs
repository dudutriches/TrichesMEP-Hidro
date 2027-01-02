using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>FixarDestino prende o ramal à ponta livre capturada; FixarPontoLivre ignora a captura.</summary>
    public enum AcaoTracadoRamal { Nenhuma, FixarDestino, FixarPontoLivre, Alternar, AjustarDestino, Confirmar, Cancelar, DesfazerTrecho }

    public readonly struct DecisaoEntradaRamal
    {
        public bool Consumir { get; }
        public AcaoTracadoRamal Acao { get; }
        internal DecisaoEntradaRamal(bool consumir, AcaoTracadoRamal acao) { Consumir = consumir; Acao = acao; }
    }

    /// <summary>Política de mensagens de teclado e mouse do Windows, sem chamar Win32 nem a API Revit. Cada tecla ou
    /// botão que a sessão toma tem uma identidade: o código virtual da tecla, que para os botões é 1 e 2.</summary>
    public sealed class EntradaTracadoRamal
    {
        public const int BotaoEsquerdo = 1, BotaoDireito = 2, Enter = 13, Esc = 27, Espaco = 32;
        /// <summary>Tudo o que a sessão pode ter tomado e ainda estar pressionado quando ela encerra.</summary>
        public static readonly IReadOnlyList<int> Identidades = new[] { BotaoEsquerdo, BotaoDireito, Enter, Esc, Espaco };

        private const uint TeclaDesce = 0x100, TeclaSobe = 0x101, TeclaDeSistemaDesce = 0x104, TeclaDeSistemaSobe = 0x105;
        private const uint PrimeiraDoMouse = 0x200, EsquerdoDesce = 0x201, EsquerdoSobe = 0x202, EsquerdoDuplo = 0x203;
        private const uint DireitoSobe = 0x205, DireitoDuplo = 0x206, UltimaDoMouse = 0x20E;

        private readonly HashSet<int> _capturados = new HashSet<int>();
        private readonly HashSet<int> _escoando = new HashSet<int>();
        // A última pressão esquerda foi da sessão: o segundo toque de um clique duplo ainda pode chegar.
        private bool _duplo;
        private uint _cliqueEm;
        private int _tempoDuplo;
        public bool Habilitada { get; private set; }
        public bool Escoando => _escoando.Count > 0 || _duplo;
        public void Habilitar() => Habilitada = true;
        public void Suspender() { Habilitada = false; _capturados.Clear(); }

        public static bool Teclado(uint mensagem) => mensagem == TeclaDesce || mensagem == TeclaSobe
            || mensagem == TeclaDeSistemaDesce || mensagem == TeclaDeSistemaSobe;
        /// <summary>Pressão, soltura e clique duplo dos botões esquerdo e direito. Movimento, botão central e rodas ficam de fora.</summary>
        public static bool Botao(uint mensagem) => mensagem >= EsquerdoDesce && mensagem <= DireitoDuplo;
        private static int Identidade(uint mensagem, int tecla) =>
            Botao(mensagem) ? (mensagem <= EsquerdoDuplo ? BotaoEsquerdo : BotaoDireito) : tecla;
        private static bool Soltura(uint mensagem) => mensagem == TeclaSobe || mensagem == TeclaDeSistemaSobe
            || mensagem == EsquerdoSobe || mensagem == DireitoSobe;

        /// <summary>Fim da sessão. As teclas, e os botões cuja pressão a sessão ainda segura, seguem em escoamento até a
        /// soltura: a repetição do Enter chegaria ao Revit como "repetir o último comando", e o resto de um clique,
        /// como clique nativo na vista. <paramref name="tempoDuplo"/> é o prazo do clique duplo do Windows, em ms;
        /// com 0 o segundo toque não é esperado.</summary>
        public void Encerrar(IEnumerable<int> pressionadas, int tempoDuplo = 0)
        {
            // Botão fora da captura: o Revit recebeu a pressão, ou uma suspensão já lhe devolveu o gesto. A soltura vai ao Revit.
            _escoando.UnionWith(pressionadas.Where(t => t > BotaoDireito || _capturados.Contains(t)));
            _tempoDuplo = tempoDuplo;
            _duplo &= tempoDuplo > 0;
            Suspender();
        }

        /// <summary>Consome a repetição e a soltura do que está em escoamento e o segundo toque do clique duplo cuja
        /// primeira pressão foi da sessão. Uma nova pressão já pertence ao Revit.</summary>
        public DecisaoEntradaRamal Escoar(uint mensagem, int tecla, bool repetida, System.Predicate<int> pressionada, uint tempo = 0)
        {
            bool teclado = Teclado(mensagem), botao = Botao(mensagem), soltura = Soltura(mensagem);
            int identidade = Identidade(mensagem, tecla);
            repetida &= teclado; // no mouse, o bit 30 do lParam é coordenada
            bool duplo = false;
            // Só mensagem de teclado ou de mouse fecha o prazo: a entrada chega na ordem em que aconteceu, e as mensagens
            // postadas, como o WM_CHAR do TranslateMessage, passam à frente da entrada que esperou na fila durante a
            // montagem. O filtro é pelo tipo: teclado ou mouse postado por outro programa também fecha o prazo.
            if (_duplo && (teclado || mensagem >= PrimeiraDoMouse && mensagem <= UltimaDoMouse))
            {
                bool noPrazo = unchecked((int)(tempo - _cliqueEm)) <= _tempoDuplo;
                duplo = mensagem == EsquerdoDuplo && noPrazo;
                if (duplo || mensagem == EsquerdoDesce || !noPrazo) _duplo = false;
            }
            bool consumir = duplo;
            if (!duplo && (teclado || botao) && _escoando.Contains(identidade))
            {
                consumir = soltura || repetida;
                if (soltura || !repetida) _escoando.Remove(identidade);
            }
            // Soltura entregue a outra janela: o estado da thread já mostra a tecla solta.
            _escoando.RemoveWhere(t => !pressionada(t));
            if (duplo) _escoando.Add(BotaoEsquerdo); // depois da conferência: o estado pode ainda não mostrar esta pressão
            return new DecisaoEntradaRamal(consumir, AcaoTracadoRamal.Nenhuma);
        }

        public DecisaoEntradaRamal Processar(uint mensagem, int tecla, bool repetida, bool modificador, bool noEscopo, bool editavel, uint tempo = 0)
        {
            var decisao = Decidir(mensagem, tecla, repetida, modificador, noEscopo, editavel);
            if (mensagem == EsquerdoDesce || mensagem == EsquerdoDuplo) { _duplo = decisao.Consumir && mensagem == EsquerdoDesce; _cliqueEm = tempo; }
            return decisao;
        }

        private DecisaoEntradaRamal Decidir(uint mensagem, int tecla, bool repetida, bool modificador, bool noEscopo, bool editavel)
        {
            bool teclado = Teclado(mensagem), botao = Botao(mensagem);
            if (!teclado && !botao) return default;
            bool teclaPermitida = tecla == Espaco || tecla == Enter || tecla == Esc;
            if (!noEscopo || editavel || modificador || (teclado && (!teclaPermitida || mensagem >= TeclaDeSistemaDesce)))
            {
                Suspender();
                return default;
            }

            // Com a entrada suspensa nada está capturado, salvo o Esc abaixo: a soltura e a repetição seguem nativas.
            int identidade = Identidade(mensagem, tecla);
            if (Soltura(mensagem)) return new DecisaoEntradaRamal(_capturados.Remove(identidade), AcaoTracadoRamal.Nenhuma);

            // Não tomar a repetição de uma tecla cujo início pertenceu a outra ferramenta.
            if (teclado && repetida)
                return new DecisaoEntradaRamal(_capturados.Contains(identidade), AcaoTracadoRamal.Nenhuma);
            // Esc no escopo sempre encerra, também com a entrada suspensa. Cada caminho que a suspende (o clique na
            // barra, o atalho de outra ferramenta, a espera do primeiro Idling) perdia o Esc para o Revit.
            if (!Habilitada && !(teclado && tecla == Esc)) return default;
            bool primeira = _capturados.Add(identidade);
            bool duplo = mensagem == EsquerdoDuplo || mensagem == DireitoDuplo;
            var acao = !primeira || duplo ? AcaoTracadoRamal.Nenhuma
                : botao ? (identidade == BotaoEsquerdo ? AcaoTracadoRamal.FixarDestino : AcaoTracadoRamal.FixarPontoLivre)
                : tecla == Espaco ? AcaoTracadoRamal.Alternar
                : tecla == Enter ? AcaoTracadoRamal.Confirmar
                : AcaoTracadoRamal.Cancelar;
            return new DecisaoEntradaRamal(true, acao);
        }
    }
}
