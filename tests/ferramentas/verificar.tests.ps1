# Confere a contagem de testes pulados do tools\verificar.ps1, sem executar as etapas dele.
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tests\ferramentas\verificar.tests.ps1
$ErrorActionPreference = 'Stop'
$verificador = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\tools\verificar.ps1')).ProviderPath
$arvore = [Management.Automation.Language.Parser]::ParseFile($verificador, [ref]$null, [ref]$null)
$funcao = $arvore.Find({ param($no) $no -is [Management.Automation.Language.FunctionDefinitionAst] -and $no.Name -ceq 'TestesPulados' }, $true)
if ($null -eq $funcao) { throw 'tools\verificar.ps1 nao conta os testes pulados.' }
. ([scriptblock]::Create($funcao.Extent.Text))

$pasta = Join-Path ([IO.Path]::GetTempPath()) ('trichesmep-hidro-verificar-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $pasta | Out-Null
try {
    $semRelatorio = $null
    try { TestesPulados $pasta } catch { $semRelatorio = $_.Exception.Message }
    if ($semRelatorio -notmatch 'Sem relatorio') { throw 'A falta do relatorio precisa reprovar a etapa.' }

    $trx = '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>{0}</Results></TestRun>'
    $um = '<UnitTestResult testName="Um" outcome="Passed" />'
    $dois = '<UnitTestResult testName="Dois" outcome="NotExecuted" />'
    [IO.File]::WriteAllText("$pasta\core.trx", ($trx -f ($um + $dois)))
    [IO.File]::WriteAllText("$pasta\loader.trx", ($trx -f $um))
    $pulados = @(TestesPulados $pasta)
    if ($pulados.Count -ne 1 -or $pulados[0] -cne 'Dois') { throw "Esperado o teste Dois. Vieram: $($pulados -join ', ')" }
}
finally { Remove-Item -LiteralPath $pasta -Recurse }
Write-Host 'Contagem de testes pulados: aprovada.'
exit 0
