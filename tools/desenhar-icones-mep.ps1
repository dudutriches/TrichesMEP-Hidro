# Renderiza cada desenho WPF de Icons\originais\mep\*.xaml em Icons\originais\<nome>.png
# (1024 px, fundo transparente). Depois rode tools\preparar-icones.ps1 para os tamanhos da faixa.
param([string]$PastaIcones = '', [int]$Tamanho = 1024)
$ErrorActionPreference = 'Stop'
if (-not $PastaIcones) { $PastaIcones = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\TrichesMEP.Hidro\Icons' }
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
# RenderTargetBitmap exige thread STA (padrao do powershell.exe 5.1).
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Rode no PowerShell em modo STA (powershell.exe -STA).' }
$desenhos = @(Get-ChildItem -LiteralPath (Join-Path $PastaIcones 'originais\mep') -Filter *.xaml)
if (-not $desenhos) { throw 'Nenhum desenho em originais\mep.' }
foreach ($desenho in $desenhos) {
    $leitor = [Xml.XmlReader]::Create($desenho.FullName)
    try { $raiz = [Windows.Markup.XamlReader]::Load($leitor) } finally { $leitor.Close() }
    $raiz.Width = $Tamanho; $raiz.Height = $Tamanho
    $raiz.Measure((New-Object Windows.Size($Tamanho, $Tamanho)))
    $raiz.Arrange((New-Object Windows.Rect(0, 0, $Tamanho, $Tamanho)))
    $raiz.UpdateLayout()
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap($Tamanho, $Tamanho, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32))
    $bitmap.Render($raiz)
    $codificador = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $codificador.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $saida = Join-Path $PastaIcones ("originais\" + $desenho.BaseName + '.png')
    $arquivo = [IO.File]::Create($saida)
    try { $codificador.Save($arquivo) } finally { $arquivo.Dispose() }
    Write-Host "desenhado: $($desenho.BaseName)"
}
