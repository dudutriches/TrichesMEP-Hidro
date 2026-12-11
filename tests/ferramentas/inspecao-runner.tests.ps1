# Executa o runner real com RVT, referencias do Revit e ponte descartaveis.
param([string]$BaseTemporaria = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
$base = (Get-Item -LiteralPath $BaseTemporaria).FullName
$nome = 'trichesmep-hidro-inspecao-' + [Guid]::NewGuid().ToString('N')
$pasta = Join-Path $base $nome
[void](New-Item -ItemType Directory -Path $pasta)
$pastaRunner = Join-Path $pasta 'inspecao'
$runner = Join-Path $pastaRunner 'rodar.ps1'
$modelo = Join-Path $pasta 'modelo.rvt'
$qa = Join-Path $pasta 'qa'
$casos = 0

function Rodar([string]$modo, [string]$evidencia, [string]$erroEsperado, [int]$copiasEsperadas) {
    $saida = New-Object 'System.Collections.Generic.List[string]'
    $erro = ''
    [IO.File]::WriteAllText((Join-Path $pasta 'cenario.json'), (@{ modo=$modo; evidencia=$evidencia; modelo=$modelo } | ConvertTo-Json))
    try {
        & $runner -ModeloBase $modelo -PastaQa $qa -Ponte $pasta -Evidencia $evidencia -PastaRevit $pasta -SomenteCatalogo 3>&1 |
            ForEach-Object { $saida.Add([string]$_) }
    } catch { $erro = $_.Exception.Message }

    if ((!$erroEsperado -and $erro) -or ($erroEsperado -and $erro -notmatch $erroEsperado)) {
        throw "$modo / $evidencia : erro inesperado '$erro' (esperava '$erroEsperado')"
    }
    if ([IO.File]::ReadAllText($modelo) -cne 'RVT descartavel') { throw "O modelo foi alterado em $modo." }
    $copias = @(Get-ChildItem -LiteralPath $qa -Recurse -File -Filter 'Inspecao-QA.rvt')
    if ($copias.Count -ne $copiasEsperadas) { throw "$modo deixou $($copias.Count) copias, esperava $copiasEsperadas." }
    if ($copiasEsperadas) {
        if (-not ($saida -like "*$($copias[0].FullName)*")) { throw "Faltou o caminho residual no aviso de $modo." }
        Remove-Item -LiteralPath $copias[0].FullName
    }
    $script:casos++
}

try {
    [void](New-Item -ItemType Directory -Path $qa,$pastaRunner)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\nativo\ExecutarSondaEmCopia.ps1') -Destination $pasta
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\nativo\inspecao-pe-coluna\rodar.ps1') -Destination $runner
    [IO.File]::WriteAllText($modelo, 'RVT descartavel')
    $csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    foreach ($nomeDll in 'RevitAPI','RevitAPIUI') {
        $fonte = Join-Path $pasta "$nomeDll.cs"
        [IO.File]::WriteAllText($fonte, "public class $nomeDll {}")
        & $csc /nologo /target:library "/out:$pasta\$nomeDll.dll" $fonte
        if ($LASTEXITCODE) { throw "Falha ao compilar $nomeDll de teste." }
    }
    [IO.File]::WriteAllText((Join-Path $pastaRunner 'Sonda.cs'), 'public class Sonda {}')
    [IO.File]::WriteAllText((Join-Path $pastaRunner 'SondaSelecao.cs'), 'public class SondaSelecao {}')
    [IO.File]::WriteAllText((Join-Path $pastaRunner 'SondaHorizontal.cs'), 'public class SondaHorizontal {}')
    $ponte = @'
param($Dll, $Root, $TimeoutSeconds, [switch]$AsJson)
if (!$AsJson -or !(Test-Path -LiteralPath (Join-Path $Root 'Inspecao-QA.rvt'))) { throw 'Entrada invalida.' }
$c = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'cenario.json') | ConvertFrom-Json
$r = @{ status='complete'; result='{"aprovado":true,"catalogo":{"tipo":"teste","Junctions":[],"Elbows":[],"Caps":[],"tampoesCarregados":[]}}'; id='pedido-de-teste' }
switch ($c.modo) {
    'reprovado' { $r.result = '{"aprovado":false,"catalogo":{"tipo":"teste","Junctions":[],"Elbows":[],"Caps":[],"tampoesCarregados":[]}}' }
    'erro' { $r = @{ status='error'; outcome='failed'; exception='falhou ao abrir o RVT' } }
    'preflight' { $r = @{ status='error'; error_code='PREFLIGHT_FAILED'; exception='sem sessao' } }
    'retirado' { $r = @{ status='withdrawn' } }
    'timeout' { $r = @{ status='running'; id='pedido-de-teste' } }
    'aberto' {
        [IO.File]::WriteAllText((Join-Path $Root 'modelo-em-uso'), 'em uso')
        $r = @{ status='error'; outcome='failed'; exception='falhou ao fechar' }
    }
    'sem-recibo' { throw 'transporte interrompido' }
    'invalido' { $r.result = '{"aprovado":"false"}' }
    'alterado' { [IO.File]::WriteAllText($c.evidencia, '{"aprovado":true,"catalogo":{"tipo":"outra execucao","Junctions":[],"Elbows":[],"Caps":[],"tampoesCarregados":[]}}') }
    'trocado' {
        [IO.File]::Move($c.evidencia, ($c.evidencia + '.original'))
        [void](New-Item -ItemType HardLink -Path $c.evidencia -Target $c.modelo)
    }
    'concorrente' { [void](New-Item -ItemType HardLink -Path $c.evidencia -Target $c.modelo) }
}
$r | ConvertTo-Json -Compress
'@
    [IO.File]::WriteAllText((Join-Path $pasta 'send.ps1'), $ponte)

    Rodar 'recusa-origem' $modelo 'arquivo .json' 0
    $anterior = Join-Path $pasta 'anterior.json'
    [IO.File]::WriteAllText($anterior, 'resultado anterior')
    Rodar 'recusa-existente' $anterior 'nao e um recibo' 0
    if ([IO.File]::ReadAllText($anterior) -cne 'resultado anterior') { throw 'Recibo anterior alterado.' }
    $outroJson = Join-Path $pasta 'outro-relatorio.json'
    [IO.File]::WriteAllText($outroJson, '{"aprovado":true,"catalogo":{"tipo":"empreendimentos"}}')
    Rodar 'recusa-outro-relatorio' $outroJson 'nao e um recibo' 0
    $vinculo = Join-Path $pasta 'outro-nome.json'
    [void](New-Item -ItemType HardLink -Path $vinculo -Target $modelo)
    Rodar 'recusa-hardlink' $vinculo 'sem links|coincide' 0
    $simbolico = Join-Path $pasta 'link-simbolico.json'
    # A criacao de links simbolicos depende do privilegio da conta do Windows.
    try { $link = New-Item -ItemType SymbolicLink -Path $simbolico -Target $modelo -ErrorAction Stop }
    catch { $link = $null }
    if ($link) { Rodar 'recusa-symlink' $simbolico 'sem links' 0 }
    if (@(Get-ChildItem -LiteralPath $qa).Count) { throw 'A validacao do destino precisa preceder a compilacao e a copia.' }

    foreach ($modo in 'aprovado','reprovado','erro','preflight','retirado','invalido','timeout','aberto','sem-recibo','concorrente') {
        $evidencia = Join-Path $pasta "$modo.json"
        $esperado = switch ($modo) {
            'aprovado' { '' }; 'reprovado' { 'Ensaio reprovado' }; 'erro' { 'falhou ao abrir' }; 'preflight' { 'sem sessao' }
            'retirado' { 'withdrawn' }; 'invalido' { 'sem o resultado' }; 'timeout' { 'running pedido-de-teste' }
            'aberto' { 'falhou ao fechar' }; 'sem-recibo' { 'transporte interrompido' }; 'concorrente' { '.+' }
        }
        Rodar $modo $evidencia $esperado ([int]($modo -in 'timeout','aberto','sem-recibo'))
        if ($modo -in 'aprovado','reprovado') {
            $recibo = [IO.File]::ReadAllText($evidencia) | ConvertFrom-Json
            if ($recibo.aprovado -ne ($modo -eq 'aprovado')) { throw "Recibo errado em $modo." }
        } elseif ($modo -eq 'concorrente') {
            if ([IO.File]::ReadAllText($evidencia) -cne 'RVT descartavel') { throw 'Sobrescreveu o link criado durante o ensaio.' }
        } elseif (Test-Path -LiteralPath $evidencia) { throw "$modo publicou uma evidencia invalida." }
        if (@(Get-ChildItem -LiteralPath $pasta -Filter '*.tmp').Count) { throw "$modo deixou um recibo temporario." }
    }
    $repetido = Join-Path $pasta 'aprovado.json'
    $antes = [IO.File]::ReadAllText($repetido)
    Rodar 'reprovado' $repetido 'Ensaio reprovado' 0
    $historicos = @(Get-ChildItem -LiteralPath $pasta -Filter 'aprovado.*.anterior.json')
    if ($historicos.Count -ne 1 -or [IO.File]::ReadAllText($historicos[0].FullName) -cne $antes -or
        ([IO.File]::ReadAllText($repetido) | ConvertFrom-Json).aprovado) { throw 'O historico ou o novo recibo se perdeu.' }
    Rodar 'alterado' $repetido 'alterado durante' 0
    if (([IO.File]::ReadAllText($repetido) | ConvertFrom-Json).catalogo.tipo -ne 'outra execucao') {
        throw 'Um recibo modificado por outra execucao foi sobrescrito.'
    }
    Rodar 'trocado' $repetido 'sem links|coincide' 0
    if ([IO.File]::ReadAllText($repetido) -cne 'RVT descartavel' -or !(Test-Path -LiteralPath ($repetido + '.original'))) {
        throw 'Um destino substituido concorrencialmente foi modificado.'
    }
    Write-Host "$casos casos do runner de inspecao passaram."
} finally {
    $alvo = (Get-Item -LiteralPath $pasta).FullName
    if ([IO.Path]::GetDirectoryName($alvo) -eq $base.TrimEnd('\') -and [IO.Path]::GetFileName($alvo) -ceq $nome) {
        Remove-Item -LiteralPath $alvo -Recurse -Force
    }
}
