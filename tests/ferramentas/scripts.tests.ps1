# Confere os scripts PowerShell sem executa-los: todos os .ps1 de tools\ e tests\ precisam ser lidos sem erro pelo
# parser do Windows PowerShell 5.1; os de distribuicao precisam ser ASCII (o 5.1 le .ps1 sem BOM como ANSI, e um
# acento mudaria mensagens e expressoes); empacotar.ps1 e instalar.ps1 precisam aceitar as mesmas extensoes.
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tests\ferramentas\scripts.tests.ps1
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$falhas = New-Object System.Collections.Generic.List[string]
$total = 0

$scripts = @(foreach ($pasta in 'tools', 'tests') {
    Get-ChildItem -LiteralPath (Join-Path $repo $pasta) -Recurse -File -Filter '*.ps1' |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }
})
foreach ($script in $scripts) {
    $total++
    $erros = $null
    [void][Management.Automation.Language.Parser]::ParseFile($script.FullName, [ref]$null, [ref]$erros)
    foreach ($erro in @($erros)) { $falhas.Add("$($script.FullName):$($erro.Extent.StartLineNumber): $($erro.Message)") }
}

$distribuicao = @(Get-Item -LiteralPath (Join-Path $repo 'tools\empacotar.ps1'), (Join-Path $repo 'tools\instalar.ps1'), (Join-Path $repo 'tools\verificar.ps1')) +
    @(Get-ChildItem -LiteralPath (Join-Path $repo 'tools\installer'), (Join-Path $repo 'tests\api-publica'), (Join-Path $repo 'tests\desempenho'), (Join-Path $repo 'tests\ferramentas'), (Join-Path $repo 'tests\nativo\integracao'), (Join-Path $repo 'tests\regressao') -File -Filter '*.ps1')
foreach ($script in $distribuicao) {
    $total++
    $bytes = [IO.File]::ReadAllBytes($script.FullName)
    for ($i = 0; $i -lt $bytes.Length; $i++) {
        if ($bytes[$i] -gt 127) { $falhas.Add("$($script.FullName): byte nao ASCII na posicao $i"); break }
    }
}

$listas = foreach ($nome in 'empacotar.ps1', 'instalar.ps1') {
    $linha = @(Get-Content -LiteralPath (Join-Path $repo "tools\$nome") | Where-Object { $_ -match '^\$ExtensoesPermitidas = ' })
    if ($linha.Count -ne 1) { $falhas.Add("tools\${nome}: esperava uma linha `$ExtensoesPermitidas, achei $($linha.Count)") }
    $linha -join ''
}
$total++
if ($listas[0] -cne $listas[1]) { $falhas.Add('tools\empacotar.ps1 e tools\instalar.ps1 aceitam extensoes diferentes') }

foreach ($falha in $falhas) { Write-Host "FALHA $falha" }
Write-Host "$($scripts.Count) scripts lidos; $total verificacoes; $($falhas.Count) falhas."
if ($falhas.Count -gt 0) { exit 1 }
exit 0
