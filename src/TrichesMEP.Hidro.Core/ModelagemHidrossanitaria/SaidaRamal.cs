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

        public Ponto OrigemMm { get; }
        public double DirecaoX { get; }
        public double DirecaoY { get; }
        public int SistemaId { get; }
        public double DiametroMm { get; }
        public double DeclividadePercentual { get; }
        public double ComprimentoMinimoMm { get; }
    }
}
