param(
    [Parameter(Mandatory)][string]$Ponte,
    [Parameter(Mandatory)][string]$PastaLocal
)
$ErrorActionPreference = 'Stop'
$local = Get-Item -LiteralPath $PastaLocal
$id = $local.Name
if ($id -cnotmatch '\A[0-9a-f]{32}\z') { throw 'Identificador da sonda invalido.' }
$nome = "HidroIntegracao_$id"
$dll = Join-Path $local.FullName "$nome.dll"
$assinatura = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
$base = Get-Item -LiteralPath $Ponte -Force
$reparse = [IO.FileAttributes]::ReparsePoint
if ($base.Attributes -band $reparse) { throw 'A pasta da Ponte nao pode ser um link.' }
$enviar = (Get-Item -LiteralPath (Join-Path $base.FullName 'send.ps1')).FullName
$execucao = (New-Item -ItemType Directory -Path $base.FullName -Name "hidro-$id").FullName
$sonda = Join-Path $execucao "$nome.dll"
[IO.File]::Copy($dll, $sonda)

$texto = & $enviar -Dll $sonda -Root $execucao -ExpectedDocument none -TimeoutSeconds 180 -AsJson
$arquivo = Join-Path $local.FullName 'recibo.json'
$texto | Set-Content -LiteralPath $arquivo -Encoding UTF8
Write-Host "Recibo da Ponte: $arquivo"
$recibo = $texto | ConvertFrom-Json
if ($recibo.status -cne 'complete') {
    throw "Ponte: $($recibo.status) $($recibo.id) $($recibo.exception)"
}
$resultado = $recibo.result | ConvertFrom-Json
if ($recibo.dll -ne $sonda -or $recibo.root -ne $execucao -or $resultado.sonda -cne $nome -or
    $resultado.aprovado -isnot [bool] -or !$resultado.aprovado -or
    !$resultado.mvid -or !$resultado.mvidCore -or $resultado.casos.Count -ne 5) {
    throw 'Recibo incompleto ou divergente da sonda executada.'
}

# A Ponte pode terminar depois do prazo. So o recibo confirmado libera esta copia.
try {
    $pasta = Get-Item -LiteralPath $execucao -Force
    if ($pasta.Parent.FullName -ne $base.FullName -or $pasta.Name -cne "hidro-$id" -or
        ($pasta.Parent.Attributes -band $reparse) -or ($pasta.Attributes -band $reparse)) {
        throw 'A pasta de execucao mudou.'
    }
    $copia = Get-Item -LiteralPath $sonda -Force
    if ($copia.DirectoryName -ne $execucao -or $copia.Name -cne "$nome.dll" -or
        ($copia.Attributes -band $reparse) -or $copia.LinkType -or
        (Get-FileHash -LiteralPath $sonda -Algorithm SHA256).Hash -cne $assinatura) {
        throw 'A copia da sonda mudou.'
    }
    [IO.File]::Delete($sonda)
    if (![IO.Directory]::GetFileSystemEntries($execucao).Length) {
        [IO.Directory]::Delete($execucao, $false)
    }
} catch {
    Write-Warning "Limpeza interrompida em $execucao. $($_.Exception.Message)"
}
$recibo.result
