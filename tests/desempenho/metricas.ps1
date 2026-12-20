function Get-ResumoRoteamento($Caso, [int]$Repeticoes) {
    [double[]]$tempos = @($Caso.amostras)
    if ($tempos.Count -ne $Repeticoes -or $Caso.alternativas -lt 1 -or $Caso.trechos -lt 1) {
        throw 'Medicao incompleta ou sem rotas.'
    }
    foreach ($ms in $tempos) {
        if ($ms -le 0 -or [double]::IsNaN($ms) -or [double]::IsInfinity($ms)) {
            throw 'Amostra de tempo invalida.'
        }
    }
    [Array]::Sort($tempos)
    $meio = [int][Math]::Floor($Repeticoes / 2)
    $mediana = $tempos[$meio]
    if ($Repeticoes % 2 -eq 0) { $mediana = ($tempos[$meio - 1] + $mediana) / 2 }
    $posto95 = [int][Math]::Ceiling(0.95 * $Repeticoes)
    [pscustomobject]@{
        medianaMs = [decimal]$mediana
        p95Ms = [decimal]$tempos[$posto95 - 1]
        alternativas = [int]$Caso.alternativas
        trechos = [int]$Caso.trechos
    }
}

function Compare-TempoRoteamento([decimal]$Anterior, [decimal]$Atual, [decimal]$LimitePercentual, [decimal]$MargemMs) {
    $aumento = $Atual - $Anterior
    [pscustomobject]@{
        diferencaMs = [Math]::Round($aumento, 5)
        variacaoPercentual = [Math]::Round(100 * $aumento / $Anterior, 2)
        regressao = $aumento -gt $MargemMs -and $aumento -gt ($Anterior * $LimitePercentual / 100)
    }
}
