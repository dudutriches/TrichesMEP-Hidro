param(
    [Parameter(Mandatory)][string]$PastaBuild,
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$PastaQa,
    [Parameter(Mandatory)][string]$Configuracao,
    [Parameter(Mandatory)][string]$Evidencia,
    [string]$PastaRevit=(Join-Path $env:ProgramFiles 'Autodesk/Revit 2023'),
    [string]$Fonte=(Join-Path $PSScriptRoot 'TaskCommand.cs'),
    [switch]$CompararExecutivo,
    [int]$TimeoutSeconds=150
)
$ErrorActionPreference='Stop'
$cfg=Get-Content -LiteralPath $Configuracao -Raw -Encoding UTF8 | ConvertFrom-Json
if ($CompararExecutivo) {
    if (!$cfg.modelo -or !(Test-Path -LiteralPath $cfg.modelo -PathType Leaf) -or !$cfg.casos.Count) {
        throw 'Informe uma cópia de QA em modelo e uma lista de casos executivos.'
    }
    foreach ($caso in $cfg.casos) {
        if (!$caso.chave -or $caso.caixa.Count -lt 2 -or $caso.bacia.Count -lt 2 -or !$caso.destino) {
            throw 'Cada caso deve conter chave, caixa, bacia e destino.'
        }
    }
    $Fonte=Join-Path $PSScriptRoot '../executivos/MontagemNoRevit.cs'
} elseif ((Resolve-Path -LiteralPath $Fonte).Path -eq (Join-Path (Resolve-Path (Join-Path $PSScriptRoot '../prumada')) 'DescargaDaBacia.cs')) {
    if (!$cfg.documento -or !$cfg.vista -or !$cfg.descarga -or !$cfg.bacia -or !$cfg.caixa -or !$cfg.lavatorio -or !$cfg.alimentacao -or $null -eq $cfg.bocaCaixa) {
        throw 'Informe documento, vista, descarga, bacia, caixa, lavatorio, alimentacao e bocaCaixa.'
    }
} elseif (!$cfg.documento -or !$cfg.documento.Contains('QA') -or $cfg.aparelhos.Count -lt 2 -or !$cfg.destinos.Count) {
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
$enviar=Join-Path $Ponte 'send.ps1'
$resposta=@(& $enviar -Dll $sonda -Root $dir.FullName -TimeoutSeconds $TimeoutSeconds)
if (($resposta -join ' ') -match 'estado.json ausente.*retirado da fila.*estado=(pronta|executando)') {
    # A Ponte confirmou que retirou o pedido enquanto o arquivo de estado estava sendo regravado.
    $resposta=@(& $enviar -Dll $sonda -Root $dir.FullName -TimeoutSeconds $TimeoutSeconds)
}
if (($resposta -join ' ') -match 'pedido ([a-f0-9]{32}) já em execução') {
    $pedido=$Matches[1]
    $recibo=Join-Path $Ponte "resultados/$pedido.json"
    $limite=[DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while (!(Test-Path -LiteralPath $recibo) -and [DateTime]::UtcNow -lt $limite) {Start-Sleep -Milliseconds 500}
    if (Test-Path -LiteralPath $recibo) {
        $final=Get-Content -LiteralPath $recibo -Raw -Encoding utf8 | ConvertFrom-Json
        if ($final.id -ne $pedido -or $final.root -ne $dir.FullName) {throw 'Recibo divergente do ensaio enviado.'}
        $resposta=@("status=$($final.status)"; "result=$($final.result)"; "exception=$($final.exception)")
    }
}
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
