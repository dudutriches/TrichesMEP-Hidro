namespace TrichesMEP.Hidro.Core.Shafts
{
    public enum FaseDaAnalise { SemResultado, Calculando, Cancelando, ComResultado, Desatualizada, Encerrada }

    /// <summary>Em que ponto a sessão está. É a fonte única do que a janela deixa ligado e do que a sessão aceita.</summary>
    public sealed class EstadoDeShafts
    {
        private bool _mudouNoCalculo;
        private FaseDaAnalise _antes; // a de quando o cálculo começou, que o cancelamento devolve

        public FaseDaAnalise Fase { get; private set; }
        /// <summary>Vale também para Meu ponto e para as escolhas: um cálculo por vez.</summary>
        public bool PodeAnalisar =>
            Fase == FaseDaAnalise.SemResultado || Fase == FaseDaAnalise.ComResultado || Fase == FaseDaAnalise.Desatualizada;
        public bool PodeInserir => Fase == FaseDaAnalise.ComResultado;
        public bool Refinando { get; private set; }

        /// <summary>Conserva o plano na janela até que o usuário aceite uma proposta.</summary>
        public bool IniciarRefinamento()
        {
            if (!PodeInserir || !Iniciar()) return false;
            Refinando = true;
            return true;
        }

        /// <summary>Falso, sem mudar nada, com cálculo em curso ou sessão encerrada.</summary>
        public bool Iniciar()
        {
            if (!PodeAnalisar) return false;
            _antes = Fase;
            Fase = FaseDaAnalise.Calculando;
            _mudouNoCalculo = false;
            return true;
        }

        /// <summary>Só pede: o cálculo ainda termina, e <see cref="Terminar"/> é quem libera a janela. Falso fora do cálculo e no
        /// segundo pedido.</summary>
        public bool Cancelar()
        {
            if (Fase != FaseDaAnalise.Calculando) return false;
            Fase = FaseDaAnalise.Cancelando;
            return true;
        }

        /// <summary>O modelo ou uma escolha mudou. No meio do cálculo, o resultado que chegar já nasce desatualizado.</summary>
        public void Mudou()
        {
            if (Fase == FaseDaAnalise.ComResultado) Fase = FaseDaAnalise.Desatualizada;
            if (Fase == FaseDaAnalise.Calculando || Fase == FaseDaAnalise.Cancelando) _mudouNoCalculo = true;
        }

        /// <summary>A volta do cálculo. O resultado que chega depois do cancelamento não vale: continua o de antes, se havia. A
        /// recusa e a falha não devolvem nada.</summary>
        public void Terminar(bool comResultado)
        {
            if (Fase != FaseDaAnalise.Calculando && Fase != FaseDaAnalise.Cancelando) return;
            Fase = Refinando || Fase == FaseDaAnalise.Cancelando ? _antes
                : comResultado ? FaseDaAnalise.ComResultado : FaseDaAnalise.SemResultado;
            if (_mudouNoCalculo) Mudou();
            Refinando = false;
        }

        /// <summary>Ao seguir para outro pavimento, a lista do anterior deixa de servir até para consulta.</summary>
        public void EsquecerResultado()
        {
            if (PodeAnalisar) Fase = FaseDaAnalise.SemResultado;
        }

        /// <summary>De volta a um resultado guardado.</summary>
        /// <param name="atual">Falso quando o modelo ou uma escolha mudou depois dele.</param>
        public void Retomar(bool atual)
        {
            if (PodeAnalisar) Fase = atual ? FaseDaAnalise.ComResultado : FaseDaAnalise.Desatualizada;
        }

        public void Encerrar()
        {
            Refinando = false;
            Fase = FaseDaAnalise.Encerrada;
        }
    }
}
