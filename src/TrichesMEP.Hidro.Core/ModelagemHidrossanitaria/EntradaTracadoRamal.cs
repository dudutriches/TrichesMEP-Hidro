using System.Collections.Generic;
using System.Linq;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>FixarDestino prende o ramal à ponta livre capturada; FixarPontoLivre ignora a captura.</summary>
    public enum AcaoTracadoRamal { Nenhuma, FixarDestino, FixarPontoLivre, Alternar, AjustarDestino, Confirmar, Cancelar }

    public readonly struct DecisaoEntradaRamal
    {
        public bool Consumir { get; }
        public AcaoTracadoRamal Acao { get; }
        internal DecisaoEntradaRamal(bool consumir, AcaoTracadoRamal acao) { Consumir = consumir; Acao = acao; }
    }

    public sealed class EntradaTracadoRamal
    {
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

        /// <summary>Fim da sessão. As teclas, e os botões cuja pressão a sessão ainda segura, seguem em escoamento até a
        /// soltura: a repetição do Enter chegaria ao Revit como "repetir o último comando", e o resto de um clique,
        /// como clique nativo na vista. <paramref name="tempoDuplo"/> é o prazo do clique duplo do Windows, em ms;
        /// com 0 o segundo toque não é esperado.</summary>
        public void Encerrar(IEnumerable<int> pressionadas, int tempoDuplo = 0)
        {
            // Botão fora da captura: o Revit recebeu a pressão, ou uma suspensão já lhe devolveu o gesto. A soltura vai ao Revit.
            _escoando.UnionWith(pressionadas.Where(t => t > 2 || _capturados.Contains(t)));
            _tempoDuplo = tempoDuplo;
            _duplo &= tempoDuplo > 0;
            Suspender();
        }

        /// <summary>Consome a repetição e a soltura do que está em escoamento e o segundo toque do clique duplo cuja
        /// primeira pressão foi da sessão. Uma nova pressão já pertence ao Revit.</summary>
        public DecisaoEntradaRamal Escoar(uint mensagem, int tecla, bool repetida, System.Predicate<int> pressionada, uint tempo = 0)
        {
            bool teclado = mensagem == 0x100 || mensagem == 0x101 || mensagem == 0x104 || mensagem == 0x105;
            bool mouse = mensagem >= 0x201 && mensagem <= 0x206;
            int identidade = mouse ? (mensagem <= 0x203 ? 1 : 2) : tecla;
            bool soltura = mensagem == 0x101 || mensagem == 0x105 || mensagem == 0x202 || mensagem == 0x205;
            repetida &= teclado; // no mouse, o bit 30 do lParam é coordenada
            bool duplo = false;
            // Só mensagem de teclado ou de mouse fecha o prazo: a entrada chega na ordem em que aconteceu, e as mensagens
            // postadas, como o WM_CHAR do TranslateMessage, passam à frente da entrada que esperou na fila durante a
            // montagem. O filtro é pelo tipo: teclado ou mouse postado por outro programa também fecha o prazo.
            if (_duplo && (teclado || mensagem >= 0x200 && mensagem <= 0x20E))
            {
                bool noPrazo = unchecked((int)(tempo - _cliqueEm)) <= _tempoDuplo;
                duplo = mensagem == 0x203 && noPrazo;
                if (duplo || mensagem == 0x201 || !noPrazo) _duplo = false;
            }
            bool consumir = duplo;
            if (!duplo && (teclado || mouse) && _escoando.Contains(identidade))
            {
                consumir = soltura || repetida;
                if (soltura || !repetida) _escoando.Remove(identidade);
            }
            // Soltura entregue a outra janela: o estado da thread já mostra a tecla solta.
            _escoando.RemoveWhere(t => !pressionada(t));
            if (duplo) _escoando.Add(1); // depois da conferência: o estado pode ainda não mostrar esta pressão
            return new DecisaoEntradaRamal(consumir, AcaoTracadoRamal.Nenhuma);
        }

        /// <summary>Política de mensagens, sem dependência de Win32 ou da API Revit.</summary>
        public DecisaoEntradaRamal Processar(uint mensagem, int tecla, bool repetida, bool modificador, bool noEscopo, bool editavel, uint tempo = 0)
        {
            var decisao = Decidir(mensagem, tecla, repetida, modificador, noEscopo, editavel);
            if (mensagem == 0x201 || mensagem == 0x203) { _duplo = decisao.Consumir && mensagem == 0x201; _cliqueEm = tempo; }
            return decisao;
        }

        private DecisaoEntradaRamal Decidir(uint mensagem, int tecla, bool repetida, bool modificador, bool noEscopo, bool editavel)
        {
            bool teclado = mensagem == 0x100 || mensagem == 0x101 || mensagem == 0x104 || mensagem == 0x105;
            bool mouse = mensagem >= 0x201 && mensagem <= 0x206;
            // Movimento, botão central e rodas ficam inteiramente com a navegação nativa.
            if (!teclado && !mouse) return default;
            bool teclaPermitida = tecla == 32 || tecla == 13 || tecla == 27;
            if (!noEscopo || editavel || modificador || (teclado && (!teclaPermitida || mensagem >= 0x104)))
            {
                Suspender();
                return default;
            }

            // Com a entrada suspensa nada está capturado, salvo o Esc abaixo: a soltura e a repetição seguem nativas.
            int identidade = mouse ? (mensagem <= 0x203 ? 1 : 2) : tecla;
            bool soltura = mensagem == 0x101 || mensagem == 0x202 || mensagem == 0x205;
            if (soltura) return new DecisaoEntradaRamal(_capturados.Remove(identidade), AcaoTracadoRamal.Nenhuma);

            // Não tomar a repetição de uma tecla cujo início pertenceu a outra ferramenta.
            if (teclado && repetida)
                return new DecisaoEntradaRamal(_capturados.Contains(identidade), AcaoTracadoRamal.Nenhuma);
            // Esc no escopo sempre encerra, também com a entrada suspensa. Cada caminho que a suspende (o clique na
            // barra, o atalho de outra ferramenta, a espera do primeiro Idling) perdia o Esc para o Revit.
            if (!Habilitada && !(teclado && tecla == 27)) return default;
            bool primeira = _capturados.Add(identidade);
            bool duplo = mensagem == 0x203 || mensagem == 0x206;
            var acao = !primeira || duplo ? AcaoTracadoRamal.Nenhuma
                : mouse ? (identidade == 1 ? AcaoTracadoRamal.FixarDestino : AcaoTracadoRamal.FixarPontoLivre)
                : tecla == 32 ? AcaoTracadoRamal.Alternar
                : tecla == 13 ? AcaoTracadoRamal.Confirmar
                : AcaoTracadoRamal.Cancelar;
            return new DecisaoEntradaRamal(true, acao);
        }
    }
}
