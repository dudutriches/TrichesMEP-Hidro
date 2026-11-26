# Exporta os estudos de composição em XAML. Na árvore do plugin, os PNGs finais são artes independentes.
param([string]$PastaIcones = '', [int]$Tamanho = 1024)
$ErrorActionPreference = 'Stop'
$repositorio = Split-Path $PSScriptRoot -Parent
$iconesPlugin = Join-Path $repositorio 'src\TrichesMEP.Hidro\Icons'
if (-not $PastaIcones) { $PastaIcones = $iconesPlugin }
$pastaSaida = Join-Path $PastaIcones 'originais'
if ((Resolve-Path -LiteralPath $PastaIcones).Path -eq (Resolve-Path -LiteralPath $iconesPlugin).Path) {
    $pastaSaida = Join-Path $repositorio 'artifacts\icones-mep-xaml'
    [void][IO.Directory]::CreateDirectory($pastaSaida)
}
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
    $saida = Join-Path $pastaSaida ($desenho.BaseName + '.png')
    $arquivo = [IO.File]::Create($saida)
    try { $codificador.Save($arquivo) } finally { $arquivo.Dispose() }
    Write-Host "desenhado: $($desenho.BaseName)"
}
