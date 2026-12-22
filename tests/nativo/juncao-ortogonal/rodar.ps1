param(
    [Parameter(Mandatory)][string]$ModeloBase,
    [Parameter(Mandatory)][string]$PastaQa,
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$PastaBuild,
    [Parameter(Mandatory)][string]$Evidencia,
    [Parameter(Mandatory)][int]$TuboReferencia,
    [double]$AlturaEncaixeElevadoMm = 168.539,
    [double]$FimColetorCurtoMm = -30,
    [double]$FimColetorCompridoMm = -10,
    [string]$PastaRevit = (Join-Path $env:ProgramFiles 'Autodesk/Revit 2023')
)
# O tubo de referência fornece sistema, tipo e nível. As cenas são novas, DN 100.
# Os três valores geométricos padrão reproduzem as medidas do catálogo de QA.
# Ajuste-os para outro catálogo, mantendo no coletor curto espaço apenas para o modo elevado.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../ExecutarSondaEmCopia.ps1')
$destino = Preparar-EvidenciaDaSonda $Evidencia $ModeloBase {
    param($r)
    $r.mvidCore -and $r.copiaRestaurada -is [bool] -and $r.casos -is [array]
}
$id = [Guid]::NewGuid().ToString('N')
$pasta = (New-Item -ItemType Directory -Path (Join-Path $PastaQa "juncao-ortogonal-$id")).FullName
$sonda = Join-Path $pasta "Topologia_$id.dll"
$csc = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $csc /nologo /target:library /platform:x64 /codepage:65001 "/out:$sonda" "/r:$PastaRevit/RevitAPI.dll" "/r:$PastaRevit/RevitAPIUI.dll" /r:System.Web.Extensions.dll (Join-Path $PSScriptRoot 'Sonda.cs')
if ($LASTEXITCODE) { throw 'Falha compilando a sonda de topologia.' }
foreach ($nome in 'TrichesMEP.Hidro.Core.dll','TrichesMEP.Hidro.dll') {
    Copy-Item -LiteralPath (Join-Path $PastaBuild $nome) -Destination $pasta
}
@{
    TuboReferencia = $TuboReferencia
    AlturaElevadaMm = $AlturaEncaixeElevadoMm
    FimCurtoMm = $FimColetorCurtoMm
    FimCompridoMm = $FimColetorCompridoMm
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $pasta 'config.json') -Encoding utf8
$copia = Join-Path $pasta 'Topologia-QA.rvt'
$recibo = Executar-SondaEmCopia -ModeloBase $ModeloBase -Copia $copia -Ponte $Ponte -Sonda $sonda -Destino $destino
$recibo.casos | Select-Object nome, aprovado, ofertaMm, subidaTopoMm, redeQueFicou, erro
if (!$recibo.aprovado) { throw "Ensaio de topologia reprovado. Consulte $($destino.Caminho)." }
