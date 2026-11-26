using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.FerramentasMep
{
    /// <summary>Conector lido do modelo, em milímetros; a direção aponta para fora do elemento.</summary>
    public sealed class ConectorMep
    {
        public ConectorMep(int id, Ponto origemMm, Ponto direcao, double dnMm, bool ligado, string dominio, string forma)
        {
            Id = id; OrigemMm = origemMm; Direcao = direcao; DnMm = dnMm; Ligado = ligado; Dominio = dominio; Forma = forma;
        }

        public int Id { get; }
        public Ponto OrigemMm { get; }
        public Ponto Direcao { get; }
        public double DnMm { get; }
        public bool Ligado { get; }
        public string Dominio { get; }
        public string Forma { get; }
    }
}
