param(
    [Parameter(Mandatory)][string]$Documento,
    [Parameter(Mandatory)][string]$PastaBuild,
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$PastaQa,
    [Parameter(Mandatory)][string]$Evidencia,
    [string]$PastaRevit=(Join-Path $env:ProgramFiles 'Autodesk/Revit 2023')
)
$ErrorActionPreference = 'Stop'
$token = [guid]::NewGuid().ToString('N')
$execucao = (New-Item -ItemType Directory -Force (Join-Path $PastaQa "vigas-$token")).FullName
$bibliotecas = @((Join-Path $PastaRevit 'RevitAPI.dll'), (Join-Path $PastaRevit 'RevitAPIUI.dll'), 'System.Web.Extensions.dll')
$manifesto = foreach ($nome in 'TrichesMEP.Hidro.Core.dll','TrichesMEP.Hidro.dll') {
    $dll = Copy-Item -LiteralPath (Join-Path $PastaBuild $nome) -Destination $execucao -PassThru
    $mvid = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll.FullName)).ManifestModule.ModuleVersionId
    "$nome|$mvid"
}
[IO.File]::WriteAllLines((Join-Path $execucao 'binarios.txt'), [string[]]$manifesto)
[IO.File]::WriteAllText((Join-Path $execucao 'documento.txt'), $Documento)
$sonda = Join-Path $execucao "QaVigas_$token.dll"
$referencias = $bibliotecas | ForEach-Object { "/r:$_" }
$csc = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $csc /nologo /target:library /platform:x64 /codepage:65001 "/out:$sonda" @referencias (Join-Path $PSScriptRoot 'TaskCommand.cs')
if ($LASTEXITCODE) { throw 'Falha na compilação do ensaio de vigas.' }
$resposta = @(& (Join-Path $Ponte 'send.ps1') -Dll $sonda -Root $execucao -TimeoutSeconds 150)
$linha = $resposta | Where-Object { $_ -like 'result=*' } | Select-Object -Last 1
if ($resposta -notcontains 'status=complete' -or !$linha) { throw ($resposta -join [Environment]::NewLine) }
$dados = $linha.Substring(7) | ConvertFrom-Json
$dados | Add-Member -NotePropertyName sha256 -NotePropertyValue @{
    addin = (Get-FileHash (Join-Path $execucao 'TrichesMEP.Hidro.dll')).Hash
    core = (Get-FileHash (Join-Path $execucao 'TrichesMEP.Hidro.Core.dll')).Hash
}
$dados | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Evidencia -Encoding utf8
if (!$dados.passou -or !$dados.restaurado) { throw "Falha na regressão de vigas. Consulte $Evidencia." }
