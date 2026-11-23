param(
    [Parameter(Mandatory)][string]$Core,
    [Parameter(Mandatory)][string]$Casos,
    [Parameter(Mandatory)][string]$Saida,
    [switch]$DestinoFixo
)
$ErrorActionPreference='Stop'
$origem=(Get-Item -LiteralPath $Core).FullName
$entrada=(Get-Item -LiteralPath $Casos).FullName
$dir=New-Item -ItemType Directory -Path (Join-Path $Saida ([guid]::NewGuid().ToString('N')))
$dll=Join-Path $dir.FullName 'TrichesMEP.Hidro.Core.dll'
Copy-Item -LiteralPath $origem -Destination $dll
$exe=Join-Path $dir.FullName 'CompararBanheiros.exe'
$csc=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$compilador=@('/nologo','/codepage:65001',"/r:$dll",'/r:System.Web.Extensions.dll',"/out:$exe")
if($DestinoFixo){$compilador+='/define:DESTINO_REAL'}
& $csc @compilador (Join-Path $PSScriptRoot 'CompararBanheiros.cs')
if($LASTEXITCODE){throw 'Falha de compilação do ensaio de percursos.'}
$modos=if($DestinoFixo){'livre','fixo'}else{'livre'}
foreach($modo in $modos){
    $arquivo=Join-Path $dir.FullName ($modo+'.jsonl')
    & $exe $entrada $modo | Set-Content -Encoding UTF8 -LiteralPath $arquivo
    if($LASTEXITCODE){throw "Falhou o ensaio de destino $modo."}
}
[pscustomobject]@{coreSha256=(Get-FileHash $dll).Hash; casosSha256=(Get-FileHash $entrada).Hash; resultados=$dir.FullName}
