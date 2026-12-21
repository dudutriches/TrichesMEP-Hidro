param(
    [string]$Core = (Join-Path $PSScriptRoot '..\..\src\TrichesMEP.Hidro.Core\bin\Release\net48\TrichesMEP.Hidro.Core.dll'),
    [ValidateNotNullOrEmpty()][string]$Base,
    [string]$Saida = (Join-Path $PSScriptRoot '..\..\.local\desempenho\roteamento.json'),
    [ValidateRange(5, 1001)][int]$Repeticoes = 21,
    [ValidateRange(0, 1000000)][double]$LimitePercentual = 35,
    [ValidateRange(0, 1000000)][double]$MargemMs = 2,
    [switch]$Informativo
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'metricas.ps1')
$aquecimento = 4
$fonte = Join-Path $PSScriptRoot 'Roteamento.cs'
$csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin = Join-Path $PSScriptRoot '..\..\.local\desempenho-bin'

function Invoke-EnsaioRoteamento([string]$Origem, [string]$Lado) {
    $pasta = (New-Item -ItemType Directory -Path (Join-Path $bin $Lado) -Force).FullName
    $dll = Join-Path $pasta 'TrichesMEP.Hidro.Core.dll'
    $exe = Join-Path $pasta 'Roteamento.exe'
    Copy-Item -LiteralPath $Origem -Destination $dll -Force
    & $csc /nologo /codepage:65001 /langversion:5 /platform:x64 /optimize+ "/r:$dll" /r:System.Web.Extensions.dll "/out:$exe" $fonte | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar o ensaio ($Lado)." }

    $json = & $exe $Repeticoes $aquecimento
    if ($LASTEXITCODE -ne 0 -or -not $json) { throw "Falha ao medir o roteamento ($Lado)." }
    $dados = ConvertFrom-Json -InputObject $json
    [pscustomobject]@{
        sha256 = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
        livre = Get-ResumoRoteamento $dados.livre $Repeticoes
        coletor = Get-ResumoRoteamento $dados.coletor $Repeticoes
    }
}

$arquivo = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Saida)
if ([IO.Path]::GetExtension($arquivo) -ne '.json') { throw 'A saida deve ter extensao .json.' }
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($arquivo))
# Uma falha de compilacao ou execucao nao pode deixar um resultado antigo como se fosse desta rodada.
[IO.File]::WriteAllText($arquivo, '{"estado":"erro"}')
& (Join-Path $PSScriptRoot 'metricas.tests.ps1')
$resultado = [ordered]@{
    estado = 'medido'
    dataUtc = [DateTime]::UtcNow.ToString('o')
    aquecimento = $aquecimento
    repeticoes = $Repeticoes
    limitePercentual = $LimitePercentual
    margemMs = $MargemMs
    base = $null
    atual = $null
    comparacao = $null
}
if ($Base) {
    $hashBase = (Get-FileHash -LiteralPath $Base -Algorithm SHA256).Hash
    $hashCore = (Get-FileHash -LiteralPath $Core -Algorithm SHA256).Hash
    if ($hashBase -eq $hashCore) {
        $resultado.estado = 'identico'
        Write-Host 'Core identico a referencia. Somente o atual sera medido.'
    }
    else {
        $resultado.base = Invoke-EnsaioRoteamento $Base 'base'
        $resultado.comparacao = [ordered]@{}
        $resultado.estado = 'aprovado'
    }
}
$resultado.atual = Invoke-EnsaioRoteamento $Core 'atual'
foreach ($nome in 'livre', 'coletor') {
    $atual = $resultado.atual.$nome
    $linha = "$nome - mediana $($atual.medianaMs) ms, p95 $($atual.p95Ms) ms"
    if ($resultado.base) {
        $anterior = $resultado.base.$nome
        $delta = Compare-TempoRoteamento $anterior.medianaMs $atual.medianaMs $LimitePercentual $MargemMs
        $resultado.comparacao[$nome] = $delta
        $linha += " (base $($anterior.medianaMs) ms, variacao $($delta.variacaoPercentual)%)"
        if ($delta.regressao) {
            $linha += ' REGRESSAO'
            $resultado.estado = 'regressao'
        }
    }
    Write-Host $linha
}
[IO.File]::WriteAllText($arquivo, ($resultado | ConvertTo-Json -Depth 5))
if ($resultado.estado -eq 'regressao' -and -not $Informativo) { exit 1 }
exit 0
