using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>Ponta de onde o ramal sai e o que ele herda dela: posição, direção em planta (não precisa ser unitária),
    /// sistema e DN, mais a declividade pedida e o menor trecho que a montagem aceita. Os valores são conferidos por
    /// quem calcula a rota, que devolve o motivo.</summary>
    public sealed class SaidaRamal
    {
        public SaidaRamal(Ponto origemMm, double direcaoX, double direcaoY, int sistemaId, double diametroMm,
            double declividadePercentual, double comprimentoMinimoMm)
        {
            OrigemMm = origemMm; DirecaoX = direcaoX; DirecaoY = direcaoY; SistemaId = sistemaId;
            DiametroMm = diametroMm; DeclividadePercentual = declividadePercentual; ComprimentoMinimoMm = comprimentoMinimoMm;
        }

        public static SaidaRamal DePeca(Ponto origemMm, double direcaoX, double direcaoY, int sistemaId, double diametroMm,
            double declividadePercentual, double comprimentoMinimoMm) =>
            new SaidaRamal(origemMm, direcaoX, direcaoY, sistemaId, diametroMm, declividadePercentual, comprimentoMinimoMm)
                { BocaDePeca = true };

        public bool BocaDePeca { get; internal set; }
        internal double LimiteDeAlinhamentoGraus => BocaDePeca ? TracadoRamal.LimiteDeAlinhamentoEmPecaGraus : TracadoRamal.LimiteDeAlinhamentoGraus;
        internal double CossenoDeAlinhamento => BocaDePeca ? TracadoRamal.CossenoEmPeca : TracadoRamal.CossenoDeAlinhamento;
        internal string RecusaDeAlinhamento => BocaDePeca
            ? "A inclinação da saída não permite o encaixe na boca da peça."
            : "A inclinação da saída não admite a declividade pedida dentro do alinhamento da luva.";
        public Ponto OrigemMm { get; }
        public double DirecaoX { get; }
        public double DirecaoY { get; }
        public int SistemaId { get; }
        public double DiametroMm { get; }
        public double DeclividadePercentual { get; }
        public double ComprimentoMinimoMm { get; }
    }
}
