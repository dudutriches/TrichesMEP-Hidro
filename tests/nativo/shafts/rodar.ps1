# Sonda do Analisar Shafts. -SomenteCompilar nao usa a Ponte. Cada envio com -Ponte precisa de autorizacao.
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
$nome = "HidroShafts_$id"
$local = (New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot "..\..\..\.local\ensaios-revit\shafts\$id")).FullName
$dll = Join-Path $local "$nome.dll"
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fontes = @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs' | ForEach-Object { $_.FullName })
& $csc /nologo /target:library /platform:x64 /warnaserror+ /codepage:65001 "/out:$dll" `
    "/r:$PastaRevit\RevitAPI.dll" "/r:$PastaRevit\RevitAPIUI.dll" /r:System.Web.Extensions.dll "/r:$core" `
    "/resource:$hidro,Hidro.dll" "/resource:$core,Core.dll" $fontes
if ($LASTEXITCODE) { throw 'A compilacao da sonda falhou.' }
if ($SomenteCompilar) { return $dll }

$base = Get-Item -LiteralPath $Ponte -Force
$reparse = [IO.FileAttributes]::ReparsePoint
if ($base.Attributes -band $reparse) { throw 'A pasta da Ponte nao pode ser um link.' }
$enviar = (Get-Item -LiteralPath (Join-Path $base.FullName 'send.ps1')).FullName
$execucao = (New-Item -ItemType Directory -Path $base.FullName -Name "hidro-shafts-$id").FullName
$sonda = Join-Path $execucao "$nome.dll"
[IO.File]::Copy($dll, $sonda)

$texto = & $enviar -Dll $sonda -Root $execucao -ExpectedDocument none -TimeoutSeconds 900 -AsJson
$arquivo = Join-Path $local 'recibo.json'
$texto | Set-Content -LiteralPath $arquivo -Encoding UTF8
Write-Host "Recibo da Ponte: $arquivo"
$recibo = $texto | ConvertFrom-Json
if ($recibo.status -cne 'complete') { throw "Ponte: $($recibo.status) $($recibo.id) $($recibo.exception)" }
$resultado = $recibo.result | ConvertFrom-Json
if ($recibo.dll -ne $sonda -or $recibo.root -ne $execucao -or $resultado.sonda -cne $nome -or
    $resultado.aprovado -isnot [bool] -or !$resultado.mvid -or !$resultado.mvidCore) {
    throw 'Recibo incompleto ou divergente da sonda executada.'
}

# A Ponte pode terminar depois do prazo. So o recibo confirmado, aprovado ou nao, libera o que esta rodada criou.
try {
    if ((Get-Item -LiteralPath $execucao -Force).Attributes -band $reparse) { throw 'A pasta da rodada virou um link.' }
    if ((Get-FileHash -LiteralPath $sonda).Hash -cne (Get-FileHash -LiteralPath $dll).Hash) { throw 'A copia da sonda mudou.' }
    [IO.File]::Delete($sonda)
    [IO.Directory]::GetFiles($execucao, 'vinculo-*.rvt') | ForEach-Object { [IO.File]::Delete($_) }
    if (![IO.Directory]::GetFileSystemEntries($execucao).Length) { [IO.Directory]::Delete($execucao, $false) }
} catch {
    Write-Warning "Limpeza interrompida em $execucao. $($_.Exception.Message)"
}
$recibo.result
$resultado.naoTestados | ForEach-Object { Write-Warning "Nao testado: $_" }
if (!$resultado.aprovado) { throw "A sonda nao foi aprovada. $($resultado.falhas -join ' ')" }
