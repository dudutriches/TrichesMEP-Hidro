#Requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Comparar')]
param(
    [switch]$SemRevit,
    [string]$RevitDir = $env:RevitDir,
    [Parameter(ParameterSetName='Comparar')][ValidateNotNullOrEmpty()][string]$ContratosBase,
    [Parameter(ParameterSetName='Comparar')][ValidateNotNullOrEmpty()][string]$ApiCoreBase,
    [Parameter(ParameterSetName='Gerar')][ValidateNotNullOrEmpty()][string]$GerarEm
)

$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$projetos = @('TrichesMEP.Hidro.Core')
if ($SemRevit) {
    $RevitDir = $null
}
else {
    $projetos += 'TrichesMEP.Hidro.Loader', 'TrichesMEP.Hidro'
    if (!$RevitDir) { $RevitDir = 'C:\Program Files\Autodesk\Revit 2023' }
    $RevitDir = (Resolve-Path -LiteralPath $RevitDir).ProviderPath
}

if ($GerarEm) {
    # Exige uma pasta nova. Nunca sobrescreve os contratos versionados.
    $destino = (New-Item -ItemType Directory -Path $GerarEm).FullName
}
Add-Type -Path (Join-Path $PSScriptRoot 'ContratoPublico.cs')
$falhas = 0
if ($ContratosBase) {
    # Conferir os contratos dos tres projetos mesmo no CI sem as DLLs do Revit.
    $arquivos = @(Get-ChildItem -LiteralPath $ContratosBase -File -Filter '*.txt')
    if (!$arquivos.Count) { throw "Nenhum contrato encontrado em $ContratosBase." }
    foreach ($anterior in $arquivos) {
        $arquivo = Join-Path $PSScriptRoot "referencia\$($anterior.Name)"
        $linhas = [Collections.Generic.HashSet[string]]::new([IO.File]::ReadAllLines($arquivo), [StringComparer]::Ordinal)
        foreach ($linha in [IO.File]::ReadAllLines($anterior.FullName)) {
            if ($linhas.Contains($linha)) { continue }
            Write-Host "Removida da referencia $($anterior.Name) - $linha"
            $falhas++
        }
    }
}
foreach ($nome in $projetos) {
    $dll = Join-Path $raiz "src\$nome\bin\Release\net48\$nome.dll"
    if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Compile em Release antes de verificar $dll." }
    $atual = [ContratoPublico]::Ler($dll, $RevitDir)
    if ($atual.Count -le 1) { throw "Nenhum tipo publico encontrado em $dll." }

    if ($GerarEm) {
        $arquivo = Join-Path $destino "$nome.txt"
        [IO.File]::WriteAllText($arquivo, ($atual -join "`n") + "`n")
        Write-Host "Gerado $arquivo"
        continue
    }

    $arquivo = Join-Path $PSScriptRoot "referencia\$nome.txt"
    $referencia = [IO.File]::ReadAllLines($arquivo)
    if ($referencia.Count -le 1 -or $referencia -cnotcontains "assembly $nome") {
        throw "Referencia vazia ou de outro assembly em $arquivo."
    }
    # A base pode publicar membros que ainda nao entraram no contrato congelado.
    if ($ApiCoreBase -and $nome -ceq 'TrichesMEP.Hidro.Core') {
        $publicada = [IO.File]::ReadAllLines($ApiCoreBase)
        if ($publicada.Count -le 1 -or $publicada -cnotcontains "assembly $nome") { throw "API invalida em $ApiCoreBase." }
        $referencia = [Collections.Generic.HashSet[string]]::new($referencia, [StringComparer]::Ordinal)
        $referencia.UnionWith($publicada)
    }
    $novas = [Collections.Generic.HashSet[string]]::new($atual, [StringComparer]::Ordinal)
    $ausentes = @($referencia | Where-Object { !$novas.Contains($_) })
    $novas.ExceptWith($referencia)
    Write-Host "$nome - referencia = $($referencia.Count), ausentes = $($ausentes.Count), novas = $($novas.Count)"
    foreach ($linha in $ausentes) { Write-Host "- $linha" }
    foreach ($linha in $atual) { if ($novas.Contains($linha)) { Write-Host "+ $linha" } }
    $falhas += $ausentes.Count
}

if ($falhas) {
    Write-Host "Assinaturas publicas removidas ou alteradas = $falhas. Consulte tests/api-publica/README.md."
    exit 1
}
exit 0
