# Compoe os tres angulos sobre a mesma matriz, que ja contem a peca e a seta.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$originais = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\TrichesMEP.Hidro\Icons\originais'
$miniaturas = [IO.Directory]::CreateDirectory((Join-Path $originais '16px')).FullName
$base = [Drawing.Bitmap]::new((Join-Path $originais 'bases\girar-angulo.png'))
$fonte = [Drawing.FontFamily]::new('Segoe UI')
$tinta = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255, 19, 45, 115))
$contorno = [Drawing.Pen]::new([Drawing.Color]::White, [single]($base.Width * 0.009))
$contorno.LineJoin = [Drawing.Drawing2D.LineJoin]::Round

# Letras de 3 x 5 pixels para que o angulo continue legivel no botao pequeno.
$glifos = @{
    '0' = '111','101','101','101','111'
    '1' = '010','110','010','010','111'
    '4' = '101','101','111','001','001'
    '5' = '111','100','111','001','111'
    '8' = '111','101','111','101','111'
    '9' = '111','101','111','001','111'
    ([string][char]0x00B0) = '010','101','010'
}

function Salvar-Miniatura([string]$texto, [int]$angulo) {
    $mini = [Drawing.Bitmap]::new(16, 16)
    $gMini = [Drawing.Graphics]::FromImage($mini)
    try {
        $gMini.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $destino = [Drawing.RectangleF]::new(1.5, 3.3, 13, 13)
        $gMini.DrawImage($base, $destino)
        $pixels = [Collections.Generic.List[Drawing.Point]]::new()
        $xInicial = 1
        foreach ($letra in $texto.ToCharArray()) {
            $linhas = $glifos[[string]$letra]
            for ($y = 0; $y -lt $linhas.Count; $y++) {
                for ($x = 0; $x -lt $linhas[$y].Length; $x++) {
                    if ($linhas[$y][$x] -eq '1') {
                        $pixels.Add([Drawing.Point]::new($xInicial + $x, 1 + $y))
                    }
                }
            }
            $xInicial += 4
        }
        # Filete de um pixel nos quatro lados das letras para a faixa com tema escuro.
        foreach ($p in $pixels) {
            foreach ($vizinho in @(
                [Drawing.Point]::new($p.X - 1, $p.Y), [Drawing.Point]::new($p.X + 1, $p.Y),
                [Drawing.Point]::new($p.X, $p.Y - 1), [Drawing.Point]::new($p.X, $p.Y + 1))) {
                if ($vizinho.X -ge 0 -and $vizinho.X -lt 16) {
                    $mini.SetPixel($vizinho.X, $vizinho.Y, [Drawing.Color]::FromArgb(180, 255, 255, 255))
                }
            }
        }
        foreach ($p in $pixels) { $mini.SetPixel($p.X, $p.Y, $tinta.Color) }
        $mini.Save((Join-Path $miniaturas "girar-$angulo.png"), [Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $gMini.Dispose()
        $mini.Dispose()
    }
}

try {
    foreach ($angulo in 45, 90, 180) {
        $png = $base.Clone()
        $g = [Drawing.Graphics]::FromImage($png)
        $letras = [Drawing.Drawing2D.GraphicsPath]::new()
        $posicao = [Drawing.Drawing2D.Matrix]::new()
        try {
            $texto = [string]$angulo + [char]0x00B0
            $letras.AddString($texto, $fonte, [int][Drawing.FontStyle]::Bold,
                [single]($base.Width * 0.222), [Drawing.PointF]::Empty, [Drawing.StringFormat]::GenericTypographic)
            $limites = $letras.GetBounds()
            $posicao.Translate([single]($base.Width * 0.11 - $limites.Left), [single]($base.Height * 0.095 - $limites.Top))
            $letras.Transform($posicao)
            $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $g.DrawPath($contorno, $letras)
            $g.FillPath($tinta, $letras)
            $png.Save((Join-Path $originais "girar-$angulo.png"), [Drawing.Imaging.ImageFormat]::Png)
            Salvar-Miniatura $texto $angulo
        } finally {
            $posicao.Dispose()
            $letras.Dispose()
            $g.Dispose()
            $png.Dispose()
        }
    }
} finally {
    $contorno.Dispose()
    $tinta.Dispose()
    $fonte.Dispose()
    $base.Dispose()
}
