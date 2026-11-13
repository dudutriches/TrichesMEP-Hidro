using System.Collections.Generic;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>FixarDestino prende o ramal à ponta livre capturada; FixarPontoLivre ignora a captura.</summary>
    public enum AcaoTracadoRamal { Nenhuma, FixarDestino, FixarPontoLivre, Alternar, AjustarDestino, Confirmar, Continuar, Cancelar }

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
        public bool Habilitada { get; private set; }
        public bool Escoando => _escoando.Count > 0;
        public void Habilitar() => Habilitada = true;
        public void Suspender() { Habilitada = false; _capturados.Clear(); }

        /// <summary>Fim da sessão. As teclas ainda pressionadas seguem em escoamento até a soltura:
        /// a repetição do Enter chegaria ao Revit como "repetir o último comando".</summary>
        public void Encerrar(IEnumerable<int> pressionadas)
        {
            Suspender();
            _escoando.UnionWith(pressionadas);
        }

        /// <summary>Consome a repetição e a soltura das teclas em escoamento. Uma nova pressão já pertence ao Revit.</summary>
        public DecisaoEntradaRamal Escoar(uint mensagem, int tecla, bool repetida, System.Predicate<int> pressionada)
        {
            bool soltura = mensagem == 0x101 || mensagem == 0x105;
            bool consumir = false;
            if ((soltura || mensagem == 0x100 || mensagem == 0x104) && _escoando.Contains(tecla))
            {
                consumir = soltura || repetida;
                if (soltura || !repetida) _escoando.Remove(tecla);
            }
            // Soltura entregue a outra janela: o estado da thread já mostra a tecla solta.
            _escoando.RemoveWhere(t => !pressionada(t));
            return new DecisaoEntradaRamal(consumir, AcaoTracadoRamal.Nenhuma);
        }

        /// <summary>Política de mensagens, sem dependência de Win32 ou da API Revit.</summary>
        public DecisaoEntradaRamal Processar(uint mensagem, int tecla, bool repetida, bool modificador, bool noEscopo, bool editavel)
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
            if (!Habilitada) return default;

            int identidade = mouse ? (mensagem <= 0x203 ? 1 : 2) : tecla;
            bool soltura = mensagem == 0x101 || mensagem == 0x202 || mensagem == 0x205;
            if (soltura) return new DecisaoEntradaRamal(_capturados.Remove(identidade), AcaoTracadoRamal.Nenhuma);

            // Não tomar a repetição de uma tecla cujo início pertenceu a outra ferramenta.
            if (teclado && repetida)
                return new DecisaoEntradaRamal(_capturados.Contains(identidade), AcaoTracadoRamal.Nenhuma);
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
