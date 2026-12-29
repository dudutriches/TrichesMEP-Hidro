param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Zip,
    [Parameter(Mandatory=$true)][string]$Versao,
    [Parameter(Mandatory=$true)][string]$ZipAnterior,
    [Parameter(Mandatory=$true)][string]$VersaoAnterior,
    [string]$ZipConferencia = '',
    [string]$PastaResultados = '',
    [switch]$Inno
)
$ErrorActionPreference = 'Stop'
$exe = (Get-Item -LiteralPath $Exe).FullName
$zip = (Get-Item -LiteralPath $Zip).FullName
$anterior = (Get-Item -LiteralPath $ZipAnterior).FullName
$ps51 = Join-Path $env:SystemRoot 'System32/WindowsPowerShell/v1.0/powershell.exe'
if (!$PastaResultados) { $PastaResultados = Join-Path $PSScriptRoot '../../artifacts/ensaios-inst' }
$PastaResultados = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PastaResultados)
function ConferirCaminhoDeEnsaio([string]$caminho) {
    $completo = [IO.Path]::GetFullPath($caminho).TrimEnd('\') + '\'
    if ($completo.StartsWith('\\')) { throw 'Escolha uma pasta local para os ensaios.' }
    foreach ($perfil in 'ApplicationData','CommonApplicationData') {
        $reais = (Join-Path ([Environment]::GetFolderPath($perfil)) 'Autodesk\Revit\Addins') + '\'
        if ($completo.StartsWith($reais, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Escolha uma pasta de resultados fora da pasta de suplementos do Revit.'
        }
    }
    for ($p = [IO.Path]::GetFullPath($caminho); $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Caminho de ensaio redirecionado: $p"
        }
    }
}
ConferirCaminhoDeEnsaio $PastaResultados
$id = [Guid]::NewGuid().ToString('N').Substring(0,8)
if ($Inno) { $id = 'hidro-qa-' + $id }
$dir = (New-Item -ItemType Directory -Path (Join-Path $PastaResultados $id)).FullName
$silencioso = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Exigir($condicao, [string]$mensagem) { if (!$condicao) { throw $mensagem } }
function ConferirPerfil([string]$teste) {
    Exigir ((Get-Item -LiteralPath $teste).Parent.FullName -eq $dir) 'Perfil fora da pasta de ensaio.'
    ConferirCaminhoDeEnsaio (Join-Path $teste 'Addins')
    ConferirCaminhoDeEnsaio (Join-Path $teste 'Instalador-Revit2023/unins000.exe')
}
function Hash([string]$arquivo) { (Get-FileHash -LiteralPath $arquivo -Algorithm SHA256).Hash }
function Extrair([string]$arquivo, [string]$nome) {
    $pasta = Join-Path $dir $nome
    [IO.Compression.ZipFile]::ExtractToDirectory($arquivo,$pasta)
    return $pasta
}
function Inventario([string]$pasta) {
    $base = (Get-Item -LiteralPath $pasta).FullName.TrimEnd('\')+'\'
    Get-ChildItem -LiteralPath $pasta -File -Recurse -Force | ForEach-Object {
        (Hash $_.FullName) + '  ' + $_.FullName.Substring($base.Length)
    }
}
function Semear([string]$pasta, [string]$versao, [string]$teste) {
    ConferirPerfil $teste
    $mods = $env:PSModulePath
    try {
        $env:PSModulePath = Join-Path (Split-Path -Parent $ps51) 'Modules'
        & $ps51 -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $pasta 'instalar.ps1') -Artefatos $pasta -Versao $versao -Addins (Join-Path $teste 'Addins') -AtualizarLoader | Out-Null
        Exigir ($LASTEXITCODE -eq 0) "Falhou ao preparar a versao $versao na pasta de teste."
    } finally { $env:PSModulePath = $mods }
}
# O texto que o assistente poria na janela: em modo silencioso, ele vai para o log do Inno.
function TextoDaJanela([string]$log) {
    $aviso = [regex]::Match((Get-Content -LiteralPath $log -Raw -Encoding UTF8),
        '(?s)suppressed message box \([^)]*\):\r?\n(.+?)(?=\r?\n\d{4}-\d\d-\d\d |\z)')
    Exigir $aviso.Success "O assistente falhou sem mostrar o motivo. Log: $log"
    return $aviso.Groups[1].Value -replace '(?m)^ +',''
}
function Rodar([string]$destino, [int]$codigo, [string]$registro) {
    ConferirPerfil $destino
    $log = Join-Path $destino 'inno.log'
    $argumentos = if ($Inno) { $silencioso + ' /TESTE="' + $destino + '" /LOG="' + $log + '"' } else { '/teste "' + $destino + '"' }
    $p = Start-Process -FilePath $exe -ArgumentList $argumentos -WindowStyle Hidden -Wait -PassThru
    $recibo = Join-Path $destino 'recibo.txt'
    $texto = Get-Content -LiteralPath $recibo -Raw -Encoding UTF8
    $texto | Set-Content -LiteralPath (Join-Path $destino $registro) -Encoding UTF8
    if ($Inno -and $codigo -ne 0) {
        Exigir ($p.ExitCode -ne 0) "O instalador deveria recusar o ensaio $registro. $texto"
        Exigir (!(Test-Path -LiteralPath (Join-Path $destino 'Instalador-Revit2023/unins000.exe'))) 'A falha deixou desinstalador registrado.'
        $janela = TextoDaJanela $log
        foreach ($linha in ($texto -split '\r?\n' | Select-Object -Skip 1 | Where-Object { $_.Trim() })) {
            Exigir $janela.Contains($linha.Trim()) "A janela escondeu parte do motivo em $registro. Ela mostrou: $janela"
        }
        return $janela
    } else {
        Exigir ($p.ExitCode -eq $codigo) "Codigo=$($p.ExitCode). Esperado=$codigo. $texto"
    }
    return $texto
}
function ConferirInstalada([string]$teste, [string]$oficial) {
    if ($Inno) {
        Exigir (Test-Path -LiteralPath (Join-Path $teste 'Instalador-Revit2023/unins000.exe') -PathType Leaf) 'Faltou o desinstalador.'
    }
    $addins = Join-Path $teste 'Addins'
    $hidro = Join-Path $addins 'TrichesMEP.Hidro'
    $pasta = Join-Path $hidro ('versoes/' + $Versao)
    Exigir ((Get-Content -LiteralPath (Join-Path $hidro 'current.txt') -Raw).Trim() -ceq $Versao) 'current.txt nao esta ativo.'
    Exigir (-not (Compare-Object @(Inventario (Join-Path $oficial $Versao)) @(Inventario $pasta))) 'Arquivos da versao divergem.'
    Exigir ((Hash (Join-Path $hidro 'loader/TrichesMEP.Hidro.Loader.dll')) -eq (Hash (Join-Path $oficial 'loader/TrichesMEP.Hidro.Loader.dll'))) 'Loader divergente.'
    Exigir ((Hash (Join-Path $addins 'TrichesMEP.Hidro.addin')) -eq (Hash (Join-Path $oficial 'loader/TrichesMEP.Hidro.addin'))) 'Manifesto AddIn divergente.'
}

function PersonalizarManifesto([string]$addin) {
    $hashOriginal = Hash $addin
    [xml]$manifesto = Get-Content -LiteralPath $addin -Raw -Encoding UTF8
    $nome = $manifesto.SelectSingleNode('/RevitAddIns/AddIn/Name')
    $nome.InnerText += ' - manifesto personalizado de ensaio'
    $manifesto.Save($addin)
    Exigir ((Hash $addin) -cne $hashOriginal) 'A copia do manifesto nao foi personalizada.'
}
function ConferirRecusaDeManifesto([string]$origem, [string]$versao, [string]$pasta, [string]$caso) {
    $teste = [IO.Directory]::CreateDirectory((Join-Path $dir $pasta)).FullName
    Semear $origem $versao $teste
    $addins = Join-Path $teste 'Addins'
    $addin = Join-Path $addins 'TrichesMEP.Hidro.addin'
    $atual = Join-Path $addins 'TrichesMEP.Hidro/current.txt'
    PersonalizarManifesto $addin
    $hashPersonalizado = Hash $addin
    Exigir ((Get-Content -LiteralPath $atual -Raw).Trim() -ceq $versao) "Preparacao deixou a versao errada ativa em $caso."
    $hashAtual = Hash $atual
    $antes = @(Inventario $addins | Sort-Object)
    $antes | Set-Content -LiteralPath (Join-Path $teste 'antes.sha256') -Encoding UTF8

    try {
        $recusa = Rodar $teste 1 'manifesto.txt'
    } finally {
        $depois = @(Inventario $addins | Sort-Object)
        $depois | Set-Content -LiteralPath (Join-Path $teste 'depois.sha256') -Encoding UTF8
    }

    Exigir ($recusa -match 'manifesto' -and $recusa -match 'preservad') "A recusa nao informou a preservacao do manifesto em $caso."
    Exigir ((Hash $addin) -ceq $hashPersonalizado) "O manifesto personalizado mudou em $caso."
    Exigir ((Hash $atual) -ceq $hashAtual) "current.txt mudou em $caso."
    Exigir (-not (Compare-Object $antes $depois)) "Addins foi alterado em $caso."
    "APROVADO: manifesto personalizado preservado em $caso."
}

function InventarioDoMotor([string]$pasta) {
    # O unico arquivo gerado para comunicar a recusa ao assistente.
    Inventario $pasta | Where-Object { $_ -notmatch '  resultado\.txt$' }
}
function DesinstalarInno([string]$teste, [string]$recusa = '') {
    ConferirPerfil $teste
    $addins = Join-Path $teste 'Addins'
    $manutencao = Join-Path $teste 'Instalador-Revit2023'
    $remover = Join-Path $manutencao 'unins000.exe'
    if ($recusa) {
        $antes = @(Inventario $addins)
        $motor = @(InventarioDoMotor $manutencao)
    }
    $p = Start-Process -FilePath $remover -WorkingDirectory $teste -ArgumentList $silencioso -WindowStyle Hidden -Wait -PassThru
    if ($recusa) {
        Exigir ($p.ExitCode -ne 0) "A desinstalacao deveria recusar $recusa."
        Exigir (!(Compare-Object $antes @(Inventario $addins))) "A recusa por $recusa alterou os suplementos."
        Exigir (!(Compare-Object $motor @(InventarioDoMotor $manutencao))) "A recusa por $recusa alterou o desinstalador."
        return
    }
    Exigir ($p.ExitCode -eq 0) "Desinstalacao falhou com codigo $($p.ExitCode)."
    foreach ($nome in 'TrichesMEP.Hidro.addin','TrichesMEP.Hidro/current.txt','TrichesMEP.Hidro/loader/TrichesMEP.Hidro.Loader.dll',"TrichesMEP.Hidro/versoes/$Versao") {
        Exigir (!(Test-Path -LiteralPath (Join-Path $addins $nome))) "A desinstalacao deixou $nome."
    }
}

function ConferirDesinstalacao([string]$teste) {
    ConferirPerfil $teste
    $addin = Join-Path $teste 'Addins/TrichesMEP.Hidro.addin'
    $atual = Join-Path $teste 'Addins/TrichesMEP.Hidro/current.txt'
    $original = [IO.File]::ReadAllBytes($addin)
    PersonalizarManifesto $addin
    DesinstalarInno $teste 'manifesto personalizado'
    [IO.File]::WriteAllBytes($addin, $original)

    $original = [IO.File]::ReadAllBytes($atual)
    [IO.File]::WriteAllText($atual, $VersaoAnterior)
    DesinstalarInno $teste 'outra revisao ativa'
    [IO.File]::WriteAllBytes($atual, $original)
    $faixa = Join-Path $teste "Addins/TrichesMEP.Hidro/versoes/$Versao/faixa.json"
    $atributos = [IO.File]::GetAttributes($faixa)
    [IO.File]::SetAttributes($faixa, ($atributos -bor [IO.FileAttributes]::ReadOnly))
    try { DesinstalarInno $teste 'arquivo de versao somente leitura' }
    finally { [IO.File]::SetAttributes($faixa, $atributos) }
    DesinstalarInno $teste
}

function ConferirAtualizacaoBloqueada([string]$origem) {
    $teste = (New-Item -ItemType Directory -Path (Join-Path $dir 'i bloqueio')).FullName
    Semear $origem $VersaoAnterior $teste
    $addins = Join-Path $teste 'Addins'
    $hidro = Join-Path $addins 'TrichesMEP.Hidro'
    $antes = @(Inventario $addins)
    $trava = [IO.File]::Open((Join-Path $hidro 'current.txt'), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $erro = Rodar $teste 1 'falha-atualizacao.txt' } finally { $trava.Dispose() }
    Exigir ($erro -match 'current\.txt') "A falha nao chegou ao bloqueio de current.txt. $erro"
    Exigir (!(Compare-Object $antes @(Inventario $addins))) 'A falha nao restaurou o Loader, o manifesto e a revisao anterior.'
    Exigir (!(Test-Path -LiteralPath (Join-Path $hidro "versoes/$Versao"))) 'A falha deixou a pasta da nova revisao.'
}

$oficial = Extrair $zip 'origem'
$antiga = Extrair $anterior 'anterior'
$nova = (New-Item -ItemType Directory -Path (Join-Path $dir 'a nova')).FullName
$subida = (New-Item -ItemType Directory -Path (Join-Path $dir 'b atualiza')).FullName
$conflito = (New-Item -ItemType Directory -Path (Join-Path $dir 'c colisao')).FullName
Rodar $nova 0 'instalacao.txt' | Out-Null
ConferirInstalada $nova $oficial
$arvoreNova = @(Inventario (Join-Path $nova 'Addins'))
$repete = Rodar $nova 0 'repeticao.txt'
Exigir ($repete -match 'oficial j.+ est.+ instalada e ativa') 'Repeticao deixou de reconhecer a instalacao oficial.'
Exigir (-not (Compare-Object $arvoreNova @(Inventario (Join-Path $nova 'Addins')))) 'Repeticao alterou arquivos.'

Semear $antiga $VersaoAnterior $subida
$antigaInstalada = Join-Path $subida ('Addins/TrichesMEP.Hidro/versoes/' + $VersaoAnterior)
$historico = @(Inventario $antigaInstalada)
Rodar $subida 0 'atualizacao.txt' | Out-Null
ConferirInstalada $subida $oficial
Exigir (-not (Compare-Object $historico @(Inventario $antigaInstalada))) 'Atualizacao alterou a revisao anterior.'

Semear $oficial $Versao $conflito
Add-Content -LiteralPath (Join-Path $conflito ('Addins/TrichesMEP.Hidro/versoes/' + $Versao + '/faixa.json')) -Value 'Conflito simulado'
$antes = @(Inventario (Join-Path $conflito 'Addins'))
$colisao = Rodar $conflito 1 'conflito.txt'
Exigir ($colisao -match 'instala.+ existente foi preservada|instala.+ e os dados existentes foram preservados') 'A colisao nao recebeu aviso explicito.'
Exigir (-not (Compare-Object $antes @(Inventario (Join-Path $conflito 'Addins')))) 'A colisao alterou arquivos.'

$validacaoConferencia = ''
$recusasDeManifesto = @()
if ($ZipConferencia) {
    $previa = Extrair (Get-Item -LiteralPath $ZipConferencia).FullName 'conferencia'
    $recusasDeManifesto += ConferirRecusaDeManifesto $previa $Versao 'f man' 'migracao da R91 de conferencia'
    $dirMigrar = (New-Item -ItemType Directory -Path (Join-Path $dir 'd migra')).FullName
    Semear $previa $Versao $dirMigrar
    $hidro = Join-Path $dirMigrar 'Addins/TrichesMEP.Hidro'
    $itensPrevios = @(Inventario (Join-Path $hidro ('versoes/' + $Versao)))
    $migra = Rodar $dirMigrar 0 'migracao.txt'
    ConferirInstalada $dirMigrar $oficial
    $backup = @(Get-ChildItem -LiteralPath $hidro -Directory -Filter 'backup-r91-conferencia-*')
    Exigir ($backup.Count -eq 1 -and $migra.Contains($backup[0].FullName)) 'A migracao nao informou seu backup.'
    Exigir (-not (Compare-Object $itensPrevios @(Inventario $backup[0].FullName))) 'O backup da conferencia diverge.'

    $dirFalha = (New-Item -ItemType Directory -Path (Join-Path $dir 'e restaura')).FullName
    Semear $previa $Versao $dirFalha
    $hidro = Join-Path $dirFalha 'Addins/TrichesMEP.Hidro'
    $lock = [IO.File]::Open((Join-Path $hidro 'current.txt'), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $falha = Rodar $dirFalha 1 'recuperacao.txt' } finally { $lock.Dispose() }
    Exigir ($falha -match 'pasta da R91 de confer.+ foi restaurada') 'A restauracao nao foi confirmada.'
    Exigir (-not (Compare-Object $itensPrevios @(Inventario (Join-Path $hidro ('versoes/' + $Versao))))) 'A conferencia nao foi restaurada fielmente.'
    Exigir ((Get-Content -LiteralPath (Join-Path $hidro 'current.txt') -Raw).Trim() -ceq $Versao) 'O ponteiro anterior nao foi preservado.'
    Exigir ((Hash (Join-Path $hidro 'loader/TrichesMEP.Hidro.Loader.dll')) -eq (Hash (Join-Path $previa 'loader/TrichesMEP.Hidro.Loader.dll'))) 'O Loader anterior nao foi restaurado.'
    Exigir (-not (Test-Path -LiteralPath (Join-Path $hidro 'current.txt.tmp'))) 'O ponteiro temporario ficou para tras.'
    $validacaoConferencia = 'APROVADO: migracao da R91 de conferencia para backup integral e restauracao com current.txt bloqueado.'
}
$recusasDeManifesto += ConferirRecusaDeManifesto $antiga $VersaoAnterior 'g man' 'atualizacao da versao anterior'
$recusasDeManifesto += ConferirRecusaDeManifesto $oficial $Versao 'h man' 'reinstalacao da versao oficial'
if ($Inno) {
    ConferirAtualizacaoBloqueada $antiga
    ConferirDesinstalacao $subida
    Exigir (!(Compare-Object $historico @(Inventario $antigaInstalada))) 'A desinstalacao alterou a revisao anterior.'
}

$linhas = @(
    'APROVADO: instalacao limpa, repeticao idempotente, atualizacao da versao anterior e recusa de colisao.'
    if ($validacaoConferencia) { $validacaoConferencia }
    $recusasDeManifesto
    if ($Inno) {
        'APROVADO: atualizacao com current.txt bloqueado restaurou a instalacao anterior.'
        'APROVADO: desinstalacao preservou a revisao anterior e recusou manifesto personalizado e outra versao ativa.'
    }
    "EXE SHA256: $(Hash $exe)"
    "ZIP SHA256: $(Hash $zip)"
    "Pasta de testes isolada: $dir"
)
$linhas | Tee-Object -FilePath (Join-Path $dir 'resumo.txt')
