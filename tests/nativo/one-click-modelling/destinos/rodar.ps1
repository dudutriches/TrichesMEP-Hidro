param(
    [Parameter(Mandatory)][string]$PastaBuild,
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$PastaQa,
    [Parameter(Mandatory)][string]$Configuracao,
    [Parameter(Mandatory)][string]$Evidencia,
    [string]$PastaRevit=(Join-Path $env:ProgramFiles 'Autodesk/Revit 2023'),
    [string]$Fonte=(Join-Path $PSScriptRoot 'TaskCommand.cs')
)
$ErrorActionPreference='Stop'
$cfg=Get-Content -LiteralPath $Configuracao -Raw -Encoding UTF8 | ConvertFrom-Json
if (!$cfg.documento -or !$cfg.documento.Contains('QA') -or $cfg.aparelhos.Count -lt 2 -or !$cfg.destinos.Count) {
    throw 'Informe o título do modelo de QA, os IDs dos aparelhos e os pares [elemento, boca] dos destinos.'
}
$token=[guid]::NewGuid().ToString('N')
$dir=New-Item -ItemType Directory -Path (Join-Path $PastaQa "destinos-$token")
$fw=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$refs=@((Join-Path $PastaRevit 'RevitAPI.dll'),(Join-Path $PastaRevit 'RevitAPIUI.dll'),'System.Web.Extensions.dll')
$manifesto=foreach($nome in 'TrichesMEP.Hidro.Core.dll','TrichesMEP.Hidro.dll') {
    $dll=Copy-Item -LiteralPath (Join-Path $PastaBuild $nome) -Destination $dir -PassThru
    $refs+=$dll.FullName
    $nome+'|'+[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll.FullName)).ManifestModule.ModuleVersionId
}
[IO.File]::WriteAllLines((Join-Path $dir 'binarios.txt'),[string[]]$manifesto)
Copy-Item -LiteralPath $Configuracao -Destination (Join-Path $dir 'config.json')
$sonda=Join-Path $dir "QaDestinos_$token.dll"
$refArgs=$refs | ForEach-Object {"/r:$_"}
& (Join-Path $fw 'csc.exe') /nologo /target:library /platform:x64 /codepage:65001 "/out:$sonda" @refArgs (Resolve-Path -LiteralPath $Fonte).Path
if ($LASTEXITCODE) {throw 'Falha na compilação do ensaio.'}
$resposta=@(& (Join-Path $Ponte 'send.ps1') -Dll $sonda -Root $dir.FullName -TimeoutSeconds 150)
$linha=$resposta | Where-Object {$_ -like 'result=*'} | Select-Object -Last 1
if ($resposta -notcontains 'status=complete' -or !$linha) {throw ($resposta -join [Environment]::NewLine)}
$json=$linha.Substring(7)
if ($json -eq 'agendado') {
    $arquivo=Join-Path $dir 'resultado.json'
    $limite=(Get-Date).AddMinutes(5)
    while (!(Test-Path -LiteralPath $arquivo) -and (Get-Date) -lt $limite) { Start-Sleep -Milliseconds 200 }
    if (!(Test-Path -LiteralPath $arquivo)) { throw "O Revit não concluiu o ensaio assíncrono em $dir." }
    $json=Get-Content -LiteralPath $arquivo -Raw -Encoding utf8
}
$dados=$json | ConvertFrom-Json
$json | Set-Content -LiteralPath $Evidencia -Encoding utf8
if ($dados.erro) { throw $dados.erro }
if (!$dados.restaurado) {throw 'O Revit não confirmou a restauração do modelo.'}
