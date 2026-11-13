# Prepara tamanhos nativos do Revit a partir das ilustracoes originais, preservando transparencia.
param([string]$PastaIcones = '')
$ErrorActionPreference = 'Stop'
if (-not $PastaIcones) { $PastaIcones = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\TrichesMEP.Hidro\Icons' }
Add-Type -AssemblyName System.Drawing
if (-not ('HidroIconeLimites' -as [type])) {
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
public static class HidroIconeLimites {
    public static Rectangle Visiveis(Bitmap image) {
        int left = image.Width, top = image.Height, right = -1, bottom = -1;
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                // Ignora apenas residuos quase transparentes da exportacao, sem cortar a ilustracao.
                if (image.GetPixel(x, y).A > 8) {
                    left = Math.Min(left, x); top = Math.Min(top, y);
                    right = Math.Max(right, x); bottom = Math.Max(bottom, y);
                }
        if (right < left) throw new InvalidOperationException("Icone sem conteudo visivel.");
        return Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }
}
'@
}
foreach ($nome in 'estudos-preliminares','relatorio','tracar-ramal') {
    $origem = New-Object Drawing.Bitmap((Join-Path $PastaIcones "originais\$nome.png"))
    try {
        $limites = [HidroIconeLimites]::Visiveis($origem)
        foreach ($tamanho in 16,32,128) {
            $png = New-Object Drawing.Bitmap($tamanho,$tamanho,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [Drawing.Graphics]::FromImage($png)
            try {
                $png.SetResolution(96,96)
                $g.Clear([Drawing.Color]::Transparent)
                $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $g.CompositingQuality = [Drawing.Drawing2D.CompositingQuality]::HighQuality
                # Ocupa o espaco nativo sem deformar a arte; 1 px de respiro na faixa e 4 px na dica.
                $margem = [Math]::Max(1, $tamanho / 32)
                $escala = ($tamanho - 2 * $margem) / [Math]::Max($limites.Width, $limites.Height)
                $largura = [single]($limites.Width * $escala)
                $altura = [single]($limites.Height * $escala)
                $destino = New-Object Drawing.RectangleF([single](($tamanho-$largura)/2),[single](($tamanho-$altura)/2),$largura,$altura)
                $recorte = New-Object Drawing.RectangleF($limites.X,$limites.Y,$limites.Width,$limites.Height)
                $g.DrawImage($origem,$destino,$recorte,[Drawing.GraphicsUnit]::Pixel)
                $png.Save((Join-Path $PastaIcones "${nome}_$tamanho.png"),[Drawing.Imaging.ImageFormat]::Png)
            } finally { $g.Dispose(); $png.Dispose() }
        }
    } finally { $origem.Dispose() }
}
# O dominio do WebView aponta para ui/: a janela recebe o mesmo PNG, dentro dessa raiz.
$pastaEstudos = Join-Path (Split-Path $PastaIcones -Parent) 'ui\estudos-preliminares'
Copy-Item -LiteralPath (Join-Path $PastaIcones 'estudos-preliminares_128.png') -Destination (Join-Path $pastaEstudos 'estudos-preliminares.png')
