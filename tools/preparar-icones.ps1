# Prepara tamanhos nativos do Revit a partir das ilustracoes originais, preservando transparencia.
param([string]$PastaIcones = '', [switch]$ComporDeclividade, [switch]$SomenteAmpliados)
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
if ($ComporDeclividade) {
    $originais = Join-Path $PastaIcones 'originais'
    $sinal = [Drawing.Bitmap]::new((Join-Path $originais 'bases\porcentagem.png'))
    try {
        foreach ($nomeBase in 'te', 'alinhar-ramal', 'aparar-ramal') {
            $base = [Drawing.Bitmap]::new((Join-Path $originais ($nomeBase + '.png')))
            $composicao = [Drawing.Bitmap]::new(1254,1254)
            $grafico = [Drawing.Graphics]::FromImage($composicao)
            try {
                $limites = [HidroIconeLimites]::Visiveis($base)
                # Uma unica escala nos dois eixos. A faixa inferior fica livre para o percentual.
                $escala = [Math]::Min(1152.0 / $limites.Width, 840.0 / $limites.Height)
                $largura = [single]($limites.Width * $escala)
                $altura = [single]($limites.Height * $escala)
                # Centraliza o conjunto peca + sinal, inclusive quando a altura limita a peca.
                $x = [single][Math]::Max((1254 - $largura) / 2, 1189 - $largura)
                $destino = [Drawing.RectangleF]::new($x, 60, $largura, $altura)
                $grafico.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $grafico.DrawImage($base, $destino, [Drawing.RectangleF]$limites, [Drawing.GraphicsUnit]::Pixel)
                $destinoSinal = [Drawing.Rectangle]::new(58, 915, $sinal.Width, $sinal.Height)
                $recorteSinal = [Drawing.Rectangle]::new(0, 0, $sinal.Width, $sinal.Height)
                $grafico.DrawImage($sinal, $destinoSinal, $recorteSinal, [Drawing.GraphicsUnit]::Pixel)
                $composicao.Save((Join-Path $originais ($nomeBase + '-declividade.png')), [Drawing.Imaging.ImageFormat]::Png)
            } finally { $grafico.Dispose(); $composicao.Dispose(); $base.Dispose() }
        }
    } finally { $sinal.Dispose() }
}
$faixa = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\src\TrichesMEP.Hidro\faixa.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$menus = @($faixa.botoes | Where-Object { $_.formato -eq 'lista' -and $_.painel -eq 'Modelagem' })
$tracado = ($faixa.botoes | Where-Object id -eq 'TracarRamal').icone
$ampliados = @($tracado) + @($menus.icone) + @($menus.itens.icone)
$nomes = @(Get-ChildItem -LiteralPath (Join-Path $PastaIcones 'originais') -Filter *.png | ForEach-Object BaseName)
if ($nomes -contains 'tracar-ramal') { $nomes += $tracado }
if ($SomenteAmpliados) { $nomes = $nomes | Where-Object { $ampliados -contains $_ } }
# Peso igual no menu Ferramentas MEP: so a arte de 128 px, a que o menu usa, encolhe por
# min(1, sqrt(600 / area de tinta em DIP2 no quadro do menu)), medida em 17/12/2026. Familias usam o fator da base.
$fatorMenuMep = @{
    'girar-45' = 0.830; 'girar-90' = 0.830; 'girar-180' = 0.830; 'girar-livre' = 0.855
    'apagar-sistema' = 0.809; 'extensao' = 0.851
    'cotovelo-cima' = 0.889; 'cotovelo-baixo' = 0.889; 'cotovelo-esquerda' = 0.893; 'cotovelo-direita' = 0.888
    'alinhar-3-d' = 0.950; 'desconectar-tudo' = 0.957; 'te' = 0.978; 'te-declividade' = 0.978
}
# Peso igual na faixa: a arte de 128 px da lista Ventilacao encolhe ate a tinta mediana dos vizinhos de mesmo
# quadro (Tracar Ramal, Ferramentas MEP e Criar Juncoes): sqrt(926 / 1663 DIP2), medida em 17/12/2026.
$fatorFaixa = @{ 'ventilacao' = 0.746 }
$verticais = @('cotovelo-cima','cotovelo-baixo')
# Quadro de referencia do par. As duas matrizes registram a entrada nas mesmas
# coordenadas, inclusive quando apenas uma vista e refeita.
$limitesVerticais = [Drawing.Rectangle]::FromLTRB(132,66,1078,1543)
foreach ($nome in $nomes) {
    $fonte = if ($nome -eq $tracado) { 'tracar-ramal' } else { $nome }
    $origem = New-Object Drawing.Bitmap((Join-Path $PastaIcones "originais\$fonte.png"))
    try {
        $limites = if ($verticais -contains $nome) { $limitesVerticais } else { [HidroIconeLimites]::Visiveis($origem) }
        foreach ($tamanho in 16,32,128) {
            $saida = Join-Path $PastaIcones "${nome}_$tamanho.png"
            if ($tamanho -eq 16) {
                $miniatura = Join-Path $PastaIcones "originais\16px\$nome.png"
                if (Test-Path -LiteralPath $miniatura -PathType Leaf) {
                    Copy-Item -LiteralPath $miniatura -Destination $saida -Force
                    continue
                }
            }
            $png = New-Object Drawing.Bitmap($tamanho,$tamanho,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [Drawing.Graphics]::FromImage($png)
            try {
                $png.SetResolution(96,96)
                $g.Clear([Drawing.Color]::Transparent)
                $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $g.CompositingQuality = [Drawing.Drawing2D.CompositingQuality]::HighQuality
                $margem = [Math]::Max(1, $tamanho / 32)
                $util = 0.9 * ($tamanho - 2 * $margem)
                if ($ampliados -contains $nome) {
                    $util = $tamanho - 2 * [Math]::Max(1, $tamanho / 64)
                }
                if ($tamanho -eq 128 -and $fatorMenuMep.ContainsKey($nome)) { $util *= $fatorMenuMep[$nome] }
                if ($tamanho -eq 128 -and $fatorFaixa.ContainsKey($nome)) { $util *= $fatorFaixa[$nome] }
                $escala = $util / [Math]::Max($limites.Width, $limites.Height)
                $largura = [single]($limites.Width * $escala)
                $altura = [single]($limites.Height * $escala)
                $destino = New-Object Drawing.RectangleF([single](($tamanho-$largura)/2),[single](($tamanho-$altura)/2),$largura,$altura)
                $recorte = New-Object Drawing.RectangleF($limites.X,$limites.Y,$limites.Width,$limites.Height)
                $g.DrawImage($origem,$destino,$recorte,[Drawing.GraphicsUnit]::Pixel)
                $png.Save($saida,[Drawing.Imaging.ImageFormat]::Png)
            } finally { $g.Dispose(); $png.Dispose() }
        }
    } finally { $origem.Dispose() }
}
# Os cabecalhos de Reservatorios e Residuos usam imagens proprias em ui/.
# Sao independentes da arte integrada da ribbon e nao sao alterados neste preparo.
