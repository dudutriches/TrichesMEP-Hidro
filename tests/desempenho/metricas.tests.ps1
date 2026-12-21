$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'metricas.ps1')

$caso = @{ amostras = 20..1; alternativas = 2; trechos = 22 }
$par = Get-ResumoRoteamento $caso 20
if ($par.medianaMs -ne 10.5 -or $par.p95Ms -ne 19) { throw 'Mediana par ou p95 incorreto.' }
$caso.amostras = @(999) + $caso.amostras
$impar = Get-ResumoRoteamento $caso 21
if ($impar.medianaMs -ne 11 -or $impar.p95Ms -ne 20) { throw 'Mediana impar ou p95 incorreto.' }

foreach ($invalido in @(
    @{ amostras = @(1); alternativas = 1; trechos = 12 },
    @{ amostras = @(1, 2); alternativas = 0; trechos = 0 },
    @{ amostras = @(1, 0); alternativas = 1; trechos = 12 },
    @{ amostras = @(1, [double]::NaN); alternativas = 1; trechos = 12 }
)) {
    $recusado = $false
    try { $null = Get-ResumoRoteamento $invalido 2 } catch { $recusado = $true }
    if (-not $recusado) { throw 'Medicao invalida aceita.' }
}

if ((Compare-TempoRoteamento 10 13.5 35 2).regressao) { throw 'Ignorou o limite percentual.' }
if ((Compare-TempoRoteamento 1 3 35 2).regressao) { throw 'Ignorou a margem absoluta.' }
if ((Compare-TempoRoteamento 10 6 35 2).regressao) { throw 'Melhoria marcada como regressao.' }
if (-not (Compare-TempoRoteamento 10 13.6 35 2).regressao) { throw 'Regressao nao detectada.' }
