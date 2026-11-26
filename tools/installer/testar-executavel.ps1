param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Zip,
    [Parameter(Mandatory=$true)][string]$Versao,
    [Parameter(Mandatory=$true)][string]$ZipAnterior,
    [Parameter(Mandatory=$true)][string]$VersaoAnterior,
    [string]$ZipConferencia = '',
    [string]$PastaResultados = ''
)
$ErrorActionPreference = 'Stop'
$exe = (Get-Item -LiteralPath $Exe).FullName
$zip = (Get-Item -LiteralPath $Zip).FullName
$anterior = (Get-Item -LiteralPath $ZipAnterior).FullName
$ps51 = Join-Path $env:SystemRoot 'System32/WindowsPowerShell/v1.0/powershell.exe'
if (!$PastaResultados) { $PastaResultados = Join-Path $PSScriptRoot '../../artifacts/ensaios-inst' }
$PastaResultados = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PastaResultados)
$addinsReais = (Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'Autodesk\Revit\Addins\2023').TrimEnd('\') + '\'
if (($PastaResultados.TrimEnd('\') + '\').StartsWith($addinsReais, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Escolha uma pasta de resultados fora da pasta de suplementos do Revit.'
}
$id = [Guid]::NewGuid().ToString('N').Substring(0,8)
$dir = [IO.Directory]::CreateDirectory((Join-Path $PastaResultados $id)).FullName
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Exigir($condicao, [string]$mensagem) { if (!$condicao) { throw $mensagem } }
function Hash([string]$arquivo) { (Get-FileHash -LiteralPath $arquivo -Algorithm SHA256).Hash }
function Extrair([string]$arquivo, [string]$nome) {
    $pasta = Join-Path $dir $nome
    [IO.Compression.ZipFile]::ExtractToDirectory($arquivo,$pasta)
    return $pasta
}
function Inventario([string]$pasta) {
    $base = (Get-Item -LiteralPath $pasta).FullName.TrimEnd('\')+'\'
    Get-ChildItem -LiteralPath $pasta -File -Recurse | ForEach-Object {
        (Hash $_.FullName) + '  ' + $_.FullName.Substring($base.Length)
    }
}
function Semear([string]$pasta, [string]$versao, [string]$teste) {
    $mods = $env:PSModulePath
    try {
        $env:PSModulePath = Join-Path (Split-Path -Parent $ps51) 'Modules'
        & $ps51 -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $pasta 'instalar.ps1') -Artefatos $pasta -Versao $versao -Addins (Join-Path $teste 'Addins') -AtualizarLoader | Out-Null
        Exigir ($LASTEXITCODE -eq 0) "Falhou ao preparar a versao $versao na pasta de teste."
    } finally { $env:PSModulePath = $mods }
}
function Rodar([string]$destino, [int]$codigo, [string]$registro) {
    $p = Start-Process -FilePath $exe -ArgumentList ('/teste "'+$destino+'"') -WindowStyle Hidden -Wait -PassThru
    $recibo = Join-Path $destino 'recibo.txt'
    $texto = Get-Content -LiteralPath $recibo -Raw -Encoding UTF8
    $texto | Set-Content -LiteralPath (Join-Path $destino $registro) -Encoding UTF8
    Exigir ($p.ExitCode -eq $codigo) "Codigo=$($p.ExitCode). Esperado=$codigo. $texto"
    return $texto
}
function ConferirInstalada([string]$teste, [string]$oficial) {
    $addins = Join-Path $teste 'Addins'
    $hidro = Join-Path $addins 'TrichesMEP.Hidro'
    $pasta = Join-Path $hidro ('versoes/' + $Versao)
    Exigir ((Get-Content -LiteralPath (Join-Path $hidro 'current.txt') -Raw).Trim() -ceq $Versao) 'current.txt nao esta ativo.'
    Exigir (-not (Compare-Object @(Inventario (Join-Path $oficial $Versao)) @(Inventario $pasta))) 'Arquivos da versao divergem.'
    Exigir ((Hash (Join-Path $hidro 'loader/TrichesMEP.Hidro.Loader.dll')) -eq (Hash (Join-Path $oficial 'loader/TrichesMEP.Hidro.Loader.dll'))) 'Loader divergente.'
    Exigir ((Hash (Join-Path $addins 'TrichesMEP.Hidro.addin')) -eq (Hash (Join-Path $oficial 'loader/TrichesMEP.Hidro.addin'))) 'Manifesto AddIn divergente.'
}

function ConferirRecusaDeManifesto([string]$origem, [string]$versao, [string]$pasta, [string]$caso) {
    $teste = [IO.Directory]::CreateDirectory((Join-Path $dir $pasta)).FullName
    Semear $origem $versao $teste
    $addins = Join-Path $teste 'Addins'
    $addin = Join-Path $addins 'TrichesMEP.Hidro.addin'
    $atual = Join-Path $addins 'TrichesMEP.Hidro/current.txt'
    $hashOriginal = Hash $addin
    [xml]$manifesto = Get-Content -LiteralPath $addin -Raw -Encoding UTF8
    $nome = $manifesto.SelectSingleNode('/RevitAddIns/AddIn/Name')
    $nome.InnerText += ' - manifesto personalizado de ensaio'
    $manifesto.Save($addin)
    $hashPersonalizado = Hash $addin
    Exigir ($hashPersonalizado -cne $hashOriginal) "A copia do manifesto nao foi personalizada em $caso."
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
    $recusasDeManifesto += ConferirRecusaDeManifesto $previa $Versao 'f man-previa' 'migracao da R91 de conferencia'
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
$recusasDeManifesto += ConferirRecusaDeManifesto $antiga $VersaoAnterior 'g man-atualiza' 'atualizacao da versao anterior'
$recusasDeManifesto += ConferirRecusaDeManifesto $oficial $Versao 'h man-repete' 'reinstalacao da versao oficial'

$linhas = @(
    'APROVADO: instalacao limpa, repeticao idempotente, atualizacao da versao anterior e recusa de colisao.'
    if ($validacaoConferencia) { $validacaoConferencia }
    $recusasDeManifesto
    "EXE SHA256: $(Hash $exe)"
    "ZIP SHA256: $(Hash $zip)"
    "Pasta de testes isolada: $dir"
)
$linhas | Tee-Object -FilePath (Join-Path $dir 'resumo.txt')
