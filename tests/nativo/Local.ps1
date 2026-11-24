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
# Modelos extras: copias QA de outros projetos, pedidas por "doc". O harness edita a copia: um caminho fora de execucao
# poderia ser um projeto do usuario. O nome qa2 ja e da segunda copia.
if ($Local.modelos) {
    foreach ($m in $Local.modelos.PSObject.Properties) {
        if ($m.Name -notmatch '^[a-z0-9-]+$' -or $m.Name -eq 'qa2') { throw "local.json: nome de modelo invalido ($($m.Name))." }
        $a = [string]$m.Value.arquivo
        if ($a -notmatch '\.rvt$' -or [IO.Path]::IsPathRooted($a) -or $a.Contains('"') -or ($a -split '[\\/]') -contains '..') {
            throw "local.json: arquivo do modelo $($m.Name) precisa ser um .rvt relativo a execucao, sem '..' ($a)." }
        foreach ($c in 'vistaId', 'tuboDeReferencia') { if ($null -eq $m.Value.$c -or [int]$m.Value.$c -lt 0) { throw "local.json: modelo $($m.Name) sem $c." } }
    }
}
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

# Fonte C# da classe Local para os harnesses da bancada. Pastas, arquivos e nomes de familias e parametros de terceiros
# saem de local.json (secao bancada), entram na DLL e ficam fora do repositorio.
function Get-FonteLocalBancada {
    $b = $Local.bancada
    if (-not $b) { throw 'local.json sem a secao bancada (veja local.exemplo.json).' }
    foreach ($campo in 'pasta', 'pastaUi') {
        if ([string]$b.$campo -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*\z') { throw "local.json: bancada.$campo precisa ser um nome de pasta simples." }
    }
    foreach ($campo in 'arquivo', 'arquivoUi') {
        if ([string]$b.$campo -notmatch '^[^\\/:*?"<>|]+\.rvt\z') { throw "local.json: bancada.$campo precisa ser um nome de arquivo .rvt, sem pasta." }
    }
    $linhas = @('internal static class Local', '{', ('    internal const string Execucao = @"' + ([string]$Local.execucao).Replace('"', '""') + '";'))
    foreach ($campo in 'pasta', 'arquivo', 'pastaUi', 'arquivoUi', 'fabricante', 'tipoDeTubo', 'familiaDoVaso', 'parametroGeometria3d') {
        if ([string]::IsNullOrWhiteSpace([string]$b.$campo)) { throw "local.json: bancada sem o campo $campo." }
        $linhas += '    internal const string Bancada' + $campo.Substring(0, 1).ToUpperInvariant() + $campo.Substring(1) +
            ' = @"' + ([string]$b.$campo).Replace('"', '""') + '";'
    }
    return ($linhas + '}') -join "`r`n"
}
