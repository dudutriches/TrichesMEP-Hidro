# Registra a vista inferior no eixo da entrada da arte superior. Requer Windows PowerShell.
param([string]$PastaIcones = (Join-Path $PSScriptRoot '..\src\TrichesMEP.Hidro\Icons'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;

public static class ComposicaoCotovelo {
    static double Transicao(double t) {
        t = Math.Min(1, Math.Max(0,t));
        return t*t*(3-2*t);
    }

    static Color Misturar(Color a, Color b, double proporcao) {
        if (proporcao <= 0) return a;
        if (proporcao >= 1) return b;
        double pesoA = (1-proporcao)*a.A;
        double pesoB = proporcao*b.A;
        double alfa = pesoA+pesoB;
        if (alfa < 0.5) return Color.Transparent;
        return Color.FromArgb((int)Math.Round(alfa),
            (int)Math.Round((pesoA*a.R+pesoB*b.R)/alfa),
            (int)Math.Round((pesoA*a.G+pesoB*b.G)/alfa),
            (int)Math.Round((pesoA*a.B+pesoB*b.B)/alfa));
    }

    static Color Amostrar(Bitmap render, double x, double y) {
        int i=(int)x, j=(int)y;
        var primeira = Misturar(render.GetPixel(i,j),render.GetPixel(i+1,j),x-i);
        var segunda = Misturar(render.GetPixel(i,j+1),render.GetPixel(i+1,j+1),x-i);
        return Misturar(primeira,segunda,y-j);
    }

    public static void Montar(string cimaPath, string renderPath, string baixoPath) {
        using (var cima = new Bitmap(cimaPath))
        using (var render = new Bitmap(renderPath))
        using (var baixo = new Bitmap(1254,1630,PixelFormat.Format32bppArgb)) {
            if (cima.Size != new Size(1254,1254) || render.Size != cima.Size)
                throw new ArgumentException("As duas vistas devem ter 1254 px.");

            // A boca de entrada coincide após a translação (3, 423). Na área da
            // saída, ajuste o registro ao diâmetro e ao eixo vertical do original.
            for (int y=589; y<1543; y++) {
                double yr=y-423;
                for (int iteracao=0; iteracao<12; iteracao++) {
                    yr=y-423+88*Transicao((yr-670)/525);
                }
                for (int x=132; x<1078; x++) {
                    double xr=x-3;
                    if (xr > 670) xr=670+(xr-670)/0.923;
                    if (yr < 0 || yr >= render.Height-1 || xr < 0 || xr >= render.Width-1) continue;
                    Color cor = Amostrar(render,xr,yr);

                    // Mantém os pixels da boca e do primeiro trecho do tubo cinza.
                    // A curta transição dentro do trecho reto evita uma linha de emenda.
                    if (x<595 && y>=720 && y<cima.Height) {
                        double proporcao = Transicao((595-x)/122.0);
                        cor = Misturar(cor,cima.GetPixel(x,y),proporcao);
                    }
                    if (cor.A>0) baixo.SetPixel(x,y,cor);
                }
            }

            // O símbolo conserva o estilo e a distância horizontal à saída.
            for (int x=438; x<=684; x++) for (int y=248; y<=668; y++) {
                Color cor=cima.GetPixel(x,y);
                if (cor.A>0) baixo.SetPixel(1132-x,1775-y,cor);
            }
            baixo.SetResolution(96,96);
            baixo.Save(baixoPath,ImageFormat.Png);
        }
    }
}
'@
$originais = Join-Path $PastaIcones 'originais'
[ComposicaoCotovelo]::Montar((Join-Path $originais 'cotovelo-cima.png'),
    (Join-Path $originais 'bases/cotovelo-baixo-render.png'), (Join-Path $originais 'cotovelo-baixo.png'))
