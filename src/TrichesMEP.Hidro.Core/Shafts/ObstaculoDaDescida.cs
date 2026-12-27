namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>O que a prumada encontra ao descer, na ordem em que vale. Até <see cref="LongeDaParede"/>, ela para; daí em diante, só
    /// avisa.</summary>
    public enum MotivoDaDescida
    {
        AreaMarcada, Escada, Vaga, Porta, Janela, Louca, Estrutura, LongeDaParede,
        PoucaFolga, DentroDaParede, VidroDeBox, Bancada, ForaDaLaje, VigaNoSolo, EstruturaNaoLida
    }

    /// <summary>O que para a prumada num pavimento ou só avisa nele.</summary>
    public sealed class ObstaculoDaDescida
    {
        public ObstaculoDaDescida(MotivoDaDescida motivo, string peca, double? medidaMm, string pavimento)
        {
            Motivo = motivo; Peca = peca; MedidaMm = medidaMm; Pavimento = pavimento;
        }

        public MotivoDaDescida Motivo { get; }
        /// <summary>"janela 1234 (ARQ)", "parede estrutural 7 (EST)", "bacia 88". Nula quando não há peça.</summary>
        public string Peca { get; }
        /// <summary>A folga que há ou quanto o tubo entra na peça. Nula nos outros motivos.</summary>
        public double? MedidaMm { get; }
        public string Pavimento { get; }
    }
}
