namespace TrichesMEP.Hidro.Core.Geometria
{
    /// <summary>Três coordenadas: um ponto do modelo, em milímetros salvo onde o nome diz outra unidade, ou uma direção.</summary>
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
