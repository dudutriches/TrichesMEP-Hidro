#Requires -Version 5.1
# O conteudo da DLL ficticia identifica o cenario para a Ponte simulada.
$ErrorActionPreference = 'Stop'
$enviar = Join-Path $PSScriptRoot 'enviar.ps1'
$temporaria = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName())
$ponte = (New-Item -ItemType Directory -Path (Join-Path $temporaria 'ponte')).FullName
$cliente = Join-Path $ponte 'send.ps1'
$anterior = (New-Item -ItemType Directory -Path $ponte -Name ('hidro-' + [Guid]::NewGuid().ToString('N'))).FullName
$marcador = Join-Path $anterior 'em-uso'
[IO.File]::WriteAllText($marcador, 'preservar')
$simulador = @'
param($Dll, $Root, $ExpectedDocument, $TimeoutSeconds, [switch]$AsJson)
if (!$AsJson -or $ExpectedDocument -ne 'none') { throw 'Pedido incorreto.' }
$r = @{ status='complete'; dll=$Dll; root=$Root }
$dados = @{ aprovado=$true; sonda=[IO.Path]::GetFileNameWithoutExtension($Dll); casos=1..5
    mvid=[Guid]::NewGuid().ToString(); mvidCore=[Guid]::NewGuid().ToString() }
switch ([IO.File]::ReadAllText($Dll)) {
    'erro'         { $r.status = 'error' }
    'timeout'      { $r.status = 'running' }
    'outra-pasta'  { $r.root = $PSScriptRoot }
    'outra-dll'    { $r.dll = 'outra.dll' }
    'outra-sonda'  { $dados.sonda = 'outra' }
    'reprovado'    { $dados.aprovado = $false }
    'incompleto'   { $dados.casos = 1..4 }
    'alterada'     { [IO.File]::WriteAllText($Dll, 'outro conteudo') }
    'com-vizinho'  { [IO.File]::WriteAllText((Join-Path $Root 'vizinho'), 'preservar') }
    'juncao' {
        $alvo = (New-Item -ItemType Directory -Path $PSScriptRoot -Name 'alvo').FullName
        [IO.File]::Copy($Dll, (Join-Path $alvo ([IO.Path]::GetFileName($Dll))))
        [IO.File]::Delete($Dll)
        [IO.Directory]::Delete($Root, $false)
        [void](New-Item -ItemType Junction -Path $Root -Target $alvo)
    }
}
$r.result = $dados | ConvertTo-Json -Compress
$r | ConvertTo-Json -Compress
'@
[IO.File]::WriteAllText($cliente, $simulador)

function Conferir-LimpezaDaSonda($Cenario, $ErroEsperado = '') {
    $id = [Guid]::NewGuid().ToString('N')
    $local = (New-Item -ItemType Directory -Path $temporaria -Name $id).FullName
    $nome = "HidroIntegracao_$id.dll"
    $origem = Join-Path $local $nome
    $recibo = Join-Path $local 'recibo.json'
    $pasta = Join-Path $ponte "hidro-$id"
    $copia = Join-Path $pasta $nome
    [IO.File]::WriteAllText($origem, $Cenario)
    $erro = ''
    try { & $enviar -Ponte $ponte -PastaLocal $local 3>$null 6>$null | Out-Null }
    catch { $erro = $_.Exception.Message }
    if (($ErroEsperado -and $erro -notmatch $ErroEsperado) -or (!$ErroEsperado -and $erro)) {
        throw "$Cenario - erro recebido '$erro', esperado '$ErroEsperado'."
    }
    if ([IO.File]::ReadAllText($marcador) -cne 'preservar' -or [IO.File]::ReadAllText($origem) -cne $Cenario -or
        ![IO.File]::Exists($recibo)) { throw "$Cenario - outra execucao ou evidencia local alterada." }
    if ($Cenario -eq 'sucesso') {
        if ([IO.Directory]::Exists($pasta)) { throw 'Pasta vazia nao removida.' }
    } elseif ($Cenario -eq 'com-vizinho') {
        $vizinho = Join-Path $pasta 'vizinho'
        if ([IO.File]::Exists($copia) -or [IO.File]::ReadAllText($vizinho) -cne 'preservar') {
            throw 'A limpeza deveria remover apenas a DLL.'
        }
        [IO.File]::Delete($vizinho)
    } else {
        $esperado = if ($Cenario -eq 'alterada') { 'outro conteudo' } else { $Cenario }
        if ([IO.File]::ReadAllText($copia) -cne $esperado) { throw "$Cenario - copia alterada." }
        if ($Cenario -eq 'juncao') {
            [IO.Directory]::Delete($pasta, $false)
            $pasta = Join-Path $ponte 'alvo'
            $copia = Join-Path $pasta $nome
        }
        [IO.File]::Delete($copia)
    }
    if ([IO.Directory]::Exists($pasta)) { [IO.Directory]::Delete($pasta, $false) }
    [IO.File]::Delete($origem)
    [IO.File]::Delete($recibo)
    [IO.Directory]::Delete($local, $false)
}

foreach ($caso in 'sucesso','com-vizinho','alterada','juncao') { Conferir-LimpezaDaSonda $caso }
Conferir-LimpezaDaSonda 'erro' 'Ponte: error'
Conferir-LimpezaDaSonda 'timeout' 'Ponte: running'
foreach ($caso in 'outra-pasta','outra-dll','outra-sonda','reprovado','incompleto') {
    Conferir-LimpezaDaSonda $caso 'Recibo incompleto ou divergente'
}
[IO.File]::Delete($marcador)
[IO.Directory]::Delete($anterior, $false)
[IO.File]::Delete($cliente)
[IO.Directory]::Delete($ponte, $false)
[IO.Directory]::Delete($temporaria, $false)
Write-Host '11 casos de limpeza da sonda passaram.'
