param(
    [Parameter(Mandatory)][string]$PastaBuild,
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$PastaQa,
    [Parameter(Mandatory)][string]$ModeloBase,
    [Parameter(Mandatory)][string]$Fonte,
    [Parameter(Mandatory)][string]$Evidencia,
    [string]$PastaRevit=(Join-Path $env:ProgramFiles 'Autodesk/Revit 2023'),
    [int]$TimeoutSeconds=300
)
# Sonda do Conectar Prumada: copia o modelo base para uma pasta nova (a sonda abre só essa cópia e fecha sem salvar),
# grava os binários com o MVID, compila Sonda.cs e envia pela Ponte. O recibo vai para $Evidencia.
$ErrorActionPreference='Stop'
$token=[guid]::NewGuid().ToString('N')
$dir=New-Item -ItemType Directory -Path (Join-Path $PastaQa "conectar-prumada-$token")
$copia=Join-Path $dir 'Urbita-ConectarPrumada-QA.rvt'
Copy-Item -LiteralPath $ModeloBase -Destination $copia
[IO.File]::WriteAllText((Join-Path $dir 'config.json'), (@{modelo=$copia} | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
$fw=Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$refs=@((Join-Path $PastaRevit 'RevitAPI.dll'),(Join-Path $PastaRevit 'RevitAPIUI.dll'),'System.Web.Extensions.dll')
$manifesto=foreach($nome in 'TrichesMEP.Hidro.Core.dll','TrichesMEP.Hidro.dll') {
    $dll=Copy-Item -LiteralPath (Join-Path $PastaBuild $nome) -Destination $dir -PassThru
    $nome+'|'+[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll.FullName)).ManifestModule.ModuleVersionId
}
[IO.File]::WriteAllLines((Join-Path $dir 'binarios.txt'),[string[]]$manifesto)
$sonda=Join-Path $dir "QaConectarPrumada_$token.dll"
& (Join-Path $fw 'csc.exe') /nologo /target:library /platform:x64 /codepage:65001 "/out:$sonda" ($refs | ForEach-Object {"/r:$_"}) (Resolve-Path -LiteralPath $Fonte).Path
if ($LASTEXITCODE) {throw 'Falha na compilação da sonda.'}
$enviar=Join-Path $Ponte 'send.ps1'
$resposta=@(& $enviar -Dll $sonda -Root $dir.FullName -TimeoutSeconds $TimeoutSeconds)
if (($resposta -join ' ') -match 'pedido ([a-f0-9]{32}) já em execução') {
    $recibo=Join-Path $Ponte "resultados/$($Matches[1]).json"
    $limite=[DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while (!(Test-Path -LiteralPath $recibo) -and [DateTime]::UtcNow -lt $limite) {Start-Sleep -Milliseconds 500}
    if (Test-Path -LiteralPath $recibo) {
        $final=Get-Content -LiteralPath $recibo -Raw -Encoding utf8 | ConvertFrom-Json
        $resposta=@("status=$($final.status)"; "result=$($final.result)"; "exception=$($final.exception)")
    }
}
$linha=$resposta | Where-Object {$_ -like 'result=*'} | Select-Object -Last 1
if ($resposta -notcontains 'status=complete' -or !$linha) {throw ($resposta -join [Environment]::NewLine)}
$linha.Substring(7) | Set-Content -LiteralPath $Evidencia -Encoding utf8
"pasta=$dir"
