using System;
using System.Windows;
using System.Windows.Controls;

namespace TrichesMEP.Hidro.Loader
{
    // Mantém os ListBoxItem do Revit. Cada item é medido na altura natural, inclusive os separadores.
    internal sealed class ColunasMenuMep : Panel
    {
        internal static readonly DependencyProperty InicioDaDireitaProperty = DependencyProperty.Register(
            "InicioDaDireita", typeof(int), typeof(ColunasMenuMep), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        private const double Intervalo = 8;
        private double _larguraEsquerda, _larguraDireita;

        public ColunasMenuMep() { }

        protected override Size MeasureOverride(Size disponivel)
        {
            int quebra = (int)GetValue(InicioDaDireitaProperty);
            _larguraEsquerda = _larguraDireita = 0;
            double alturaEsquerda = 0, alturaDireita = 0;
            var natural = new Size(double.PositiveInfinity, double.PositiveInfinity);
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                var item = InternalChildren[i];
                item.Measure(natural);
                var desejada = item.DesiredSize;
                if (i < quebra)
                {
                    _larguraEsquerda = Math.Max(_larguraEsquerda, desejada.Width);
                    alturaEsquerda += desejada.Height;
                }
                else
                {
                    _larguraDireita = Math.Max(_larguraDireita, desejada.Width);
                    alturaDireita += desejada.Height;
                }
            }
            return new Size(_larguraEsquerda + Intervalo + _larguraDireita, Math.Max(alturaEsquerda, alturaDireita));
        }

        protected override Size ArrangeOverride(Size final)
        {
            int quebra = (int)GetValue(InicioDaDireitaProperty);
            double y = 0;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                if (i == quebra) y = 0;
                var item = InternalChildren[i];
                double altura = item.DesiredSize.Height;
                double x = i < quebra ? 0 : _larguraEsquerda + Intervalo;
                double largura = i < quebra ? _larguraEsquerda : _larguraDireita;
                item.Arrange(new Rect(x, y, largura, altura));
                y += altura;
            }
            return final;
        }
    }
}
