namespace TrichesMEP.Hidro.Core.Shafts
{
    public enum FaseDaAnalise { SemResultado, Calculando, Cancelando, ComResultado, Desatualizada, Encerrada }

    /// <summary>Em que ponto a sessão está. É a fonte única do que a janela deixa ligado e do que a sessão aceita.</summary>
    public sealed class EstadoDeShafts
    {
        private bool _mudouNoCalculo;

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
            if (Fase == FaseDaAnalise.Calculando || Refinando) _mudouNoCalculo = true;
        }

        /// <summary>A volta do cálculo. O resultado que chega depois do cancelamento não vale.</summary>
        public void Terminar(bool comResultado)
        {
            if (Fase != FaseDaAnalise.Calculando && Fase != FaseDaAnalise.Cancelando) return;
            if (!Refinando && (!comResultado || Fase == FaseDaAnalise.Cancelando)) Fase = FaseDaAnalise.SemResultado;
            else Fase = _mudouNoCalculo ? FaseDaAnalise.Desatualizada : FaseDaAnalise.ComResultado;
            Refinando = false;
        }

        /// <summary>Ao seguir para outro pavimento, a lista do anterior deixa de servir até para consulta.</summary>
        public void EsquecerResultado()
        {
            if (PodeAnalisar) Fase = FaseDaAnalise.SemResultado;
        }

        public void Encerrar()
        {
            Refinando = false;
            Fase = FaseDaAnalise.Encerrada;
        }
    }
}
