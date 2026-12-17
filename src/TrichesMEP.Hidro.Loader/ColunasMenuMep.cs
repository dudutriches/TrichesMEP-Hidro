using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace TrichesMEP.Hidro.Loader
{
    // Mantém os ListBoxItem do Revit. Cada item é medido na altura natural, inclusive os separadores.
    internal sealed class ColunasMenuMep : Panel
    {
        // Índice do primeiro item de cada coluna nova; sem quebras, uma coluna.
        internal static readonly DependencyProperty QuebrasProperty = DependencyProperty.Register(
            "Quebras", typeof(int[]), typeof(ColunasMenuMep), new FrameworkPropertyMetadata(new int[0], FrameworkPropertyMetadataOptions.AffectsMeasure));
        private const double Intervalo = 8;
        private double[] _larguras = new double[0];

        public ColunasMenuMep() { }

        private int Coluna(int indice) => ((int[])GetValue(QuebrasProperty)).Count(q => indice >= q);

        protected override Size MeasureOverride(Size disponivel)
        {
            int colunas = ((int[])GetValue(QuebrasProperty)).Length + 1;
            _larguras = new double[colunas];
            var alturas = new double[colunas];
            var natural = new Size(double.PositiveInfinity, double.PositiveInfinity);
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                var item = InternalChildren[i];
                item.Measure(natural);
                int c = Coluna(i);
                _larguras[c] = Math.Max(_larguras[c], item.DesiredSize.Width);
                alturas[c] += item.DesiredSize.Height;
            }
            return new Size(_larguras.Sum() + Intervalo * (colunas - 1), alturas.Max());
        }

        protected override Size ArrangeOverride(Size final)
        {
            double x = 0, y = 0;
            int atual = 0;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                int c = Coluna(i);
                for (; atual < c; atual++) { x += _larguras[atual] + Intervalo; y = 0; }
                var item = InternalChildren[i];
                double altura = item.DesiredSize.Height;
                item.Arrange(new Rect(x, y, _larguras[c], altura));
                y += altura;
            }
            return final;
        }
    }
}
