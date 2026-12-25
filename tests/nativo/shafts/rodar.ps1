# Sonda do Analisar Shafts. -SomenteCompilar nao usa a Ponte. Cada envio com -Ponte precisa de autorizacao.
[CmdletBinding(DefaultParameterSetName = 'Executar')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Executar')][string]$Ponte,
    # O Ctrl+Z leva dois envios: o Revit so desfaz depois que a sonda termina.
    [Parameter(ParameterSetName = 'Executar')][ValidateSet('casos', 'ctrl-z', 'conferir-ctrl-z')][string]$Fase = 'casos',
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
$familias = (New-Item -ItemType Directory -Path $execucao -Name 'familias').FullName
$sonda = Join-Path $execucao "$nome.dll"
$arquivoDaFase = Join-Path $execucao 'fase.txt'
$arquivoDaPasta = Join-Path $execucao 'pasta.txt'
[IO.File]::Copy($dll, $sonda)
[IO.File]::WriteAllText($arquivoDaFase, $Fase.ToLowerInvariant())
# Onde a sonda grava o que nao e apagado: o IFC, o que o Revit cria ao lado dele e o projeto com trabalho compartilhado.
[IO.File]::WriteAllText($arquivoDaPasta, $local)
# Sem a .rfa no build, a propria sonda diz o que ficou sem teste.
$familiasDoBuild = Join-Path $PastaBuild 'familias'
if (Test-Path -LiteralPath $familiasDoBuild) {
    Get-ChildItem -LiteralPath $familiasDoBuild -File -Filter '*.rfa' | Copy-Item -Destination $familias
}

$pedido = @{ Dll = $sonda; Root = $execucao; TimeoutSeconds = 900; AsJson = $true }
# As duas fases do Ctrl+Z usam o projeto ativo: sem -ExpectedDocument, send.ps1 fixa o documento do momento.
if ($Fase -eq 'casos') { $pedido.ExpectedDocument = 'none' }
$texto = & $enviar @pedido
$arquivo = Join-Path $local 'recibo.json'
$texto | Set-Content -LiteralPath $arquivo -Encoding UTF8
Write-Host "Recibo da Ponte: $arquivo"
$recibo = $texto | ConvertFrom-Json
if ($recibo.status -cne 'complete') { throw "Ponte: $($recibo.status) $($recibo.id) $($recibo.exception)" }
$resultado = $recibo.result | ConvertFrom-Json
if ($recibo.dll -ne $sonda -or $recibo.root -ne $execucao -or $resultado.sonda -cne $nome -or $resultado.fase -ne $Fase -or
    $resultado.aprovado -isnot [bool] -or !$resultado.mvid -or !$resultado.mvidCore) {
    throw 'Recibo incompleto ou divergente da sonda executada.'
}

# A Ponte pode terminar depois do prazo. So o recibo confirmado, aprovado ou nao, libera o que esta rodada criou.
try {
    foreach ($pasta in $execucao, $familias) {
        if ((Get-Item -LiteralPath $pasta -Force).Attributes -band $reparse) { throw 'A pasta da rodada virou um link.' }
    }
    if ((Get-FileHash -LiteralPath $sonda).Hash -cne (Get-FileHash -LiteralPath $dll).Hash) { throw 'A copia da sonda mudou.' }
    [IO.File]::Delete($sonda)
    [IO.File]::Delete($arquivoDaFase)
    [IO.File]::Delete($arquivoDaPasta)
    [IO.Directory]::GetFiles($execucao, 'vinculo-*.rvt') | ForEach-Object { [IO.File]::Delete($_) }
    [IO.Directory]::GetFiles($familias, '*.rfa') | ForEach-Object { [IO.File]::Delete($_) }
    foreach ($pasta in $familias, $execucao) {
        if (![IO.Directory]::GetFileSystemEntries($pasta).Length) { [IO.Directory]::Delete($pasta, $false) }
    }
} catch {
    Write-Warning "Limpeza interrompida em $execucao. $($_.Exception.Message)"
}
$recibo.result
$resultado.naoTestados | ForEach-Object { Write-Warning "Nao testado: $_" }
if (!$resultado.aprovado) { throw "A sonda nao foi aprovada. $($resultado.falhas -join ' ')" }
if ($Fase -eq 'ctrl-z') { Write-Host 'Falta conferir: com o mesmo projeto na frente, envie com -Fase conferir-ctrl-z.' }
