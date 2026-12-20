[CmdletBinding(DefaultParameterSetName = 'Executar')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Executar')][string]$Ponte,
    [Parameter(Mandatory, ParameterSetName = 'Compilar')][switch]$SomenteCompilar,
    [string]$PastaBuild,
    [string]$PastaRevit = (Join-Path $env:ProgramFiles 'Autodesk\Revit 2023')
)
$ErrorActionPreference = 'Stop'
if (!$PastaBuild) { $PastaBuild = Join-Path $PSScriptRoot '..\..\..\src\TrichesMEP.Hidro\bin\Release\net48' }
$hidro = (Get-Item -LiteralPath (Join-Path $PastaBuild 'TrichesMEP.Hidro.dll')).FullName
$core = (Get-Item -LiteralPath (Join-Path $PastaBuild 'TrichesMEP.Hidro.Core.dll')).FullName
$id = [Guid]::NewGuid().ToString('N')
$nome = "HidroIntegracao_$id"
$local = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot "..\..\..\.local\ensaios-revit\integracao\$id")).FullName
$dll = Join-Path $local "$nome.dll"
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:library /platform:x64 /warnaserror+ /codepage:65001 "/out:$dll" `
    "/r:$PastaRevit\RevitAPI.dll" "/r:$PastaRevit\RevitAPIUI.dll" /r:System.Web.Extensions.dll `
    "/resource:$hidro,Hidro.dll" "/resource:$core,Core.dll" (Join-Path $PSScriptRoot 'TaskCommand.cs')
if ($LASTEXITCODE) { throw 'A compilacao da sonda falhou.' }
if ($SomenteCompilar) { return $dll }

$enviar = (Get-Item -LiteralPath (Join-Path $Ponte 'send.ps1')).FullName
$execucao = (New-Item -ItemType Directory -Path (Join-Path $Ponte "hidro-$id")).FullName
$sonda = (Copy-Item -LiteralPath $dll -Destination $execucao -PassThru).FullName
$texto = & $enviar -Dll $sonda -Root $execucao -ExpectedDocument none -TimeoutSeconds 180 -AsJson
$arquivo = Join-Path $local 'recibo.json'
$texto | Set-Content -LiteralPath $arquivo -Encoding UTF8
Write-Host "Recibo da Ponte: $arquivo"
$recibo = $texto | ConvertFrom-Json
if ($recibo.status -ne 'complete') {
    throw "Ponte: $($recibo.status) $($recibo.id) $($recibo.exception)"
}
$resultado = $recibo.result | ConvertFrom-Json
if ($resultado.sonda -cne $nome -or $resultado.aprovado -isnot [bool] -or !$resultado.aprovado -or
    !$resultado.mvid -or !$resultado.mvidCore -or $resultado.casos.Count -ne 5) {
    throw 'Recibo incompleto ou divergente da sonda executada.'
}
$recibo.result
