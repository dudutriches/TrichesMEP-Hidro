# Prepara tamanhos nativos do Revit a partir das ilustracoes originais, preservando transparencia.
param([string]$PastaIcones = '')
$ErrorActionPreference = 'Stop'
if (-not $PastaIcones) { $PastaIcones = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\TrichesMEP.Hidro\Icons' }
Add-Type -AssemblyName System.Drawing
foreach ($nome in 'estudos-preliminares','relatorio','tracar-ramal') {
    $origem = [Drawing.Image]::FromFile((Join-Path $PastaIcones "originais\$nome.png"))
    try {
        foreach ($tamanho in 16,32,128) {
            $png = New-Object Drawing.Bitmap($tamanho,$tamanho,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [Drawing.Graphics]::FromImage($png)
            try {
                $png.SetResolution(96,96)
                $g.Clear([Drawing.Color]::Transparent)
                $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $g.CompositingQuality = [Drawing.Drawing2D.CompositingQuality]::HighQuality
                $g.DrawImage($origem,(New-Object Drawing.Rectangle(0,0,$tamanho,$tamanho)))
                $png.Save((Join-Path $PastaIcones "${nome}_$tamanho.png"),[Drawing.Imaging.ImageFormat]::Png)
            } finally { $g.Dispose(); $png.Dispose() }
        }
    } finally { $origem.Dispose() }
}
