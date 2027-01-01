# Executa o verificador com evento, diff e respostas da API locais. Sem credenciais.
$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot '..\..\tools\conferir-referencias.ps1'
$evento = [IO.Path]::GetTempFileName()
$anterior = $env:GITHUB_EVENT_PATH
$env:GITHUB_EVENT_PATH = $evento
$sha = 'b' * 40
$base = 'a' * 40
$aceite = "/aprovar-referencias $sha"
$mudou = $false
$codigo = 0
function git {
    if ($args -notcontains '--no-renames' -or $args -notcontains $base) { throw 'Diff incorreto.' }
    $global:LASTEXITCODE = $codigo
    if ($mudou) { 'tests/arquitetura/limites.tsv' }
}
function Invoke-RestMethod {
    if (!$mudou) { throw 'Consultou a API sem mudanca.' }
    ,@(@{ user = @{ id = 99 }; body = $aceite })
    ,@(@{ id = 2; user = @{ id = 17 }; body = $mensagem })
}
function Exigir-Recusa([string]$motivo) {
    try { & $script } catch {
        if ($_.Exception.Message.Contains($motivo)) { return }
        throw
    }
    throw "Deveria recusar: $motivo"
}
try {
    @{ pull_request = @{ number = 12; head = @{ sha = $sha }; base = @{ sha = $base } }
       repository = @{ owner = @{ id = 17 } }
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $evento -Encoding UTF8
    & $script
    $codigo = 1
    Exigir-Recusa 'Falha ao comparar'
    $codigo = 0
    $mudou = $true
    foreach ($mensagem in @('', "/aprovar-referencias $base", "Citado: $aceite")) {
        Exigir-Recusa 'O proprietario'
    }
    $mensagem = $aceite
    & $script
    Write-Host 'OK - referencias sem mudanca, diff indisponivel, autor, commit e texto da aprovacao.'
}
finally {
    $env:GITHUB_EVENT_PATH = $anterior
    Remove-Item -LiteralPath $evento
}
