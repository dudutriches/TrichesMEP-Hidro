# Compila as cinco redes de regressao sem Revit contra uma DLL do Core, com o csc do .NET Framework (C# 5).
# O regressao.ps1 chama este script para cada lado. No CI ele roda sozinho: um renome ou uma assinatura nova no
# Core que quebre uma rede reprova a verificacao.
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tests\regressao\compilar.ps1 -Core <dll> -Saida <pasta>
# Devolve o nome e o sha256 de cada fonte compilada (o do blob do git, com quebra LF).
param(
    [Parameter(Mandatory = $true)][string]$Core,
    [Parameter(Mandatory = $true)][string]$Saida
)
$ErrorActionPreference = 'Stop'
$origem = (Get-Item -LiteralPath $Core).FullName
$pasta = (New-Item -ItemType Directory -Force -Path $Saida).FullName
$dll = Join-Path $pasta 'TrichesMEP.Hidro.Core.dll'
if ($origem -ne $dll) { Copy-Item -LiteralPath $origem -Destination $dll -Force }
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
# O CompararBanheiros fica em tests/nativo/one-click-modelling/executivos, com o comparar.ps1 do ensaio executivo.
$fontes = @('Ensaio.cs', 'ConferirTomadasExecutivas.cs', 'Comparar.cs', 'Causa.cs',
    '..\nativo\one-click-modelling\executivos\CompararBanheiros.cs') |
    ForEach-Object { (Get-Item -LiteralPath (Join-Path $PSScriptRoot $_)).FullName }
$latin1 = [Text.Encoding]::GetEncoding(28591)
$sha256 = [Security.Cryptography.SHA256]::Create()
foreach ($fonte in $fontes) {
    $nome = [IO.Path]::GetFileNameWithoutExtension($fonte)
    $exe = Join-Path $pasta "$nome.exe"
    & $csc /nologo /codepage:65001 /langversion:5 "/r:$dll" /r:System.Web.Extensions.dll "/out:$exe" $fonte | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar $nome.cs contra $origem." }
    # O sha256 e o do texto com quebra LF, como o git guarda: o checkout com autocrlf nao muda o recibo.
    $lf = $latin1.GetBytes($latin1.GetString([IO.File]::ReadAllBytes($fonte)).Replace("`r`n", "`n"))
    [pscustomobject]@{ fonte = "$nome.cs"; sha256 = ([BitConverter]::ToString($sha256.ComputeHash($lf)) -replace '-', '') }
}
