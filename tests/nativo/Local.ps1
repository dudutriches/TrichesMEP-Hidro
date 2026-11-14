# Configuracao local do harness, fora do git. Uso nos outros scripts: . (Join-Path $PSScriptRoot 'Local.ps1')
# Define $Local (local.json), $Registros (recibos e logs) e $Execucao (pasta de onde a Ponte executa).
$ErrorActionPreference = 'Stop'
# O git escreve o caminho em UTF-8; lido na pagina OEM do console, um acento no caminho viria trocado.
$codificacao = [Console]::OutputEncoding
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8; $comum = (& git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir) }
finally { [Console]::OutputEncoding = $codificacao }
if ($LASTEXITCODE -ne 0 -or -not $comum) { throw 'tests\nativo precisa estar dentro do repositorio git.' }
# .local fica no clone principal, tambem quando o script roda de um worktree.
$LocalDir = Join-Path (Split-Path ($comum -replace '/', '\')) '.local\ensaios-revit'
$arquivoLocal = Join-Path $LocalDir 'local.json'
if (-not (Test-Path -LiteralPath $arquivoLocal)) { throw "Falta $arquivoLocal. Copie tests\nativo\local.exemplo.json para la e ajuste." }
$Local = Get-Content -LiteralPath $arquivoLocal -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($campo in 'ponte', 'execucao', 'vistaId', 'tuboDeReferencia') { if (-not $Local.$campo) { throw "local.json sem o campo $campo." } }
# Forma canonica (sem barra final, barras invertidas): e com ela que a DLL compara a pasta de onde a Ponte executa.
$Local.execucao = [IO.Path]::GetFullPath($Local.execucao).TrimEnd('\')
# Sem a barra, a raiz de uma unidade ('Q:') e relativa a unidade: a DLL montaria 'Q:robustez' e recusaria todo pedido.
if ($Local.execucao -match '^[a-z]:$') { throw "local.json: execucao nao pode ser a raiz de uma unidade ($($Local.execucao))." }
$Registros = Join-Path $LocalDir 'robustez'
$Execucao = Join-Path $Local.execucao 'robustez'

# PID do Revit que recebe a entrada real. Sem -Processo vale o unico Revit aberto; com mais de um, e preciso escolher.
function Resolve-Revit([int]$Processo) {
    if ($Processo) {
        if ((Get-Process -Id $Processo -ErrorAction Stop).ProcessName -ne 'Revit') { throw "O processo $Processo nao e o Revit." }
        return $Processo
    }
    $abertos = @(Get-Process -Name Revit -ErrorAction SilentlyContinue)
    if ($abertos.Count -ne 1) { throw "Informe -Processo: ha $($abertos.Count) processos do Revit abertos." }
    return $abertos[0].Id
}
