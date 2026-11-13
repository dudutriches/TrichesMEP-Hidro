namespace TrichesMEP.Hidro.Core.Geometria
{
    /// <summary>Ponto em milímetros nas coordenadas internas do modelo ativo.</summary>
    public readonly struct Ponto
    {
        public Ponto(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public double X { get; }
        public double Y { get; }
        public double Z { get; }
    }
}
