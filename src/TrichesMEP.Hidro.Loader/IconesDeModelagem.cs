using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TrichesMEP.Hidro.Loader
{
    internal static class IconesDeModelagem
    {
        internal static bool EhAlvo(string id)
        {
            return id == "TracarRamal" || id == "VentilarRamal" || id == "FerramentasMep";
        }

        // Mantém a dimensão lógica do quadro independentemente do template da faixa e do DPI do monitor.
        // A fonte sempre vem da arte original; a imagem já enquadrada nunca é usada como entrada.
        internal static BitmapSource Reduzir(BitmapSource original, double ladoDip)
        {
            const double escala = 0.90;
            double dpi = Math.Max(original.PixelWidth, original.PixelHeight) * 96.0 / ladoDip;
            double largura = original.PixelWidth * 96.0 / dpi;
            double altura = original.PixelHeight * 96.0 / dpi;
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var desenho = visual.RenderOpen())
            {
                desenho.DrawImage(original, new Rect(largura * (1 - escala) / 2, altura * (1 - escala) / 2,
                    largura * escala, altura * escala));
            }
            var quadro = new RenderTargetBitmap(original.PixelWidth, original.PixelHeight, dpi, dpi, PixelFormats.Pbgra32);
            quadro.Render(visual);
            quadro.Freeze();
            return quadro;
        }
    }
}
