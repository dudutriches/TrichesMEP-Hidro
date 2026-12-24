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
    $itens = @($principal, 'TrichesMEP.Hidro.Core.dll', 'familias\Shaft_Sugerido_TrichesMEP.rfa')
    foreach ($item in $itens) {
        Escrever (Join-Path $pasta $item) "Binario simulado $item de $Versao"
    }
    $linhas = foreach ($item in $itens) {
        "$(Hash (Join-Path $pasta $item))  $item"
    }
    [IO.File]::WriteAllLines((Join-Path $pasta 'manifesto.sha256'), [string[]]$linhas)
}

# Acrescenta ao manifesto linhas "<sha>  <caminho>" (criando o arquivo quando ele pode existir no disco).
function AcrescentarAoManifesto([string]$Versao, [string]$Caminho, [switch]$CriarArquivo) {
    $pasta = Join-Path $artefatos $Versao
    $hash = '0' * 64
    if ($CriarArquivo) {
        Escrever (Join-Path $pasta $Caminho) "Arquivo $Caminho"
        $hash = Hash (Join-Path $pasta $Caminho)
    }
    [IO.File]::AppendAllText((Join-Path $pasta 'manifesto.sha256'), "$hash  $Caminho" + [Environment]::NewLine)
}

# Abre o arquivo como o Revit faz com o loader: leitura compartilhada, sem permitir escrita nem troca.
function Travar([string]$Caminho) {
    return [IO.File]::Open($Caminho, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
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

    Copy-Item -LiteralPath $manifestoHidro -Destination $addinEmpacotado -Force

    $extra = '0.1.0_20261117'
    NovoPacote $extra
    Escrever (Join-Path $artefatos "$extra\extra.dll") 'Arquivo que o manifesto nao lista'
    $resultado = Instalar $extra
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'arquivo fora do manifesto: extra\.dll') 'Arquivo fora do manifesto e recusado' $resultado.Saida
    Conferir ((Estado $addins) -ceq $estadoAposInstalar) 'Arquivo fora do manifesto nao altera as instalacoes'

    $n = 0
    foreach ($proibido in @('..\fora.dll', '../fora.dll', 'sub/fora.dll', 'C:\fora.dll', '\fora.dll', 'a:b.dll', 'sub\..\fora.dll', '.oculto.dll', 'nome com espaco.dll', 'NUL.json', 'aux\x.png', 'com1.dll', 'dir.\a.json', 'familias\NUL.rfa', 'familias\nome com espaco.rfa')) {
        $n++
        $caso = '0.1.0_20261118_r' + $n.ToString('00')
        NovoPacote $caso
        AcrescentarAoManifesto $caso $proibido
        $resultado = Instalar $caso
        Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'caminho proibido no manifesto') "Caminho '$proibido' e recusado" $resultado.Saida
    }
    Conferir ((Estado $addins) -ceq $estadoAposInstalar) 'Caminhos proibidos nao alteram as instalacoes'

    $n = 0
    foreach ($inesperado in @('ui\script.ps1', 'app.exe', 'TrichesMEP.Hidro.pdb', 'sem-extensao', 'x.rfa', 'ui\x.rfa', 'familias\sub\x.rfa', 'familias\x.rfa.exe', 'ui\familias\x.rfa')) {
        $n++
        $caso = '0.1.0_20261119_r' + $n.ToString('00')
        NovoPacote $caso
        AcrescentarAoManifesto $caso $inesperado -CriarArquivo
        $resultado = Instalar $caso
        Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'extensao nao permitida no manifesto') "Extensao de '$inesperado' e recusada" $resultado.Saida
    }
    $repetido = '0.1.0_20261120'
    NovoPacote $repetido
    AcrescentarAoManifesto $repetido 'trichesmep.hidro.dll'
    $resultado = Instalar $repetido
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'caminho repetido no manifesto') 'Caminho repetido no manifesto e recusado' $resultado.Saida
    Conferir ((Estado $addins) -ceq $estadoAposInstalar) 'Extensoes e repeticoes recusadas nao alteram as instalacoes'

    # Loader aberto pelo Revit: a troca falha, o loader instalado, a versao ativa e o resto ficam como estavam.
    $travado = '0.1.0_20261121'
    NovoPacote $travado
    Escrever (Join-Path $artefatos 'loader\TrichesMEP.Hidro.Loader.dll') 'Loader Hidro simulado 2'
    $loaderInstalado = Join-Path $hidro 'loader\TrichesMEP.Hidro.Loader.dll'
    $trava = Travar $loaderInstalado
    try { $resultado = Instalar $travado -AtualizarLoader } finally { $trava.Dispose() }
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'nao foi possivel gravar .+ versao ativa nao mudou') 'Loader travado recusa a instalacao' $resultado.Saida
    Conferir ((Estado $addins) -ceq $estadoAposInstalar) 'Loader travado nao deixa .novo, copia temporaria nem versao nova'

    # current.txt travado: falha na ultima gravacao. A pasta criada nesta execucao sai e a versao ativa continua.
    Escrever (Join-Path $artefatos 'loader\TrichesMEP.Hidro.Loader.dll') 'Loader Hidro simulado'
    $trava = Travar $current
    try { $resultado = Instalar $travado } finally { $trava.Dispose() }
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match "current\.txt nao foi trocado.+versao ativa continua '$versao'") 'Falha ao trocar current.txt e informada' $resultado.Saida
    Conferir ((Estado $addins) -ceq $estadoAposInstalar) 'Falha ao trocar current.txt preserva a revisao ativa e remove a pasta nova'

    # Sobra de uma execucao interrompida: com arquivos so do manifesto, sai; com algo a mais, recusa e preserva.
    $temporariaAntiga = Join-Path $hidro "versoes\.$travado.copiando"
    Escrever (Join-Path $temporariaAntiga 'lixo.txt') 'Arquivo desconhecido'
    $resultado = Instalar $travado
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'arquivos fora do manifesto') 'Pasta temporaria com arquivo desconhecido e recusada' $resultado.Saida
    Conferir (Test-Path -LiteralPath (Join-Path $temporariaAntiga 'lixo.txt')) 'Arquivo desconhecido da pasta temporaria e preservado'
    Remove-Item -LiteralPath (Join-Path $temporariaAntiga 'lixo.txt')

    # Junction na sobra apontando para fora, com um arquivo que o manifesto lista: nada la fora e apagado.
    $comSub = '0.1.0_20261122'
    NovoPacote $comSub
    AcrescentarAoManifesto $comSub 'sub\a.json' -CriarArquivo
    $sentinela = Join-Path $temporaria 'sentinela'
    Escrever (Join-Path $sentinela 'a.json') 'Arquivo de fora'
    $antesDaJuncao = Estado $addins
    $sobraComSub = Join-Path $hidro "versoes\.$comSub.copiando"
    New-Item -ItemType Directory -Path $sobraComSub | Out-Null
    $juncao = Join-Path $sobraComSub 'sub'
    New-Item -ItemType Junction -Path $juncao -Value $sentinela | Out-Null
    try { $resultado = Instalar $comSub } finally { [IO.Directory]::Delete($juncao); [IO.Directory]::Delete($sobraComSub) }
    Conferir ($resultado.Codigo -eq 1 -and $resultado.Saida -match 'redirecionamentos') 'Sobra com junction e recusada' $resultado.Saida
    Conferir (Test-Path -LiteralPath (Join-Path $sentinela 'a.json')) 'Arquivo alcancado pela junction e preservado'
    Conferir ((Estado $addins) -ceq $antesDaJuncao) 'Sobra com junction nao altera as instalacoes'

    Escrever (Join-Path $temporariaAntiga $principal) 'Copia interrompida'

    # Atualizacao do loader sem trava: troca por File.Replace, ativa a versao e preserva a anterior.
    $estadoAnterior = Estado (Join-Path $hidro "versoes\$versao")
    Escrever (Join-Path $artefatos 'loader\TrichesMEP.Hidro.Loader.dll') 'Loader Hidro simulado 3'
    $resultado = Instalar $travado -AtualizarLoader
    Conferir ($resultado.Codigo -eq 0 -and $resultado.Saida -match 'TrichesMEP\.Hidro\.Loader\.dll: atualizado') 'Loader e atualizado com -AtualizarLoader' $resultado.Saida
    Conferir ((Hash $loaderInstalado) -ceq (Hash (Join-Path $artefatos 'loader\TrichesMEP.Hidro.Loader.dll'))) 'Loader instalado tem o SHA-256 do pacote'
    Conferir (([IO.File]::ReadAllText($current)) -ceq $travado) 'Current aponta para a versao nova'
    Conferir (-not (Test-Path -LiteralPath "$loaderInstalado.novo") -and -not (Test-Path -LiteralPath $temporariaAntiga) -and
        -not (Test-Path -LiteralPath "$current.tmp")) 'Nenhum arquivo temporario fica para tras'
    Conferir ((Estado (Join-Path $hidro "versoes\$versao")) -ceq $estadoAnterior) 'Versao anterior fica intacta'

    # Release v0.2.0-r91: o mesmo manifesto com CRLF. Conhecido: -AtualizarLoader troca pelo do pacote.
    $addinAtual = Join-Path $addins 'TrichesMEP.Hidro.addin'
    $textoCrlf = [IO.File]::ReadAllText($manifestoHidro).Replace("`r`n", "`n").Replace("`n", "`r`n")
    [IO.File]::WriteAllText($addinAtual, $textoCrlf)
    Conferir ((Hash $addinAtual) -ceq 'a48f5b7e070a76aea7bfce273407ffb6632afb6b703b0666412c266d8f7f6c93') 'Copia CRLF reproduz o manifesto da release r91'
    $crlf = '0.1.0_20261123'
    NovoPacote $crlf
    $resultado = Instalar $crlf -AtualizarLoader
    Conferir ($resultado.Codigo -eq 0 -and (Hash $addinAtual) -ceq (Hash $addinEmpacotado)) 'Manifesto CRLF da r91 e trocado pelo do pacote' $resultado.Saida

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
