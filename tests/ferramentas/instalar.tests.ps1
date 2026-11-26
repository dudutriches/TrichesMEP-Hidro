param(
    [string]$BaseTemporaria = [IO.Path]::GetTempPath()
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).ProviderPath
$instalador = Join-Path $repo 'tools\instalar.ps1'
$manifestoHidro = Join-Path $repo 'tools\TrichesMEP.Hidro.addin'
$powershell = Join-Path $PSHOME 'powershell.exe'

$base = (Get-Item -LiteralPath $BaseTemporaria).FullName.TrimEnd('\')
$nomeTeste = 'trichesmep-hidro-instalar-' + [Guid]::NewGuid().ToString('N')
$temporaria = Join-Path $base $nomeTeste
$artefatos = Join-Path $temporaria 'artefatos'
$addins = Join-Path $temporaria 'Addins'
$hidro = Join-Path $addins 'TrichesMEP.Hidro'
$current = Join-Path $hidro 'current.txt'
$addinEmpacotado = Join-Path $artefatos 'loader\TrichesMEP.Hidro.addin'
$original = Join-Path $addins 'TrichesMEP.addin'
$principal = 'TrichesMEP.Hidro.dll'
$versao = '0.1.0_20261113'
$script:verificacoes = 0

function Conferir([bool]$Condicao, [string]$Descricao, [string]$Detalhe) {
    if (-not $Condicao) { throw "FALHOU: $Descricao. $Detalhe" }
    $script:verificacoes++
    Write-Host "OK $script:verificacoes - $Descricao"
}

function Escrever([string]$Caminho, [string]$Conteudo) {
    New-Item -ItemType Directory -Path (Split-Path -Parent $Caminho) -Force | Out-Null
    [IO.File]::WriteAllText($Caminho, $Conteudo)
}

function Hash([string]$Caminho) {
    (Get-FileHash -Algorithm SHA256 -LiteralPath $Caminho).Hash.ToLowerInvariant()
}

function Estado([string]$Raiz) {
    $prefixo = $Raiz.TrimEnd('\') + '\'
    $estado = foreach ($item in Get-ChildItem -LiteralPath $Raiz -Recurse -Force | Sort-Object FullName) {
        $relativo = $item.FullName.Substring($prefixo.Length)
        if ($item.PSIsContainer) { "$relativo/" }
        else { "$relativo|$(Hash $item.FullName)|$($item.LastWriteTimeUtc.Ticks)" }
    }
    $estado -join [Environment]::NewLine
}

function NovoPacote([string]$Versao) {
    $pasta = Join-Path $artefatos $Versao
    $itens = @($principal, 'TrichesMEP.Hidro.Core.dll')
    foreach ($item in $itens) {
        Escrever (Join-Path $pasta $item) "Binario simulado $item de $Versao"
    }
    $linhas = foreach ($item in $itens) {
        "$(Hash (Join-Path $pasta $item))  $item"
    }
    [IO.File]::WriteAllLines((Join-Path $pasta 'manifesto.sha256'), [string[]]$linhas)
}

function Instalar {
    param([string]$Versao, [switch]$AtualizarLoader)
    $opcoes = @()
    if ($AtualizarLoader) { $opcoes += '-AtualizarLoader' }
    $saida = & $powershell -NoProfile -ExecutionPolicy Bypass -File $instalador -Versao $Versao -Artefatos $artefatos -Addins $addins @opcoes
    [pscustomobject]@{ Codigo = $LASTEXITCODE; Saida = $saida -join [Environment]::NewLine }
}

New-Item -ItemType Directory -Path $temporaria | Out-Null
try {
    $registroOriginal = @(
        '<RevitAddIns>'
        '  <AddIn Type="Application">'
        '    <Name>TrichesMEP</Name>'
        '    <Assembly>TrichesMEP\loader\TrichesMEP.Loader.dll</Assembly>'
        '    <AddInId>4C5FFF78-FA18-4F60-A0BC-4E466BE40420</AddInId>'
        '    <FullClassName>TrichesMEP.Loader.App</FullClassName>'
        '  </AddIn>'
        '</RevitAddIns>'
    ) -join [Environment]::NewLine
    Escrever $original $registroOriginal
    $raizOriginal = Join-Path $addins 'TrichesMEP'
    Escrever (Join-Path $raizOriginal 'current.txt') '1.2.7_20261020'
    Escrever (Join-Path $raizOriginal 'loader\TrichesMEP.Loader.dll') 'Loader original'
    Escrever (Join-Path $raizOriginal 'versoes\1.2.7_20261020\TrichesMEP.dll') 'Versao original'
    $hashOriginal = Hash $original
    $estadoOriginal = Estado $raizOriginal

    Escrever (Join-Path $artefatos 'loader\TrichesMEP.Hidro.Loader.dll') 'Loader Hidro simulado'
    Copy-Item -LiteralPath $manifestoHidro -Destination $addinEmpacotado
    NovoPacote $versao

    $resultado = Instalar $versao
    Conferir ($resultado.Codigo -eq 0) 'Primeira instalacao Hidro conclui' $resultado.Saida
    Conferir (([IO.File]::ReadAllText($current)) -ceq $versao) 'Current Hidro aponta para a versao instalada'
    $pastaInstalada = Join-Path $hidro "versoes\$versao"
    $pastaOrigem = Join-Path $artefatos $versao
    Conferir ((Hash (Join-Path $pastaInstalada $principal)) -ceq (Hash (Join-Path $pastaOrigem $principal))) 'Payload instalado tem o SHA-256 do pacote'
    Conferir ((Hash (Join-Path $addins 'TrichesMEP.Hidro.addin')) -ceq (Hash $manifestoHidro)) 'Manifesto Hidro tem caminho e conteudo proprios'
    Conferir ((Hash $original) -ceq $hashOriginal -and (Estado $raizOriginal) -ceq $estadoOriginal) 'Instalacao preserva as sentinelas do TrichesMEP original'

    $estadoAposInstalar = Estado $addins
    $resultado = Instalar $versao
    Conferir ($resultado.Codigo -eq 1) 'Reexecucao recusa sobrescrever a versao imutavel' $resultado.Saida
    Conferir ($resultado.Saida -match 'ja esta instalada') 'Reexecucao informa que a versao ja esta instalada' $resultado.Saida
    Conferir ((Estado $addins) -ceq $estadoAposInstalar) 'Reexecucao preserva arquivos, hashes e datas nos dois produtos'

    $adulterada = '0.1.0_20261114'
    NovoPacote $adulterada
    Escrever (Join-Path $artefatos "$adulterada\$principal") 'Conteudo alterado apos o manifesto'
    $resultado = Instalar $adulterada
    Conferir ($resultado.Codigo -eq 1) 'Pacote adulterado e recusado' $resultado.Saida
    Conferir ($resultado.Saida -match 'SHA-256 diferente') 'Recusa identifica a divergencia de SHA-256' $resultado.Saida
    Conferir ((Estado $addins) -ceq $estadoAposInstalar) 'Divergencia de SHA-256 nao altera as instalacoes'

    $registroIncorreto = '0.1.0_20261115'
    NovoPacote $registroIncorreto
    Copy-Item -LiteralPath $original -Destination $addinEmpacotado -Force
    $resultado = Instalar $registroIncorreto
    Conferir ($resultado.Codigo -eq 1) 'Manifesto original renomeado e recusado' $resultado.Saida
    Conferir ($resultado.Saida -match 'manifesto \.addin do pacote nao pertence ao TrichesMEP Hidro') 'Recusa identifica a identidade incorreta do manifesto' $resultado.Saida
    Conferir ((Estado $addins) -ceq $estadoAposInstalar) 'Manifesto incorreto nao altera as instalacoes'

    $personalizada = '0.1.0_20261116'
    NovoPacote $personalizada
    Copy-Item -LiteralPath $manifestoHidro -Destination $addinEmpacotado -Force
    Escrever (Join-Path $artefatos 'loader\TrichesMEP.Hidro.Loader.dll') 'Loader novo simulado'
    $addinAtual = Join-Path $addins 'TrichesMEP.Hidro.addin'
    Add-Content -LiteralPath $addinAtual -Value '<!-- personalizacao da estacao -->' -Encoding UTF8
    $estadoPersonalizado = Estado $addins
    $resultado = Instalar $personalizada -AtualizarLoader
    Conferir ($resultado.Codigo -eq 1) 'Atualizacao do loader recusa substituir manifesto personalizado' $resultado.Saida
    Conferir ($resultado.Saida -match 'manifesto .+ preservados') 'Recusa informa a preservacao do manifesto' $resultado.Saida
    Conferir ((Estado $addins) -ceq $estadoPersonalizado) 'Recusa preserva o manifesto, o loader e a revisao ativa'

    Write-Host "$script:verificacoes verificacoes passaram."
}
finally {
    $pastaTeste = Get-Item -LiteralPath $temporaria
    if ($pastaTeste.Parent.FullName -cne $base -or $pastaTeste.Name -cne $nomeTeste -or
        ($pastaTeste.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Pasta de teste inesperada: $($pastaTeste.FullName)"
    }
    Remove-Item -LiteralPath $pastaTeste.FullName -Recurse -Force
}
