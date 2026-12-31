#Requires -Version 5.1

[CmdletBinding()]
param(
    [switch]$SemRevit,
    [ValidateNotNullOrEmpty()][string]$CoreReferencia,
    [ValidateNotNullOrEmpty()][string]$ContratosBase,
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
$api = $opcoesPowerShell + 'tests/api-publica/verificar.ps1'
$desempenho = $opcoesPowerShell + 'tests/desempenho/medir.ps1'
if ($CoreReferencia) {
    $desempenho += @('-Base', (Resolve-Path -LiteralPath $CoreReferencia).ProviderPath)
}
if ($ContratosBase) {
    $api += @('-ContratosBase', (Resolve-Path -LiteralPath $ContratosBase).ProviderPath)
}
if ($SemRevit) {
    $projeto = 'tests/TrichesMEP.Hidro.Core.Tests/TrichesMEP.Hidro.Core.Tests.csproj'
    $escopo = 'do Core'
    $api += '-SemRevit'
}

$relatorios = '.local/verificacao/testes'

# Um teste sem os dados privados e pulado sem reprovar a etapa: o resumo precisa mostrar.
function TestesPulados([string]$pasta) {
    $arquivos = @(Get-ChildItem -LiteralPath $pasta -Filter '*.trx' -ErrorAction SilentlyContinue)
    if (!$arquivos) { throw "Sem relatorio dos testes em $pasta." }
    foreach ($arquivo in $arquivos) {
        $relatorio = New-Object Xml.XmlDocument
        $relatorio.Load($arquivo.FullName)
        $relatorio.SelectNodes("//*[local-name()='UnitTestResult' and @outcome='NotExecuted']") | ForEach-Object { $_.testName }
    }
}

$etapas = @(
    @{ Nome = 'Autoteste do verificador'; Comando = $powershell
       Argumentos = $opcoesPowerShell + 'tests/ferramentas/verificar.tests.ps1' }
    @{ Nome = 'Arquitetura e complexidade'; Comando = $DotNet
       Argumentos = @('run', '--project', 'tests/arquitetura', '-c', 'Release') }
    @{ Nome = "Compilacao $escopo"; Comando = $DotNet
       Argumentos = @('build', $projeto, '-c', 'Release') }
    @{ Nome = 'Autoteste do contrato de API'; Comando = $powershell
       Argumentos = $opcoesPowerShell + 'tests/api-publica/verificar.tests.ps1' }
    @{ Nome = "API publica $escopo"; Comando = $powershell
       Argumentos = $api }
    @{ Nome = 'Autoteste da comparacao de desempenho'; Comando = $powershell
       Argumentos = $opcoesPowerShell + 'tests/desempenho/medir.tests.ps1' }
    @{ Nome = 'Desempenho do roteamento'; Comando = $powershell
       Argumentos = $desempenho }
    @{ Nome = "Testes $escopo"; Comando = $DotNet; ContaPulados = $true
       Argumentos = @('test', $projeto, '-c', 'Release', '--no-build', '--logger', 'trx', '--results-directory', $relatorios) }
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
    @{ Nome = 'Protecao dos arquivos da sonda de integracao'; Comando = $powershell
       Argumentos = $opcoesPowerShell + 'tests/nativo/integracao/limpeza.tests.ps1' }
    @{ Nome = 'Especificacao da familia de shaft'; Comando = $powershell
       Argumentos = $opcoesPowerShell + 'familias/desenvolvimento/conferir-offline.ps1' }
)

if (!$SemRevit) {
    $soCompilar = @('-SomenteCompilar')
    if ($env:RevitDir) { $soCompilar += @('-PastaRevit', (Resolve-Path -LiteralPath $env:RevitDir).ProviderPath) }
    $etapas += @(
        @{ Nome = 'Compilacao da sonda de integracao'; Comando = $powershell
           Argumentos = $opcoesPowerShell + 'tests/nativo/integracao/testar.ps1' + $soCompilar }
        @{ Nome = 'Compilacao da sonda de shafts'; Comando = $powershell
           Argumentos = $opcoesPowerShell + 'tests/nativo/shafts/rodar.ps1' + $soCompilar }
        @{ Nome = 'Compilacao do construtor da familia de shaft'; Comando = $powershell
           Argumentos = $opcoesPowerShell + 'familias/desenvolvimento/rodar.ps1' + $soCompilar }
        # Por ultimo: compila o pacote de ensaio com outro numero de versao.
        @{ Nome = 'Instalador para Windows'; Comando = $powershell; PodePular = $true
           Argumentos = $opcoesPowerShell + @('tests/ferramentas/instalador.tests.ps1', '-DotNet', $DotNet) }
    )
}

foreach ($etapa in $etapas) {
    $etapa.Estado = 'NAO EXECUTADA'
}

$codigo = 0
Push-Location -LiteralPath $raiz
try {
    if (Test-Path -LiteralPath $relatorios) { Remove-Item -LiteralPath $relatorios -Recurse }
    foreach ($etapa in $etapas) {
        Write-Host "`n=== $($etapa.Nome) ==="
        try {
            $argumentos = $etapa.Argumentos
            & $etapa.Comando @argumentos
            if ($etapa.PodePular -and $LASTEXITCODE -eq 3) {
                $etapa.Estado = 'PULADA'
                continue
            }
            if ($LASTEXITCODE -ne 0) {
                throw "Codigo de saida $LASTEXITCODE."
            }
            if ($etapa.ContaPulados) {
                $etapa.Pulados = @(TestesPulados $relatorios)
                $etapa.Nome += " ($($etapa.Pulados.Count) pulados)"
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
        foreach ($teste in $etapa.Pulados) { Write-Host "              pulado: $teste" }
    }
}
exit $codigo
