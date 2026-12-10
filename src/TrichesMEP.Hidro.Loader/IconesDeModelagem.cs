using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TrichesMEP.Hidro.Loader
{
    internal static class IconesDeModelagem
    {
        internal const double AmpliacaoFerramentasMep = 1.10;

        internal static bool EhMenuDeModelagem(string id) => id == "FerramentasMep" || id == "CriarJuncoes";

        internal static bool EhAlvo(string id)
        {
            return id == "TracarRamal" || id == "VentilarRamal" || EhMenuDeModelagem(id);
        }

        // Mantém a dimensão lógica do quadro independentemente do template da faixa e do DPI do monitor.
        // A fonte sempre vem da arte original; a imagem já enquadrada nunca é usada como entrada.
        internal static BitmapSource Enquadrar(string id, BitmapSource original, double ladoDip)
        {
            double escala = EhMenuDeModelagem(id) ? 0.90 * AmpliacaoFerramentasMep : 0.90;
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
