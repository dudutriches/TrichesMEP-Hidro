#Requires -Version 5.1

[CmdletBinding()]
param(
    [switch]$SemRevit,
    [ValidateNotNullOrEmpty()][string]$DotNet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$powershell = Join-Path $env:windir 'System32\WindowsPowerShell\v1.0\powershell.exe'
$opcoesPowerShell = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File')

# Resolve um caminho do SDK relativo a pasta de quem chamou o script.
if (Test-Path -LiteralPath $DotNet -PathType Leaf) {
    $DotNet = (Resolve-Path -LiteralPath $DotNet).ProviderPath
}

$projeto = 'TrichesMEP.Hidro.sln'
$escopo = 'da solucao'
if ($SemRevit) {
    $projeto = 'tests/TrichesMEP.Hidro.Core.Tests/TrichesMEP.Hidro.Core.Tests.csproj'
    $escopo = 'do Core'
}

$etapas = @(
    @{ Nome = "Compilacao $escopo"; Comando = $DotNet
       Argumentos = @('build', $projeto, '-c', 'Release') }
    @{ Nome = "Testes $escopo"; Comando = $DotNet
       Argumentos = @('test', $projeto, '-c', 'Release', '--no-build') }
    @{ Nome = 'Compilacao das redes de regressao'; Comando = $powershell
       Argumentos = $opcoesPowerShell + @('tests/regressao/compilar.ps1',
           '-Core', 'src/TrichesMEP.Hidro.Core/bin/Release/net48/TrichesMEP.Hidro.Core.dll',
           '-Saida', '.local/verificacao/regressao') }
    @{ Nome = 'Tipos dos Estudos Preliminares'; Comando = 'npx.cmd'
       Argumentos = @('--yes', '--package=typescript@5.9.3', 'tsc', '-p', 'tsconfig.json') }
    @{ Nome = 'Testes da interface'; Comando = 'node.exe'
       Argumentos = @('--test', 'tests/ui/*.test.mjs') }
    @{ Nome = 'Checagem dos scripts PowerShell'; Comando = $powershell
       Argumentos = $opcoesPowerShell + 'tests/ferramentas/scripts.tests.ps1' }
    @{ Nome = 'Teste de instalacao'; Comando = $powershell
       Argumentos = $opcoesPowerShell + 'tests/ferramentas/instalar.tests.ps1' }
    @{ Nome = 'Teste de empacotamento'; Comando = $powershell
       Argumentos = $opcoesPowerShell + 'tests/ferramentas/empacotar.tests.ps1' }
    @{ Nome = 'Protecao dos arquivos do ensaio de inspecao'; Comando = $powershell
       Argumentos = $opcoesPowerShell + 'tests/ferramentas/inspecao-runner.tests.ps1' }
)

foreach ($etapa in $etapas) {
    $etapa.Estado = 'NAO EXECUTADA'
}

$codigo = 0
Push-Location -LiteralPath $raiz
try {
    foreach ($etapa in $etapas) {
        Write-Host "`n=== $($etapa.Nome) ==="
        try {
            $argumentos = $etapa.Argumentos
            & $etapa.Comando @argumentos
            if ($LASTEXITCODE -ne 0) {
                throw "Codigo de saida $LASTEXITCODE."
            }
            $etapa.Estado = 'APROVADA'
        }
        catch {
            $etapa.Estado = 'REPROVADA'
            Write-Host "Falha em $($etapa.Nome): $($_.Exception.Message)"
            $codigo = 1
            break
        }
    }
}
finally {
    Pop-Location
    Write-Host "`nResumo da verificacao"
    foreach ($etapa in $etapas) {
        Write-Host ("{0,-13} {1}" -f $etapa.Estado, $etapa.Nome)
    }
}
exit $codigo
